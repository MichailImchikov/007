using System;
using System.Collections.Generic;
using UnityEngine;

namespace FPS.Smash
{
    public enum SmashFxEvent : byte
    {
        HitLight = 0,
        HitHeavy = 1,
        Block = 2,
        Jump = 3,
        DoubleJump = 4,
        Land = 5,
        WallBounce = 6,
        GroundBounce = 7,
        Shockwave = 8,
        CounterTrigger = 9,
        UltActivate = 10,
        KO = 11,
        ShieldBreak = 12,
        Pickup = 13,
    }

    public enum SmashExtraFxKind : byte
    {
        Beam = 0,              // p0=start, p1=end, a=thickness, b=life, i0=sfx (0=none,1=ShotSniper,2=Warp)
        SkyPillar = 1,         // p0=(x,height), a=width, b=life, i0=(int)fighterId
        GrappleChain = 2,      // p0=start, p1=anchor, b=life
        EarthSpikes = 3,       // p0=pos, a=radius, i0=count
        LightningArcs = 4,     // p0=pos, i0=count
        IcePrison = 5,         // p0=pos, b=duration
        TimeGearBurst = 6,     // p0=pos, a=radius, b=life
        RageBurst = 7,         // p0=pos, a=radius, b=life
        HealBurst = 8,         // p0=pos
        JumpRing = 9,          // p0=pos
        HitBurstRaw = 10,      // p0=pos, a=heavy(1/0), i0=(int)fighterId (-1 none), i1=facing
        TeleportTelegraph = 11,// p0=origin, p1=targetHint, a=hasTarget(1/0), b=duration, i0=(int)fighterId
        PickupBurst = 12,      // p0=pos
        InkSlash = 13,         // p0=pos, a=heavy(1/0), i0=(int)fighterId, i1=facing
        GroundBlood = 14,      // p0=pos, a=heavy(1/0)
        Dust = 15,             // p0=pos, a=spread, i0=count
        Banner = 16,           // text, b=duration
    }

    public struct SmashExtraFx
    {
        public SmashExtraFxKind kind;
        public Vector2 p0;
        public Vector2 p1;
        public Color color;
        public float a;
        public float b;
        public int i0;
        public int i1;
        public string text;
    }

    public struct SmashHookSnap
    {
        public int handle;
        public Vector2 start;
        public Vector2 tip;
        public float whip;
        public float phase;
        public float hookScale;
    }

    /// <summary>
    /// Deterministic 60 Hz platform-fighter combat & physics simulation for 2 to 6 fighters.
    /// Handles 2D movement, one-way pass-through platforms, moving platforms, input buffering,
    /// directional Light/Heavy/Special/Ultimate combat, hitstop, combo chaining, wall/ground bounces,
    /// shields/dodges/counters, projectiles, gravity runes, and HP + Stock KO flow.
    /// </summary>
    public class SmashSim
    {
        public const float FixedDt = 1f / 120f;

        public SmashArena Arena { get; private set; }
        public readonly List<SmashFighter> Fighters = new List<SmashFighter>();
        public readonly List<SmashProjectile> Projectiles = new List<SmashProjectile>();
        public readonly List<SmashRune> Runes = new List<SmashRune>();
        public readonly List<SmashPickup> Pickups = new List<SmashPickup>();
        readonly List<ActiveHook> activeHooks = new List<ActiveHook>(4);

        class ActiveHook
        {
            public int ownerSlot;
            public int facing;
            public int chainHandle;
            public MoveSpec spec;
            public Vector2 targetEnd;
            public Vector2 currentTip;
            public Vector2 catchStartPos;
            public SmashFighter caught;
            public int phase; // 0 = extending out, 1 = impale bite pause, 2 = reeling back together with enemy!
            public float phaseT;
            public float extendDur;
            public float biteDur;
            public float reelDur;
            public float totalT;
        }
        float pickupSpawnT = 4.5f;

        public float SimTime { get; private set; }
        public float TimeLeft { get; set; }
        public float GlobalSlowMoT { get; set; }
        public bool MatchEnded { get; private set; }
        public int WinnerSlot { get; private set; } = -1;
        public float CountdownT { get; set; } = 2.4f;
        public string BannerText { get; private set; } = "";
        public float BannerT { get; private set; }

        // Training mode state & live move readout
        public bool IsTraining { get; set; }
        public DummyBehavior DummyMode { get; set; } = DummyBehavior.Stand;
        public string LastMoveLabel { get; private set; } = "Нажми J, K, L или Space!";
        public float LastMoveDamage { get; private set; }
        public float CurrentComboDmg { get; private set; }
        public int CurrentComboHits { get; private set; }
        float dummyJumpTimer;

        public event Action<SmashFxEvent, Vector2, int, Color> OnFxEvent;
        public event Action<SmashExtraFx> OnExtraFx;
        public event Action<SmashProjectile> OnProjectileSpawned;
        public event Action<int, Vector2, Color, bool, int, int> OnProjectileEnded;
        public event Action<int, int, int> OnComboChanged; // attackerSlot, comboCount, victimSlot
        public event Action<int, ComboDef> OnComboFinisher; // attackerSlot, completed signature combo
        public event Action<int, int> OnKO;                // killerSlot, victimSlot

        public void NotifyComboFinisher(int attackerSlot, ComboDef combo) => OnComboFinisher?.Invoke(attackerSlot, combo);

        public int ActiveHookCount => activeHooks.Count;

        public bool TryGetHookSnap(int index, out SmashHookSnap snap)
        {
            snap = default;
            if (index < 0 || index >= activeHooks.Count) return false;
            var hk = activeHooks[index];
            var owner = (hk.ownerSlot >= 0 && hk.ownerSlot < Fighters.Count) ? Fighters[hk.ownerSlot] : null;
            if (owner == null || !owner.Alive) return false;
            Vector2 hand = owner.pos + new Vector2(hk.facing * 0.72f, 1.05f);
            float whip = hk.phase == 0
                ? Mathf.Sin(Mathf.Clamp01(hk.phaseT / Mathf.Max(0.01f, hk.extendDur)) * Mathf.PI) * 0.36f
                : (hk.phase == 1 ? Mathf.Sin(hk.phaseT * 60f) * 0.05f : 0.03f);
            float hScale = hk.phase == 1 ? 1.12f : 1.0f;
            snap = new SmashHookSnap
            {
                handle = hk.chainHandle,
                start = hand,
                tip = hk.currentTip,
                whip = whip,
                phase = hk.totalT * 24f,
                hookScale = hScale,
            };
            return true;
        }

        public void EmitExtraFx(in SmashExtraFx fx)
        {
            if (OnExtraFx != null)
            {
                OnExtraFx.Invoke(fx);
                return;
            }
            ExecuteExtraFxFallback(fx);
        }

        static void ExecuteExtraFxFallback(in SmashExtraFx fx)
        {
            if (!SmashFX.I) return;
            switch (fx.kind)
            {
                case SmashExtraFxKind.Beam:
                    SmashFX.I.SpawnBeam(fx.p0, fx.p1, fx.color, fx.a, fx.b);
                    break;
                case SmashExtraFxKind.SkyPillar:
                    SmashFX.I.SpawnSkyPillar(fx.p0.x, fx.p0.y, fx.color, fx.a, fx.b);
                    if (fx.i0 == (int)FighterId.Valkyrie) SmashFX.I.SpawnHeavenSpear(fx.p0.x, 0f, fx.a * 0.65f, 0.52f);
                    else if (fx.i0 == (int)FighterId.Frost) SmashFX.I.SpawnIcePrison(new Vector2(fx.p0.x, 0f), 0.58f);
                    break;
                case SmashExtraFxKind.GrappleChain:
                    SmashFX.I.SpawnGrappleChain(fx.p0, fx.p1, fx.color, fx.b);
                    break;
                case SmashExtraFxKind.EarthSpikes:
                    SmashFX.I.SpawnEarthSpikes(fx.p0, fx.a, fx.i0);
                    break;
                case SmashExtraFxKind.LightningArcs:
                    SmashFX.I.SpawnLightningArcs(fx.p0, fx.i0);
                    break;
                case SmashExtraFxKind.IcePrison:
                    SmashFX.I.SpawnIcePrison(fx.p0, fx.b);
                    break;
                case SmashExtraFxKind.TimeGearBurst:
                    SmashFX.I.SpawnTimeGearBurst(fx.p0, fx.a, fx.b);
                    break;
                case SmashExtraFxKind.RageBurst:
                    SmashFX.I.SpawnRageBurst(fx.p0, fx.a, fx.b);
                    break;
                case SmashExtraFxKind.HealBurst:
                    SmashFX.I.SpawnHealBurst(fx.p0);
                    break;
                case SmashExtraFxKind.JumpRing:
                    SmashFX.I.SpawnJumpRing(fx.p0, fx.color);
                    break;
                case SmashExtraFxKind.HitBurstRaw:
                    SmashFX.I.SpawnHitBurst(fx.p0, fx.color, fx.a > 0.5f, false, fx.i0 >= 0 ? (FighterId?)fx.i0 : null, fx.i1 != 0 ? fx.i1 : 1);
                    break;
                case SmashExtraFxKind.TeleportTelegraph:
                    SmashFX.I.SpawnTeleportTelegraph(fx.p0, fx.p1, fx.a > 0.5f, fx.color, fx.b, (FighterId)Mathf.Max(0, fx.i0));
                    break;
                case SmashExtraFxKind.PickupBurst:
                    SmashFX.I.SpawnPickupBurst(fx.p0, fx.color);
                    break;
                case SmashExtraFxKind.InkSlash:
                    SmashFX.I.SpawnInkSlash(fx.p0, fx.i1 != 0 ? fx.i1 : 1, fx.a > 0.5f, (FighterId)Mathf.Max(0, fx.i0));
                    break;
                case SmashExtraFxKind.GroundBlood:
                    SmashFX.I.SpawnGroundBloodPool(fx.p0, fx.a > 0.5f);
                    break;
                case SmashExtraFxKind.Dust:
                    SmashFX.I.SpawnDust(fx.p0, fx.i0, fx.a);
                    break;
            }
        }

        public void PlayBeam(Vector2 start, Vector2 end, Color col, float thickness = 0.42f, float life = 0.28f, int sfxCode = 0)
            => EmitExtraFx(new SmashExtraFx { kind = SmashExtraFxKind.Beam, p0 = start, p1 = end, color = col, a = thickness, b = life, i0 = sfxCode });
        public void PlaySkyPillar(float x, float height, Color col, float width, float life, FighterId fid)
            => EmitExtraFx(new SmashExtraFx { kind = SmashExtraFxKind.SkyPillar, p0 = new Vector2(x, height), color = col, a = width, b = life, i0 = (int)fid });
        public void PlayGrappleChain(Vector2 start, Vector2 anchor, Color col, float life = 0.38f)
            => EmitExtraFx(new SmashExtraFx { kind = SmashExtraFxKind.GrappleChain, p0 = start, p1 = anchor, color = col, b = life });
        public void PlayEarthSpikes(Vector2 pos, float radius = 2.2f, int count = 3)
            => EmitExtraFx(new SmashExtraFx { kind = SmashExtraFxKind.EarthSpikes, p0 = pos, a = radius, i0 = count });
        public void PlayLightningArcs(Vector2 pos, int count = 4)
            => EmitExtraFx(new SmashExtraFx { kind = SmashExtraFxKind.LightningArcs, p0 = pos, i0 = count });
        public void PlayIcePrison(Vector2 pos, float duration = 1.15f)
            => EmitExtraFx(new SmashExtraFx { kind = SmashExtraFxKind.IcePrison, p0 = pos, b = duration });
        public void PlayTimeGearBurst(Vector2 pos, float radius = 2.6f, float life = 0.65f)
            => EmitExtraFx(new SmashExtraFx { kind = SmashExtraFxKind.TimeGearBurst, p0 = pos, a = radius, b = life });
        public void PlayRageBurst(Vector2 pos, float radius = 2.2f, float life = 0.48f)
            => EmitExtraFx(new SmashExtraFx { kind = SmashExtraFxKind.RageBurst, p0 = pos, a = radius, b = life });
        public void PlayHealBurst(Vector2 pos)
            => EmitExtraFx(new SmashExtraFx { kind = SmashExtraFxKind.HealBurst, p0 = pos });
        public void PlayJumpRing(Vector2 pos, Color col)
            => EmitExtraFx(new SmashExtraFx { kind = SmashExtraFxKind.JumpRing, p0 = pos, color = col });
        public void PlayHitBurstRaw(Vector2 pos, Color col, bool heavy, FighterId? fid, int facing = 1)
            => EmitExtraFx(new SmashExtraFx { kind = SmashExtraFxKind.HitBurstRaw, p0 = pos, color = col, a = heavy ? 1f : 0f, i0 = fid.HasValue ? (int)fid.Value : -1, i1 = facing });
        public void PlayTeleportTelegraph(Vector2 origin, Vector2 targetHint, bool hasTarget, Color col, float duration, FighterId fid)
            => EmitExtraFx(new SmashExtraFx { kind = SmashExtraFxKind.TeleportTelegraph, p0 = origin, p1 = targetHint, a = hasTarget ? 1f : 0f, b = duration, color = col, i0 = (int)fid });
        public void PlayPickupBurst(Vector2 pos, Color col)
            => EmitExtraFx(new SmashExtraFx { kind = SmashExtraFxKind.PickupBurst, p0 = pos, color = col });
        public void PlayInkSlash(Vector2 pos, int facing, bool heavy, FighterId fid)
            => EmitExtraFx(new SmashExtraFx { kind = SmashExtraFxKind.InkSlash, p0 = pos, a = heavy ? 1f : 0f, i0 = (int)fid, i1 = facing });
        public void PlayGroundBlood(Vector2 pos, bool heavy)
            => EmitExtraFx(new SmashExtraFx { kind = SmashExtraFxKind.GroundBlood, p0 = pos, a = heavy ? 1f : 0f });
        public void PlayDust(Vector2 pos, int count = 5, float spread = 1f)
            => EmitExtraFx(new SmashExtraFx { kind = SmashExtraFxKind.Dust, p0 = pos, a = spread, i0 = count });

        public bool HasActiveHook(int ownerSlot)
        {
            for (int i = 0; i < activeHooks.Count; i++)
                if (activeHooks[i].ownerSlot == ownerSlot) return true;
            return false;
        }

        int nextObjId = 1;
        Transform fxParent;

        public void Init(SmashArena arena, Transform worldParent)
        {
            Arena = arena;
            fxParent = worldParent;
            SimTime = 0f;
            TimeLeft = SmashSettings.MatchTime;
            MatchEnded = false;
            WinnerSlot = -1;
            CountdownT = IsTraining ? 0f : 2.2f;
            BannerText = IsTraining ? "ТРЕНИРОВКА · ПРОБУЙ ПРИЁМЫ!" : "";
            BannerT = IsTraining ? 1.8f : 0f;
            LastMoveLabel = "Нажми J / K / L / Space";
            LastMoveDamage = 0f;
            CurrentComboDmg = 0f;
            CurrentComboHits = 0;
            dummyJumpTimer = 1.2f;
            Fighters.Clear();
            ClearObjects();
        }

        public void ClearObjects()
        {
            foreach (var p in Projectiles) if (p.visual) UnityEngine.Object.Destroy(p.visual);
            foreach (var r in Runes) if (r.visual) UnityEngine.Object.Destroy(r.visual);
            foreach (var pk in Pickups) if (pk.visual) UnityEngine.Object.Destroy(pk.visual);
            foreach (var hk in activeHooks) SmashFX.I?.DestroyLiveSpectralChain(hk.chainHandle);
            Projectiles.Clear();
            Runes.Clear();
            Pickups.Clear();
            activeHooks.Clear();
            pickupSpawnT = IsTraining ? 2.5f : 5.5f;
        }

        public void ShowBanner(string text, float duration)
        {
            BannerText = text;
            BannerT = duration;
            OnExtraFx?.Invoke(new SmashExtraFx { kind = SmashExtraFxKind.Banner, text = text ?? "", b = duration });
        }

