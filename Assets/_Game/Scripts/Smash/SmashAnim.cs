using UnityEngine;

namespace FPS.Smash
{
    /// <summary>
    /// Full body pose for a 2.5D Smash fighter. Every pose blends cleanly with exponential damping
    /// plus snappy non-linear easing curves (anticipation, overshoot, follow-through, squash & stretch).
    /// </summary>
    public struct SmashPose
    {
        public Vector3 hip;
        public float hipYaw, hipPitch, hipRoll;
        public float chestYaw, chestPitch, chestRoll;
        public float headPitch, headYaw;
        public Vector3 lHand, rHand;
        public Vector3 lElbowPole, rElbowPole;
        public Vector3 lFoot, rFoot;
        public Vector3 lKneePole, rKneePole;
        public float weaponPitch, weaponYaw, weaponRoll;
        public float bodySpinX, bodySpinY, bodySpinZ;
        public float squash;
        public float keepFeetLevel;
        public float trailIntensity;

        public static SmashPose Default(float standHip, float h) => new SmashPose
        {
            hip = new Vector3(0f, standHip - 0.06f * h, 0f),
            lHand = new Vector3(-0.26f, -0.05f, 0.24f) * h,
            rHand = new Vector3(0.24f, -0.08f, 0.28f) * h,
            lElbowPole = new Vector3(-0.6f, -0.7f, -0.4f),
            rElbowPole = new Vector3(0.6f, -0.7f, -0.4f),
            lFoot = new Vector3(-0.15f, 0.07f, 0.16f) * h,
            rFoot = new Vector3(0.15f, 0.07f, -0.18f) * h,
            lKneePole = new Vector3(-0.2f, 0.1f, 1f),
            rKneePole = new Vector3(0.2f, 0.1f, 1f),
            squash = 1f,
            keepFeetLevel = 0.85f,
            trailIntensity = 0f,
        };

        public static SmashPose Lerp(in SmashPose a, in SmashPose b, float t)
        {
            return new SmashPose
            {
                hip = Vector3.LerpUnclamped(a.hip, b.hip, t),
                hipYaw = Mathf.LerpUnclamped(a.hipYaw, b.hipYaw, t),
                hipPitch = Mathf.LerpUnclamped(a.hipPitch, b.hipPitch, t),
                hipRoll = Mathf.LerpUnclamped(a.hipRoll, b.hipRoll, t),
                chestYaw = Mathf.LerpUnclamped(a.chestYaw, b.chestYaw, t),
                chestPitch = Mathf.LerpUnclamped(a.chestPitch, b.chestPitch, t),
                chestRoll = Mathf.LerpUnclamped(a.chestRoll, b.chestRoll, t),
                headPitch = Mathf.LerpUnclamped(a.headPitch, b.headPitch, t),
                headYaw = Mathf.LerpUnclamped(a.headYaw, b.headYaw, t),
                lHand = Vector3.LerpUnclamped(a.lHand, b.lHand, t),
                rHand = Vector3.LerpUnclamped(a.rHand, b.rHand, t),
                lElbowPole = Vector3.LerpUnclamped(a.lElbowPole, b.lElbowPole, t),
                rElbowPole = Vector3.LerpUnclamped(a.rElbowPole, b.rElbowPole, t),
                lFoot = Vector3.LerpUnclamped(a.lFoot, b.lFoot, t),
                rFoot = Vector3.LerpUnclamped(a.rFoot, b.rFoot, t),
                lKneePole = Vector3.LerpUnclamped(a.lKneePole, b.lKneePole, t),
                rKneePole = Vector3.LerpUnclamped(a.rKneePole, b.rKneePole, t),
                weaponPitch = Mathf.LerpUnclamped(a.weaponPitch, b.weaponPitch, t),
                weaponYaw = Mathf.LerpUnclamped(a.weaponYaw, b.weaponYaw, t),
                weaponRoll = Mathf.LerpUnclamped(a.weaponRoll, b.weaponRoll, t),
                bodySpinX = Mathf.LerpUnclamped(a.bodySpinX, b.bodySpinX, t),
                bodySpinY = Mathf.LerpUnclamped(a.bodySpinY, b.bodySpinY, t),
                bodySpinZ = Mathf.LerpUnclamped(a.bodySpinZ, b.bodySpinZ, t),
                squash = Mathf.LerpUnclamped(a.squash, b.squash, t),
                keepFeetLevel = Mathf.LerpUnclamped(a.keepFeetLevel, b.keepFeetLevel, t),
                trailIntensity = Mathf.LerpUnclamped(a.trailIntensity, b.trailIntensity, t),
            };
        }
    }

