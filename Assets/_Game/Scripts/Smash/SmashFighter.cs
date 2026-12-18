using System.Collections.Generic;
using UnityEngine;

namespace FPS.Smash
{
    /// <summary>
    /// Complete simulation + visual state for one participant in a 2–6 player Smash match.
    /// Simulated authoritatively on the host (or locally in singleplayer), and replicated
    /// compactly to clients who evaluate the exact same skeletal pose & VFX locally.
    /// </summary>
    public class SmashFighter
    {
        public int slot;          // 0..5
        public int netId;         // NetGame player id (0 = local offline, >=1000 = bot)
        public bool isBot;
        public bool isLocalHuman;
        public string displayName;
        public Color slotColor;
        public FighterId fighterId;
        public FighterArchetype Arch;

        // Core 2D physics
        public Vector2 pos;
        public Vector2 vel;
        public int facing = 1; // +1 right, -1 left
        public bool grounded;
        public int standingPlatform = -1; // -1 = floor, >=0 = arena platform index
        public int jumpsLeft;
        public float coyoteT;
        public float dropThroughT;
        public bool fastFalling;

        // State machine
        public FighterState state = FighterState.Idle;
        public float stateT;
        public MoveId activeMove = MoveId.None;
        public MoveSpec activeMoveSpec;
        public float moveHitSeqT;
        public int hitsLandedThisMove;
        public bool moveSpawnedExtra; // projectile / rune / teleport / shockwave fired
        public bool moveTelegraphed;  // windup telegraph FX fired (e.g. Phantom BackstabBlink)
        public bool moveHitConfirmed;
        public readonly HashSet<int> hitVictims = new HashSet<int>();

        // Health, Stocks, Shield, Ultimate, Timers
        public float hp;
        public float maxHp;
        public float displayHp; // smoothly trailing damage bar
        public int stocks;
        public float shieldHp = 100f;
        public float ultCharge; // 0..100
        public float invulnT;
        public float hitstopT;
        public float hitstunT;
        public float dodgeCooldownT;
        public float parryWindowT;
        public float parryCooldownT;
        public float powerBuffT;   // +35% damage & knockback pickup/rage buff
        public float speedBuffT;   // +35% speed & jump pickup/rage buff
        public float burnT;        // Pyro fire DOT timer
        public int burnAttacker = -1;
        public float burnTickT;
        public float chillT;       // Frost / Chronos slow timer
        public float freezeT;      // Frost / Chronos solid freeze timer (shatter takes +35% dmg!)
        public float[] specialCooldowns = new float[4]; // N, Side, Up, Down

        // Chronos Time-Rewind history ring buffer (sampled every 0.1s -> 15 samples = 1.5s recall!)
        public readonly Vector2[] rewindPos = new Vector2[16];
        public readonly float[] rewindHp = new float[16];
        public int rewindHead;
        public float rewindSampleT;
        public int lastAttackerSlot = -1;
        public float lastHitTime = -99f;

        // Bounce flags (prevent infinite bounces in one launch)
        public bool wallBounceAvail;
        public bool groundBounceAvail;

        // Combo & Match Stats
        public int comboHits;
        public float comboTimer;
        public int maxCombo;
        public int kills;
        public int deaths;
        public float damageDealt;
        public readonly FighterComboState comboState = new FighterComboState();

        // Input & Input Buffer
        public SmashInputFrame input;
        public float bufJumpT, bufLightT, bufHeavyT, bufSpecT, bufShieldT, bufUltT;
        public sbyte bufDirX, bufDirY;
        public float downTapTimer;
        public bool prevDownHeld;
        public bool doubleTapDrop;
        // Pure double-tap side dodge tracking (ignores taps when any attack/shield button is held)
        public sbyte prevMoveX;
        public sbyte lastSideTapDir;
        public float sideTapTimer;
        public sbyte doubleTapDodgeDir;

        // AI brain (null for human)
        public SmashAI ai;

        // Visuals (3D articulated rig + smooth pose blending)
        public SmashRig rig;
        public SmashPose blendedPose;
        public bool poseInit;
        public float animSeed;
        public float afterimageT;
        public Vector2 netTargetPos;
        public bool isNetworkMirror;

        public bool Eliminated => stocks <= 0 && state == FighterState.KO;
        public bool Alive => state != FighterState.KO && state != FighterState.Respawn;
        public bool CanBeHit => Alive && invulnT <= 0f && state != FighterState.Dodge && state != FighterState.AirDodge
                                && !(state == FighterState.Attack && (activeMoveSpec.flags & MoveFlags.InvulnerableActive) != 0);