        /// <summary>Client mirror helper: advance local clock & sync match-end state from host snapshot.</summary>
        public void AdvanceClientClock(float dt)
        {
            SimTime += dt;
            if (BannerT > 0f) BannerT = Mathf.Max(0f, BannerT - dt);
            Arena?.TickVisuals(SimTime);
        }

        public void SyncClientMeta(float hostSimTime, float timeLeft, float countdownT, bool ended, int winnerSlot)
        {
            if (Mathf.Abs(SimTime - hostSimTime) > 0.25f) SimTime = hostSimTime;
            else SimTime = Mathf.Lerp(SimTime, hostSimTime, 0.25f);
            TimeLeft = timeLeft;
            CountdownT = countdownT;
            MatchEnded = ended;
            WinnerSlot = winnerSlot;
        }

        public void Step(float dt)
        {
            if (BannerT > 0f) BannerT = Mathf.Max(0f, BannerT - dt);
            if (GlobalSlowMoT > 0f) GlobalSlowMoT = Mathf.Max(0f, GlobalSlowMoT - dt);

            SimTime += dt;
            Arena?.TickVisuals(SimTime);

            if (CountdownT > 0f)
            {
                float prev = CountdownT;
                CountdownT = Mathf.Max(0f, CountdownT - dt);
                if (prev > 0f && CountdownT <= 0f)
                {
                    ShowBanner("БОЙ!", 0.9f);
                    ProcAudio.Play(Sfx.AbilityReady, 0.8f);
                }
                return;
            }

            if (MatchEnded)
            {
                for (int i = 0; i < Fighters.Count; i++)
                {
                    var f = Fighters[i];
                    f.stateT += dt;
                    if (i == WinnerSlot) f.state = FighterState.Victory;
                }
                return;
            }

            if (!IsTraining) TimeLeft = Mathf.Max(0f, TimeLeft - dt);

            // 1. Update AI inputs (or passive Training Dummy behavior) & Training Auto-Demo driver
            for (int i = 0; i < Fighters.Count; i++)
            {
                var f = Fighters[i];
                if (f.isBot)
                {
                    if (IsTraining) f.input = ThinkTrainingDummy(f, dt);
                    else if (f.ai != null) f.input = f.ai.Think(f, this, dt);
                }
                else if (IsTraining && f.isLocalHuman && f.comboState.demoActive)
                {
                    f.input = SmashComboSystem.StepAutoDemo(this, f, dt);
                }
            }

            // 2. Step each fighter
            for (int i = 0; i < Fighters.Count; i++)
                StepFighter(Fighters[i], dt);

            // 3. Soft fighter-fighter body separation (keeps brawls readable!)
            ResolveFighterPush();

            // 4. Active attack hitboxes
            for (int i = 0; i < Fighters.Count; i++)
                StepAttackHitboxes(Fighters[i], dt);

            // 5. Projectiles, Active Spectral Chains, Gravity Runes & Collectible Arena Pickups
            StepProjectiles(dt);
            StepActiveHooks(dt);
            StepRunes(dt);
            StepPickups(dt);

            // 6. Check win condition
            CheckMatchEnd();
        }

        // ================================================================== Fighter Step

        void StepFighter(SmashFighter f, float dt)
        {
            // Combo decay & unique MK combo timers
            SmashComboSystem.TickState(this, f, dt);
            if (f.comboTimer > 0f)
            {
                f.comboTimer -= dt;
                if (f.comboTimer <= 0f)
                {
                    f.comboHits = 0;
                    SmashComboSystem.OnComboReset(this, f);
                }
            }

            // Cooldowns & timers
            if (f.invulnT > 0f) f.invulnT = Mathf.Max(0f, f.invulnT - dt);
            if (f.dodgeCooldownT > 0f) f.dodgeCooldownT = Mathf.Max(0f, f.dodgeCooldownT - dt);
            if (f.parryWindowT > 0f) f.parryWindowT = Mathf.Max(0f, f.parryWindowT - dt);
            if (f.parryCooldownT > 0f) f.parryCooldownT = Mathf.Max(0f, f.parryCooldownT - dt);
            if (f.powerBuffT > 0f) f.powerBuffT = Mathf.Max(0f, f.powerBuffT - dt);
            if (f.speedBuffT > 0f) f.speedBuffT = Mathf.Max(0f, f.speedBuffT - dt);
            if (f.chillT > 0f) f.chillT = Mathf.Max(0f, f.chillT - dt);
            if (f.dropThroughT > 0f) f.dropThroughT = Mathf.Max(0f, f.dropThroughT - dt);

            // Chronos Time-Rewind history sampling (every 0.1s -> 1.5s recall!)
            if (f.Alive && f.fighterId == FighterId.Chronos)
            {
                f.rewindSampleT += dt;
                if (f.rewindSampleT >= 0.10f)
                {
                    f.rewindSampleT = 0f;
                    f.rewindHead = (f.rewindHead + 1) % f.rewindPos.Length;
                    f.rewindPos[f.rewindHead] = f.pos;
                    f.rewindHp[f.rewindHead] = f.hp;
                }
            }

            // Pyro Burn DOT ticking damage
            if (f.Alive && f.burnT > 0f)
            {
                f.burnT = Mathf.Max(0f, f.burnT - dt);
                f.burnTickT -= dt;
                if (f.burnTickT <= 0f)
                {
                    f.burnTickT = 0.42f;
                    f.hp = Mathf.Max(1f, f.hp - 9f);
                    f.rig?.TriggerFlash(new Color(1f, 0.42f, 0.10f), 0.08f);
                    PlayHitBurstRaw(f.pos + Vector2.up * 0.95f, new Color(1f, 0.45f, 0.10f), false, FighterId.Pyro, f.facing);
                }
            }

            // Frost / Chronos Solid Freeze lock (shatter on next hit deals +35%!)
            if (f.Alive && f.freezeT > 0f)
            {
                f.freezeT = Mathf.Max(0f, f.freezeT - dt);
                f.vel *= Mathf.Pow(0.86f, dt * 60f);
                f.rig?.TriggerFlash(new Color(0.45f, 0.92f, 1.0f), 0.06f);
                IntegratePhysics(f, dt, false);
                return;
            }
            float cdRate = (IsTraining && f.isLocalHuman && f.comboTimer <= 0f) ? 2.4f : 1f;
            for (int c = 0; c < 4; c++)
                if (f.specialCooldowns[c] > 0f) f.specialCooldowns[c] = Mathf.Max(0f, f.specialCooldowns[c] - dt * cdRate);

            // Passive ultimate trickle + shield regeneration + training dummy auto-heal
            if (f.Alive)
            {
                f.ultCharge = Mathf.Min(100f, f.ultCharge + dt * (IsTraining ? 6.5f : 1.6f));
                if (f.state != FighterState.Shield)
                    f.shieldHp = Mathf.Min(100f, f.shieldHp + dt * 16f);
                if (IsTraining && f.isBot && SimTime - f.lastHitTime > 2.3f && f.hp < f.maxHp)
                {
                    f.hp = Mathf.MoveTowards(f.hp, f.maxHp, f.maxHp * 0.85f * dt);
                    if (f.hp >= f.maxHp - 1f) { CurrentComboHits = 0; CurrentComboDmg = 0f; }
                }
            }

            // Always latch inputs into the buffer BEFORE hitstop early-out so combo presses during freeze-frames are NEVER lost!
            UpdateInputBuffer(f, dt);

            // Hitstop freeze frame (fighter pauses briefly on impact for juicy punch!)
            if (f.hitstopT > 0f)
            {
                f.hitstopT = Mathf.Max(0f, f.hitstopT - dt);
                return;
            }

            // KO & Respawn handling
            if (f.state == FighterState.KO)
            {
                f.stateT += dt;
                if (f.stocks > 0 && f.stateT >= 1.35f)
                {
                    f.hp = f.maxHp;
                    f.displayHp = f.maxHp;
                    f.shieldHp = 100f;
                    f.pos = new Vector2(UnityEngine.Random.Range(-5f, 5f), Arena.CeilingY - 2.6f);
                    f.vel = new Vector2(0f, -2.5f);
                    f.grounded = false;
                    f.jumpsLeft = f.Arch.maxJumps;
                    f.invulnT = 2.2f;
                    f.SetState(FighterState.Respawn);
                }
                return;
            }

            if (f.state == FighterState.Respawn)
            {
                f.stateT += dt;
                f.vel.y = -4.0f;
                f.vel.x = f.input.moveX * f.Arch.airSpeed * 0.7f;
                IntegratePhysics(f, dt, false);
                if (f.grounded || f.stateT >= 1.0f || f.bufJumpT > 0f || f.bufLightT > 0f)
                {
                    f.SetState(f.grounded ? FighterState.Idle : FighterState.AirFall);
                }
                return;
            }

            f.stateT += dt;

            // State-specific logic
            switch (f.state)
            {
                case FighterState.Hitstun:
                case FighterState.Launch:
                    StepHitstun(f, dt);
                    return;

                case FighterState.Knockdown:
                    f.vel.x = Mathf.MoveTowards(f.vel.x, 0f, 34f * dt);
                    IntegratePhysics(f, dt, false);
                    if (f.stateT >= 0.38f && (f.input.moveX != 0 || f.bufJumpT > 0f || f.bufLightT > 0f || f.bufHeavyT > 0f || f.bufSpecT > 0f || f.bufShieldT > 0f || f.stateT >= 0.85f))
                    {
                        f.invulnT = Mathf.Max(f.invulnT, 0.32f);
                        f.SetState(FighterState.Getup);
                    }
                    return;

                case FighterState.Getup:
                    f.vel.x = Mathf.MoveTowards(f.vel.x, 0f, 32f * dt);
                    IntegratePhysics(f, dt, false);
                    if (f.stateT >= 0.30f) f.SetState(FighterState.Idle);
                    return;

                case FighterState.Dodge:
                    StepDodge(f, dt, false);
                    return;

                case FighterState.AirDodge:
                    StepDodge(f, dt, true);
                    return;

                case FighterState.Shield:
                    StepShield(f, dt);
                    return;

                case FighterState.CounterStance:
                    f.vel.x = Mathf.MoveTowards(f.vel.x, 0f, 45f * dt);
                    IntegratePhysics(f, dt, false);
                    if (f.stateT >= f.activeMoveSpec.startup + f.activeMoveSpec.active)
                        f.SetState(f.grounded ? FighterState.Idle : FighterState.AirFall);
                    return;

                case FighterState.Attack:
                    StepAttackMotion(f, dt);
                    return;

                case FighterState.JumpSquat:
                    // Forgiving 42ms window so W + J/K/L pressed slightly unevenly executes Up-Attack instead of jumping!
                    if (TryStartCombatAction(f)) return;
                    // Forgiving drop-through if S was pressed a split-second after Space while standing on a platform!
                    if (f.standingPlatform >= 0 && (f.input.moveY < 0 || f.doubleTapDrop))
                    {
                        PerformPlatformDrop(f, dt);
                        return;
                    }
                    f.vel.x = Mathf.MoveTowards(f.vel.x, f.input.moveX * f.Arch.runSpeed * 0.85f, 65f * dt);
                    IntegratePhysics(f, dt, false);
                    if (f.stateT >= 0.042f)
                    {
                        f.grounded = false;
                        f.standingPlatform = -1;
                        f.vel.y = f.Arch.jumpVel * (f.speedBuffT > 0f ? 1.14f : 1.0f);
                        f.jumpsLeft = Mathf.Max(0, f.Arch.maxJumps - 1);
                        f.fastFalling = false;
                        SmashComboSystem.OnNormalJumpTaken(this, f);
                        f.SetState(FighterState.AirRise);
                        EmitFx(SmashFxEvent.Jump, f.pos, f.slot, f.Arch.accentColor);
                    }
                    return;

                case FighterState.Land:
                    f.vel.x = Mathf.MoveTowards(f.vel.x, 0f, 70f * dt);
                    IntegratePhysics(f, dt, false);
                    // Zero sluggishness on landing: allow instant attack, jump, drop-through, dodge, or run!
                    if (TryStartCombatAction(f)) return;
                    if (f.bufJumpT > 0f || f.doubleTapDrop || f.input.moveX != 0 || f.stateT >= 0.075f)
                        f.SetState(FighterState.Idle);
                    else
                        return;
                    break;
            }

            // Free locomotion (Idle / Run / Turn / Crouch / AirRise / AirDoubleJump / AirFall)
            if (TryStartCombatAction(f)) return;

            if (f.grounded)
            {
                f.coyoteT = 0.09f;
                f.jumpsLeft = f.Arch.maxJumps;
                f.fastFalling = false;

                // Platform drop-through: S + Space, BtnDrop (AI), or double-tap S + S while standing on a one-way platform!
                bool queuedJumpForDrop = f.comboState.dialCount > 0 && f.comboState.dialQueue[0].kind == DialActionKind.Jump;
                bool wantDrop = f.standingPlatform >= 0 && (
                    (f.input.moveY < 0 && (f.bufJumpT > 0f || queuedJumpForDrop))
                    || f.input.Down(SmashInputFrame.BtnDrop)
                    || f.doubleTapDrop);
                if (wantDrop)
                {
                    PerformPlatformDrop(f, dt);
                    return;
                }
                if (f.standingPlatform < 0) f.doubleTapDrop = false;

                // Jump takeoff (also honors FIFO queued Space jump!)
                bool queuedJump = f.comboState.dialCount > 0 && f.comboState.dialQueue[0].kind == DialActionKind.Jump;
                if (f.bufJumpT > 0f || queuedJump)
                {
                    f.bufJumpT = 0f;
                    if (queuedJump) f.comboState.PopDial();
                    f.SetState(FighterState.JumpSquat);
                    return;
                }

                // Pure double-tap side dodge (A+A or D+D with no attack/shield buttons!)
                if (f.doubleTapDodgeDir != 0 && f.dodgeCooldownT <= 0f)
                {
                    StartDodge(f, false, f.doubleTapDodgeDir);
                    f.doubleTapDodgeDir = 0;
                    return;
                }

                // Universal Block & Timed Parry-Counter on Shift / E!
                if ((f.bufShieldT > 0f || f.input.Held(SmashInputFrame.BtnShield)) && f.shieldHp > 12f)
                {
                    StartBlockParry(f);
                    return;
                }

                // Crouch or Run
                if (f.input.moveY < 0 && Mathf.Abs(f.input.moveX) == 0)
                {
                    f.vel.x = Mathf.MoveTowards(f.vel.x, 0f, 54f * dt);
                    if (f.state != FighterState.Crouch) f.SetState(FighterState.Crouch);
                }
                else if (f.input.moveX != 0)
                {
                    int wantDir = f.input.moveX > 0 ? 1 : -1;
                    float rageSpd = (f.fighterId == FighterId.Berserk) ? (1f + (1f - Mathf.Clamp01(f.hp / Mathf.Max(1f, f.maxHp))) * 0.25f) : 1f;
                    float spdMult = (f.speedBuffT > 0f ? 1.35f : 1.0f) * (f.chillT > 0f ? 0.58f : 1.0f) * rageSpd;
                    bool sharpTurn = f.facing != wantDir && Mathf.Abs(f.vel.x) > f.Arch.runSpeed * spdMult * 0.55f;
                    f.facing = wantDir;
                    float targetVx = wantDir * f.Arch.runSpeed * spdMult;
                    f.vel.x = Mathf.MoveTowards(f.vel.x, targetVx, f.Arch.accel * 1.65f * dt);
                    if (sharpTurn)
                    {
                        f.SetState(FighterState.Turn);
                        SmashFX.I?.SpawnDust(f.pos, 3, 0.7f);
                    }
                    else if (f.state != FighterState.Run && (f.state != FighterState.Turn || f.stateT > 0.06f))
                    {
                        f.SetState(FighterState.Run);
                    }
                }
                else
                {
                    f.vel.x = Mathf.MoveTowards(f.vel.x, 0f, 92f * dt);
                    if (Mathf.Abs(f.vel.x) < 0.2f && f.state != FighterState.Idle) f.SetState(FighterState.Idle);
                }
            }
            else
            {
                if (f.coyoteT > 0f) f.coyoteT = Mathf.Max(0f, f.coyoteT - dt);

                // Air jump (coyote or double/triple jump — also honors FIFO queued Jump!)
                bool queuedAirJump = f.comboState.dialCount > 0 && f.comboState.dialQueue[0].kind == DialActionKind.Jump;
                if ((f.bufJumpT > 0f || queuedAirJump) && (f.coyoteT > 0f || f.jumpsLeft > 0))
                {
                    f.bufJumpT = 0f;
                    bool isDouble = f.coyoteT <= 0f;
                    f.coyoteT = 0f;
                    if (isDouble) f.jumpsLeft = Mathf.Max(0, f.jumpsLeft - 1);
                    else f.jumpsLeft = Mathf.Max(0, f.Arch.maxJumps - 1);

                    f.vel.y = isDouble ? f.Arch.doubleJumpVel : f.Arch.jumpVel;
                    if (f.input.moveX != 0)
                    {
                        f.facing = f.input.moveX > 0 ? 1 : -1;
                        f.vel.x = f.facing * f.Arch.airSpeed * 0.9f;
                    }
                    f.fastFalling = false;
                    SmashComboSystem.OnNormalJumpTaken(this, f);
                    f.SetState(isDouble ? FighterState.AirDoubleJump : FighterState.AirRise);
                    EmitFx(isDouble ? SmashFxEvent.DoubleJump : SmashFxEvent.Jump, f.pos, f.slot, f.Arch.accentColor);
                }
                // Air Dodge on pure double-tap A+A / D+D!
                else if (f.doubleTapDodgeDir != 0 && f.dodgeCooldownT <= 0f)
                {
                    StartDodge(f, true, f.doubleTapDodgeDir);
                    f.doubleTapDodgeDir = 0;
                    return;
                }
                // Air Parry-Block on Shift / E tap!
                else if (f.bufShieldT > 0f && f.parryCooldownT <= 0f && f.shieldHp > 12f)
                {
                    StartBlockParry(f);
                    return;
                }

                // Air horizontal steering
                float targetVx = f.input.moveX * f.Arch.airSpeed;
                if (f.input.moveX != 0)
                    f.vel.x = Mathf.MoveTowards(f.vel.x, targetVx, f.Arch.airAccel * dt);
                else
                    f.vel.x = Mathf.MoveTowards(f.vel.x, 0f, f.Arch.airAccel * 0.28f * dt);

                // Fast-fall
                if (f.input.moveY < 0 && f.vel.y < 0.5f)
                    f.fastFalling = true;

                if (f.vel.y < -0.5f && f.state != FighterState.AirFall && !(f.state == FighterState.AirDoubleJump && f.stateT < 0.36f))
                    f.SetState(FighterState.AirFall);
            }

            IntegratePhysics(f, dt, true);
        }