    /// <summary>
    /// Expressive 2.5D platform-fighter animation evaluator:
    /// locomotion, character-specific idle personality, squash & stretch, somersault double-jumps,
    /// fast-fall dives, landings, dodges, shield brace, hitstun/tumble, and full move choreography.
    /// </summary>
    public static partial class SmashAnim
    {
        // Easing helpers for snappy anticipation + overshoot
        public static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }
        public static float EaseOutExpo(float t) { t = Mathf.Clamp01(t); return t >= 1f ? 1f : 1f - Mathf.Pow(2f, -10f * t); }
        public static float EaseInQuad(float t) { t = Mathf.Clamp01(t); return t * t; }
        public static float EaseOutBack(float t, float s = 1.65f)
        {
            t = Mathf.Clamp01(t) - 1f;
            return 1f + (s + 1f) * t * t * t + s * t * t;
        }

        /// <summary>
        /// Computes 3-phase attack curve:
        /// windup: 0..1 during startup, strike: 0..1+overshoot during active, recover: 0..1 during recovery.
        /// </summary>
        public static void MovePhases(in MoveSpec mv, float t, out float windup, out float strike, out float recover, out bool isActive)
        {
            float su = Mathf.Max(0.02f, mv.startup);
            float ac = Mathf.Max(0.02f, mv.active);
            float re = Mathf.Max(0.02f, mv.recovery);

            if (t < su)
            {
                windup = Smooth(t / su);
                strike = 0f;
                recover = 0f;
                isActive = false;
            }
            else if (t < su + ac)
            {
                float u = (t - su) / ac;
                windup = 1f - EaseOutExpo(Mathf.Min(1f, u * 3.5f));
                strike = EaseOutBack(Mathf.Min(1f, u * 1.45f), 1.2f);
                recover = 0f;
                isActive = true;
            }
            else
            {
                float u = Mathf.Clamp01((t - su - ac) / re);
                windup = 0f;
                strike = 1f - Smooth(u);
                recover = Smooth(u);
                isActive = false;
            }
        }

        public static SmashPose Evaluate(FighterArchetype arch, FighterState state, MoveSpec activeMove,
                                         float stateT, float time, Vector2 vel, int facing, float seed, float hitShakeT)
        {
            float h = arch.heightScale;
            float standHip = 0.82f * h * 0.98f + 0.08f * h;

            SmashPose p = IdlePose(arch, standHip, h, time, seed);

            switch (state)
            {
                case FighterState.Idle:
                    break;

                case FighterState.Run:
                    p = RunPose(arch, standHip, h, time, vel, facing, seed);
                    break;

                case FighterState.Turn:
                    p = SkidTurnPose(standHip, h, stateT);
                    break;

                case FighterState.Crouch:
                    p = CrouchPose(arch, standHip, h, time);
                    break;

                case FighterState.JumpSquat:
                    p = JumpSquatPose(standHip, h, Mathf.Clamp01(stateT / 0.06f));
                    break;

                case FighterState.AirRise:
                    p = AirRisePose(arch, standHip, h, vel, facing, stateT);
                    break;

                case FighterState.AirDoubleJump:
                    p = DoubleJumpFlipPose(standHip, h, stateT);
                    break;

                case FighterState.AirFall:
                    p = AirFallPose(arch, standHip, h, vel, facing, time);
                    break;

                case FighterState.Land:
                    p = LandAbsorbPose(standHip, h, Mathf.Clamp01(stateT / 0.11f));
                    break;

                case FighterState.Shield:
                    p = ShieldBracePose(arch, standHip, h, time);
                    break;

                case FighterState.Dodge:
                    p = DodgeRollPose(standHip, h, Mathf.Clamp01(stateT / 0.28f));
                    break;

                case FighterState.AirDodge:
                    p = AirDodgePose(standHip, h, Mathf.Clamp01(stateT / 0.26f));
                    break;

                case FighterState.CounterStance:
                    p = CounterReadyPose(arch, standHip, h, time);
                    break;

                case FighterState.Attack:
                    p = EvaluateMove(arch, activeMove, stateT, standHip, h, time, vel, facing);
                    break;

                case FighterState.Hitstun:
                    p = HitstunPose(standHip, h, stateT, hitShakeT);
                    break;

                case FighterState.Launch:
                    p = LaunchTumblePose(standHip, h, stateT, vel, facing);
                    break;

                case FighterState.Knockdown:
                    p = KnockdownPose(standHip, h, stateT);
                    break;

                case FighterState.Getup:
                    p = KipUpPose(standHip, h, Mathf.Clamp01(stateT / 0.34f));
                    break;

                case FighterState.KO:
                    p = KnockdownPose(standHip, h, 1f);
                    p.bodySpinX = -90f;
                    break;

                case FighterState.Respawn:
                    p = AirFallPose(arch, standHip, h, Vector2.zero, facing, time);
                    p.chestPitch = 4f;
                    break;

                case FighterState.Victory:
                    p = VictoryPose(arch, standHip, h, time);
                    break;
            }

            // Subtle hit-vibrate jitter during freeze-frames
            if (hitShakeT > 0.001f)
            {
                float amp = Mathf.Min(0.06f, hitShakeT * 0.45f);
                p.hip.x += Mathf.Sin(time * 165f) * amp;
                p.hip.z += Mathf.Cos(time * 145f) * amp;
            }

            return p;
        }