        public static readonly Color[] SlotColors =
        {
            new Color(0.10f, 0.86f, 1.00f), // P1 Cyan
            new Color(1.00f, 0.30f, 0.28f), // P2 Coral Red
            new Color(1.00f, 0.80f, 0.16f), // P3 Gold
            new Color(0.28f, 0.94f, 0.46f), // P4 Emerald
            new Color(0.76f, 0.38f, 1.00f), // P5 Violet
            new Color(1.00f, 0.54f, 0.14f), // P6 Orange
        };

        public void Init(int slotIdx, int netEntityId, string name, FighterId fid, bool bot, bool localHuman, int stockCount, Vector2 spawnPos)
        {
            slot = slotIdx;
            netId = netEntityId;
            displayName = string.IsNullOrWhiteSpace(name) ? "Боец " + (slotIdx + 1) : name;
            isBot = bot;
            isLocalHuman = localHuman;
            slotColor = SlotColors[slotIdx % SlotColors.Length];
            fighterId = fid;
            Arch = SmashRoster.Get(fid);

            maxHp = Arch.maxHp;
            hp = maxHp;
            displayHp = maxHp;
            stocks = Mathf.Max(1, stockCount);
            shieldHp = 100f;
            ultCharge = 0f;
            pos = spawnPos;
            netTargetPos = spawnPos;
            vel = Vector2.zero;
            facing = spawnPos.x <= 0f ? 1 : -1;
            grounded = spawnPos.y <= 0.06f;
            standingPlatform = -1;
            jumpsLeft = Arch.maxJumps;
            state = grounded ? FighterState.Idle : FighterState.AirFall;
            stateT = 0f;
            animSeed = slotIdx * 1.73f;
            powerBuffT = 0f; speedBuffT = 0f; burnT = 0f; chillT = 0f; freezeT = 0f; burnAttacker = -1;
            comboState.ResetAll();
            for (int r = 0; r < rewindPos.Length; r++) { rewindPos[r] = spawnPos; rewindHp[r] = maxHp; }
            rewindHead = 0; rewindSampleT = 0f;

            if (isBot) ai = new SmashAI(SmashSettings.Difficulty);
        }

        public void SpawnRig(Transform parent)
        {
            if (rig) Object.Destroy(rig.gameObject);
            rig = SmashRig.Build(Arch, slotColor, parent);
            rig.transform.position = new Vector3(pos.x, pos.y, 0f);
            poseInit = false;
        }

        public void SetState(FighterState next)
        {
            state = next;
            stateT = 0f;
            if (next != FighterState.Attack)
            {
                activeMove = MoveId.None;
                activeMoveSpec = default;
                hitVictims.Clear();
            }
        }

        public void StartMove(MoveId mid)
        {
            var spec = Arch.GetMove(mid);
            if (spec.id == MoveId.None) return;
            SmashComboSystem.ApplyCombatPacing(ref spec);
            state = FighterState.Attack;
            stateT = 0f;
            activeMove = mid;
            activeMoveSpec = spec;
            moveHitSeqT = 0f;
            hitsLandedThisMove = 0;
            moveSpawnedExtra = false;
            moveTelegraphed = false;
            moveHitConfirmed = false;
            hitVictims.Clear();
            comboState.OnMoveStarted(mid);

            if (mid == MoveId.Ultimate)
            {
                ultCharge = 0f;
                invulnT = Mathf.Max(invulnT, spec.startup + spec.active);
                SmashFX.I?.SpawnUltActivation(pos, Arch.accentColor, fighterId);
                ProcAudio.Play(Sfx.AbilityReady, 0.85f);
            }
            else if (mid == MoveId.SpecNeutral) specialCooldowns[0] = spec.cooldown;
            else if (mid == MoveId.SpecSide) specialCooldowns[1] = spec.cooldown;
            else if (mid == MoveId.SpecUp) specialCooldowns[2] = spec.cooldown;
            else if (mid == MoveId.SpecDown) specialCooldowns[3] = spec.cooldown;

            if ((spec.flags & MoveFlags.Counter) != 0)
            {
                state = FighterState.CounterStance;
                stateT = 0f;
            }
        }