        void UpdateInputBuffer(SmashFighter f, float dt)
        {
            const float Buf = 0.24f;
            SmashComboSystem.RecordInputs(this, f, dt);
            if (f.bufJumpT > 0f) f.bufJumpT = Mathf.Max(0f, f.bufJumpT - dt);
            if (f.bufLightT > 0f) f.bufLightT = Mathf.Max(0f, f.bufLightT - dt);
            if (f.bufHeavyT > 0f) f.bufHeavyT = Mathf.Max(0f, f.bufHeavyT - dt);
            if (f.bufSpecT > 0f) f.bufSpecT = Mathf.Max(0f, f.bufSpecT - dt);
            if (f.bufShieldT > 0f) f.bufShieldT = Mathf.Max(0f, f.bufShieldT - dt);
            if (f.bufUltT > 0f) f.bufUltT = Mathf.Max(0f, f.bufUltT - dt);
            if (f.downTapTimer > 0f) f.downTapTimer = Mathf.Max(0f, f.downTapTimer - dt);
            if (f.sideTapTimer > 0f) f.sideTapTimer = Mathf.Max(0f, f.sideTapTimer - dt);

            const ushort CombatBtns = SmashInputFrame.BtnLight | SmashInputFrame.BtnHeavy | SmashInputFrame.BtnSpecial | SmashInputFrame.BtnShield | SmashInputFrame.BtnUlt;
            bool anyCombat = ((f.input.buttons | f.input.pressed) & CombatBtns) != 0;

            bool downNow = f.input.moveY < 0;
            if (anyCombat)
            {
                f.doubleTapDrop = false;
                f.downTapTimer = 0f;
            }
            else if (downNow && !f.prevDownHeld)
            {
                if (f.downTapTimer > 0f)
                {
                    f.doubleTapDrop = true;
                    f.downTapTimer = 0f;
                }
                else
                {
                    f.downTapTimer = 0.28f;
                }
            }
            f.prevDownHeld = downNow;

            // Pure side double-tap detector: ONLY triggers when tapping A or D with ZERO combat/shield buttons pressed!
            if (anyCombat)
            {
                f.sideTapTimer = 0f;
                f.lastSideTapDir = 0;
                f.doubleTapDodgeDir = 0;
            }
            else if (f.input.moveX != 0 && f.prevMoveX == 0)
            {
                if (f.input.moveX == f.lastSideTapDir && f.sideTapTimer > 0f)
                {
                    f.doubleTapDodgeDir = f.input.moveX;
                    f.sideTapTimer = 0f;
                    f.lastSideTapDir = 0;
                }
                else
                {
                    f.lastSideTapDir = f.input.moveX;
                    f.sideTapTimer = 0.24f;
                }
            }
            f.prevMoveX = f.input.moveX;

            if (f.input.Down(SmashInputFrame.BtnJump)) f.bufJumpT = Buf;
            if (f.input.Down(SmashInputFrame.BtnLight)) { f.bufLightT = Buf; f.bufDirX = f.input.moveX; f.bufDirY = f.input.moveY; }
            if (f.input.Down(SmashInputFrame.BtnHeavy)) { f.bufHeavyT = Buf; f.bufDirX = f.input.moveX; f.bufDirY = f.input.moveY; }
            if (f.input.Down(SmashInputFrame.BtnSpecial)) { f.bufSpecT = Buf; f.bufDirX = f.input.moveX; f.bufDirY = f.input.moveY; }
            if (f.input.Down(SmashInputFrame.BtnShield)) { f.bufShieldT = Buf; f.bufDirX = f.input.moveX; f.bufDirY = f.input.moveY; }
            if (f.input.Down(SmashInputFrame.BtnUlt)) f.bufUltT = Buf;
        }

        bool TryStartCombatAction(SmashFighter f)
        {
            // Mortal Kombat FIFO Dial-a-Combo Queue takes full ownership whenever queued inputs exist
            // (so juggleJumpHoldT, bounceHoldT, HasActiveHook, and FIFO press order are NEVER bypassed by legacy buffers!).
            if (f.comboState.dialCount > 0)
            {
                if (SmashComboSystem.TryStartFromDialQueue(this, f))
                {
                    if (f.activeMove == MoveId.Ultimate)
                        EmitFx(SmashFxEvent.UltActivate, f.pos, f.slot, f.Arch.accentColor);
                    return true;
                }
                return false;
            }

            // Legacy fallback (only when dialQueue is empty)
            // Ultimate!
            if (f.bufUltT > 0f && f.ultCharge >= 99.5f)
            {
                f.bufUltT = 0f;
                if (f.input.moveX != 0) f.facing = f.input.moveX > 0 ? 1 : -1;
                f.StartMove(MoveId.Ultimate);
                EmitFx(SmashFxEvent.UltActivate, f.pos, f.slot, f.Arch.accentColor);
                return true;
            }

            // Specials (4 directions)
            if (f.bufSpecT > 0f)
            {
                MoveId mid;
                int cdIdx;
                if (f.bufDirY > 0) { mid = MoveId.SpecUp; cdIdx = 2; }
                else if (f.bufDirY < 0) { mid = MoveId.SpecDown; cdIdx = 3; }
                else if (f.bufDirX != 0) { mid = MoveId.SpecSide; cdIdx = 1; f.facing = f.bufDirX > 0 ? 1 : -1; }
                else { mid = MoveId.SpecNeutral; cdIdx = 0; }

                if (f.specialCooldowns[cdIdx] <= 0f)
                {
                    f.bufSpecT = 0f;
                    f.StartMove(mid);
                    ProcAudio.Play(Sfx.KnifeSwing, 0.5f, 0.14f);
                    return true;
                }
            }

            // Heavies (4 directions)
            if (f.bufHeavyT > 0f)
            {
                f.bufHeavyT = 0f;
                if (f.bufDirX != 0) f.facing = f.bufDirX > 0 ? 1 : -1;
                MoveId mid;
                if (!f.grounded)
                {
                    if (f.bufDirY > 0) mid = MoveId.UpAir;
                    else if (f.bufDirY < 0) mid = MoveId.DownAir;
                    else mid = MoveId.ForwardAir;
                }
                else
                {
                    if (f.bufDirY > 0) mid = MoveId.UpHeavy;
                    else if (f.bufDirY < 0) mid = MoveId.DownHeavy;
                    else if (f.bufDirX != 0) mid = MoveId.SideHeavy;
                    else mid = MoveId.NeutralHeavy;
                }
                f.StartMove(mid);
                ProcAudio.Play(Sfx.KnifeSwing, 0.65f, 0.08f);
                return true;
            }

            // Lights & Aerials
            if (f.bufLightT > 0f)
            {
                f.bufLightT = 0f;
                if (f.bufDirX != 0) f.facing = f.bufDirX > 0 ? 1 : -1;
                MoveId mid;
                if (!f.grounded)
                {
                    if (f.bufDirY > 0) mid = MoveId.UpAir;
                    else if (f.bufDirY < 0) mid = MoveId.DownAir;
                    else if (f.bufDirX != 0) mid = MoveId.ForwardAir;
                    else mid = MoveId.NeutralAir;
                }
                else
                {
                    if (f.bufDirY > 0) mid = MoveId.UpLight;
                    else if (f.bufDirY < 0) mid = MoveId.DownLight;
                    else if (f.bufDirX != 0) mid = MoveId.SideLight;
                    else mid = MoveId.Jab1;
                }
                f.StartMove(mid);
                ProcAudio.Play(Sfx.KnifeSwing, 0.42f, 0.16f);
                return true;
            }

            return false;
        }

        void PerformPlatformDrop(SmashFighter f, float dt)
        {
            f.bufJumpT = 0f;
            f.coyoteT = 0f;
            f.doubleTapDrop = false;
            f.comboState.PurgeKind(DialActionKind.Jump);
            f.dropThroughT = 0.28f;
            f.grounded = false;
            f.standingPlatform = -1;
            f.pos.y -= 0.10f;
            f.vel.y = -5.2f;
            f.SetState(FighterState.AirFall);
            IntegratePhysics(f, dt, false);
        }

        // ================================================================== Attack Execution & Cancel Chains