        // ------------------------------------------------------------------ Locomotion & Base States

        static SmashPose IdlePose(FighterArchetype arch, float H, float h, float t, float seed)
        {
            var p = SmashPose.Default(H, h);
            float breath = Mathf.Sin(t * 5.2f + seed);
            float bounce = Mathf.Sin(t * 10.4f + seed);

            if (arch.id == FighterId.Ronin)
            {
                // Low samurai ready guard, katana poised forward-angled
                p.hip = new Vector3(0f, H - 0.11f * h + breath * 0.018f, 0f);
                p.hipYaw = -26f; p.hipPitch = 6f;
                p.chestYaw = -20f; p.chestPitch = 10f; p.headYaw = 34f; p.headPitch = -6f;
                p.lHand = new Vector3(-0.14f, -0.04f + breath * 0.015f, 0.30f) * h;
                p.rHand = new Vector3(0.20f, -0.10f + breath * 0.015f, 0.24f) * h;
                p.weaponPitch = 52f; p.weaponYaw = -25f; p.weaponRoll = -22f;
                p.lFoot = new Vector3(-0.15f, 0.07f, 0.26f) * h;
                p.rFoot = new Vector3(0.16f, 0.07f, -0.28f) * h;
            }
            else if (arch.id == FighterId.Titan)
            {
                // Heavy powerhouse stance, jet-hammer resting over right shoulder
                p.hip = new Vector3(0f, H - 0.09f * h + breath * 0.014f, 0f);
                p.hipYaw = -18f; p.hipPitch = 4f;
                p.chestYaw = -16f; p.chestPitch = 6f; p.headYaw = 24f;
                p.lHand = new Vector3(-0.34f, -0.10f + breath * 0.018f, 0.24f) * h;
                p.rHand = new Vector3(0.28f, 0.18f + breath * 0.012f, 0.02f) * h;
                p.rElbowPole = new Vector3(0.9f, -0.3f, 0.2f);
                p.weaponPitch = -48f; p.weaponYaw = 15f; p.weaponRoll = -28f;
                p.lFoot = new Vector3(-0.22f, 0.08f, 0.24f) * h;
                p.rFoot = new Vector3(0.22f, 0.08f, -0.24f) * h;
            }
            else if (arch.id == FighterId.Spark)
            {
                // Energetic boxer bounce stance!
                p.hip = new Vector3(0f, H - 0.13f * h + bounce * 0.026f, 0f);
                p.hipYaw = -28f; p.hipPitch = 8f;
                p.chestYaw = -18f; p.chestPitch = 14f; p.headYaw = 36f; p.headPitch = -10f;
                p.lHand = new Vector3(-0.12f, 0.14f + bounce * 0.024f, 0.34f) * h;
                p.rHand = new Vector3(0.14f, 0.10f - bounce * 0.022f, 0.24f) * h;
                p.lElbowPole = new Vector3(-0.5f, -0.9f, 0.1f);
                p.rElbowPole = new Vector3(0.5f, -0.9f, 0.1f);
                p.lFoot = new Vector3(-0.14f, 0.07f, 0.26f) * h;
                p.rFoot = new Vector3(0.15f, 0.07f, -0.26f) * h;
                p.squash = 1f + bounce * 0.022f;
            }
            else if (arch.id == FighterId.Phantom)
            {
                // Menacing scythe reaper guard, long weapon angled across body
                p.hip = new Vector3(0f, H - 0.10f * h + breath * 0.018f, 0f);
                p.hipYaw = -30f; p.hipPitch = 8f; p.chestYaw = -22f; p.chestPitch = 12f; p.headYaw = 38f; p.headPitch = -8f;
                p.lHand = new Vector3(-0.18f, -0.02f + breath * 0.02f, 0.28f) * h;
                p.rHand = new Vector3(0.24f, -0.06f + breath * 0.015f, 0.20f) * h;
                p.weaponPitch = 32f; p.weaponYaw = -18f; p.weaponRoll = -28f;
                p.lFoot = new Vector3(-0.16f, 0.07f, 0.26f) * h;
                p.rFoot = new Vector3(0.16f, 0.07f, -0.26f) * h;
            }
            else if (arch.id == FighterId.Valkyrie)
            {
                // Proud winged lancer stance, spear poised ready to thrust
                p.hip = new Vector3(0f, H - 0.08f * h + breath * 0.016f, 0f);
                p.hipYaw = -24f; p.hipPitch = 4f; p.chestYaw = -18f; p.chestPitch = 6f; p.headYaw = 30f;
                p.lHand = new Vector3(-0.12f, 0.08f + breath * 0.016f, 0.34f) * h;
                p.rHand = new Vector3(0.24f, -0.04f + breath * 0.014f, 0.16f) * h;
                p.weaponPitch = 78f; p.weaponYaw = -8f; p.weaponRoll = -12f;
                p.lFoot = new Vector3(-0.15f, 0.07f, 0.28f) * h;
                p.rFoot = new Vector3(0.15f, 0.07f, -0.28f) * h;
            }
            else if (arch.id == FighterId.Pyro)
            {
                // Sturdy demolitionist stance, heavy FlameCannon braced at hip
                p.hip = new Vector3(0f, H - 0.10f * h + breath * 0.015f, 0f);
                p.hipYaw = -22f; p.hipPitch = 5f; p.chestYaw = -16f; p.chestPitch = 8f; p.headYaw = 28f;
                p.lHand = new Vector3(-0.10f, -0.06f + breath * 0.012f, 0.36f) * h;
                p.rHand = new Vector3(0.24f, -0.10f + breath * 0.012f, 0.16f) * h;
                p.weaponPitch = 86f; p.weaponYaw = -6f; p.weaponRoll = -10f;
                p.lFoot = new Vector3(-0.19f, 0.08f, 0.24f) * h;
                p.rFoot = new Vector3(0.19f, 0.08f, -0.24f) * h;
            }
            else if (arch.id == FighterId.Frost)
            {
                // Regal frost knight guard, tall crystalline halberd planted diagonally
                p.hip = new Vector3(0f, H - 0.08f * h + breath * 0.014f, 0f);
                p.hipYaw = -20f; p.hipPitch = 3f; p.chestYaw = -14f; p.chestPitch = 5f; p.headYaw = 26f;
                p.lHand = new Vector3(-0.14f, 0.06f + breath * 0.014f, 0.30f) * h;
                p.rHand = new Vector3(0.22f, -0.02f + breath * 0.012f, 0.22f) * h;
                p.weaponPitch = 28f; p.weaponYaw = -12f; p.weaponRoll = -18f;
                p.lFoot = new Vector3(-0.17f, 0.07f, 0.26f) * h;
                p.rFoot = new Vector3(0.17f, 0.07f, -0.26f) * h;
            }
            else if (arch.id == FighterId.Vector)
            {
                // Tactical cyber-sniper ready stance, long railgun sighted forward
                p.hip = new Vector3(0f, H - 0.11f * h + breath * 0.012f, 0f);
                p.hipYaw = -34f; p.hipPitch = 7f; p.chestYaw = -26f; p.chestPitch = 9f; p.headYaw = 42f; p.headPitch = -6f;
                p.lHand = new Vector3(-0.08f, 0.06f + breath * 0.010f, 0.38f) * h;
                p.rHand = new Vector3(0.18f, 0.04f + breath * 0.010f, 0.14f) * h;
                p.weaponPitch = 88f; p.weaponYaw = -14f; p.weaponRoll = -6f;
                p.lFoot = new Vector3(-0.15f, 0.07f, 0.28f) * h;
                p.rFoot = new Vector3(0.16f, 0.07f, -0.28f) * h;
            }
            else if (arch.id == FighterId.Chronos)
            {
                // Agile dual-blade time-assassin stance, poised to blink
                p.hip = new Vector3(0f, H - 0.12f * h + bounce * 0.018f, 0f);
                p.hipYaw = -24f; p.hipPitch = 7f; p.chestYaw = -16f; p.chestPitch = 10f; p.headYaw = 30f; p.headPitch = -6f;
                p.lHand = new Vector3(-0.24f, 0.06f + bounce * 0.018f, 0.32f) * h;
                p.rHand = new Vector3(0.26f, -0.04f - bounce * 0.016f, 0.26f) * h;
                p.weaponPitch = 58f; p.weaponYaw = -20f; p.weaponRoll = -24f;
                p.lFoot = new Vector3(-0.15f, 0.07f, 0.26f) * h;
                p.rFoot = new Vector3(0.15f, 0.07f, -0.26f) * h;
            }
            else if (arch.id == FighterId.Berserk)
            {
                // Hunched ferocious twin-axe brawler ready to lunge
                p.hip = new Vector3(0f, H - 0.14f * h + bounce * 0.024f, 0f);
                p.hipYaw = -18f; p.hipPitch = 12f; p.chestYaw = -12f; p.chestPitch = 16f; p.headYaw = 22f; p.headPitch = -12f;
                p.lHand = new Vector3(-0.30f, -0.06f + bounce * 0.02f, 0.32f) * h;
                p.rHand = new Vector3(0.32f, -0.04f - bounce * 0.02f, 0.30f) * h;
                p.lElbowPole = new Vector3(-0.8f, -0.5f, -0.2f);
                p.rElbowPole = new Vector3(0.8f, -0.5f, -0.2f);
                p.weaponPitch = 40f; p.weaponYaw = -10f; p.weaponRoll = -16f;
                p.lFoot = new Vector3(-0.22f, 0.08f, 0.26f) * h;
                p.rFoot = new Vector3(0.22f, 0.08f, -0.26f) * h;
                p.squash = 1f + bounce * 0.02f;
            }
            else // Arcanus
            {
                // Grounded regal battle-mage stance (feet firmly planted, no accidental levitation!)
                p.hip = new Vector3(0f, H - 0.08f * h + breath * 0.016f, 0f);
                p.hipYaw = -16f; p.hipPitch = 3f; p.chestPitch = 5f; p.headYaw = 22f; p.headPitch = -4f;
                p.lHand = new Vector3(-0.26f, 0.06f + breath * 0.025f, 0.26f) * h;
                p.rHand = new Vector3(0.26f, -0.02f - breath * 0.02f, 0.24f) * h;
                p.weaponPitch = 14f; p.weaponRoll = -12f;
                p.lFoot = new Vector3(-0.14f, 0.07f, 0.20f) * h;
                p.rFoot = new Vector3(0.14f, 0.07f, -0.20f) * h;
                p.keepFeetLevel = 0.85f;
            }
            return p;
        }

