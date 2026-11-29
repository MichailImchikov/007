using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace FPS
{
    /// <summary>
    /// "Файтинг": the caster and the nearest enemy (bot, shooting-range dummy or another player, up to the ability
    /// radius) are carried off to a side-view fighting stage built far away from the map, and fight it out with their
    /// own bodies: A/D walk (double tap — dash), W jump, S crouch, LMB punch (jab → cross → uppercut on contact,
    /// S+LMB low jab), Q/E kick (S+Q/E sweep), RMB hold block (standing blocks high and jump-ins, crouching blocks
    /// lows), Space — the charged dash punch when the meter (filled by hitting and being hit) is full. Health bars,
    /// a 60 s round timer, best of three rounds, combos with damage scaling, hit-stop, knockback, knockdowns, wall
    /// pushback. The loser of the match dies (the kill is the winner's, weapon <see cref="Weapon"/>), the winner goes
    /// back to where he stood. Nobody can touch either fighter meanwhile (MiniGames).
    ///
    /// Online: the caster's machine is the authority — it simulates both fighters (60 Hz steps), runs the AI and
    /// decides the hits, rounds and the verdict. The opponent's owner gets a mirror (Start): it builds the same
    /// stage, moves its own fighter there and poses it from the authority's state (~20/s), and for a human shows
    /// the camera / HUD and sends the buttons back (Input). The verdict (End) kills or releases its own fighter.
    /// Each machine moves only the bodies it simulates and poses the other one itself from the same state.
    /// </summary>
    [DefaultExecutionOrder(220)]
    public partial class Brawl : MonoBehaviour
    {
        public const string Weapon = "Файтинг";
        public static readonly List<Brawl> Active = new List<Brawl>();
        static readonly HashSet<int> usedSlots = new HashSet<int>();
        static bool allowKill;

        const byte OpStart = 0, OpState = 1, OpInput = 2, OpFx = 3, OpEnd = 4, OpAbort = 5;
        const float IntroTime = 2.1f, RoundOverTime = 2.8f, KillAt = 0.9f, MatchOverTime = 3.4f;

        enum FxKind : byte { Swing, Charge, Jump, Land, Hit, HitHeavy, Block, KO }

        public readonly Fighter[] F = new Fighter[2];
        int id, slot = -1;
        bool mirror, released, verdictDone;
        Vector3 center;
        GameObject stage;

        // match state (simulated on the authority, replicated to the mirror)
        int phase, round = 1, endKind, roundWinner = -1, matchWinner = -1;
        float phaseT, timer = RoundTime, hitStop;
        float syncT, sinceState, mirrorStop, endT = -1f, inputSendT, slowUntil = -1f;
        byte lastSentHolds;
        bool slowMo;

        // ------------------------------------------------------------------ queries

        public static Brawl Of(Combatant c)
        {
            if (!c) return null;
            foreach (var g in Active) if (g && !g.released && (g.F[0].c == c || g.F[1].c == c)) return g;
            return null;
        }

        /// <summary>Carried off to a fight (on this machine: as its authority or its mirror).</summary>
        public static bool InFight(Combatant c) => Of(c) != null;

        /// <summary>Damage hook: both fighters are untouchable while the fight lasts (the loser's death excepted).</summary>
        public static bool Protects(Combatant c) => !allowKill && InFight(c);

        public int Phase => phase;
        public float PhaseT => phaseT;
        public int Round => round;
        public float Timer => timer;
        public int EndKind => endKind;
        public int RoundWinner => roundWinner;
        public int MatchWinner => matchWinner;
        public bool HasLocal => F[0].IsLocalHuman || F[1].IsLocalHuman;
        public int LocalIndex => F[0].IsLocalHuman ? 0 : F[1].IsLocalHuman ? 1 : -1;
        Vector3 World(float x, float y) => center + Vector3.right * x + Vector3.up * y;

        // ------------------------------------------------------------------ start (authority)

        public static bool Begin(Combatant caster, float radius, out string why)
        {
            why = null;
            if (!caster || !caster.alive || caster.remote) return false;
            if (SkyArena.Active || TimeRewind.Playing || (MatchManager.Instance && MatchManager.Instance.Ended)) { why = "Сейчас нельзя"; return false; }
            Combatant best = null;
            float bestD = radius;
            foreach (var c in Combatant.All)
            {
                if (!c || !c.alive || c.IsClone || !caster.IsEnemyOf(c)) continue;
                if (MiniGames.Busy(c) || KnifeDuel.InDuel(c) || SkyArena.IsGunner(c)) continue;
                if (c.remote) { if (!c.abilities || c.netId == 0 || !Net.Active) continue; }
                else
                {
                    var ph = c.GetComponent<PlayerHealth>();
                    var bot = c.GetComponent<CombatBot>();
                    var dummy = c.GetComponent<TrainingBot>();
                    if (ph) { if (ph.IsDead || ph.BeingExecuted) continue; }
                    else if (bot) { if (!bot.IsAlive || bot.ExternalControl) continue; }
                    else if (dummy) { if (!dummy.IsAlive || dummy.IsBeingExecuted || dummy.ExternalControl) continue; }
                    else continue;
                }
                float d = Vector3.Distance(c.transform.position, caster.transform.position);
                if (d < bestD) { bestD = d; best = c; }
            }
            if (!best) { why = $"Нет соперника рядом ({radius:0} м)"; return false; }
            var go = new GameObject("Brawl");
            go.AddComponent<Brawl>().Init(caster, best, Random.Range(1, int.MaxValue), false, Vector3.zero);
            return true;
        }

        static int PickSlot()
        {
            for (int i = 0; i < 40; i++)
            {
                int s = Random.Range(0, 1000);
                if (!usedSlots.Contains(s)) return s;
            }
            return Random.Range(0, 1000);
        }

        static Vector3 SlotCenter(int s) => new Vector3(-2600f - (s % 25) * 160f, 1650f, 2600f + (s / 25) * 160f);

        Fighter MakeFighter(Combatant c)
        {
            var f = new Fighter { c = c };
            f.ph = c.GetComponent<PlayerHealth>();
            f.bot = c.GetComponent<CombatBot>();
            f.dummy = c.GetComponent<TrainingBot>();
            if (f.bot) { f.rig = f.bot.rig; f.anim = f.bot.anim; f.difficulty = f.bot.difficulty; }
            else if (f.dummy) { f.rig = f.dummy.rig; f.anim = f.dummy.anim; }
            if (!f.rig) f.rig = c.GetComponentInChildren<HumanoidRig>();
            if (!f.anim) f.anim = c.GetComponentInChildren<CharacterAnimator>();
            if (!f.anim) f.anim = c.GetComponent<CharacterAnimator>();
            f.body = new BrawlBody(c);
            f.startPos = c.transform.position;
            f.startYaw = c.transform.eulerAngles.y;
            return f;
        }

        void Init(Combatant a, Combatant b, int fightId, bool isMirror, Vector3 c0)
        {
            id = fightId;
            mirror = isMirror;
            F[0] = MakeFighter(a);
            F[1] = MakeFighter(b);
            if (!mirror) { slot = PickSlot(); usedSlots.Add(slot); center = SlotCenter(slot); }
            else center = c0;
            stage = BrawlStage.Build(center, id);
            Active.Add(this);
            gameObject.AddComponent<BrawlLate>().owner = this;

            foreach (var f in F)
            {
                Vector3 p = f.c.transform.position + Vector3.up * 1.1f;
                FX.Ensure().Puff(p, Vector3.up, 12, 1f, new Vector2(0.4f, 1.6f), new Vector2(0.4f, 0.9f), new Vector2(0.4f, 0.9f),
                                 new Color(1f, 0.85f, 0.5f, 0.55f), new Color(1f, 0.6f, 0.3f, 0.4f));
                ProcAudio.PlayAt(Sfx.Warp, p, 0.7f, 0.05f);
            }
            foreach (var f in F) if (!f.Remote) Grab(f);
            ResetRound();
            if (HasLocal) SetupView();
            if (!mirror)
            {
                var r = RemoteSide;
                if (r != null)
                    Send(r.c, OpStart, w =>
                    {
                        w.Write((short)F[0].c.netId); w.Write((short)F[1].c.netId);
                        w.Write(center.x); w.Write(center.y); w.Write(center.z);
                    }, Other(r).c);
                if (a.abilities)
                    a.abilities.SendEventPublic(AbilityNetEvent.Brawl, w =>
                    {
                        w.Write((byte)0);
                        Vector3 pa = F[0].startPos, pb = F[1].startPos;
                        w.Write(pa.x); w.Write(pa.y); w.Write(pa.z); w.Write(pb.x); w.Write(pb.y); w.Write(pb.z);
                    });
            }
        }

        Fighter RemoteSide => F[0].Remote ? F[0] : F[1].Remote ? F[1] : null;
        Fighter Other(Fighter f) => f == F[0] ? F[1] : F[0];

        void ResetRound()
        {
            for (int i = 0; i < 2; i++)
            {
                var f = F[i];
                f.x = i == 0 ? -StartGap : StartGap;
                f.y = f.vx = f.vy = f.kb = 0f;
                f.face = i == 0 ? 1 : -1;
                f.hp = MaxHp;
                f.act = BrawlAct.Idle; f.actT = 0f;
                f.stun = f.invuln = 0f;
                f.combo = 0; f.comboShow = 0f;
                f.guard = f.crouch = f.contact = false;
                f.input = default;
                f.rx = f.lastRx = f.x; f.ry = 0f;
            }
            timer = RoundTime;
            hitStop = 0f;
            phase = 0; phaseT = 0f;
            endKind = 0; roundWinner = -1;
            syncT = 0f;
        }

        // ------------------------------------------------------------------ taking over / letting go of bodies

        void Grab(Fighter f)
        {
            f.grabbed = true;
            if (f.c.abilities) f.c.abilities.ClearStatus();
            if (f.ph)
            {
                if (f.ph.motor.IsPulled) f.ph.motor.StopPull();
                f.ph.motor.Locked = true;
                f.ph.playerCam.Locked = true;
                if (f.IsLocalHuman) GameInput.Piloting = true; // the on-foot controls are off; the keys are read here
            }
            else if (f.bot) { f.bot.CancelMelee(); f.bot.ExternalControl = true; f.bot.YawOverride = null; }
            else if (f.dummy) f.dummy.ExternalControl = true;
        }

        void Release(Fighter f)
        {
            if (f == null || !f.c) return;
            foreach (var r in f.hiddenRenderers) if (r) r.enabled = true;
            f.hiddenRenderers.Clear();
            if (f.anim)
            {
                f.anim.holdingWeapon = !(f.dummy && f.dummy.sparring);
                f.anim.crouch = 0f;
            }
            if (f.c.abilities) f.c.abilities.RefreshVisibility();
            if (f.dummy && f.dummy.sparring && f.dummy.heldWeapon) f.dummy.heldWeapon.gameObject.SetActive(false);
            if (f.Remote || !f.grabbed) return; // its owner lets it go
            f.grabbed = false;
            if (f.ph)
            {
                if (f.shadowsChanged && f.rig)
                {
                    var pb = f.ph.GetComponent<PlayerBody>();
                    f.rig.SetShadowsOnly(pb ? pb.firstPersonShadowsOnly : true);
                }
                f.ph.playerCam.ThirdPerson = 0f;
                if (f.IsLocalHuman) GameInput.Piloting = false;
                if (!f.ph.IsDead)
                {
                    f.ph.motor.Teleport(f.startPos + Vector3.up * 0.05f);
                    f.ph.motor.Locked = false;
                    f.ph.playerCam.Locked = false;
                    f.ph.playerCam.SetLook(f.startYaw, 0f);
                }
            }
            else if (f.bot)
            {
                if (f.bot.IsAlive)
                {
                    f.c.transform.SetPositionAndRotation(f.startPos, Quaternion.Euler(0f, f.startYaw, 0f));
                    f.bot.ExternalControl = false;
                    f.bot.Stun(0.4f);
                }
            }
            else if (f.dummy && f.dummy.IsAlive)
            {
                f.c.transform.SetPositionAndRotation(f.startPos, Quaternion.Euler(0f, f.startYaw, 0f));
                f.dummy.ExternalControl = false;
            }
            if (f.c.alive)
                FX.Ensure().Puff(f.startPos + Vector3.up * 1.1f, Vector3.up, 12, 1f, new Vector2(0.4f, 1.6f), new Vector2(0.4f, 0.9f), new Vector2(0.4f, 0.9f),
                                 new Color(1f, 0.85f, 0.5f, 0.55f), new Color(1f, 0.6f, 0.3f, 0.4f));
        }

        /// <summary>Every frame: the body stands where the fight says, the gun is away, the animation is a neutral idle.</summary>
        void DriveBodies()
        {
            foreach (var f in F)
            {
                if (!f.c || !f.c.alive) continue;
                if (!f.Remote) PlaceRoot(f);
                var an = f.anim;
                if (an && f.c.alive)
                {
                    an.localVelocity = Vector3.zero; an.grounded = true; an.crouch = 0f; an.prone = 0f; an.lean = 0f;
                    an.aimPitch = 0f; an.aim = 0f; an.holdingWeapon = false; an.knife = -1f; an.throwT = -1f;
                    an.lookYaw = 0f; an.sliding = false; an.vault = -1f; an.verticalSpeed = 0f; an.wallRun = 0f;
                    an.bentOver = 0f; an.slip = 0f; an.blind = 0f; an.reloading = false; an.swordHold = false; an.parry = -1f;
                    an.executeAttack = -1f; an.executeVictim = -1f;
                }
                HideGear(f);
            }
        }

        void PlaceRoot(Fighter f)
        {
            var tr = f.c.transform;
            Vector3 pos = World(f.rx, f.ry);
            float yaw = f.face > 0 ? 90f : -90f;
            if (f.ph)
            {
                tr.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
                f.ph.playerCam.SetLook(yaw, 0f);
                if (f.IsLocalHuman) f.ph.playerCam.ThirdPerson = 1f; // the whole body (head included) renders for our camera
            }
            else tr.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        }

        void HideGear(Fighter f)
        {
            if (f.rig && f.rig.weaponSocket)
                foreach (Transform ch in f.rig.weaponSocket) if (ch.gameObject.activeSelf) ch.gameObject.SetActive(false);
            if (f.dummy && f.dummy.heldWeapon && f.dummy.heldWeapon.gameObject.activeSelf) f.dummy.heldWeapon.gameObject.SetActive(false);
            if (!f.ph || f.Remote) return;
            // the player's own weapons (first-person models / the ones the true first-person body holds)
            f.hideCheck -= Time.unscaledDeltaTime;
            if (f.hideCheck <= 0f)
            {
                f.hideCheck = 0.3f;
                var lo = f.ph.loadout;
                if (lo && lo.weapons != null)
                    foreach (var w in lo.weapons)
                    {
                        if (!w) continue;
                        foreach (var r in w.GetComponentsInChildren<Renderer>(true))
                            if (r && r.enabled) { r.enabled = false; f.hiddenRenderers.Add(r); }
                    }
                var pb = f.ph.GetComponent<PlayerBody>();
                if (pb && !pb.TrueFirstPerson && f.rig && !f.shadowsChanged) { f.rig.SetShadowsOnly(false); f.shadowsChanged = true; }
            }
        }

        // ------------------------------------------------------------------ update

        bool Valid(Fighter f) => f != null && f.c && f.c.gameObject.activeInHierarchy;

        void Update()
        {
            float dt = Time.deltaTime;
            if (released) return;
            if (slowMo && Time.unscaledTime >= slowUntil) EndSlowMo();
            if (dt <= 0f) return;
            if (mirror) { MirrorUpdate(dt); return; }

            if (!Valid(F[0]) || !Valid(F[1]) || (MatchManager.Instance && MatchManager.Instance.Ended) || TimeRewind.Playing) { Abort(true); return; }
            foreach (var f in F)
            {
                if (f.c.alive || f.killed || verdictDone) { f.deadT = 0f; continue; }
                f.deadT += dt;
                if (!f.Remote || f.deadT > 1.5f) { Abort(true); return; } // died some other way (or left)
            }

            foreach (var f in F)
                if (f.IsLocalHuman)
                {
                    var inp = ReadHuman(f);
                    f.input.holds = inp.holds;
                    f.input.edges |= inp.edges;
                }

            phaseT += dt;
            switch (phase)
            {
                case 0:
                    if (phaseT >= IntroTime) { phase = 1; phaseT = 0f; syncT = 0f; }
                    break;
                case 1:
                    timer = Mathf.Max(0f, timer - dt);
                    if (timer <= 0f) EndRound(2, F[0].hp > F[1].hp ? 0 : F[1].hp > F[0].hp ? 1 : -1);
                    break;
                case 2:
                    RoundOverPoses();
                    if (phaseT >= RoundOverTime) NextRound();
                    break;
                case 3:
                    if (!verdictDone && phaseT >= KillAt) Verdict();
                    if (phaseT >= MatchOverTime) { Finish(false); return; }
                    break;
            }
            Simulate(dt);
            foreach (var f in F) { f.rx = f.x; f.ry = f.y; Walk(f); if (hitStop <= 0f) f.shake = 0f; }

            syncT -= dt;
            if (syncT <= 0f) SyncState();
            DriveBodies();
        }

        static void Walk(Fighter f)
        {
            f.walkPhase += Mathf.Abs(f.rx - f.lastRx) * 9f;
            f.lastRx = f.rx;
        }

        void EndRound(int kind, int winner)
        {
            if (phase != 1) return;
            phase = 2; phaseT = 0f;
            endKind = kind == 2 && winner < 0 ? 3 : kind;
            roundWinner = winner;
            if (winner >= 0) F[winner].wins++;
            syncT = 0f;
            if (kind == 1 && HasLocal && !Net.Active && Mathf.Approximately(Time.timeScale, 1f))
            {
                slowMo = true;
                slowUntil = Time.unscaledTime + 0.9f;
                Time.timeScale = 0.35f;
            }
        }

        void EndSlowMo()
        {
            slowMo = false;
            if (Mathf.Approximately(Time.timeScale, 0.35f)) Time.timeScale = 1f;
        }

        void RoundOverPoses()
        {
            if (phaseT < 0.8f) return;
            for (int i = 0; i < 2; i++)
            {
                var f = F[i];
                if (!IsFree(f.act) || f.y > 0f) continue;
                if (i == roundWinner) { f.act = BrawlAct.Win; f.actT = 0f; }
                else if (endKind != 1) { f.act = BrawlAct.Lose; f.actT = 0f; }
            }
        }

        void NextRound()
        {
            bool decided = F[0].wins >= 2 || F[1].wins >= 2 || round >= 5;
            if (!decided) { round++; ResetRound(); syncT = 0f; return; }
            matchWinner = F[0].wins > F[1].wins ? 0 : F[1].wins > F[0].wins ? 1 : F[1].hp > F[0].hp ? 1 : 0;
            phase = 3; phaseT = 0f; syncT = 0f;
            var w = F[matchWinner];
            if (w.act != BrawlAct.KO) { w.act = BrawlAct.Win; w.actT = 0f; }
        }

        void Verdict()
        {
            verdictDone = true;
            var w = F[matchWinner]; var l = F[1 - matchWinner];
            var r = RemoteSide;
            if (r != null) Send(r.c, OpEnd, wr => wr.Write((byte)(matchWinner + 1)), Other(r).c);
            if (!l.Remote) KillLoser(l, w);
        }

        void KillLoser(Fighter l, Fighter w)
        {
            if (!l.c || l.Remote || !l.c.alive) return;
            l.killed = true;
            Vector3 dir = (l.rx >= w.rx ? Vector3.right : Vector3.left) + Vector3.up * 0.3f;
            if (l.anim) l.anim.Flinch(l.c.transform.InverseTransformDirection(dir), 1.5f);
            var dmg = l.c.GetComponent<IDamageable>();
            allowKill = true;
            try
            {
                dmg?.TakeDamage(new DamageInfo { amount = 9999f, point = l.c.Chest, normal = -dir, direction = dir, attacker = w.c, weapon = Weapon, critical = true });
            }
            finally { allowKill = false; }
            if (l.c.alive) l.killed = false; // refused (spawn protection...): the fight still ends
            if (HasLocal) { ProcAudio.Play(Sfx.Kill, 0.7f, 0f); camShake = 1f; }
        }

        // ------------------------------------------------------------------ mirror

        void MirrorUpdate(float dt)
        {
            sinceState += dt;
            var own = F[1];
            if (!Valid(F[0]) || !Valid(own) || (!own.c.alive && !own.killed) || sinceState > 6f || TimeRewind.Playing) { Abort(true); return; }
            if (endT >= 0f)
            {
                endT -= dt;
                if (endT <= 0f) { Finish(false); return; }
            }
            if (own.IsLocalHuman && phase != 3)
            {
                var inp = ReadHuman(own);
                inputSendT -= dt;
                if (inp.edges != 0 || inp.holds != lastSentHolds || inputSendT <= 0f)
                {
                    inputSendT = 0.1f;
                    lastSentHolds = inp.holds;
                    byte h = inp.holds, e = inp.edges;
                    Send(F[0].c, OpInput, w => { w.Write(h); w.Write(e); }, own.c);
                }
            }
            phaseT += dt;
            if (phase == 1) timer = Mathf.Max(0f, timer - dt);
            mirrorStop -= dt;
            foreach (var f in F)
            {
                if (mirrorStop <= 0f) { f.actT += dt; f.stun = Mathf.Max(0f, f.stun - dt); f.shake = 0f; }
                f.comboShow -= dt;
                f.rx = Mathf.Abs(f.rx - f.x) > 2.5f ? f.x : Anim.Damp(f.rx, f.x, 16f, dt);
                f.ry = Anim.Damp(f.ry, f.y, 22f, dt);
                Walk(f);
            }
            DriveBodies();
        }

        void OnVerdict(int result)
        {
            if (result == 0) { Finish(true); return; }
            matchWinner = Mathf.Clamp(result - 1, 0, 1);
            phase = 3; phaseT = KillAt; verdictDone = true;
            endT = MatchOverTime - KillAt;
            var l = F[1 - matchWinner];
            if (!l.Remote) KillLoser(l, F[matchWinner]);
        }

        // ------------------------------------------------------------------ input

        /// <summary>Network auto-test (NetAutoTest -netabilnew): the local human fighter walks in and attacks on its own.</summary>
        public static bool TestAutopilot;

        static BrawlInput AutoInput(Fighter f)
        {
            var res = new BrawlInput();
            res.holds |= f.face > 0 ? BrawlInput.R : BrawlInput.L;
            float now = Time.unscaledTime;
            if (now - f.tapL > 0.22f) { f.tapL = now; res.edges |= Random.value < 0.75f ? BrawlInput.Punch : BrawlInput.Kick; }
            return res;
        }

        static BrawlInput ReadHuman(Fighter f)
        {
            if (TestAutopilot) return AutoInput(f);
            var res = new BrawlInput();
            var k = Keyboard.current;
            var m = Mouse.current;
            bool on = Cursor.lockState == CursorLockMode.Locked && !GameInput.Blocked && !PauseMenu.IsOpen && k != null;
            if (!on) { f.prevL = f.prevR = f.prevU = false; return res; }
            bool L = k.aKey.isPressed || k.leftArrowKey.isPressed || GameSettings.Held(BindAction.MoveLeft);
            bool R = k.dKey.isPressed || k.rightArrowKey.isPressed || GameSettings.Held(BindAction.MoveRight);
            bool U = k.wKey.isPressed || k.upArrowKey.isPressed || GameSettings.Held(BindAction.MoveForward);
            bool D = k.sKey.isPressed || k.downArrowKey.isPressed || GameSettings.Held(BindAction.MoveBack);
            bool B = m != null && m.rightButton.isPressed;
            if (L) res.holds |= BrawlInput.L;
            if (R) res.holds |= BrawlInput.R;
            if (U) res.holds |= BrawlInput.U;
            if (D) res.holds |= BrawlInput.D;
            if (B) res.holds |= BrawlInput.B;
            if (m != null && m.leftButton.wasPressedThisFrame) res.edges |= BrawlInput.Punch;
            if (k.qKey.wasPressedThisFrame || k.eKey.wasPressedThisFrame) res.edges |= BrawlInput.Kick;
            if (k.spaceKey.wasPressedThisFrame || k.fKey.wasPressedThisFrame) res.edges |= BrawlInput.Special;
            if (U && !f.prevU) res.edges |= BrawlInput.Jump;
            float now = Time.unscaledTime;
            if (L && !f.prevL) { if (now - f.tapL < 0.25f) { res.edges |= BrawlInput.DashL; f.tapL = -9f; } else f.tapL = now; }
            if (R && !f.prevR) { if (now - f.tapR < 0.25f) { res.edges |= BrawlInput.DashR; f.tapR = -9f; } else f.tapR = now; }
            f.prevL = L; f.prevR = R; f.prevU = U;
            return res;
        }

        // ------------------------------------------------------------------ effects

        void Fx(FxKind kind, Fighter f, Vector3 point, bool heavy)
        {
            int who = f == F[0] ? 0 : 1;
            PlayFx(kind, who, point, heavy);
            if (mirror) return;
            var r = RemoteSide;
            if (r != null && r.c.human && kind != FxKind.Swing && kind != FxKind.Jump)
                Send(r.c, OpFx, w => { w.Write((byte)kind); w.Write((byte)who); w.Write(point.x); w.Write(point.y); w.Write(point.z); w.Write(heavy); }, Other(r).c);
        }

        void PlayFx(FxKind kind, int who, Vector3 point, bool heavy)
        {
            if (mirror && (kind == FxKind.Hit || kind == FxKind.HitHeavy || kind == FxKind.Block || kind == FxKind.KO))
                mirrorStop = kind == FxKind.KO ? 0.28f : kind == FxKind.Block ? 0.05f : heavy ? 0.1f : 0.065f;
            if (!HasLocal) return;
            var fx = FX.Ensure();
            var f = F[who];
            Vector3 feet = World(f.rx, 0.05f);
            switch (kind)
            {
                case FxKind.Swing:
                    ProcAudio.Play(Sfx.KnifeSwing, heavy ? 0.55f : 0.35f, 0.15f);
                    break;
                case FxKind.Charge:
                    ProcAudio.Play(Sfx.Warp, 0.6f, 0.05f);
                    fx.SparkBurst(World(f.rx, 1.2f), Vector3.up, 18, 5f);
                    break;
                case FxKind.Jump:
                    ProcAudio.Play(Sfx.Step, 0.5f, 0.1f);
                    break;
                case FxKind.Land:
                    ProcAudio.Play(Sfx.Land, heavy ? 0.8f : 0.35f, 0.1f);
                    fx.DustBurst(feet, Vector3.up, heavy ? 10 : 4, new Color(0.7f, 0.6f, 0.5f, 0.5f), new Color(0.6f, 0.5f, 0.4f, 0.4f), heavy ? 0.7f : 0.45f);
                    if (heavy) camShake = Mathf.Max(camShake, 0.35f);
                    break;
                case FxKind.Hit:
                case FxKind.HitHeavy:
                    ProcAudio.Play(Sfx.KnifeHit, heavy ? 1f : 0.75f, 0.12f);
                    if (heavy) ProcAudio.Play(Sfx.Land, 0.7f, 0.1f);
                    fx.SparkBurst(point, Vector3.up + Vector3.back * 0.6f, heavy ? 22 : 10, heavy ? 9f : 6f);
                    fx.Puff(point, Vector3.back, heavy ? 6 : 3, 0.8f, new Vector2(0.5f, 1.5f), new Vector2(0.15f, 0.35f), new Vector2(0.15f, 0.3f),
                            new Color(1f, 1f, 1f, 0.6f), new Color(1f, 0.9f, 0.7f, 0.4f));
                    camShake = Mathf.Max(camShake, heavy ? 0.55f : 0.22f);
                    camPunch = Mathf.Max(camPunch, heavy ? 0.5f : 0.2f);
                    break;
                case FxKind.Block:
                    ProcAudio.Play(Sfx.Parry, heavy ? 0.6f : 0.4f, 0.12f);
                    fx.SparkBurst(point, Vector3.up, heavy ? 12 : 6, 5f);
                    camShake = Mathf.Max(camShake, 0.12f);
                    break;
                case FxKind.KO:
                    ProcAudio.Play(Sfx.KnifeHit, 1f, 0.05f);
                    ProcAudio.Play(Sfx.Explosion, 0.35f, 0.1f);
                    fx.SparkBurst(point, Vector3.up, 36, 11f);
                    fx.Puff(point, Vector3.up, 10, 1f, new Vector2(0.6f, 2f), new Vector2(0.3f, 0.7f), new Vector2(0.3f, 0.6f),
                            new Color(1f, 1f, 1f, 0.7f), new Color(1f, 0.8f, 0.5f, 0.5f));
                    camShake = 1f;
                    camPunch = 1f;
                    break;
            }
        }

        // ------------------------------------------------------------------ end

        /// <summary>Match over / a fighter vanished: both go back unharmed.</summary>
        public void Abort(bool tell)
        {
            if (released) return;
            if (tell)
            {
                if (!mirror) { var r = RemoteSide; if (r != null && !verdictDone) Send(r.c, OpEnd, w => w.Write((byte)0), Other(r).c); }
                else if (F[0] != null && F[0].c) Send(F[0].c, OpAbort, w => { }, F[1].c);
            }
            Finish(true);
        }

        void Finish(bool aborted)
        {
            if (released) return;
            released = true;
            if (slowMo) EndSlowMo();
            ReleaseView();
            Release(F[0]);
            Release(F[1]);
            Active.Remove(this);
            if (slot >= 0) usedSlots.Remove(slot);
            var wf = F[matchWinner >= 0 ? matchWinner : 0];
            if (!mirror && !aborted && wf.c && wf.c.alive && wf.c.abilities)
            {
                Vector3 p = wf.startPos;
                var wc = wf.c;
                wc.abilities.SendEventPublic(AbilityNetEvent.Brawl, w => { w.Write((byte)1); w.Write(p.x); w.Write(p.y); w.Write(p.z); });
            }
            // the loser's body lies on the stage until it respawns
            if (stage) Destroy(stage, aborted ? 0.2f : 12f);
            Destroy(gameObject);
        }

        void OnDestroy()
        {
            if (!released)
            {
                released = true;
                if (slowMo) EndSlowMo();
                ReleaseView();
                if (F[0] != null) Release(F[0]);
                if (F[1] != null) Release(F[1]);
                if (slot >= 0) usedSlots.Remove(slot);
                if (stage) Destroy(stage);
            }
            Active.Remove(this);
        }

        // ------------------------------------------------------------------ network

        void Send(Combatant target, byte op, System.Action<BinaryWriter> body, Combatant sender)
        {
            if (!Net.Active || !target || target.netId == 0 || !target.remote) return;
            int fid = id;
            NetGame.SendAbilityEffect(target, sender, AbilityNetEffect.Brawl, w => { w.Write(op); w.Write(fid); body(w); });
        }

        void SyncState()
        {
            syncT = 0.05f;
            var r = RemoteSide;
            if (r == null) return;
            Send(r.c, OpState, w =>
            {
                w.Write((byte)phase); w.Write(phaseT); w.Write((byte)round); w.Write(timer);
                w.Write((byte)endKind); w.Write((sbyte)roundWinner); w.Write((sbyte)matchWinner);
                foreach (var f in F)
                {
                    w.Write(f.x); w.Write(f.y); w.Write((sbyte)f.face);
                    w.Write((byte)Mathf.Clamp(Mathf.RoundToInt(f.hp), 0, 255)); w.Write((byte)Mathf.Clamp(Mathf.RoundToInt(f.meter), 0, 255));
                    w.Write((byte)f.act); w.Write(f.actT); w.Write(f.stun); w.Write(f.stunMax);
                    byte fl = (byte)((f.guard ? 1 : 0) | (f.crouch ? 2 : 0) | (f.lowHit ? 4 : 0) | (f.airAttacked ? 8 : 0));
                    w.Write(fl); w.Write((byte)f.wins); w.Write((byte)Mathf.Min(255, f.combo)); w.Write(f.comboShow);
                }
            }, Other(r).c);
        }

        void ReadState(BinaryReader r)
        {
            sinceState = 0f;
            int ph = r.ReadByte(); float pt = r.ReadSingle(); int rd = r.ReadByte(); float tm = r.ReadSingle();
            int ek = r.ReadByte(); int rw = r.ReadSByte(); int mw = r.ReadSByte();
            if (phase != 3) { phase = ph; phaseT = pt; }
            round = rd; timer = tm; endKind = ek; roundWinner = rw; if (mw >= 0) matchWinner = mw;
            foreach (var f in F)
            {
                f.x = r.ReadSingle(); f.y = r.ReadSingle(); f.face = r.ReadSByte() >= 0 ? 1 : -1;
                f.hp = r.ReadByte(); f.meter = r.ReadByte();
                var act = (BrawlAct)r.ReadByte(); float at = r.ReadSingle();
                f.stun = r.ReadSingle(); f.stunMax = r.ReadSingle();
                byte fl = r.ReadByte();
                f.guard = (fl & 1) != 0; f.crouch = (fl & 2) != 0; f.lowHit = (fl & 4) != 0; f.airAttacked = (fl & 8) != 0;
                f.wins = r.ReadByte(); f.combo = r.ReadByte(); f.comboShow = r.ReadSingle();
                if (act != f.act && IsAttack(act)) PlayFx(FxKind.Swing, f == F[0] ? 0 : 1, center, act == BrawlAct.Kick || act == BrawlAct.Sweep || act == BrawlAct.Special);
                if (act != f.act || Mathf.Abs(at - f.actT) > 0.15f) { f.act = act; f.actT = at; }
            }
        }

        static Brawl ById(int fid)
        {
            foreach (var g in Active) if (g && g.id == fid && !g.released) return g;
            return null;
        }

        /// <summary>Broadcast by the caster's machine: puffs where the fighters vanish from / come back to the map.</summary>
        public static void OnNetEvent(Combatant caster, BinaryReader r)
        {
            int op = r.ReadByte();
            int n = op == 0 ? 2 : 1;
            for (int i = 0; i < n; i++)
            {
                Vector3 p = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()) + Vector3.up * 1.1f;
                FX.Ensure().Puff(p, Vector3.up, 12, 1f, new Vector2(0.4f, 1.6f), new Vector2(0.4f, 0.9f), new Vector2(0.4f, 0.9f),
                                 new Color(1f, 0.85f, 0.5f, 0.55f), new Color(1f, 0.6f, 0.3f, 0.4f));
                ProcAudio.PlayAt(Sfx.Warp, p, 0.7f, 0.05f);
            }
        }

        /// <summary>Fight messages routed to <paramref name="self"/>'s owner (this machine).</summary>
        public static void OnNetEffect(Combatant self, Combatant sender, BinaryReader r)
        {
            byte op = r.ReadByte();
            int fid = r.ReadInt32();
            var g = ById(fid);
            switch (op)
            {
                case OpStart:
                {
                    var a = NetGame.Find(r.ReadInt16());
                    var b = NetGame.Find(r.ReadInt16());
                    Vector3 c = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    if (g || !a || !b || b != self) return;
                    bool ok = self.alive && !MiniGames.Busy(self) && !KnifeDuel.InDuel(self) && !SkyArena.Active && !TimeRewind.Playing;
                    var ph = self.GetComponent<PlayerHealth>();
                    if (ph && (ph.IsDead || ph.BeingExecuted)) ok = false;
                    if (!ok)
                    {
                        if (Net.Active && a.netId != 0) NetGame.SendAbilityEffect(a, self, AbilityNetEffect.Brawl, w => { w.Write(OpAbort); w.Write(fid); });
                        return;
                    }
                    var go = new GameObject("Brawl (mirror)");
                    go.AddComponent<Brawl>().Init(a, b, fid, true, c);
                    break;
                }
                case OpState:
                    if (g && g.mirror) g.ReadState(r);
                    break;
                case OpInput:
                {
                    byte h = r.ReadByte(), e = r.ReadByte();
                    if (!g || g.mirror) return;
                    var s = g.F[0].c == sender ? g.F[0] : g.F[1].c == sender ? g.F[1] : null;
                    if (s == null || !s.Remote) return;
                    s.input.holds = h;
                    s.input.edges |= e;
                    break;
                }
                case OpFx:
                {
                    var kind = (FxKind)r.ReadByte(); int who = r.ReadByte();
                    Vector3 p = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    bool heavy = r.ReadBoolean();
                    if (g && g.mirror) g.PlayFx(kind, Mathf.Clamp(who, 0, 1), p, heavy);
                    break;
                }
                case OpEnd:
                {
                    int res = r.ReadByte();
                    if (g && g.mirror) g.OnVerdict(res);
                    break;
                }
                case OpAbort:
                    if (g && !g.mirror) g.Abort(false);
                    break;
            }
        }

        // ------------------------------------------------------------------ local view: camera, HUD, environment

        Camera cam;
        Camera playerCamera;
        AudioListener playerListener;
        BrawlHUD hud;
        readonly List<Canvas> hiddenCanvases = new List<Canvas>();
        bool viewOn, savedFog;
        AmbientMode savedAmbientMode;
        Color savedAmbient;
        float camX, camD = 7f, camY = 1.2f, camVX, camVD, camVY, camShake, camPunch, introBlend;
        Vector3 introFrom;

        static readonly Color SkyTop = new Color(0.16f, 0.1f, 0.32f);

        void SetupView()
        {
            var me = F[LocalIndex];
            viewOn = true;
            var go = new GameObject("BrawlCam");
            go.transform.SetParent(transform, false);
            cam = go.AddComponent<Camera>();
            cam.fieldOfView = 28f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 400f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = SkyTop;
            var acd = go.AddComponent<UniversalAdditionalCameraData>();
            acd.renderPostProcessing = true;
            acd.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            go.AddComponent<AudioListener>();
            playerCamera = me.ph && me.ph.playerCam ? me.ph.playerCam.cam : null;
            if (playerCamera)
            {
                playerCamera.enabled = false;
                playerListener = playerCamera.GetComponent<AudioListener>();
                if (playerListener) playerListener.enabled = false;
                playerCamera.tag = "Untagged";
            }
            go.tag = "MainCamera";

            hiddenCanvases.Clear();
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (!c || !c.enabled || !c.isRootCanvas || c.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                if (c.sortingOrder >= 50 || c.GetComponent<PauseMenu>()) continue;
                c.enabled = false;
                hiddenCanvases.Add(c);
            }

            savedFog = RenderSettings.fog;
            savedAmbientMode = RenderSettings.ambientMode;
            savedAmbient = RenderSettings.ambientLight;
            RenderSettings.fog = false;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.45f, 0.38f, 0.42f);

            camX = 0f; camD = 7f; camY = 1.2f;
            introBlend = 0f;
            introFrom = center + new Vector3(4.5f, 5.5f, -14f);
            go.transform.position = introFrom;
            hud = BrawlHUD.Create(this);
            ProcAudio.Play(Sfx.Warp, 0.8f, 0f);
        }

        void ReleaseView()
        {
            if (!viewOn) return;
            viewOn = false;
            if (playerCamera)
            {
                playerCamera.enabled = true;
                playerCamera.tag = "MainCamera";
                if (playerListener) playerListener.enabled = true;
            }
            if (cam) { cam.tag = "Untagged"; Destroy(cam.gameObject); }
            foreach (var c in hiddenCanvases) if (c) c.enabled = true;
            hiddenCanvases.Clear();
            RenderSettings.fog = savedFog;
            RenderSettings.ambientMode = savedAmbientMode;
            RenderSettings.ambientLight = savedAmbient;
            if (hud) Destroy(hud.gameObject);
            hud = null;
            var ph = PlayerHealth.Local;
            if (ph) GameInput.Piloting = false;
        }

        // ------------------------------------------------------------------ late: poses and camera (BrawlLate, after the animation)

        /// <summary>After CharacterAnimator / SkinnedBody / NetProxy: bodies of the other machine are put in place, every body is posed, the camera films.</summary>
        public void Late()
        {
            if (released) return;
            float dt = Time.deltaTime;
            bool frozen = mirror ? mirrorStop > 0f : hitStop > 0f;
            foreach (var f in F)
            {
                if (!f.c || !f.c.alive || !f.c.gameObject.activeInHierarchy) continue;
                if (f.anim && f.anim.Ragdolled) continue;
                if (f.Remote) f.c.transform.SetPositionAndRotation(World(f.rx, f.ry), Quaternion.Euler(0f, f.face > 0 ? 90f : -90f, 0f));
                if (!f.body.Resolve()) continue;
                var target = TargetPose(f, Time.time);
                if (!f.poseInit) { f.pose = target; f.poseInit = true; }
                else if (!frozen || f.shake > 0f)
                {
                    float k = IsAttack(f.act) ? 40f : f.act == BrawlAct.Hit || f.act == BrawlAct.Knock || f.act == BrawlAct.KO || f.act == BrawlAct.Block ? 30f : 18f;
                    f.pose = BrawlPose.Lerp(f.pose, target, 1f - Mathf.Exp(-k * Mathf.Max(dt, 0.0001f)));
                    if (frozen) f.pose.hip.x = target.hip.x;
                }
                f.body.Apply(f.pose);
            }
            UpdateCamera();
        }

        void UpdateCamera()
        {
            if (!cam) return;
            float udt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            var a = F[0]; var b = F[1];
            float mid = (a.rx + b.rx) * 0.5f, spread = Mathf.Abs(a.rx - b.rx);
            float top = Mathf.Max(a.ry, b.ry);
            float tanV = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float tanH = tanV * Mathf.Max(0.5f, cam.aspect);
            float D = Mathf.Max((spread + 2.6f) / (2f * tanH), (2.7f + top * 0.6f) / (2f * tanV));
            D = Mathf.Clamp(D, 5f, 13f);
            float lookY = 1.05f + top * 0.45f;
            if ((phase == 2 && endKind == 1 && roundWinner >= 0) || phase == 3)
            {
                int lo = phase == 3 && matchWinner >= 0 ? 1 - matchWinner : roundWinner >= 0 ? 1 - roundWinner : -1;
                if (lo >= 0) { mid = Mathf.Lerp(mid, F[lo].rx, 0.4f); D *= 0.78f; lookY -= 0.3f; }
            }
            mid = Mathf.Clamp(mid, -StageHalf + 1.6f, StageHalf - 1.6f);
            camX = Mathf.SmoothDamp(camX, mid, ref camVX, 0.12f, Mathf.Infinity, udt);
            camD = Mathf.SmoothDamp(camD, D, ref camVD, 0.25f, Mathf.Infinity, udt);
            camY = Mathf.SmoothDamp(camY, lookY, ref camVY, 0.18f, Mathf.Infinity, udt);
            camShake = Mathf.MoveTowards(camShake, 0f, udt * 2.6f);
            camPunch = Mathf.MoveTowards(camPunch, 0f, udt * 4f);

            Vector3 look = World(camX, camY);
            Vector3 pos = look - Vector3.forward * (camD * (1f - 0.06f * camPunch)) + Vector3.up * 0.35f;
            Quaternion rot = Quaternion.LookRotation(look - pos);
            if (introBlend < 1f)
            {
                introBlend = Mathf.Min(1f, introBlend + udt / 1.5f);
                float k = Anim.Smooth(introBlend);
                Vector3 from = introFrom;
                pos = Vector3.Lerp(from, pos, k);
                rot = Quaternion.Slerp(Quaternion.LookRotation(look - from), rot, k);
            }
            float sh = camShake * camShake;
            float tt = Time.unscaledTime * 30f;
            Vector3 jitter = new Vector3(Mathf.PerlinNoise(tt, 0.3f) - 0.5f, Mathf.PerlinNoise(1.7f, tt) - 0.5f, 0f) * 0.22f * sh;
            Quaternion roll = Quaternion.Euler(0f, 0f, (Mathf.PerlinNoise(tt, 3.1f) - 0.5f) * 5f * sh);
            cam.transform.SetPositionAndRotation(pos + jitter, rot * roll);
        }
    }
}