        void StepAttackMotion(SmashFighter f, float dt)
        {
            var mv = f.activeMoveSpec;
            bool inActive = f.stateT >= mv.startup && f.stateT <= mv.startup + mv.active;

            // Phantom Up-Spec (BackstabBlink) & Chronos Specials (TimeBlink / TimeRewind): unmistakable teleport windup telegraph!
            bool hasTelegraphBlink = (mv.flags & (MoveFlags.BackstabBlink | MoveFlags.TimeBlink | MoveFlags.TimeRewind)) != 0;
            if (hasTelegraphBlink && f.stateT < mv.startup)
            {
                if (!f.moveTelegraphed)
                {
                    f.moveTelegraphed = true;
                    bool hasTgt = false;
                    Vector2 hintPos = f.pos;
                    if ((mv.flags & MoveFlags.BackstabBlink) != 0)
                    {
                        SmashFighter previewTarget = FindNearestEnemy(f, 9.8f);
                        hasTgt = previewTarget != null;
                        hintPos = hasTgt
                            ? new Vector2(Mathf.Clamp(previewTarget.pos.x - previewTarget.facing * 1.35f, -Arena.HalfWidth + 0.8f, Arena.HalfWidth - 0.8f),
                                          Mathf.Min(Arena.CeilingY - 2.2f, previewTarget.pos.y + 0.25f))
                            : new Vector2(Mathf.Clamp(f.pos.x + f.facing * 3.8f, -Arena.HalfWidth + 0.8f, Arena.HalfWidth - 0.8f),
                                          Mathf.Min(Arena.CeilingY - 2.2f, f.pos.y + 3.2f));
                        PlayTeleportTelegraph(f.pos, hintPos, hasTgt, f.Arch.accentColor, Mathf.Max(0.16f, mv.startup), f.fighterId);
                        f.rig?.TriggerFlash(new Color(0.85f, 0.16f, 0.24f), 0.14f);
                        ProcAudio.Play(Sfx.Trap, 0.58f, -0.18f);
                    }
                    else if ((mv.flags & MoveFlags.TimeBlink) != 0)
                    {
                        hasTgt = true;
                        hintPos = new Vector2(Mathf.Clamp(f.pos.x + f.facing * 5.6f, -Arena.HalfWidth + 0.8f, Arena.HalfWidth - 0.8f), f.pos.y);
                        PlayTeleportTelegraph(f.pos, hintPos, true, f.Arch.accentColor, Mathf.Max(0.16f, mv.startup), f.fighterId);
                        f.rig?.TriggerFlash(f.Arch.accentColor, 0.14f);
                        ProcAudio.Play(Sfx.ReassembleStart, 0.58f, 0.12f);
                    }
                    else if ((mv.flags & MoveFlags.TimeRewind) != 0)
                    {
                        int oldest = (f.rewindHead + 1) % f.rewindPos.Length;
                        Vector2 oldPos = f.rewindPos[oldest];
                        hintPos = new Vector2(Mathf.Clamp(oldPos.x, -Arena.HalfWidth + 0.8f, Arena.HalfWidth - 0.8f),
                                              Mathf.Clamp(oldPos.y, 0.05f, Arena.CeilingY - 2.2f));
                        PlayTeleportTelegraph(f.pos, hintPos, true, f.Arch.secondaryColor, Mathf.Max(0.16f, mv.startup), f.fighterId);
                        f.rig?.TriggerFlash(f.Arch.accentColor, 0.14f);
                        ProcAudio.Play(Sfx.ReassembleStart, 0.62f, -0.05f);
                    }
                }
                // Supernatural hover-damp during windup so the telegraph reads cleanly in both air and ground
                f.vel.x = Mathf.MoveTowards(f.vel.x, 0f, 36f * dt);
                if (!f.grounded && f.vel.y < -1.5f) f.vel.y = Mathf.MoveTowards(f.vel.y, -1.5f, 38f * dt);
            }

            // Impulse at active start (guaranteed single-fire via moveSpawnedExtra so no frame/dt edge can ever skip it!)
            if (f.stateT >= mv.startup && !f.moveSpawnedExtra)
            {
                f.moveSpawnedExtra = true;
                if (Mathf.Abs(mv.selfVx) > 0.01f) f.vel.x = f.facing * mv.selfVx;
                if (Mathf.Abs(mv.selfVy) > 0.01f)
                {
                    f.vel.y = mv.selfVy;
                    if (mv.selfVy > 1f) { f.grounded = false; f.standingPlatform = -1; }
                }

                // Teleport Up (Arcanus Up-Spec — directional blink!)
                if ((mv.flags & MoveFlags.TeleportUp) != 0)
                {
                    PlayJumpRing(f.pos, f.Arch.accentColor);
                    float dx = f.input.moveX != 0 ? f.input.moveX * 4.2f : 0f;
                    float dy = f.input.moveY < 0 ? 1.2f : 4.6f;
                    f.pos.x = Mathf.Clamp(f.pos.x + dx, -Arena.HalfWidth + 0.8f, Arena.HalfWidth - 0.8f);
                    f.pos.y = Mathf.Clamp(f.pos.y + dy, 0.2f, Arena.CeilingY - 2.4f);
                    f.grounded = false;
                    f.standingPlatform = -1;
                    f.vel = new Vector2(f.input.moveX * 4.5f, 4.5f);
                    PlayHitBurstRaw(f.pos + Vector2.up * 1.0f, f.Arch.accentColor, true, f.fighterId, f.facing);
                    ProcAudio.Play(Sfx.Warp, 0.7f);
                }

                // Phantom Up-Spec: Backstab Blink directly BEHIND nearest enemy!
                if ((mv.flags & MoveFlags.BackstabBlink) != 0)
                {
                    PlayJumpRing(f.pos, f.Arch.accentColor);
                    SmashFighter target = FindNearestEnemy(f, 9.8f);
                    if (target != null)
                    {
                        float behindX = Mathf.Clamp(target.pos.x - target.facing * 1.35f, -Arena.HalfWidth + 0.8f, Arena.HalfWidth - 0.8f);
                        f.pos = new Vector2(behindX, Mathf.Min(Arena.CeilingY - 2.2f, target.pos.y + 0.35f));
                        f.facing = target.pos.x >= f.pos.x ? 1 : -1;
                        f.grounded = false; f.standingPlatform = -1;
                        f.vel = new Vector2(f.facing * 4.5f, 4.2f);
                    }
                    else
                    {
                        f.pos.x = Mathf.Clamp(f.pos.x + f.facing * 3.8f, -Arena.HalfWidth + 0.8f, Arena.HalfWidth - 0.8f);
                        f.pos.y = Mathf.Min(Arena.CeilingY - 2.2f, f.pos.y + 3.6f);
                        f.grounded = false; f.standingPlatform = -1;
                        f.vel = new Vector2(f.facing * 5f, 6.5f);
                    }
                    PlayHitBurstRaw(f.pos + Vector2.up * 1.0f, f.Arch.accentColor, true, f.fighterId, f.facing);
                    ProcAudio.Play(Sfx.Warp, 0.72f, 0.15f);
                }

                // Arcanus Side-Spec & Vector Railgun: Instant piercing beam across arena!
                if ((mv.flags & MoveFlags.BeamHitscan) != 0)
                    ExecuteBeamHitscan(f, mv);

                // Vector recoil kickback on sniper shots!
                if ((mv.flags & MoveFlags.RecoilBack) != 0)
                    f.vel.x = -f.facing * 9.5f;

                // Vector Side-Spec: Backflip away while firing a 3-slug burst forward!
                if ((mv.flags & MoveFlags.BackflipShot) != 0)
                {
                    f.vel = new Vector2(-f.facing * 11.8f, 8.2f);
                    f.grounded = false; f.standingPlatform = -1;
                    float[] angs = { -8f, 0f, 8f };
                    for (int k = 0; k < angs.Length; k++)
                    {
                        float rad = angs[k] * Mathf.Deg2Rad;
                        Vector2 dir = new Vector2(f.facing * Mathf.Cos(rad), Mathf.Sin(rad));
                        SpawnProjectileCustom(f, mv, dir * mv.projSpeed, homing: false, boomerang: false);
                    }
                    ProcAudio.Play(Sfx.ShotSniper, 0.65f, 0.22f);
                }

                // Vector Up-Spec: Diagonal Grapple-Line Zip upward-forward with real 3D grapple claw & cable!
                if ((mv.flags & MoveFlags.GrappleZip) != 0)
                {
                    Vector2 start = f.pos + Vector2.up * 1.1f;
                    Vector2 anchor = new Vector2(Mathf.Clamp(start.x + f.facing * 6.5f, -Arena.HalfWidth + 0.5f, Arena.HalfWidth - 0.5f),
                                                 Mathf.Min(Arena.CeilingY - 0.8f, start.y + 7.2f));
                    PlayGrappleChain(start, anchor, f.Arch.accentColor, 0.38f);
                    f.vel = new Vector2(f.facing * 13.5f, 18.8f);
                    f.grounded = false; f.standingPlatform = -1;
                    ProcAudio.Play(Sfx.HookFire, 0.78f);
                }

                // Pyro N-Spec: 3-burst blazing flame stream!
                if ((mv.flags & MoveFlags.FlameStream) != 0)
                {
                    float[] angs = { -10f, 0f, 10f };
                    for (int k = 0; k < angs.Length; k++)
                    {
                        float rad = angs[k] * Mathf.Deg2Rad;
                        Vector2 dir = new Vector2(f.facing * Mathf.Cos(rad), Mathf.Sin(rad));
                        SpawnProjectileCustom(f, mv, dir * (mv.projSpeed * (0.88f + k * 0.10f)), homing: false, boomerang: false);
                    }
                    ProcAudio.Play(Sfx.Explosion, 0.45f, 0.24f);
                }

                // Pyro Side-Spec: Parabolic bouncing explosive grenade!
                if ((mv.flags & MoveFlags.LobGrenade) != 0)
                {
                    SpawnProjectileCustom(f, mv, new Vector2(f.facing * mv.projSpeed, 9.8f), homing: false, boomerang: false, gravityLob: true, bounces: 2);
                    ProcAudio.Play(Sfx.Vault, 0.65f, 0.1f);
                }

                // Pyro Up-Spec: Downward blast + Sky Rocket Jump!
                if ((mv.flags & MoveFlags.RocketJump) != 0)
                {
                    EmitFx(SmashFxEvent.Shockwave, f.pos, f.slot, f.Arch.accentColor);
                    f.vel = new Vector2(f.input.moveX * 7.5f, mv.selfVy);
                    f.grounded = false; f.standingPlatform = -1;
                }

                // Pyro Ultimate: Rain 5 blazing diagonal meteors across arena!
                if ((mv.flags & MoveFlags.MeteorRainUlt) != 0)
                {
                    for (int k = 0; k < 5; k++)
                    {
                        float rx = Mathf.Lerp(-Arena.HalfWidth * 0.75f, Arena.HalfWidth * 0.75f, k / 4f);
                        Vector2 mPos = new Vector2(rx, Arena.CeilingY - 0.8f - (k % 2) * 1.2f);
                        SpawnProjectileCustom(f, mv, new Vector2(f.facing * 4.5f, -15.5f - k * 1.4f), homing: false, boomerang: false, gravityLob: true, bounces: 0, spawnPosOverride: mPos);
                    }
                    ShowBanner("МЕТЕОРИТНЫЙ ДОЖДЬ!", 1.2f);
                }

                // Chronos Side-Spec: Instant 5.6m phase blink + explosive echo behind!
                if ((mv.flags & MoveFlags.TimeBlink) != 0)
                {
                    Vector2 origin = f.pos;
                    PlayJumpRing(origin, f.Arch.secondaryColor);
                    f.pos.x = Mathf.Clamp(f.pos.x + f.facing * 5.6f, -Arena.HalfWidth + 0.8f, Arena.HalfWidth - 0.8f);
                    f.vel = new Vector2(f.facing * 6f, Mathf.Max(0f, f.vel.y));
                    PlayBeam(origin + Vector2.up, f.pos + Vector2.up, f.Arch.accentColor, 0.28f, 0.26f, 2);
                    PlayHitBurstRaw(f.pos + Vector2.up, f.Arch.secondaryColor, true, f.fighterId, f.facing);
                    ProcAudio.Play(Sfx.Warp, 0.78f, 0.14f);
                }

                // Chronos Up-Spec: REWIND 1.5s back in time (position + +110 HP Recall!)
                if ((mv.flags & MoveFlags.TimeRewind) != 0)
                {
                    int oldest = (f.rewindHead + 1) % f.rewindPos.Length;
                    Vector2 oldPos = f.rewindPos[oldest];
                    PlayBeam(f.pos + Vector2.up, oldPos + Vector2.up, f.Arch.secondaryColor, 0.34f, 0.36f, 2);
                    f.pos = new Vector2(Mathf.Clamp(oldPos.x, -Arena.HalfWidth + 0.8f, Arena.HalfWidth - 0.8f),
                                        Mathf.Clamp(oldPos.y, 0.05f, Arena.CeilingY - 2.2f));
                    f.vel = new Vector2(0f, 4.5f);
                    f.grounded = false; f.standingPlatform = -1;
                    f.hp = Mathf.Min(f.maxHp, f.hp + 110f);
                    f.displayHp = Mathf.Max(f.displayHp, f.hp);
                    PlayHealBurst(f.pos);
                    PlayPickupBurst(f.pos + Vector2.up * 0.8f, f.Arch.secondaryColor);
                    ShowBanner("ПЕРЕМОТКА!  +110 HP", 0.95f);
                    ProcAudio.Play(Sfx.Warp, 0.85f, 0.08f);
                }

                // Chronos Down-Spec: Massive Time-Slow Bubble around Chronos!
                if ((mv.flags & MoveFlags.TimeBubble) != 0)
                {
                    EmitFx(SmashFxEvent.Shockwave, f.pos, f.slot, f.Arch.accentColor);
                    PlayTimeGearBurst(f.pos, mv.hitRadius, 0.65f);
                    for (int i = 0; i < Fighters.Count; i++)
                    {
                        var v = Fighters[i];
                        if (v.slot == f.slot || !v.Alive) continue;
                        if (Vector2.Distance(f.pos, v.pos) <= mv.hitRadius)
                        {
                            v.chillT = Mathf.Max(v.chillT, 3.4f);
                            v.vel *= 0.35f;
                            PlayJumpRing(v.pos, f.Arch.secondaryColor);
                        }
                    }
                    ShowBanner("ЗАМЕДЛЕНИЕ ВРЕМЕНИ!", 0.9f);
                }

                // Chronos Ultimate: FREEZE ALL ENEMIES on the arena, blink to nearest & detonate!
                if ((mv.flags & MoveFlags.TimeStopUlt) != 0)
                {
                    for (int i = 0; i < Fighters.Count; i++)
                    {
                        var v = Fighters[i];
                        if (v.slot == f.slot || !v.Alive) continue;
                        v.freezeT = Mathf.Max(v.freezeT, 1.65f);
                        v.vel = Vector2.zero;
                        PlayPickupBurst(v.pos + Vector2.up, f.Arch.secondaryColor);
                    }
                    var tgt = FindNearestEnemy(f, 36f);
                    if (tgt != null)
                    {
                        f.pos = new Vector2(Mathf.Clamp(tgt.pos.x - f.facing * 1.4f, -Arena.HalfWidth + 0.8f, Arena.HalfWidth - 0.8f), tgt.pos.y + 0.15f);
                        f.facing = tgt.pos.x >= f.pos.x ? 1 : -1;
                    }
                    EmitFx(SmashFxEvent.Shockwave, f.pos, f.slot, f.Arch.secondaryColor);
                    PlayTimeGearBurst(f.pos, 4.4f, 0.85f);
                    ShowBanner("ОСТАНОВКА ВРЕМЕНИ!", 1.3f);
                }

                // Berserk Down-Spec: Bloodlust Roar (-60 HP for 6s Power+Speed+Ult!)
                if ((mv.flags & MoveFlags.BloodlustRoar) != 0)
                {
                    if (f.hp > 75f) f.hp -= 60f;
                    f.powerBuffT = Mathf.Max(f.powerBuffT, 6.0f);
                    f.speedBuffT = Mathf.Max(f.speedBuffT, 6.0f);
                    f.ultCharge = Mathf.Min(100f, f.ultCharge + 20f);
                    EmitFx(SmashFxEvent.Shockwave, f.pos, f.slot, f.Arch.secondaryColor);
                    PlayRageBurst(f.pos, mv.hitRadius, 0.52f);
                    ShowBanner("ЯРОСТЬ БЕРСЕРКА!", 1.05f);
                    ProcAudio.Play(Sfx.AbilityReady, 0.9f);
                }

                // Phantom Side-Spec: Spectral Chain Hook that yanks enemy right in front of Phantom!
                if ((mv.flags & MoveFlags.HookPull) != 0)
                    ExecuteHookPull(f, mv);

                // Valkyrie Down-Spec & Frost Up-Spec: Vertical Sky Lightning / Cryo Geyser Pillar!
                if ((mv.flags & MoveFlags.SkyLightning) != 0)
                {
                    float strikeX = Mathf.Clamp(f.pos.x + f.facing * mv.hitOffsetX, -Arena.HalfWidth + 0.9f, Arena.HalfWidth - 0.9f);
                    // During an active combo, lock pillar cleanly onto the stunned/launched combo victim within range!
                    if (f.comboTimer > 0f && f.comboState.lastVictimSlot >= 0 && f.comboState.lastVictimSlot < Fighters.Count)
                    {
                        var cv = Fighters[f.comboState.lastVictimSlot];
                        if (cv.Alive && Mathf.Abs(cv.pos.x - f.pos.x) <= 4.8f)
                            strikeX = Mathf.Clamp(cv.pos.x, -Arena.HalfWidth + 0.9f, Arena.HalfWidth - 0.9f);
                    }
                    ExecuteSkyPillar(f, mv, strikeX, 1.55f);
                }

                // Valkyrie Ultimate: 3 Giant Heaven-Spear Pillars across arena!
                if ((mv.flags & MoveFlags.HeavenSpearsUlt) != 0)
                {
                    float[] offs = { -4.4f, 0f, 4.4f };
                    for (int k = 0; k < offs.Length; k++)
                    {
                        float sx = Mathf.Clamp(f.pos.x + offs[k], -Arena.HalfWidth + 1.1f, Arena.HalfWidth - 1.1f);
                        ExecuteSkyPillar(f, mv, sx, 2.05f);
                    }
                }

                // Arcanus N-Spec: Fan of 3 Homing Orbs!
                if ((mv.flags & MoveFlags.HomingFan) != 0)
                {
                    float[] angs = { -20f, 0f, 20f };
                    for (int k = 0; k < angs.Length; k++)
                    {
                        float rad = angs[k] * Mathf.Deg2Rad;
                        Vector2 dir = new Vector2(f.facing * Mathf.Cos(rad), Mathf.Sin(rad));
                        SpawnProjectileCustom(f, mv, dir * mv.projSpeed, homing: true, boomerang: false);
                    }
                }
                // Valkyrie N-Spec: Hop + 3 Angled Light Spears downward!
                else if ((mv.flags & MoveFlags.SpearBarrage) != 0)
                {
                    float[] angs = { -12f, -26f, -40f };
                    for (int k = 0; k < angs.Length; k++)
                    {
                        float rad = angs[k] * Mathf.Deg2Rad;
                        Vector2 dir = new Vector2(f.facing * Mathf.Cos(rad), Mathf.Sin(rad));
                        SpawnProjectileCustom(f, mv, dir * mv.projSpeed, homing: false, boomerang: false);
                    }
                }
                // Standard or Boomerang projectile spawn
                else if ((mv.flags & (MoveFlags.Projectile | MoveFlags.Boomerang)) != 0)
                {
                    SpawnProjectileCustom(f, mv, new Vector2(f.facing * mv.projSpeed, 0f), homing: false, boomerang: (mv.flags & MoveFlags.Boomerang) != 0);
                }

                // Gravity Rune trap spawn
                if ((mv.flags & MoveFlags.PlaceRune) != 0)
                    SpawnRune(f, mv);

                // Ground shockwave visual + Titan 3D seismic earth spikes!
                if ((mv.flags & MoveFlags.ShockwaveGround) != 0 && f.grounded)
                {
                    EmitFx(SmashFxEvent.Shockwave, f.pos, f.slot, f.Arch.accentColor);
                    if (f.fighterId == FighterId.Titan)
                        PlayEarthSpikes(f.pos, mv.hitRadius, (mv.flags & MoveFlags.Ultimate) != 0 ? 5 : 3);
                }

                // Spark 3D crackling lightning bolts on specials & ultimate!
                if (f.fighterId == FighterId.Spark && (mv.id >= MoveId.SpecNeutral || mv.id == MoveId.UpHeavy))
                    PlayLightningArcs(f.pos, mv.id == MoveId.Ultimate ? 6 : 3);

                // Berserk 3D crimson rage spikes on Ultimate!
                if (f.fighterId == FighterId.Berserk && mv.id == MoveId.Ultimate)
                    PlayRageBurst(f.pos, 3.2f, 0.72f);
            }

            // Valkyrie Up-Spec: Free steerable 360-degree wing flight!
            if (inActive && (mv.flags & MoveFlags.FreeFlight) != 0)
            {
                Vector2 steer = new Vector2(f.input.moveX != 0 ? f.input.moveX : f.facing * 0.55f, f.input.moveY != 0 ? f.input.moveY : 0.85f).normalized;
                if (steer.x != 0f) f.facing = steer.x > 0f ? 1 : -1;
                f.vel = Vector2.Lerp(f.vel, steer * 19.5f, 16f * dt);
                f.grounded = false; f.standingPlatform = -1;
            }

            // Vector Ultimate: 3 tracked orbital railgun snipe beams!
            if (inActive && (mv.flags & MoveFlags.OrbitalSnipeUlt) != 0)
            {
                int mh = Mathf.Max(1, mv.multiHits);
                float interval = mv.active / mh;
                int expectedWave = Mathf.FloorToInt((f.stateT - mv.startup) / Mathf.Max(0.05f, interval));
                if (expectedWave > f.hitsLandedThisMove)
                {
                    f.hitsLandedThisMove = expectedWave;
                    var tgt = FindNearestEnemy(f, 42f);
                    if (tgt != null)
                    {
                        f.facing = tgt.pos.x >= f.pos.x ? 1 : -1;
                        Vector2 start = f.pos + new Vector2(f.facing * 0.8f, 1.25f);
                        Vector2 end = tgt.pos + Vector2.up * 0.95f;
                        PlayBeam(start, end, f.Arch.accentColor, 0.65f, 0.32f, 1);
                        ProcAudio.Play(Sfx.ShotSniper, 0.85f, 0.08f);
                        if (tgt.CanBeHit)
                            ApplyHit(f, tgt, mv, 0.85f, 0.85f, end, f.facing);
                    }
                }
            }

            // Phantom Ultimate: 3-Strike Blink Hunt (teleports to nearest enemy on each wave!)
            if (inActive && (mv.flags & MoveFlags.ChainTeleportUlt) != 0)
            {
                int mh = Mathf.Max(1, mv.multiHits);
                float interval = mv.active / mh;
                int expectedWave = Mathf.FloorToInt((f.stateT - mv.startup) / Mathf.Max(0.04f, interval));
                if (expectedWave > f.hitsLandedThisMove)
                {
                    var tgt = FindNearestEnemy(f, 14f);
                    if (tgt != null)
                    {
                        int side = (expectedWave % 2 == 0) ? -1 : 1;
                        f.pos = new Vector2(Mathf.Clamp(tgt.pos.x + side * 1.25f, -Arena.HalfWidth + 0.8f, Arena.HalfWidth - 0.8f), tgt.pos.y + 0.25f);
                        f.facing = tgt.pos.x >= f.pos.x ? 1 : -1;
                        f.vel = new Vector2(f.facing * 5f, 3.5f);
                        f.grounded = false; f.standingPlatform = -1;
                        PlayJumpRing(f.pos, f.Arch.accentColor);
                        ProcAudio.Play(Sfx.Warp, 0.55f, 0.2f);
                    }
                }
            }

            // Pull-in during Supernova Ultimate!
            if (inActive && (mv.flags & MoveFlags.PullIn) != 0)
            {
                Vector2 center = f.pos + new Vector2(0f, 1.2f);
                for (int i = 0; i < Fighters.Count; i++)
                {
                    var other = Fighters[i];
                    if (other.slot == f.slot || !other.Alive) continue;
                    Vector2 d = center - (other.pos + Vector2.up);
                    float dist = d.magnitude;
                    if (dist < 6.5f && dist > 0.4f)
                        other.vel += d.normalized * (36f * dt);
                }
            }

            // Ground friction vs aerial drift during attacks
            if (f.grounded)
                f.vel.x = Mathf.MoveTowards(f.vel.x, 0f, (inActive && (mv.flags & MoveFlags.DashThrough) != 0 ? 12f : 38f) * dt);
            else if (f.input.moveX != 0)
                f.vel.x = Mathf.MoveTowards(f.vel.x, f.input.moveX * f.Arch.airSpeed * 0.7f, f.Arch.airAccel * 0.45f * dt);

            bool wasAir = !f.grounded;
            IntegratePhysics(f, dt, false);

            // Meteor slam shockwave upon touching ground!
            if (wasAir && f.grounded && (mv.flags & MoveFlags.ShockwaveGround) != 0)
            {
                EmitFx(SmashFxEvent.Shockwave, f.pos, f.slot, f.Arch.accentColor);
                if (f.fighterId == FighterId.Titan)
                    PlayEarthSpikes(f.pos, mv.hitRadius, 4);
            }

            // Mortal Kombat FIFO Dial-a-Combo Cancel Engine (handles Jab chains, Launcher Jump-Cancels, Hero & Universal cancels!)
            if (f.comboState.dialCount > 0)
            {
                if (SmashComboSystem.TryCancelFromDialQueue(this, f))
                    return;
            }
            // Fallback cancel path ONLY when dialQueue is empty
            else if (mv.cancelAt > 0f && f.stateT >= mv.cancelAt)
            {
                if (f.bufLightT > 0f)
                {
                    if (f.activeMove == MoveId.Jab1)
                    {
                        f.bufLightT = 0f;
                        if (f.bufDirY > 0) f.StartMove(MoveId.UpLight);
                        else if (f.bufDirY < 0) f.StartMove(MoveId.DownLight);
                        else f.StartMove(MoveId.Jab2);
                        ProcAudio.Play(Sfx.KnifeSwing, 0.48f, 0.14f);
                        return;
                    }
                    if (f.activeMove == MoveId.Jab2)
                    {
                        f.bufLightT = 0f;
                        if (f.bufDirY > 0) f.StartMove(MoveId.UpLight);
                        else f.StartMove(MoveId.Jab3);
                        ProcAudio.Play(Sfx.KnifeSwing, 0.58f, 0.10f);
                        return;
                    }
                }
                if (f.moveHitConfirmed)
                {
                    if ((mv.flags & MoveFlags.Launcher) != 0 && f.bufJumpT > 0f)
                    {
                        f.bufJumpT = 0f;
                        f.grounded = false;
                        f.standingPlatform = -1;
                        f.vel.y = f.Arch.jumpVel * 0.96f;
                        f.jumpsLeft = Mathf.Max(0, f.Arch.maxJumps - 1);
                        f.SetState(FighterState.AirRise);
                        EmitFx(SmashFxEvent.Jump, f.pos, f.slot, f.Arch.accentColor);
                        return;
                    }
                    if (f.bufHeavyT > 0f || f.bufSpecT > 0f || f.bufUltT > 0f)
                    {
                        if (TryStartCombatAction(f)) return;
                    }
                }
            }

            if (f.isLocalHuman && f.state == FighterState.Attack && f.stateT <= dt * 1.5f)
            {
                LastMoveLabel = $"{f.activeMoveSpec.displayName}  ({MoveInputHint(f.activeMove)})";
                LastMoveDamage = f.activeMoveSpec.damage;
            }

            if (f.stateT >= mv.TotalDuration)
            {
                // On whiff, prune stale buffered inputs (>140ms old) so stopping presses NEVER triggers phantom swings!
                if (!f.moveHitConfirmed)
                    f.comboState.PruneStale(SmashComboSystem.DialQueueTTL - 0.14f);
                f.SetState(f.grounded ? FighterState.Idle : FighterState.AirFall);
            }
        }