        static SmashPose RunPose(FighterArchetype arch, float H, float h, float t, Vector2 vel, int facing, float seed)
        {
            var p = SmashPose.Default(H, h);
            float speed01 = Mathf.Clamp01(Mathf.Abs(vel.x) / Mathf.Max(1f, arch.runSpeed));

            float freq = arch.id == FighterId.Spark ? 17.5f : arch.id == FighterId.Titan ? 11.5f : arch.id == FighterId.Arcanus ? 14.0f : 15.0f;
            float phase = t * freq + seed;
            float s = Mathf.Sin(phase);
            float c = Mathf.Cos(phase);
            float stride = (arch.id == FighterId.Titan ? 0.36f : 0.48f) * h * speed01;
            float lift = 0.24f * h * speed01;

            p.hip = new Vector3(0f, H - 0.14f * h + Mathf.Abs(s) * 0.06f * h, 0f);
            p.hipPitch = 16f * speed01;
            p.hipYaw = -s * 16f * speed01;
            p.chestPitch = (arch.id == FighterId.Ronin ? 24f : 14f) * speed01;
            p.chestYaw = s * 22f * speed01;
            p.headPitch = -(arch.id == FighterId.Ronin ? 28f : 18f) * speed01;

            p.lFoot = new Vector3(-0.14f * h, 0.07f * h + Mathf.Max(0f, c) * lift, s * stride);
            p.rFoot = new Vector3(0.14f * h, 0.07f * h + Mathf.Max(0f, -c) * lift, -s * stride);

            if (arch.id == FighterId.Ronin)
            {
                // Sleek samurai dash: sword trailed back-low!
                p.lHand = new Vector3(-0.22f, -0.06f, 0.24f - s * 0.16f) * h;
                p.rHand = new Vector3(0.24f, -0.14f, -0.26f) * h;
                p.weaponPitch = -76f; p.weaponYaw = 15f; p.weaponRoll = -20f;
            }
            else if (arch.id == FighterId.Titan)
            {
                // Heavy stomp with hammer hoisted
                p.lHand = new Vector3(-0.34f, -0.06f, s * 0.24f) * h;
                p.rHand = new Vector3(0.32f, 0.10f, -0.06f) * h;
                p.weaponPitch = -56f; p.weaponRoll = -24f;
            }
            else
            {
                // Athletic sprint arm pump
                p.lHand = new Vector3(-0.22f, -0.02f + Mathf.Max(0f, -s) * 0.14f, -s * 0.34f) * h;
                p.rHand = new Vector3(0.22f, -0.02f + Mathf.Max(0f, s) * 0.14f, s * 0.34f) * h;
            }
            p.keepFeetLevel = 0.25f;
            return p;
        }