        public void UpdateVisual(float dt, float simTime, SmashArena arena)
        {
            if (!rig) return;

            if (isNetworkMirror)
                pos = Vector2.Lerp(pos, netTargetPos, 1f - Mathf.Exp(-24f * dt));

            rig.transform.position = new Vector3(pos.x, pos.y, 0f);

            // Blink during respawn invulnerability (keep Getup & Dodge smooth with sprite shimmer!)
            bool hideBlink = invulnT > 0.01f
                             && state != FighterState.Attack
                             && state != FighterState.Getup
                             && state != FighterState.Dodge
                             && state != FighterState.AirDodge
                             && (Mathf.FloorToInt(simTime * 18f) % 2 == 0);
            rig.modelRoot.gameObject.SetActive(!Eliminated && !hideBlink);

            // Evaluate target skeletal pose
            var targetPose = SmashAnim.Evaluate(Arch, state, activeMoveSpec, stateT, simTime, vel, facing, animSeed, hitstopT);
            if (!poseInit)
            {
                blendedPose = targetPose;
                poseInit = true;
            }
            else
            {
                // Ultra-snappy response on attacks/jumps/turns, smooth on idle/run
                float rate = (state == FighterState.Attack || state == FighterState.Hitstun || state == FighterState.JumpSquat || state == FighterState.AirRise) ? 46f : 24f;
                float k = 1f - Mathf.Exp(-rate * dt);
                blendedPose = SmashPose.Lerp(blendedPose, targetPose, k);
            }

            // Smooth trailing display HP bar
            if (displayHp > hp)
                displayHp = Mathf.MoveTowards(displayHp, hp, maxHp * 0.42f * dt);
            else
                displayHp = hp;

            float shadowY = arena ? arena.SampleSurfaceBelow(pos.x, pos.y, simTime) : 0f;
            bool shieldOn = state == FighterState.Shield;
            bool parryOn = shieldOn && parryWindowT > 0.01f;
            bool superArmor = state == FighterState.Attack && (activeMoveSpec.flags & MoveFlags.SuperArmor) != 0;
            bool ultReady = Alive && ultCharge >= 99.5f;

            rig.ApplySkinnedAnimation(state, activeMoveSpec, stateT, dt, vel, hitstopT > 0.001f, grounded, hitstunT);
            rig.ApplyPose(blendedPose, facing, dt, vel, shieldOn, shieldHp / 100f, parryOn, superArmor, ultReady, shadowY, simTime, state == FighterState.Attack);

            // Speed afterimages during dashes, dodges, rush specials, Phantom blink windup, and SpeedBoost pickup!
            bool fastTrail = state == FighterState.Dodge || state == FighterState.AirDodge
                             || (speedBuffT > 0.05f && Mathf.Abs(vel.x) > 7f)
                             || (state == FighterState.Attack && ((activeMoveSpec.flags & (MoveFlags.DashThrough | MoveFlags.Ultimate)) != 0
                                 || ((activeMoveSpec.flags & (MoveFlags.BackstabBlink | MoveFlags.TimeBlink | MoveFlags.TimeRewind)) != 0 && stateT < activeMoveSpec.startup)
                                 || Mathf.Abs(vel.x) > 15f));
            if (fastTrail && Alive)
            {
                afterimageT -= dt;
                if (afterimageT <= 0f)
                {
                    afterimageT = 0.055f;
                    SmashFX.I?.SpawnAfterimage(pos, Arch.accentColor, Arch.heightScale);
                }
            }
        }
    }

    public class SmashProjectile
    {
        public int id;
        public int ownerSlot;
        public FighterId ownerFighter;
        public Vector2 pos;
        public Vector2 vel;
        public float radius;
        public float life;
        public float maxLife;
        public bool homing;
        public bool boomerang;
        public bool returning;
        public bool gravityLob; // Pyro bouncing grenades & meteors!
        public int bouncesLeft;
        public MoveSpec spec;
        public Color color;
        public GameObject visual;
        public readonly HashSet<int> hitSlots = new HashSet<int>();
    }

    public class SmashRune
    {
        public int id;
        public int ownerSlot;
        public Vector2 pos;
        public float radius;
        public float life;
        public float armT;
        public MoveSpec spec;
        public Color color;
        public GameObject visual;
    }

    public class SmashPickup
    {
        public int id;
        public PickupKind kind;
        public Vector2 pos;
        public float baseY;
        public float age;
        public float life;
        public GameObject visual;
    }
}