        void StepAttackHitboxes(SmashFighter attacker, float dt)
        {
            if (attacker.state != FighterState.Attack) return;
            var mv = attacker.activeMoveSpec;
            if ((mv.flags & (MoveFlags.Projectile | MoveFlags.HomingFan | MoveFlags.Boomerang | MoveFlags.SpearBarrage | MoveFlags.BeamHitscan | MoveFlags.HookPull | MoveFlags.SkyLightning | MoveFlags.HeavenSpearsUlt | MoveFlags.PlaceRune | MoveFlags.Counter)) != 0) return;

            if (attacker.stateT < mv.startup || attacker.stateT > mv.startup + mv.active) return;

            // Multi-hit refresh timer
            int mh = Mathf.Max(1, mv.multiHits);
            if (mh > 1)
            {
                float interval = mv.active / mh;
                int expectedWave = Mathf.FloorToInt((attacker.stateT - mv.startup) / Mathf.Max(0.03f, interval));
                if (expectedWave > attacker.hitsLandedThisMove)
                {
                    attacker.hitsLandedThisMove = expectedWave;
                    attacker.hitVictims.Clear();
                }
            }

            Vector2 hitCenter = attacker.pos + new Vector2(attacker.facing * mv.hitOffsetX, mv.hitOffsetY);
            bool isFinalHit = mh <= 1 || attacker.hitsLandedThisMove >= mh - 1;
            float dmgScale = mh > 1 ? (isFinalHit ? 0.42f : 0.58f / Mathf.Max(1, mh - 1)) : 1f;
            float kbScale = mh > 1 && !isFinalHit ? 0.22f : 1f;

            for (int i = 0; i < Fighters.Count; i++)
            {
                var victim = Fighters[i];
                if (victim.slot == attacker.slot || !victim.CanBeHit) continue;
                if (attacker.hitVictims.Contains(victim.slot)) continue;

                // Capsule-to-circle distance against victim torso
                Vector2 vCenter = victim.pos + new Vector2(0f, 0.95f * victim.Arch.heightScale);
                float dist = Vector2.Distance(hitCenter, vCenter);
                float combinedR = mv.hitRadius + 0.46f * victim.Arch.widthScale;
                if (dist <= combinedR)
                {
                    attacker.hitVictims.Add(victim.slot);
                    attacker.moveHitConfirmed = true;
                    ApplyHit(attacker, victim, mv, dmgScale, kbScale, (hitCenter + vCenter) * 0.5f, attacker.facing);
                }
            }
        }

        // ================================================================== Hit Resolution, Shields, Counters, Bounces

        void ApplyHit(SmashFighter attacker, SmashFighter victim, in MoveSpec mv, float dmgScale, float kbScale, Vector2 hitPos, int hitDir)
        {
            // Counter stance check!
            if (victim.state == FighterState.CounterStance && (mv.flags & MoveFlags.Ultimate) == 0)
            {
                victim.facing = attacker.pos.x >= victim.pos.x ? 1 : -1;
                EmitFx(SmashFxEvent.CounterTrigger, hitPos, victim.slot, victim.Arch.accentColor);
                victim.invulnT = 0.45f;
                victim.hitstopT = 0.14f;
                attacker.hitstopT = 0.14f;
                GlobalSlowMoT = 0.22f;
                // Instantly execute devastating counter slash against attacker!
                var cMove = victim.Arch.GetMove(MoveId.SpecDown);
                cMove.flags &= ~MoveFlags.Counter;
                victim.StartMove(MoveId.Jab3);
                ApplyHit(victim, attacker, cMove, 1f, 1f, hitPos, victim.facing);
                return;
            }

            // Shield block + Universal Timed Parry-Counter (Shift/E right as an attack lands!)
            if (victim.state == FighterState.Shield && (mv.flags & MoveFlags.Ultimate) == 0)
            {
                if (victim.parryWindowT > 0f && attacker != null)
                {
                    // PERFECT PARRY + COUNTER-ATTACK (available to ALL fighters!)
                    victim.parryWindowT = 0f;
                    victim.shieldHp = Mathf.Min(100f, victim.shieldHp + 28f);
                    victim.facing = attacker.pos.x >= victim.pos.x ? 1 : -1;
                    victim.invulnT = 0.45f;
                    victim.hitstopT = 0.12f;
                    attacker.hitstopT = 0.14f;
                    GlobalSlowMoT = 0.24f;
                    EmitFx(SmashFxEvent.CounterTrigger, hitPos, victim.slot, new Color(1f, 0.90f, 0.25f));
                    ShowBanner("ПАРИРОВАНИЕ!  " + victim.displayName, 1.0f);

                    var counterMv = new MoveSpec
                    {
                        id = MoveId.Jab3,
                        displayName = "Контратака (Парирование!)",
                        anim = MoveAnimStyle.SlashHoriz,
                        flags = MoveFlags.WallBounce,
                        startup = 0.05f,
                        active = 0.12f,
                        recovery = 0.18f,
                        damage = 120f,
                        shieldDamage = 48f,
                        hitstun = 0.54f,
                        hitstop = 0.12f,
                        kbX = 16.5f,
                        kbY = 7.5f,
                        ultGain = 14f,
                    };
                    victim.StartMove(MoveId.Jab3);
                    ApplyHit(victim, attacker, counterMv, 1f, 1f, hitPos, victim.facing);
                    return;
                }

                float sDmg = mv.shieldDamage * dmgScale;
                victim.shieldHp = Mathf.Max(0f, victim.shieldHp - sDmg);
                victim.vel.x = hitDir * (mv.kbX * 0.35f);
                victim.hitstopT = mv.hitstop * 0.6f;
                attacker.hitstopT = mv.hitstop * 0.6f;
                EmitFx(SmashFxEvent.Block, hitPos, victim.slot, victim.slotColor);

                if (victim.shieldHp <= 0.1f)
                {
                    // SHIELD BREAK! Dizzy launch!
                    victim.shieldHp = 0f;
                    victim.hitstunT = 1.25f;
                    victim.vel = new Vector2(hitDir * 4f, 8.5f);
                    victim.grounded = false;
                    victim.SetState(FighterState.Hitstun);
                    EmitFx(SmashFxEvent.ShieldBreak, hitPos, victim.slot, Color.red);
                    ShowBanner("ЩИТ ПРОБИТ!", 1.1f);
                }
                return;
            }

            // Combo scaling (rewarding 6-12 hit MK combos without infinite stunlock)
            bool victimInCombo = victim.state == FighterState.Hitstun || victim.state == FighterState.Launch || victim.freezeT > 0.05f;
            if (attacker != null)
            {
                if (victimInCombo || attacker.comboTimer > 0f) attacker.comboHits++;
                else attacker.comboHits = 1;
                attacker.comboTimer = 2.65f;
                if (attacker.comboHits > attacker.maxCombo) attacker.maxCombo = attacker.comboHits;
            }
            float comboDmgMult = attacker != null ? Mathf.Max(0.45f, 1f - (attacker.comboHits - 1) * 0.05f) : 1f;
            float powerMult = (attacker != null && attacker.powerBuffT > 0f) ? 1.35f : 1f;
            // Berserk passive: RAGE scales up to +45% damage as HP drops!
            float rageMult = (attacker != null && attacker.fighterId == FighterId.Berserk)
                ? (1f + (1f - Mathf.Clamp01(attacker.hp / Mathf.Max(1f, attacker.maxHp))) * 0.45f) : 1f;
            // Frost Shatter bonus: hitting a frozen target deals +35% bonus damage & shatters ice!
            bool shatter = victim.freezeT > 0.05f && (mv.flags & MoveFlags.FreezeTarget) == 0;
            float shatterMult = shatter ? 1.35f : 1f;
            if (shatter)
            {
                victim.freezeT = 0f;
                EmitFx(SmashFxEvent.Shockwave, victim.pos + Vector2.up * 0.9f, attacker != null ? attacker.slot : victim.slot, new Color(0.55f, 0.96f, 1f));
                ShowBanner("РАСКОЛ ЛЬДА!  +35%", 0.9f);
            }
            float dmg = mv.damage * dmgScale * comboDmgMult * powerMult * rageMult * shatterMult;

            // Signature MK Hero Combo tracking, unique combo finishers, Training Trial verification & MK physics role!
            ComboStepRole? mkStepRole = attacker != null
                ? SmashComboSystem.OnHitLanded(this, attacker, victim, mv, hitPos, ref dmg)
                : null;

            // Elemental status infliction (Pyro Burn, Frost/Chronos Chill & Solid Freeze)
            if ((mv.flags & MoveFlags.BurnDot) != 0)
            {
                victim.burnT = Mathf.Max(victim.burnT, 3.5f);
                victim.burnAttacker = attacker != null ? attacker.slot : -1;
            }
            if ((mv.flags & MoveFlags.ChillSlow) != 0)
                victim.chillT = Mathf.Max(victim.chillT, 3.0f);
            if ((mv.flags & MoveFlags.FreezeTarget) != 0 && victim.freezeT <= 0f)
            {
                victim.freezeT = 1.15f;
                victim.chillT = Mathf.Max(victim.chillT, 3.0f);
                PlayIcePrison(victim.pos, victim.freezeT);
                PlayPickupBurst(victim.pos + Vector2.up * 0.95f, new Color(0.48f, 0.95f, 1f));
                ShowBanner("ЗАМОРОЖЕН!", 0.85f);
            }

            // Apply damage & ultimate charge
            victim.hp = Mathf.Max(0f, victim.hp - dmg);
            victim.lastAttackerSlot = attacker != null ? attacker.slot : -1;
            victim.lastHitTime = SimTime;
            victim.ultCharge = Mathf.Min(100f, victim.ultCharge + dmg * 0.085f);
            if (attacker != null)
            {
                attacker.damageDealt += dmg;
                attacker.ultCharge = Mathf.Min(100f, attacker.ultCharge + mv.ultGain * dmgScale);

                // Phantom unique mechanic: Soul Lifesteal (heals 30% of damage dealt!)
                if ((mv.flags & MoveFlags.Lifesteal) != 0 && attacker.Alive && attacker.hp < attacker.maxHp)
                {
                    attacker.hp = Mathf.Min(attacker.maxHp, attacker.hp + dmg * 0.30f);
                    attacker.displayHp = Mathf.Max(attacker.displayHp, attacker.hp);
                    PlayHealBurst(attacker.pos);
                }
                if (IsTraining && attacker.isLocalHuman)
                {
                    if (attacker.comboHits <= 1) CurrentComboDmg = dmg;
                    else CurrentComboDmg += dmg;
                    CurrentComboHits = attacker.comboHits;
                    LastMoveLabel = $"{mv.displayName}  ({MoveInputHint(mv.id)})";
                    LastMoveDamage = Mathf.Round(dmg);
                }
                if (attacker.comboHits >= 2)
                    OnComboChanged?.Invoke(attacker.slot, attacker.comboHits, victim.slot);
            }

            bool heavyHit = (mv.damage * dmgScale >= 90f) || (mv.flags & (MoveFlags.WallBounce | MoveFlags.GroundBounce | MoveFlags.Ultimate)) != 0;
            victim.rig?.TriggerFlash(Color.white, heavyHit ? 0.12f : 0.07f);
            EmitFx(heavyHit ? SmashFxEvent.HitHeavy : SmashFxEvent.HitLight, hitPos, attacker != null ? attacker.slot : victim.slot,
                   attacker != null ? attacker.Arch.accentColor : Color.white);

            // Hitstop freeze frames
            float hs = mv.hitstop * (heavyHit ? 1.1f : 0.85f);
            victim.hitstopT = hs;
            if (attacker != null) attacker.hitstopT = hs * 0.78f;

            // Check KO!
            if (victim.hp <= 0.01f)
            {
                TriggerKO(attacker, victim, hitDir);
                return;
            }

            // Super armor absorbs hitstun & knockback (takes 70% damage)
            bool hasArmor = victim.state == FighterState.Attack && (victim.activeMoveSpec.flags & MoveFlags.SuperArmor) != 0 && (mv.flags & MoveFlags.Ultimate) == 0;
            if (hasArmor)
            {
                victim.rig?.TriggerFlash(new Color(1f, 0.8f, 0.2f), 0.12f);
                return;
            }

            // Knockback & Launch (shaped by Mortal Kombat combo keep-in/juggle/bounce physics when mid-combo!)
            float invWeight = 1f / Mathf.Max(0.6f, victim.Arch.weight);
            float kbPower = (attacker != null && attacker.powerBuffT > 0f) ? 1.22f : 1f;
            float kbX = hitDir * mv.kbX * kbScale * kbPower * invWeight;
            float kbY = mv.kbY * kbScale * kbPower * invWeight;

            float stunMult = attacker != null ? Mathf.Max(0.78f, 1f - (attacker.comboHits - 1) * 0.018f) : 1f;
            float hitstun = mv.hitstun * stunMult;
            bool wallBounce = (mv.flags & MoveFlags.WallBounce) != 0;
            bool groundBounce = (mv.flags & (MoveFlags.GroundBounce | MoveFlags.Spike)) != 0;

            SmashComboSystem.ApplyComboHitPhysics(attacker, victim, mv, hitDir, mkStepRole,
                ref kbX, ref kbY, ref hitstun, ref wallBounce, ref groundBounce);

            victim.vel = new Vector2(kbX, kbY);
            // Any upward knockback MUST detach from ground so gravity always applies (prevents levitation!)
            if (kbY > 0.05f) { victim.grounded = false; victim.standingPlatform = -1; }

            victim.hitstunT = hitstun;
            victim.wallBounceAvail = wallBounce;
            victim.groundBounceAvail = groundBounce;
            victim.facing = -hitDir;
            victim.comboState.ClearDialQueue();

            bool bigLaunch = victim.vel.magnitude >= 11.5f || (!victim.grounded && victim.pos.y > 0.25f) || kbY >= 4.0f;
            victim.SetState(bigLaunch ? FighterState.Launch : FighterState.Hitstun);
        }