        static SmashPose SkidTurnPose(float H, float h, float stateT)
        {
            var p = SmashPose.Default(H, h);
            p.hip = new Vector3(0f, H - 0.18f * h, -0.04f * h);
            p.hipPitch = -12f; p.chestPitch = -10f; p.headPitch = 14f;
            p.lHand = new Vector3(-0.28f, 0.06f, 0.28f) * h;
            p.rHand = new Vector3(0.26f, -0.06f, -0.20f) * h;
            p.lFoot = new Vector3(-0.15f, 0.07f, 0.34f) * h;
            p.rFoot = new Vector3(0.15f, 0.07f, -0.20f) * h;
            p.squash = 0.92f;
            return p;
        }

        static SmashPose CrouchPose(FighterArchetype arch, float H, float h, float t)
        {
            var p = SmashPose.Default(H, h);
            p.hip = new Vector3(0f, H * 0.56f, -0.04f * h);
            p.hipPitch = 18f; p.chestPitch = 28f; p.headPitch = -24f;
            p.lHand = new Vector3(-0.20f, -0.06f, 0.32f) * h;
            p.rHand = new Vector3(0.22f, -0.10f, 0.22f) * h;
            p.lFoot = new Vector3(-0.18f, 0.07f, 0.28f) * h;
            p.rFoot = new Vector3(0.18f, 0.07f, -0.28f) * h;
            p.weaponPitch = 65f;
            p.squash = 0.88f;
            return p;
        }