        void TriggerKO(SmashFighter killer, SmashFighter victim, int hitDir)
        {
            victim.hp = 0f;
            if (!IsTraining) victim.stocks = Mathf.Max(0, victim.stocks - 1);
            victim.deaths++;
            if (killer != null && killer.slot != victim.slot) killer.kills++;

            victim.vel = new Vector2(hitDir * 14f, 10f);
            victim.SetState(FighterState.KO);
            GlobalSlowMoT = 0.45f;

            EmitFx(SmashFxEvent.KO, victim.pos, killer != null ? killer.slot : victim.slot, victim.slotColor);
            OnKO?.Invoke(killer != null ? killer.slot : -1, victim.slot);
            ShowBanner(victim.stocks > 0 ? $"НОКАУТ!  {victim.displayName}" : $"ВЫБЫЛ!  {victim.displayName}", 1.5f);
        }

        void StepHitstun(SmashFighter f, float dt)
        {
            f.hitstunT -= dt;
            if (f.grounded) f.vel.x = Mathf.MoveTowards(f.vel.x, 0f, 22f * dt);
            else f.vel.x = Mathf.MoveTowards(f.vel.x, 0f, 3.2f * dt);

            IntegratePhysics(f, dt, false);

            if (f.hitstunT <= 0f)
            {
                if (f.grounded && f.state == FighterState.Launch)
                {
                    f.SetState(FighterState.Knockdown);
                    // If already slid on the floor during Launch, advance Knockdown slightly so total lying time stays crisp
                    f.stateT = 0.16f;
                }
                else
                    f.SetState(f.grounded ? FighterState.Idle : FighterState.AirFall);
            }
        }

        void StartBlockParry(SmashFighter f)
        {
            f.bufShieldT = 0f;
            f.comboState.ClearDialQueue();
            f.SetState(FighterState.Shield);
            if (f.parryCooldownT <= 0f)
            {
                f.parryWindowT = 0.25f;
                f.parryCooldownT = 0.55f;
                ProcAudio.Play(Sfx.Parry, 0.32f, 0.12f);
            }
        }

        void StartDodge(SmashFighter f, bool air, int explicitDir = 0)
        {
            f.bufShieldT = 0f;
            f.comboState.ClearDialQueue();
            f.dodgeCooldownT = air ? 0.50f : 0.34f;
            f.invulnT = 0.24f;
            int dir = explicitDir != 0 ? explicitDir : (f.input.moveX != 0 ? (f.input.moveX > 0 ? 1 : -1) : f.facing);
            f.facing = dir;
            if (air)
            {
                f.vel = new Vector2(dir * 13.8f, f.input.moveY * 6.0f + 2.2f);
                f.SetState(FighterState.AirDodge);
            }
            else
            {
                f.vel = new Vector2(dir * 15.0f, 0f);
                f.SetState(FighterState.Dodge);
                SmashFX.I?.SpawnDust(f.pos, 5, 1.2f);
            }
            ProcAudio.Play(Sfx.Slide, 0.45f, 0.12f);
        }

        void StepDodge(SmashFighter f, float dt, bool air)
        {
            f.vel.x = Mathf.MoveTowards(f.vel.x, 0f, (air ? 34f : 42f) * dt);
            if (air) f.vel.y = Mathf.MoveTowards(f.vel.y, 0f, 24f * dt);
            IntegratePhysics(f, dt, false);
            if (f.stateT >= (air ? 0.25f : 0.27f))
                f.SetState(f.grounded ? FighterState.Idle : FighterState.AirFall);
        }

        void StepShield(SmashFighter f, float dt)
        {
            f.vel.x = Mathf.MoveTowards(f.vel.x, 0f, 54f * dt);
            f.shieldHp = Mathf.Max(0f, f.shieldHp - dt * 13f);
            IntegratePhysics(f, dt, false);

            // NOTE: Shift + A/D no longer rolls! Pure double-tap A+A / D+D triggers roll instead.
            if (f.bufJumpT > 0f)
            {
                f.bufJumpT = 0f;
                f.SetState(f.grounded ? FighterState.JumpSquat : FighterState.AirFall);
                return;
            }
            // In air, parry stance expires once parryWindowT ends; on ground, holding Shift keeps blocking
            if ((!f.grounded && f.parryWindowT <= 0f) || (!f.input.Held(SmashInputFrame.BtnShield) && f.parryWindowT <= 0f) || f.shieldHp <= 4f)
                f.SetState(f.grounded ? FighterState.Idle : FighterState.AirFall);
        }

        // ================================================================== 2D Physics, Platforms & Wall/Ground Bounce

        void IntegratePhysics(SmashFighter f, float dt, bool allowLandState)
        {
            float prevY = f.pos.y;

            // Strict Grounded Invariant: never allow walking/floating in mid-air!
            if (f.vel.y > 0.05f)
            {
                f.grounded = false;
                f.standingPlatform = -1;
            }
            if (f.grounded)
            {
                if (f.standingPlatform >= 0 && f.standingPlatform < Arena.Platforms.Count)
                {
                    var plat = Arena.Platforms[f.standingPlatform];
                    float px = plat.CurrentX(SimTime);
                    if (Mathf.Abs(f.pos.x - px) > plat.halfW + 0.22f || Mathf.Abs(f.pos.y - plat.y) > 0.15f)
                    {
                        f.grounded = false;
                        f.standingPlatform = -1;
                    }
                    else
                    {
                        f.pos.y = plat.y;
                        f.vel.y = 0f;
                    }
                }
                else if (f.pos.y > 0.08f)
                {
                    // Standing on floor (-1) while above y=0 is impossible -> fall under gravity!
                    f.grounded = false;
                    f.standingPlatform = -1;
                }
                else
                {
                    f.pos.y = 0f;
                    f.vel.y = 0f;
                }
            }

            // Carry fighter horizontally on moving platforms
            if (f.grounded && f.standingPlatform >= 0 && f.standingPlatform < Arena.Platforms.Count)
            {
                var plat = Arena.Platforms[f.standingPlatform];
                f.pos.x += plat.VelocityX(SimTime) * dt;
            }

            if (!f.grounded)
            {
                // Valkyrie unique passive: Wing Glide when holding Space while falling!
                bool wingGlide = f.Arch.hasWings && f.vel.y < -0.5f && f.input.Held(SmashInputFrame.BtnJump) && f.state != FighterState.Hitstun && f.state != FighterState.Launch;
                float g = wingGlide ? f.Arch.gravity * 0.24f : (f.fastFalling ? f.Arch.fastFallGravity : f.Arch.gravity);
                // MK-style floaty juggle gravity for launched/hitstunned victims so aerial combos feel smooth, readable & forgiving!
                if (f.state == FighterState.Hitstun || f.state == FighterState.Launch) g *= 0.56f;
                float maxFall = wingGlide ? -3.2f : -28f;
                f.vel.y = Mathf.Max(maxFall, f.vel.y - g * dt);
            }

            f.pos += f.vel * dt;

            // Arena Solid Side Walls (NO ring-out pit; pure HP + juicy WALL BOUNCE!)
            float limitX = Arena.HalfWidth - 0.45f * f.Arch.widthScale;
            if (f.pos.x < -limitX || f.pos.x > limitX)
            {
                int side = f.pos.x < -limitX ? -1 : 1;
                f.pos.x = side * limitX;
                if ((f.state == FighterState.Launch || f.state == FighterState.Hitstun) && f.wallBounceAvail && Mathf.Abs(f.vel.x) > 8.5f)
                {
                    f.wallBounceAvail = false;
                    f.vel.x = -f.vel.x * 0.72f;
                    f.vel.y = Mathf.Max(f.vel.y, 6.8f);
                    f.hitstunT = Mathf.Max(f.hitstunT, 0.42f);
                    f.hitstopT = 0.07f;
                    EmitFx(SmashFxEvent.WallBounce, new Vector2(side * Arena.HalfWidth, f.pos.y + 1.0f), f.slot, f.slotColor);
                }
                else
                {
                    f.vel.x = 0f;
                }
            }

            // Ceiling clamp
            float limitY = Arena.CeilingY - 1.8f;
            if (f.pos.y > limitY)
            {
                f.pos.y = limitY;
                if (f.vel.y > 0f) f.vel.y = -f.vel.y * 0.35f;
            }

            // Check standing off edge of a platform
            if (f.grounded && f.standingPlatform >= 0)
            {
                var plat = Arena.Platforms[f.standingPlatform];
                float px = plat.CurrentX(SimTime);
                if (Mathf.Abs(f.pos.x - px) > plat.halfW + 0.25f)
                {
                    f.grounded = false;
                    f.standingPlatform = -1;
                }
            }

            // One-way pass-through platform landing (only while descending and not dropping through)
            bool landedNow = false;
            if (!f.grounded && f.vel.y <= 0f && f.dropThroughT <= 0f)
            {
                for (int i = 0; i < Arena.Platforms.Count; i++)
                {
                    var p = Arena.Platforms[i];
                    float px = p.CurrentX(SimTime);
                    if (Mathf.Abs(f.pos.x - px) <= p.halfW + 0.22f && prevY >= p.y - 0.08f && f.pos.y <= p.y)
                    {
                        f.pos.y = p.y;
                        f.standingPlatform = i;
                        landedNow = true;
                        break;
                    }
                }
            }

            // Main floor collision (y = 0)
            if (f.pos.y <= 0f)
            {
                f.pos.y = 0f;
                f.standingPlatform = -1;
                if (!f.grounded) landedNow = true;
            }

            if (landedNow)
            {
                // Ground bounce on heavy downward spikes (crisp MK bounce re-launch right in front of attacker!)
                if ((f.state == FighterState.Launch || f.state == FighterState.Hitstun) && f.groundBounceAvail && f.vel.y < -8.0f)
                {
                    f.groundBounceAvail = false;
                    f.vel.y = Mathf.Clamp(-f.vel.y * 0.76f, 10.5f, 14.5f);
                    f.vel.x *= 0.45f;
                    f.hitstunT = Mathf.Max(f.hitstunT, 1.18f);
                    f.hitstopT = 0.08f;
                    SmashComboSystem.OnVictimGroundBounced(this, f);
                    EmitFx(SmashFxEvent.GroundBounce, f.pos, f.slot, f.slotColor);
                    return;
                }

                float fallSpd = -f.vel.y;
                f.vel.y = 0f;
                f.grounded = true;
                f.fastFalling = false;
                f.jumpsLeft = f.Arch.maxJumps;

                if (f.state == FighterState.Launch)
                {
                    if (fallSpd > 2.5f) EmitFx(SmashFxEvent.Land, f.pos, f.slot, Color.white);
                    if (f.hitstunT <= 0.28f)
                        f.SetState(FighterState.Knockdown);
                }
                else if (allowLandState && fallSpd > 6.5f)
                {
                    f.SetState(FighterState.Land);
                    EmitFx(SmashFxEvent.Land, f.pos, f.slot, Color.white);
                }
            }
        }

        void ResolveFighterPush()
        {
            for (int i = 0; i < Fighters.Count; i++)
            {
                var a = Fighters[i];
                if (!a.Alive) continue;
                bool aDash = a.state == FighterState.Dodge || (a.state == FighterState.Attack && (a.activeMoveSpec.flags & MoveFlags.DashThrough) != 0);
                for (int j = i + 1; j < Fighters.Count; j++)
                {
                    var b = Fighters[j];
                    if (!b.Alive) continue;
                    bool bDash = b.state == FighterState.Dodge || (b.state == FighterState.Attack && (b.activeMoveSpec.flags & MoveFlags.DashThrough) != 0);
                    if (aDash || bDash) continue;

                    float dy = Mathf.Abs(a.pos.y - b.pos.y);
                    if (dy > 1.45f) continue;
                    float dx = b.pos.x - a.pos.x;
                    float minDist = 0.76f;
                    float absDx = Mathf.Abs(dx);
                    if (absDx < minDist)
                    {
                        float push = (minDist - absDx) * 0.35f;
                        float sign = dx >= 0f ? 1f : -1f;
                        if (absDx < 0.001f) sign = (i % 2 == 0) ? 1f : -1f;
                        a.pos.x = Mathf.Clamp(a.pos.x - sign * push, -Arena.HalfWidth + 0.5f, Arena.HalfWidth - 0.5f);
                        b.pos.x = Mathf.Clamp(b.pos.x + sign * push, -Arena.HalfWidth + 0.5f, Arena.HalfWidth - 0.5f);
                    }
                }
            }
        }

        // ================================================================== Unique Special Helpers (Beam, Hook, Sky Pillars, Boomerang, Homing)

        SmashFighter FindNearestEnemy(SmashFighter me, float maxDist)
        {
            SmashFighter best = null;
            float bestD = maxDist;
            for (int i = 0; i < Fighters.Count; i++)
            {
                var o = Fighters[i];
                if (o.slot == me.slot || !o.Alive) continue;
                float d = Vector2.Distance(me.pos, o.pos);
                if (d < bestD) { bestD = d; best = o; }
            }
            return best;
        }

        void ExecuteBeamHitscan(SmashFighter f, MoveSpec mv)
        {
            Vector2 start = f.pos + new Vector2(f.facing * 0.9f, 1.15f);
            float reach = f.fighterId == FighterId.Vector ? 24.0f : 16.5f;
            float endX = Mathf.Clamp(start.x + f.facing * reach, -Arena.HalfWidth + 0.2f, Arena.HalfWidth - 0.2f);
            Vector2 end = new Vector2(endX, start.y);
            PlayBeam(start, end, f.Arch.accentColor, 0.56f, 0.30f, 1);
            ProcAudio.Play(Sfx.ShotSniper, 0.72f, 0.1f);

            float minX = Mathf.Min(start.x, end.x) - 0.4f;
            float maxX = Mathf.Max(start.x, end.x) + 0.4f;
            for (int i = 0; i < Fighters.Count; i++)
            {
                var v = Fighters[i];
                if (v.slot == f.slot || !v.CanBeHit) continue;
                if (v.pos.x >= minX && v.pos.x <= maxX && Mathf.Abs((v.pos.y + 0.95f) - start.y) <= 1.48f)
                {
                    f.moveHitConfirmed = true;
                    ApplyHit(f, v, mv, 1f, 1f, new Vector2(v.pos.x, start.y), f.facing);
                }
            }
        }

        void ExecuteHookPull(SmashFighter f, MoveSpec mv)
        {
            Vector2 start = f.pos + new Vector2(f.facing * 0.72f, 1.05f);
            float reach = 8.2f;
            Vector2 end = new Vector2(Mathf.Clamp(start.x + f.facing * reach, -Arena.HalfWidth + 0.45f, Arena.HalfWidth - 0.45f), start.y);

            // Aim gently toward an enemy in vertical cone if one is in front of Phantom
            float bestD = reach;
            for (int i = 0; i < Fighters.Count; i++)
            {
                var v = Fighters[i];
                if (v.slot == f.slot || !v.CanBeHit) continue;
                float dx = (v.pos.x - f.pos.x) * f.facing;
                if (dx > 0.35f && dx < bestD && Mathf.Abs(v.pos.y - f.pos.y) <= 1.95f)
                {
                    bestD = dx;
                    end = v.pos + Vector2.up * 1.05f;
                }
            }

            // Cancel any previous unfinished hook from this owner
            for (int i = activeHooks.Count - 1; i >= 0; i--)
            {
                if (activeHooks[i].ownerSlot == f.slot)
                {
                    SmashFX.I?.DestroyLiveSpectralChain(activeHooks[i].chainHandle);
                    activeHooks.RemoveAt(i);
                }
            }

            int handle = SmashFX.I ? SmashFX.I.SpawnLiveSpectralChain(start, start + new Vector2(f.facing * 0.35f, 0f), f.Arch.accentColor) : -1;
            ProcAudio.Play(Sfx.HookFire, 0.75f);

            activeHooks.Add(new ActiveHook
            {
                ownerSlot = f.slot,
                facing = f.facing,
                chainHandle = handle,
                spec = mv,
                targetEnd = end,
                currentTip = start,
                phase = 0,
                phaseT = 0f,
                extendDur = 0.12f,
                biteDur = 0.06f,
                reelDur = 0.28f,
                totalT = 0f,
            });
        }

        void StepActiveHooks(float dt)
        {
            for (int i = activeHooks.Count - 1; i >= 0; i--)
            {
                var hk = activeHooks[i];
                var owner = (hk.ownerSlot >= 0 && hk.ownerSlot < Fighters.Count) ? Fighters[hk.ownerSlot] : null;
                if (owner == null || !owner.Alive)
                {
                    SmashFX.I?.DestroyLiveSpectralChain(hk.chainHandle);
                    activeHooks.RemoveAt(i);
                    continue;
                }

                hk.totalT += dt;
                hk.phaseT += dt;
                Vector2 hand = owner.pos + new Vector2(hk.facing * 0.72f, 1.05f);

                if (hk.phase == 0)
                {
                    // Phase 0: Explosive whip-out! Check live collision along tip path so hook impales the enemy physically!
                    float u = Mathf.Clamp01(hk.phaseT / hk.extendDur);
                    float ease = 1f - (1f - u) * (1f - u) * (1f - u);
                    hk.currentTip = Vector2.Lerp(hand, hk.targetEnd, ease);
                    float whip = Mathf.Sin(u * Mathf.PI) * 0.36f;
                    SmashFX.I?.UpdateLiveSpectralChain(hk.chainHandle, hand, hk.currentTip, whip, hk.totalT * 26f, 1.0f);

                    SmashFighter hitEnemy = null;
                    for (int j = 0; j < Fighters.Count; j++)
                    {
                        var v = Fighters[j];
                        if (v.slot == owner.slot || !v.CanBeHit) continue;
                        Vector2 vc = v.pos + Vector2.up * 1.0f;
                        if (Vector2.Distance(hk.currentTip, vc) <= 1.15f)
                        {
                            hitEnemy = v;
                            break;
                        }
                    }

                    if (hitEnemy != null)
                    {
                        hk.caught = hitEnemy;
                        hk.currentTip = hitEnemy.pos + Vector2.up * 1.0f;
                        hk.catchStartPos = hitEnemy.pos;
                        owner.moveHitConfirmed = true;
                        ProcAudio.Play(Sfx.HookHit, 0.85f);
                        PlayHitBurstRaw(hk.currentTip, owner.Arch.accentColor, true, owner.fighterId, hk.facing);
                        ApplyHit(owner, hitEnemy, hk.spec, 1f, 0.10f, hk.currentTip, hk.facing);
                        if (hitEnemy.Alive && hitEnemy.state != FighterState.Shield)
                        {
                            hitEnemy.vel = Vector2.zero;
                            hitEnemy.grounded = false;
                            hitEnemy.standingPlatform = -1;
                            hitEnemy.hitstunT = Mathf.Max(hitEnemy.hitstunT, hk.biteDur + hk.reelDur + 0.45f);
                            hitEnemy.SetState(FighterState.Hitstun);
                            ShowBanner("ПРИТЯЖЕН!", 0.75f);
                        }
                        else
                        {
                            hk.caught = null;
                        }
                        hk.phase = 1;
                        hk.phaseT = 0f;
                    }
                    else if (u >= 1f)
                    {
                        hk.phase = 1;
                        hk.phaseT = 0f;
                    }
                }
                else if (hk.phase == 1)
                {
                    // Phase 1: Brief impale bite clench so the catch reads unmistakably before yanking!
                    if (hk.caught != null && hk.caught.Alive)
                    {
                        hk.caught.pos = hk.catchStartPos;
                        hk.caught.vel = Vector2.zero;
                        hk.currentTip = hk.caught.pos + Vector2.up * 1.0f;
                    }
                    float vibr = Mathf.Sin(hk.phaseT * 60f) * 0.05f;
                    SmashFX.I?.UpdateLiveSpectralChain(hk.chainHandle, hand, hk.currentTip, vibr, hk.totalT * 26f, 1.12f);

                    if (hk.phaseT >= hk.biteDur)
                    {
                        hk.phase = 2;
                        hk.phaseT = 0f;
                        if (hk.caught == null)
                            hk.catchStartPos = hk.currentTip;
                    }
                }
                else
                {
                    // Phase 2: SYNCHRONIZED REEL-IN — enemy is physically dragged directly on the hook tip as chain links coil back!
                    float dur = hk.caught != null ? hk.reelDur : (hk.reelDur * 0.72f);
                    float u = Mathf.Clamp01(hk.phaseT / dur);
                    float ease = u * u * (3f - 2f * u);

                    float pullX = Mathf.Clamp(owner.pos.x + hk.facing * 1.38f, -Arena.HalfWidth + 0.6f, Arena.HalfWidth - 0.6f);
                    Vector2 destPos = new Vector2(pullX, owner.pos.y + 0.20f);

                    if (hk.caught != null && hk.caught.Alive)
                    {
                        Vector2 dragged = Vector2.Lerp(hk.catchStartPos, destPos, ease);
                        dragged.y += Mathf.Sin(u * Mathf.PI) * 0.42f;
                        hk.caught.pos = dragged;
                        hk.caught.vel = Vector2.zero;
                        hk.caught.grounded = false;
                        hk.caught.standingPlatform = -1;
                        hk.caught.hitstunT = Mathf.Max(hk.caught.hitstunT, 0.52f);
                        hk.currentTip = dragged + Vector2.up * 1.0f;
                    }
                    else
                    {
                        hk.currentTip = Vector2.Lerp(hk.catchStartPos, hand + new Vector2(hk.facing * 0.25f, 0f), ease);
                    }

                    float hScale = Mathf.Lerp(1.05f, 0.35f, Mathf.Clamp01((u - 0.82f) / 0.18f));
                    SmashFX.I?.UpdateLiveSpectralChain(hk.chainHandle, hand, hk.currentTip, 0.03f * (1f - u), hk.totalT * 20f, hScale);

                    if (u >= 1f)
                    {
                        if (hk.caught != null && hk.caught.Alive)
                        {
                            // Classic Mortal Kombat "GET OVER HERE!" standing stagger right in front of Phantom!
                            hk.caught.pos = new Vector2(pullX, owner.pos.y);
                            hk.caught.vel = new Vector2(0f, 0.6f);
                            hk.caught.grounded = owner.grounded;
                            hk.caught.hitstunT = Mathf.Max(hk.caught.hitstunT, 1.15f);
                            PlayHitBurstRaw(hk.caught.pos + Vector2.up, owner.Arch.accentColor, false, owner.fighterId, hk.facing);
                        }
                        SmashFX.I?.DestroyLiveSpectralChain(hk.chainHandle);
                        activeHooks.RemoveAt(i);
                    }
                }
            }
        }

        void ExecuteSkyPillar(SmashFighter f, MoveSpec mv, float x, float width)
        {
            PlaySkyPillar(x, Arena.CeilingY, f.Arch.accentColor, width, 0.38f, f.fighterId);
            ProcAudio.Play(Sfx.Explosion, 0.72f, 0.16f);
            for (int i = 0; i < Fighters.Count; i++)
            {
                var v = Fighters[i];
                if (v.slot == f.slot || !v.CanBeHit) continue;
                if (Mathf.Abs(v.pos.x - x) <= width * 0.95f)
                {
                    f.moveHitConfirmed = true;
                    ApplyHit(f, v, mv, 1f, 1f, new Vector2(x, v.pos.y + 1.0f), v.pos.x >= x ? 1 : -1);
                }
            }
        }

        SmashProjectile SpawnProjectileCustom(SmashFighter owner, MoveSpec mv, Vector2 velocity, bool homing, bool boomerang, bool gravityLob = false, int bounces = 0, Vector2? spawnPosOverride = null)
        {
            Vector2 p = spawnPosOverride ?? (owner.pos + new Vector2(owner.facing * mv.hitOffsetX, mv.hitOffsetY));
            float life = mv.projLife > 0.1f ? mv.projLife : 1.4f;
            var proj = new SmashProjectile
            {
                id = nextObjId++,
                ownerSlot = owner.slot,
                ownerFighter = owner.fighterId,
                pos = p,
                vel = velocity,
                radius = mv.projRadius > 0.1f ? mv.projRadius : 0.55f,
                life = life,
                maxLife = life,
                homing = homing,
                boomerang = boomerang,
                returning = false,
                gravityLob = gravityLob,
                bouncesLeft = bounces,
                spec = mv,
                color = owner.Arch.accentColor,
            };
            if (SmashFX.I)
            {
                proj.visual = SmashFX.I.CreateProjectileVisual(owner.fighterId, owner.Arch.accentColor, proj.radius, mv.flags);
                proj.visual.transform.SetParent(fxParent, false);
                proj.visual.transform.position = new Vector3(p.x, p.y, 0f);
                SmashFX.OrientProjectileVisual(proj.visual.transform, owner.fighterId, velocity, 0f);
            }
            Projectiles.Add(proj);
            OnProjectileSpawned?.Invoke(proj);
            ProcAudio.Play(Sfx.Throw, 0.55f, 0.1f);
            return proj;
        }