        static SmashPose JumpSquatPose(float H, float h, float u)
        {
            var p = SmashPose.Default(H, h);
            float dip = Mathf.Sin(u * Mathf.PI);
            p.hip = new Vector3(0f, H - 0.28f * h * dip, 0f);
            p.hipPitch = 14f * dip; p.chestPitch = 22f * dip; p.headPitch = -18f * dip;
            p.lHand = new Vector3(-0.26f, -0.14f, -0.18f) * h;
            p.rHand = new Vector3(0.26f, -0.14f, -0.18f) * h;
            p.lFoot = new Vector3(-0.16f, 0.07f, 0.16f) * h;
            p.rFoot = new Vector3(0.16f, 0.07f, -0.16f) * h;
            p.squash = Mathf.Lerp(1f, 0.78f, dip);
            return p;
        }

        static SmashPose AirRisePose(FighterArchetype arch, float H, float h, Vector2 vel, int facing, float stateT)
        {
            var p = SmashPose.Default(H, h);
            float stretch = Mathf.Lerp(1.24f, 1.04f, Smooth(stateT / 0.22f));
            float fwd = vel.x * facing * 0.015f;
            p.hip = new Vector3(0f, H + 0.06f * h, 0f);
            p.hipPitch = -8f + fwd * 80f;
            p.chestPitch = -6f + fwd * 60f;
            p.headPitch = 4f;
            p.lHand = new Vector3(-0.30f, 0.28f, 0.20f) * h;
            p.rHand = new Vector3(0.30f, 0.22f, 0.14f) * h;
            // Expressive hero jump knee tuck (front knee high, rear leg trailing)
            p.lFoot = new Vector3(-0.15f, 0.44f, 0.28f) * h;
            p.rFoot = new Vector3(0.15f, 0.18f, -0.26f) * h;
            p.squash = stretch;
            p.keepFeetLevel = 0f;
            p.weaponPitch = 25f;
            return p;
        }

        static SmashPose DoubleJumpFlipPose(float H, float h, float stateT)
        {
            var p = SmashPose.Default(H, h);
            float u = Mathf.Clamp01(stateT / 0.34f);
            p.hip = new Vector3(0f, H, 0f);
            p.hipPitch = 28f; p.chestPitch = 36f; p.headPitch = 14f;
            p.lHand = new Vector3(-0.22f, 0.08f, 0.28f) * h;
            p.rHand = new Vector3(0.22f, 0.08f, 0.28f) * h;
            p.lFoot = new Vector3(-0.14f, 0.54f, 0.22f) * h;
            p.rFoot = new Vector3(0.14f, 0.50f, 0.18f) * h;
            // Full snappy 360 front somersault!
            p.bodySpinX = EaseOutExpo(u) * 360f;
            p.squash = 0.92f + Mathf.Sin(u * Mathf.PI) * 0.14f;
            p.keepFeetLevel = 0f;
            return p;
        }

        static SmashPose AirFallPose(FighterArchetype arch, float H, float h, Vector2 vel, int facing, float t)
        {
            var p = SmashPose.Default(H, h);
            bool fastFall = vel.y < -15f;
            p.hip = new Vector3(0f, H, 0f);
            p.hipPitch = fastFall ? 16f : 6f;
            p.chestPitch = fastFall ? 20f : 8f;
            p.headPitch = -14f;
            float flail = Mathf.Sin(t * 14f) * 0.04f;
            p.lHand = new Vector3(-0.34f, 0.26f + flail, 0.12f) * h;
            p.rHand = new Vector3(0.34f, 0.20f - flail, 0.14f) * h;
            p.lFoot = new Vector3(-0.15f, 0.26f, 0.20f) * h;
            p.rFoot = new Vector3(0.15f, 0.38f, -0.18f) * h;
            p.squash = fastFall ? 1.14f : 1.02f;
            p.keepFeetLevel = 0f;
            p.weaponPitch = 35f;
            return p;
        }

        static SmashPose LandAbsorbPose(float H, float h, float u)
        {
            var p = SmashPose.Default(H, h);
            float dip = 1f - Smooth(u);
            p.hip = new Vector3(0f, H - 0.32f * h * dip, 0f);
            p.hipPitch = 18f * dip; p.chestPitch = 28f * dip; p.headPitch = -22f * dip;
            p.lHand = new Vector3(-0.32f, -0.14f * dip, 0.28f) * h;
            p.rHand = new Vector3(0.30f, -0.14f * dip, 0.22f) * h;
            p.lFoot = new Vector3(-0.18f, 0.07f, 0.28f) * h;
            p.rFoot = new Vector3(0.18f, 0.07f, -0.26f) * h;
            p.squash = Mathf.Lerp(1f, 0.76f, dip);
            return p;
        }

        static SmashPose ShieldBracePose(FighterArchetype arch, float H, float h, float t)
        {
            var p = SmashPose.Default(H, h);
            p.hip = new Vector3(0f, H - 0.18f * h, -0.05f * h);
            p.hipPitch = 10f; p.chestPitch = 18f; p.headPitch = -14f;
            p.lHand = new Vector3(-0.08f, 0.18f, 0.32f) * h;
            p.rHand = new Vector3(0.08f, 0.16f, 0.28f) * h;
            p.lElbowPole = new Vector3(-0.4f, -0.9f, 0.2f);
            p.rElbowPole = new Vector3(0.4f, -0.9f, 0.2f);
            p.lFoot = new Vector3(-0.18f, 0.07f, 0.26f) * h;
            p.rFoot = new Vector3(0.18f, 0.07f, -0.26f) * h;
            p.weaponPitch = 18f; p.weaponRoll = -68f;
            p.squash = 0.93f;
            return p;
        }

        static SmashPose DodgeRollPose(float H, float h, float u)
        {
            var p = SmashPose.Default(H, h);
            p.hip = new Vector3(0f, H * 0.62f, 0f);
            p.hipPitch = 34f; p.chestPitch = 40f; p.headPitch = 18f;
            p.lHand = new Vector3(-0.20f, 0.05f, 0.25f) * h;
            p.rHand = new Vector3(0.20f, 0.05f, 0.25f) * h;
            p.lFoot = new Vector3(-0.14f, 0.42f, 0.16f) * h;
            p.rFoot = new Vector3(0.14f, 0.42f, 0.10f) * h;
            p.bodySpinX = Smooth(u) * 360f;
            p.squash = 0.85f;
            p.keepFeetLevel = 0f;
            return p;
        }

        static SmashPose AirDodgePose(float H, float h, float u)
        {
            var p = SmashPose.Default(H, h);
            p.hip = new Vector3(0f, H, 0f);
            p.hipPitch = 18f; p.chestPitch = 20f;
            p.lHand = new Vector3(-0.16f, 0.12f, 0.24f) * h;
            p.rHand = new Vector3(0.16f, 0.12f, 0.24f) * h;
            p.lFoot = new Vector3(-0.14f, 0.44f, 0.18f) * h;
            p.rFoot = new Vector3(0.14f, 0.40f, -0.12f) * h;
            p.bodySpinY = Smooth(u) * 360f;
            p.squash = 0.90f;
            p.keepFeetLevel = 0f;
            return p;
        }