        void StepProjectiles(float dt)
        {
            for (int i = Projectiles.Count - 1; i >= 0; i--)
            {
                var p = Projectiles[i];
                p.life -= dt;
                var owner = p.ownerSlot >= 0 && p.ownerSlot < Fighters.Count ? Fighters[p.ownerSlot] : null;

                // Arcanus Homing Orbs: curve gracefully toward nearest enemy!
                if (p.homing && owner != null)
                {
                    SmashFighter tgt = null;
                    float bestD = 12f;
                    for (int j = 0; j < Fighters.Count; j++)
                    {
                        var v = Fighters[j];
                        if (v.slot == p.ownerSlot || !v.Alive) continue;
                        float d = Vector2.Distance(p.pos, v.pos + Vector2.up);
                        if (d < bestD) { bestD = d; tgt = v; }
                    }
                    if (tgt != null)
                    {
                        float spd = p.vel.magnitude;
                        Vector2 want = ((tgt.pos + Vector2.up) - p.pos).normalized * spd;
                        p.vel = Vector2.MoveTowards(p.vel, want, 22f * dt).normalized * spd;
                    }
                }

                // Phantom Boomerang Scythe: flies out, slows, then returns to Phantom cutting again!
                if (p.boomerang && owner != null)
                {
                    if (!p.returning && p.life < p.maxLife * 0.55f)
                    {
                        p.returning = true;
                        p.hitSlots.Clear(); // can slice enemies a SECOND time on the way back!
                    }
                    if (p.returning)
                    {
                        Vector2 toOwner = (owner.pos + Vector2.up * 1.0f) - p.pos;
                        if (toOwner.magnitude < 0.85f) p.life = 0f; // caught back in hand!
                        else p.vel = Vector2.Lerp(p.vel, toOwner.normalized * 21f, 8f * dt);
                    }
                }

                // Pyro parabolic bouncing grenades & falling meteors!
                if (p.gravityLob)
                {
                    p.vel.y -= 28f * dt;
                    if (p.pos.y <= 0.35f && p.vel.y < 0f)
                    {
                        p.pos.y = 0.35f;
                        if (p.bouncesLeft > 0)
                        {
                            p.bouncesLeft--;
                            p.vel.y = Mathf.Abs(p.vel.y) * 0.62f;
                            p.vel.x *= 0.85f;
                            PlayJumpRing(new Vector2(p.pos.x, 0.06f), p.color);
                        }
                        else
                        {
                            p.life = 0f;
                        }
                    }
                    if (Mathf.Abs(p.pos.x) >= Arena.HalfWidth - 0.35f && p.bouncesLeft > 0)
                    {
                        p.bouncesLeft--;
                        p.vel.x = -p.vel.x * 0.72f;
                        p.pos.x = Mathf.Sign(p.pos.x) * (Arena.HalfWidth - 0.4f);
                    }
                }

                p.pos += p.vel * dt;
                if (p.visual)
                {
                    p.visual.transform.position = new Vector3(p.pos.x, p.pos.y, 0f);
                    SmashFX.OrientProjectileVisual(p.visual.transform, p.ownerFighter, p.vel, dt);
                }

                bool dead = p.life <= 0f || (!p.boomerang && (Mathf.Abs(p.pos.x) > Arena.HalfWidth || p.pos.y < -0.5f));
                if (!dead)
                {
                    for (int j = 0; j < Fighters.Count; j++)
                    {
                        var v = Fighters[j];
                        if (v.slot == p.ownerSlot || !v.CanBeHit || p.hitSlots.Contains(v.slot)) continue;
                        Vector2 vc = v.pos + new Vector2(0f, 0.95f * v.Arch.heightScale);
                        if (Vector2.Distance(p.pos, vc) <= p.radius + 0.5f)
                        {
                            // Parrying a projectile reflects it right back at the shooter at 1.4x speed!
                            if (v.state == FighterState.Shield && v.parryWindowT > 0f)
                            {
                                p.ownerSlot = v.slot;
                                p.vel = -p.vel * 1.4f;
                                p.life = Mathf.Max(p.life, 1.2f);
                                p.returning = false;
                                p.hitSlots.Clear();
                                v.parryWindowT = 0f;
                                EmitFx(SmashFxEvent.CounterTrigger, p.pos, v.slot, new Color(1f, 0.90f, 0.25f));
                                ShowBanner("ОТРАЖЕНИЕ!  " + v.displayName, 0.9f);
                                break;
                            }
                            p.hitSlots.Add(v.slot);
                            if (owner != null && owner.state == FighterState.Attack && owner.activeMove == p.spec.id)
                                owner.moveHitConfirmed = true;
                            int hdir = p.vel.x >= 0f ? 1 : -1;
                            ApplyHit(owner, v, p.spec, p.boomerang ? 0.72f : 1f, 1f, p.pos, hdir);
                            if (!p.boomerang) { dead = true; break; }
                        }
                    }
                }

                if (dead)
                {
                    if (p.gravityLob)
                    {
                        EmitFx(SmashFxEvent.Shockwave, p.pos, p.ownerSlot, p.color);
                        for (int j = 0; j < Fighters.Count; j++)
                        {
                            var v = Fighters[j];
                            if (v.slot == p.ownerSlot || !v.CanBeHit || p.hitSlots.Contains(v.slot)) continue;
                            if (Vector2.Distance(p.pos, v.pos + Vector2.up * 0.9f) <= 2.45f)
                                ApplyHit(owner, v, p.spec, 0.85f, 0.85f, p.pos, v.pos.x >= p.pos.x ? 1 : -1);
                        }
                    }
                    PlayHitBurstRaw(p.pos, p.color, p.gravityLob, owner != null ? (FighterId?)owner.fighterId : null, p.vel.x >= 0f ? 1 : -1);
                    OnProjectileEnded?.Invoke(p.id, p.pos, p.color, p.gravityLob, owner != null ? (int)owner.fighterId : -1, p.vel.x >= 0f ? 1 : -1);
                    if (p.visual) UnityEngine.Object.Destroy(p.visual);
                    Projectiles.RemoveAt(i);
                }
            }
        }

        void SpawnRune(SmashFighter owner, MoveSpec mv)
        {
            // Limit 2 runes per owner
            int count = 0;
            for (int i = 0; i < Runes.Count; i++) if (Runes[i].ownerSlot == owner.slot) count++;
            if (count >= 2)
            {
                for (int i = 0; i < Runes.Count; i++)
                    if (Runes[i].ownerSlot == owner.slot) { if (Runes[i].visual) UnityEngine.Object.Destroy(Runes[i].visual); Runes.RemoveAt(i); break; }
            }

            Vector2 p = owner.pos + new Vector2(owner.facing * mv.hitOffsetX, 0.08f);
            p.x = Mathf.Clamp(p.x, -Arena.HalfWidth + 0.9f, Arena.HalfWidth - 0.9f);
            var r = new SmashRune
            {
                id = nextObjId++,
                ownerSlot = owner.slot,
                pos = p,
                radius = mv.hitRadius,
                life = 6.5f,
                armT = 0.25f,
                spec = mv,
                color = owner.Arch.accentColor,
            };
            if (SmashFX.I)
            {
                r.visual = SmashFX.I.CreateRuneVisual(owner.Arch.accentColor, r.radius);
                r.visual.transform.SetParent(fxParent, false);
                r.visual.transform.position = new Vector3(p.x, p.y, 0f);
            }
            Runes.Add(r);
            ProcAudio.Play(Sfx.Trap, 0.55f);
        }

        void StepRunes(float dt)
        {
            for (int i = Runes.Count - 1; i >= 0; i--)
            {
                var r = Runes[i];
                r.life -= dt;
                if (r.armT > 0f) r.armT -= dt;
                if (r.visual) r.visual.transform.Rotate(0f, 140f * dt, 0f);

                bool detonate = false;
                if (r.armT <= 0f)
                {
                    for (int j = 0; j < Fighters.Count; j++)
                    {
                        var v = Fighters[j];
                        if (v.slot == r.ownerSlot || !v.CanBeHit) continue;
                        if (Vector2.Distance(r.pos, v.pos + Vector2.up * 0.6f) <= r.radius)
                        {
                            detonate = true;
                            break;
                        }
                    }
                }

                if (detonate)
                {
                    var owner = r.ownerSlot >= 0 && r.ownerSlot < Fighters.Count ? Fighters[r.ownerSlot] : null;
                    for (int j = 0; j < Fighters.Count; j++)
                    {
                        var v = Fighters[j];
                        if (v.slot == r.ownerSlot || !v.CanBeHit) continue;
                        if (Vector2.Distance(r.pos, v.pos + Vector2.up * 0.6f) <= r.radius + 0.65f)
                            ApplyHit(owner, v, r.spec, 1f, 1f, r.pos + Vector2.up * 0.6f, v.pos.x >= r.pos.x ? 1 : -1);
                    }
                    EmitFx(SmashFxEvent.Shockwave, r.pos, r.ownerSlot, r.color);
                    if (r.visual) UnityEngine.Object.Destroy(r.visual);
                    Runes.RemoveAt(i);
                    continue;
                }

                if (r.life <= 0f)
                {
                    if (r.visual) UnityEngine.Object.Destroy(r.visual);
                    Runes.RemoveAt(i);
                }
            }
        }

        // ================================================================== Arena Pickups (Collectible Small Items)

        void StepPickups(float dt)
        {
            if (Arena == null || Arena.PickupSpots.Count == 0) return;

            int maxActive = IsTraining ? 2 : 3;
            if (Pickups.Count < maxActive)
            {
                pickupSpawnT -= dt;
                if (pickupSpawnT <= 0f)
                {
                    SpawnRandomPickup();
                    pickupSpawnT = IsTraining ? 5.5f : UnityEngine.Random.Range(7.5f, 11.5f);
                }
            }

            for (int i = Pickups.Count - 1; i >= 0; i--)
            {
                var pk = Pickups[i];
                pk.age += dt;
                pk.life -= dt;
                pk.pos.y = pk.baseY + Mathf.Sin(pk.age * 3.8f) * 0.16f;

                if (pk.visual)
                {
                    pk.visual.transform.position = new Vector3(pk.pos.x, pk.pos.y, 0f);
                    pk.visual.transform.Rotate(0f, 115f * dt, 0f);
                    // Blink during final 3 seconds before expiring
                    bool visible = pk.life > 3.0f || (Mathf.FloorToInt(pk.age * 12f) % 2 == 0);
                    pk.visual.SetActive(visible);
                }

                // Check fighter collection
                SmashFighter collector = null;
                for (int f = 0; f < Fighters.Count; f++)
                {
                    var fg = Fighters[f];
                    if (!fg.Alive) continue;
                    // In training mode let the human player collect pickups (not passive dummy)
                    if (IsTraining && fg.isBot) continue;
                    if (Vector2.Distance(pk.pos, fg.pos + Vector2.up * 0.95f) <= 1.15f)
                    {
                        collector = fg;
                        break;
                    }
                }

                if (collector != null)
                {
                    ApplyPickup(collector, pk);
                    if (pk.visual) UnityEngine.Object.Destroy(pk.visual);
                    Pickups.RemoveAt(i);
                    continue;
                }

                if (pk.life <= 0f)
                {
                    if (pk.visual) UnityEngine.Object.Destroy(pk.visual);
                    Pickups.RemoveAt(i);
                }
            }
        }

        void SpawnRandomPickup()
        {
            // Pick a spot not already occupied by another pickup
            Vector2 spot = Arena.PickupSpots[UnityEngine.Random.Range(0, Arena.PickupSpots.Count)];
            for (int tries = 0; tries < 6; tries++)
            {
                var candidate = Arena.PickupSpots[UnityEngine.Random.Range(0, Arena.PickupSpots.Count)];
                bool busy = false;
                for (int i = 0; i < Pickups.Count; i++)
                    if (Vector2.Distance(Pickups[i].pos, candidate) < 2.2f) { busy = true; break; }
                if (!busy) { spot = candidate; break; }
            }

            // Weighted random selection
            float roll = UnityEngine.Random.value;
            PickupKind kind = roll < 0.28f ? PickupKind.Medkit
                            : roll < 0.50f ? PickupKind.PowerCore
                            : roll < 0.72f ? PickupKind.SpeedBoost
                            : roll < 0.88f ? PickupKind.UltBattery
                            : PickupKind.ShockMine;

            var pk = new SmashPickup
            {
                id = nextObjId++,
                kind = kind,
                pos = spot,
                baseY = spot.y,
                age = 0f,
                life = 18.0f,
            };

            if (SmashFX.I)
            {
                pk.visual = SmashFX.I.CreatePickupVisual(kind);
                pk.visual.transform.SetParent(fxParent, false);
                pk.visual.transform.position = new Vector3(spot.x, spot.y, 0f);
                SmashFX.I.SpawnJumpRing(new Vector2(spot.x, Mathf.Max(0.05f, spot.y - 0.65f)), SmashSettings.PickupColor(kind));
            }
            Pickups.Add(pk);
        }

        void ApplyPickup(SmashFighter f, SmashPickup pk)
        {
            Color col = SmashSettings.PickupColor(pk.kind);
            f.rig?.TriggerFlash(col, 0.16f);
            EmitFx(SmashFxEvent.Pickup, pk.pos, f.slot, col);

            switch (pk.kind)
            {
                case PickupKind.Medkit:
                    f.hp = Mathf.Min(f.maxHp, f.hp + 220f);
                    f.displayHp = Mathf.Max(f.displayHp, f.hp);
                    PlayHealBurst(f.pos);
                    break;
                case PickupKind.PowerCore:
                    f.powerBuffT = 8.0f;
                    break;
                case PickupKind.SpeedBoost:
                    f.speedBuffT = 8.0f;
                    break;
                case PickupKind.UltBattery:
                    f.ultCharge = Mathf.Min(100f, f.ultCharge + 45f);
                    break;
                case PickupKind.ShockMine:
                    EmitFx(SmashFxEvent.Shockwave, pk.pos, f.slot, col);
                    var blast = new MoveSpec
                    {
                        id = MoveId.SpecDown,
                        displayName = "Плазмо-волна",
                        flags = MoveFlags.WallBounce | MoveFlags.GroundBounce,
                        damage = 95f,
                        shieldDamage = 48f,
                        hitstun = 0.48f,
                        hitstop = 0.08f,
                        kbX = 14.5f,
                        kbY = 9.5f,
                    };
                    for (int j = 0; j < Fighters.Count; j++)
                    {
                        var v = Fighters[j];
                        if (v.slot == f.slot || !v.CanBeHit) continue;
                        if (Vector2.Distance(pk.pos, v.pos + Vector2.up * 0.9f) <= 4.8f)
                            ApplyHit(f, v, blast, 1f, 1f, v.pos + Vector2.up * 0.9f, v.pos.x >= pk.pos.x ? 1 : -1);
                    }
                    break;
            }

            if (f.isLocalHuman || !f.isBot)
                ShowBanner($"{f.displayName}: {SmashSettings.PickupLabel(pk.kind)}", 1.15f);
        }

        // ================================================================== Win Check & FX Hook

        void CheckMatchEnd()
        {
            if (IsTraining || Fighters.Count < 2) return;
            int aliveCount = 0;
            int lastAlive = -1;
            for (int i = 0; i < Fighters.Count; i++)
            {
                if (!Fighters[i].Eliminated)
                {
                    aliveCount++;
                    lastAlive = i;
                }
            }

            if (aliveCount <= 1 || TimeLeft <= 0f)
            {
                MatchEnded = true;
                if (aliveCount == 1) WinnerSlot = lastAlive;
                else
                {
                    // Highest stocks -> highest kills -> highest remaining HP
                    int best = 0;
                    for (int i = 1; i < Fighters.Count; i++)
                    {
                        var a = Fighters[i];
                        var b = Fighters[best];
                        if (a.stocks > b.stocks || (a.stocks == b.stocks && (a.kills > b.kills || (a.kills == b.kills && a.hp > b.hp))))
                            best = i;
                    }
                    WinnerSlot = best;
                }
                string wName = WinnerSlot >= 0 ? Fighters[WinnerSlot].displayName : "НИЧЬЯ";
                ShowBanner("ПОБЕДА: " + wName, 6f);
                ProcAudio.Play(Sfx.AbilityReady, 0.9f);
            }
        }

        SmashInputFrame ThinkTrainingDummy(SmashFighter dummy, float dt)
        {
            var inp = new SmashInputFrame();
            if (!dummy.Alive) return inp;

            // Face player gently
            if (Fighters.Count > 0 && Fighters[0].Alive && dummy.grounded && dummy.state == FighterState.Idle)
                dummy.facing = Fighters[0].pos.x >= dummy.pos.x ? 1 : -1;

            if (DummyMode == DummyBehavior.Shield && dummy.shieldHp > 15f)
            {
                inp.buttons |= SmashInputFrame.BtnShield;
            }
            else if (DummyMode == DummyBehavior.Jump)
            {
                dummyJumpTimer -= dt;
                if (dummyJumpTimer <= 0f && dummy.grounded)
                {
                    dummyJumpTimer = 1.55f;
                    inp.buttons |= SmashInputFrame.BtnJump;
                    inp.pressed |= SmashInputFrame.BtnJump;
                }
            }
            return inp;
        }

        public static string MoveInputHint(MoveId id) => id switch
        {
            MoveId.Jab1 => "J / ЛКМ",
            MoveId.Jab2 => "J → J",
            MoveId.Jab3 => "J → J → J",
            MoveId.SideLight => "A/D + J",
            MoveId.UpLight => "W + J · подброс",
            MoveId.DownLight => "S + J · подсечка",
            MoveId.NeutralAir => "в воздухе: J",
            MoveId.ForwardAir => "в воздухе: A/D + J",
            MoveId.UpAir => "в воздухе: W + J",
            MoveId.DownAir => "в воздухе: S + J · спайк",
            MoveId.NeutralHeavy => "K / ПКМ",
            MoveId.SideHeavy => "A/D + K",
            MoveId.UpHeavy => "W + K",
            MoveId.DownHeavy => "S + K",
            MoveId.SpecNeutral => "L / Q · спец",
            MoveId.SpecSide => "A/D + L · бок-спец",
            MoveId.SpecUp => "W + L · верх-спец",
            MoveId.SpecDown => "S + L · низ-спец",
            MoveId.Ultimate => "R / F · УЛЬТА!",
            _ => "",
        };

        void EmitFx(SmashFxEvent ev, Vector2 pos, int slot, Color color)
        {
            OnFxEvent?.Invoke(ev, pos, slot, color);
        }
    }
}