        static SmashPose CounterReadyPose(FighterArchetype arch, float H, float h, float t)
        {
            var p = SmashPose.Default(H, h);
            p.hip = new Vector3(0f, H - 0.18f * h, 0f);
            p.hipYaw = -42f; p.chestYaw = -26f; p.chestPitch = 12f; p.headYaw = 58f;
            p.lHand = new Vector3(-0.18f, 0.16f, 0.34f) * h;
            p.rHand = new Vector3(0.14f, 0.06f, 0.12f) * h;
            p.weaponPitch = 82f; p.weaponYaw = -45f; p.weaponRoll = -35f;
            p.lFoot = new Vector3(-0.18f, 0.07f, 0.34f) * h;
            p.rFoot = new Vector3(0.18f, 0.07f, -0.34f) * h;
            p.squash = 0.92f + Mathf.Sin(t * 24f) * 0.02f;
            return p;
        }

        static SmashPose HitstunPose(float H, float h, float stateT, float hitShakeT)
        {
            var p = SmashPose.Default(H, h);
            float snap = 1f - Smooth(Mathf.Clamp01(stateT / 0.24f)) * 0.35f;
            p.hip = new Vector3(0f, H - 0.06f * h, -0.14f * h * snap);
            p.hipPitch = -22f * snap; p.chestPitch = -30f * snap; p.headPitch = -26f * snap;
            p.lHand = new Vector3(-0.42f, 0.26f, -0.10f) * h;
            p.rHand = new Vector3(0.42f, 0.22f, -0.14f) * h;
            p.lFoot = new Vector3(-0.16f, 0.14f, 0.28f) * h;
            p.rFoot = new Vector3(0.16f, 0.09f, -0.16f) * h;
            p.squash = hitShakeT > 0f ? 0.84f : 1.04f;
            p.keepFeetLevel = 0.2f;
            return p;
        }

        static SmashPose LaunchTumblePose(float H, float h, float stateT, Vector2 vel, int facing)
        {
            var p = SmashPose.Default(H, h);
            p.hip = new Vector3(0f, H, 0f);
            p.hipPitch = -24f; p.chestPitch = -28f; p.headPitch = -18f;
            p.lHand = new Vector3(-0.46f, 0.30f, -0.14f) * h;
            p.rHand = new Vector3(0.46f, 0.24f, -0.18f) * h;
            p.lFoot = new Vector3(-0.18f, 0.36f, 0.24f) * h;
            p.rFoot = new Vector3(0.18f, 0.20f, -0.22f) * h;
            float spinRate = Mathf.Clamp(vel.magnitude * 26f, 220f, 640f);
            p.bodySpinX = -stateT * spinRate;
            p.squash = 1.12f;
            p.keepFeetLevel = 0f;
            return p;
        }

        static SmashPose KnockdownPose(float H, float h, float stateT)
        {
            var p = SmashPose.Default(H, h);
            p.hip = new Vector3(0f, 0.20f * h, 0f);
            p.hipPitch = -86f; p.chestPitch = -86f; p.headPitch = 16f;
            p.lHand = new Vector3(-0.42f, -0.18f, 0.06f) * h;
            p.rHand = new Vector3(0.42f, -0.18f, 0.06f) * h;
            p.lFoot = new Vector3(-0.16f, 0.10f, 0.78f) * h;
            p.rFoot = new Vector3(0.16f, 0.14f, 0.72f) * h;
            p.squash = stateT < 0.12f ? 0.80f : 1f;
            p.keepFeetLevel = 0f;
            return p;
        }

        static SmashPose KipUpPose(float H, float h, float u)
        {
            var kd = KnockdownPose(H, h, 1f);
            var st = SmashPose.Default(H, h);
            var p = SmashPose.Lerp(kd, st, EaseOutBack(u, 1.1f));
            p.hip.y += Mathf.Sin(u * Mathf.PI) * 0.42f * h;
            p.squash = 1f + Mathf.Sin(u * Mathf.PI) * 0.16f;
            return p;
        }

        static SmashPose VictoryPose(FighterArchetype arch, float H, float h, float t)
        {
            var p = SmashPose.Default(H, h);
            float pulse = Mathf.Sin(t * 4f) * 0.03f;
            p.hip = new Vector3(0f, H - 0.04f * h + pulse, 0f);
            p.hipYaw = -16f; p.chestYaw = -10f; p.chestPitch = -8f; p.headYaw = 24f;
            p.lHand = new Vector3(-0.34f, 0.28f + pulse, 0.16f) * h;
            p.rHand = new Vector3(0.30f, 0.56f + pulse, 0.12f) * h;
            p.weaponPitch = 15f; p.weaponRoll = -10f;
            p.lFoot = new Vector3(-0.20f, 0.07f, 0.22f) * h;
            p.rFoot = new Vector3(0.20f, 0.07f, -0.22f) * h;
            return p;
        }
    }
}
