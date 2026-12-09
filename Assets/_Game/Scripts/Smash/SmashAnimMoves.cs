using UnityEngine;

namespace FPS.Smash
{
    /// <summary>
    /// Full 3-phase attack choreography (Anticipation Windup → Overshoot Snap Strike → Follow-Through)
    /// for every MoveAnimStyle across all 4 fighters, including weapon smear trail intensity and squash/stretch.
    /// </summary>
    public static partial class SmashAnim
    {
        static SmashPose EvaluateMove(FighterArchetype arch, in MoveSpec mv, float t, float H, float h, float time, Vector2 vel, int facing)
        {
            var idle = IdlePose(arch, H, h, time, 0f);
            MovePhases(mv, t, out float wind, out float str, out float rec, out bool active);

            SmashPose p = idle;
            float s = h;
            p.keepFeetLevel = Mathf.Abs(vel.y) < 0.2f ? 0.6f : 0f;

            switch (mv.anim)
            {
                // ========================================================== KATANA / BLADE MOVES
                case MoveAnimStyle.SlashHoriz:
                {
                    var wPose = idle;
                    wPose.hip.y -= 0.14f * s;
                    wPose.hipYaw = -62f; wPose.chestYaw = -54f; wPose.chestPitch = 16f; wPose.headYaw = 72f;
                    wPose.rHand = new Vector3(0.40f, 0.16f, -0.24f) * s;
                    wPose.lHand = new Vector3(-0.10f, 0.04f, 0.34f) * s;
                    wPose.weaponPitch = 78f; wPose.weaponYaw = -70f; wPose.weaponRoll = -82f;
                    wPose.squash = 0.88f;

                    var sPose = idle;
                    sPose.hip.y -= 0.10f * s; sPose.hip.z += 0.18f * s;
                    sPose.hipYaw = 52f; sPose.chestYaw = 68f; sPose.chestPitch = 20f; sPose.headYaw = -56f;
                    sPose.rHand = new Vector3(-0.34f, 0.06f, 0.56f) * s;
                    sPose.lHand = new Vector3(-0.36f, -0.06f, -0.18f) * s;
                    sPose.lFoot = new Vector3(-0.16f, 0.07f, 0.42f) * s;
                    sPose.rFoot = new Vector3(0.18f, 0.07f, -0.36f) * s;
                    sPose.weaponPitch = 96f; sPose.weaponYaw = 62f; sPose.weaponRoll = 86f;
                    sPose.squash = 1.12f;

                    p = BlendAttack(idle, wPose, sPose, wind, str, rec, active);
                    break;
                }

                case MoveAnimStyle.SlashDiagUp:
                {
                    var wPose = idle;
                    wPose.hip.y -= 0.22f * s;
                    wPose.hipYaw = -48f; wPose.chestYaw = -40f; wPose.chestPitch = 28f; wPose.headYaw = 52f;
                    wPose.rHand = new Vector3(0.28f, -0.28f, -0.14f) * s;
                    wPose.weaponPitch = 132f; wPose.weaponRoll = -45f;
                    wPose.squash = 0.84f;

                    var sPose = idle;
                    sPose.hip.y += 0.08f * s; sPose.hip.z += 0.12f * s;
                    sPose.hipYaw = 36f; sPose.chestYaw = 46f; sPose.chestPitch = -16f; sPose.headPitch = -18f;
                    sPose.rHand = new Vector3(-0.16f, 0.56f, 0.42f) * s;
                    sPose.lHand = new Vector3(-0.36f, -0.14f, -0.18f) * s;
                    sPose.weaponPitch = 18f; sPose.weaponYaw = 28f; sPose.weaponRoll = 26f;
                    sPose.squash = 1.18f;

                    p = BlendAttack(idle, wPose, sPose, wind, str, rec, active);
                    break;
                }

                case MoveAnimStyle.SlashThrust:
                {
                    var wPose = idle;
                    wPose.hip.y -= 0.18f * s; wPose.hip.z -= 0.14f * s;
                    wPose.hipYaw = -68f; wPose.chestYaw = -50f; wPose.chestPitch = 22f; wPose.headYaw = 76f;
                    wPose.rHand = new Vector3(0.32f, -0.02f, -0.28f) * s;
                    wPose.weaponPitch = 92f; wPose.weaponYaw = 0f; wPose.weaponRoll = 0f;
                    wPose.squash = 0.84f;

                    var sPose = idle;
                    sPose.hip.y -= 0.16f * s; sPose.hip.z += 0.28f * s;
                    sPose.hipYaw = 42f; sPose.chestYaw = 52f; sPose.chestPitch = 28f; sPose.headYaw = -48f;
                    sPose.rHand = new Vector3(0.06f, 0.06f, 0.72f) * s;
                    sPose.lHand = new Vector3(-0.34f, -0.04f, -0.28f) * s;
                    sPose.lFoot = new Vector3(-0.16f, 0.07f, 0.48f) * s;
                    sPose.rFoot = new Vector3(0.18f, 0.07f, -0.44f) * s;
                    sPose.weaponPitch = 90f; sPose.weaponYaw = 0f; sPose.weaponRoll = 90f;
                    sPose.squash = 1.15f;

                    p = BlendAttack(idle, wPose, sPose, wind, str, rec, active);
                    break;
                }

                case MoveAnimStyle.SlashDown:
                {
                    var wPose = idle;
                    wPose.hip.y += 0.06f * s;
                    wPose.chestPitch = -18f;
                    wPose.rHand = new Vector3(0.24f, 0.56f, -0.10f) * s;
                    wPose.weaponPitch = -22f;
                    wPose.squash = 1.12f;

                    var sPose = idle;
                    sPose.hip.y -= 0.26f * s;
                    sPose.hipPitch = 26f; sPose.chestPitch = 42f;
                    sPose.rHand = new Vector3(0.04f, -0.36f, 0.56f) * s;
                    sPose.lHand = new Vector3(-0.36f, 0.12f, -0.22f) * s;
                    sPose.weaponPitch = 148f;
                    sPose.squash = 0.82f;

                    p = BlendAttack(idle, wPose, sPose, wind, str, rec, active);
                    break;
                }

                case MoveAnimStyle.SlashSpin:
                {
                    var sPose = idle;
                    sPose.hip.y -= 0.04f * s;
                    sPose.chestPitch = 14f;
                    sPose.rHand = new Vector3(0.46f, 0.08f, 0.40f) * s;
                    sPose.lHand = new Vector3(-0.42f, 0.14f, -0.16f) * s;
                    sPose.weaponPitch = 88f; sPose.weaponRoll = 82f;
                    sPose.lFoot = new Vector3(-0.16f, 0.36f, 0.22f) * s;
                    sPose.rFoot = new Vector3(0.16f, 0.24f, -0.22f) * s;
                    float spin = (t / Mathf.Max(0.1f, mv.TotalDuration)) * 720f;
                    sPose.bodySpinY = spin;
                    p = SmashPose.Lerp(idle, sPose, Mathf.Clamp01(wind + str));
                    p.trailIntensity = active ? 1f : 0.2f;
                    return p;
                }

                // ========================================================== JET HAMMER MOVES
                case MoveAnimStyle.HammerSwing:
                {
                    var wPose = idle;
                    wPose.hip.y -= 0.14f * s; wPose.hip.z -= 0.12f * s;
                    wPose.hipYaw = -72f; wPose.chestYaw = -62f; wPose.chestPitch = 12f; wPose.headYaw = 78f;
                    wPose.rHand = new Vector3(0.42f, 0.12f, -0.34f) * s;
                    wPose.lHand = new Vector3(0.26f, 0.06f, -0.16f) * s;
                    wPose.weaponPitch = 62f; wPose.weaponYaw = -75f; wPose.weaponRoll = -86f;
                    wPose.squash = 0.86f;

                    var sPose = idle;
                    sPose.hip.y -= 0.10f * s; sPose.hip.z += 0.24f * s;
                    sPose.hipYaw = 64f; sPose.chestYaw = 72f; sPose.chestPitch = 20f; sPose.headYaw = -54f;
                    sPose.rHand = new Vector3(-0.36f, 0.08f, 0.56f) * s;
                    sPose.lHand = new Vector3(-0.24f, 0.02f, 0.38f) * s;
                    sPose.lFoot = new Vector3(-0.22f, 0.08f, 0.44f) * s;
                    sPose.rFoot = new Vector3(0.22f, 0.08f, -0.38f) * s;
                    sPose.weaponPitch = 94f; sPose.weaponYaw = 68f; sPose.weaponRoll = 86f;
                    sPose.squash = 1.14f;

                    p = BlendAttack(idle, wPose, sPose, wind, str, rec, active);
                    break;
                }

                case MoveAnimStyle.HammerOverhead:
                {
                    var wPose = idle;
                    wPose.hip.y += 0.04f * s; wPose.hip.z -= 0.14f * s;
                    wPose.hipPitch = -16f; wPose.chestPitch = -28f; wPose.headPitch = 14f;
                    wPose.rHand = new Vector3(0.24f, 0.64f, -0.26f) * s;
                    wPose.lHand = new Vector3(-0.18f, 0.56f, -0.20f) * s;
                    wPose.weaponPitch = -45f;
                    wPose.squash = 1.16f;

                    var sPose = idle;
                    sPose.hip.y -= 0.28f * s; sPose.hip.z += 0.24f * s;
                    sPose.hipPitch = 26f; sPose.chestPitch = 44f; sPose.headPitch = -24f;
                    sPose.rHand = new Vector3(0.12f, -0.34f, 0.62f) * s;
                    sPose.lHand = new Vector3(-0.14f, -0.28f, 0.46f) * s;
                    sPose.lFoot = new Vector3(-0.22f, 0.08f, 0.46f) * s;
                    sPose.rFoot = new Vector3(0.22f, 0.08f, -0.40f) * s;
                    sPose.weaponPitch = 132f;
                    sPose.squash = 0.78f;

                    p = BlendAttack(idle, wPose, sPose, wind, str, rec, active);
                    break;
                }

                case MoveAnimStyle.HammerUpper:
                {
                    var wPose = idle;
                    wPose.hip.y -= 0.28f * s;
                    wPose.hipPitch = 24f; wPose.chestPitch = 34f;
                    wPose.rHand = new Vector3(0.28f, -0.34f, 0.06f) * s;
                    wPose.lHand = new Vector3(-0.12f, -0.26f, 0.12f) * s;
                    wPose.weaponPitch = 140f;
                    wPose.squash = 0.80f;

                    var sPose = idle;
                    sPose.hip.y += 0.12f * s;
                    sPose.hipPitch = -14f; wPose.chestPitch = -24f; sPose.chestPitch = -26f;
                    sPose.rHand = new Vector3(0.10f, 0.66f, 0.36f) * s;
                    sPose.lHand = new Vector3(-0.14f, 0.50f, 0.26f) * s;
                    sPose.weaponPitch = 10f;
                    sPose.squash = 1.24f;

                    p = BlendAttack(idle, wPose, sPose, wind, str, rec, active);
                    break;
                }

                case MoveAnimStyle.HammerSlam:
                {
                    var wPose = idle;
                    wPose.hip.y += 0.14f * s;
                    wPose.chestPitch = -24f;
                    wPose.rHand = new Vector3(0.20f, 0.68f, -0.18f) * s;
                    wPose.lHand = new Vector3(-0.20f, 0.62f, -0.16f) * s;
                    wPose.weaponPitch = -35f;
                    wPose.squash = 1.20f;

                    var sPose = idle;
                    sPose.hip.y -= 0.36f * s;
                    sPose.hipPitch = 32f; sPose.chestPitch = 48f;
                    sPose.rHand = new Vector3(0.08f, -0.44f, 0.52f) * s;
                    sPose.lHand = new Vector3(-0.12f, -0.38f, 0.42f) * s;
                    sPose.weaponPitch = 152f;
                    sPose.squash = 0.72f;

                    p = BlendAttack(idle, wPose, sPose, wind, str, rec, active);
                    break;
                }

                case MoveAnimStyle.HammerSpin:
                {
                    var sPose = idle;
                    sPose.hip.y -= 0.10f * s;
                    sPose.chestPitch = 16f;
                    sPose.rHand = new Vector3(0.42f, 0.04f, 0.46f) * s;
                    sPose.lHand = new Vector3(0.18f, 0.02f, 0.34f) * s;
                    sPose.weaponPitch = 90f; sPose.weaponRoll = 85f;
                    sPose.bodySpinY = (t / Mathf.Max(0.1f, mv.TotalDuration)) * 720f;
                    p = SmashPose.Lerp(idle, sPose, Mathf.Clamp01(wind + str));
                    p.trailIntensity = active ? 1f : 0.25f;
                    return p;
                }

                // ========================================================== MARTIAL ARTS / GAUNTLETS
                case MoveAnimStyle.PunchQuick:
                {
                    bool altHand = mv.multiHits > 1 && (Mathf.FloorToInt(t * 22f) % 2 == 1);
                    var wPose = idle;
                    wPose.hipYaw = altHand ? -46f : 38f;
                    wPose.chestYaw = altHand ? -42f : 34f;
                    wPose.rHand = new Vector3(0.22f, 0.06f, -0.16f) * s;
                    wPose.lHand = new Vector3(-0.22f, 0.08f, -0.12f) * s;
                    wPose.squash = 0.92f;

                    var sPose = idle;
                    sPose.hip.z += 0.14f * s;
                    sPose.hipYaw = altHand ? 46f : -46f;
                    sPose.chestYaw = altHand ? 54f : -54f;
                    sPose.chestPitch = 16f;
                    if (altHand)
                    {
                        sPose.rHand = new Vector3(0.08f, 0.10f, 0.70f) * s;
                        sPose.lHand = new Vector3(-0.24f, 0.06f, -0.14f) * s;
                    }
                    else
                    {
                        sPose.lHand = new Vector3(-0.08f, 0.10f, 0.70f) * s;
                        sPose.rHand = new Vector3(0.24f, 0.06f, -0.14f) * s;
                    }
                    sPose.squash = 1.08f;

                    p = BlendAttack(idle, wPose, sPose, wind, str, rec, active);
                    break;
                }

                case MoveAnimStyle.PunchHook:
                {
                    var wPose = idle;
                    wPose.hip.y -= 0.14f * s;
                    wPose.hipYaw = -62f; wPose.chestYaw = -56f; wPose.headYaw = 72f;
                    wPose.rHand = new Vector3(0.44f, 0.08f, -0.22f) * s;
                    wPose.lHand = new Vector3(-0.18f, 0.14f, 0.24f) * s;
                    wPose.squash = 0.86f;

                    var sPose = idle;
                    sPose.hip.y -= 0.08f * s; sPose.hip.z += 0.22f * s;
                    sPose.hipYaw = 62f; sPose.chestYaw = 72f; sPose.chestPitch = 20f; sPose.headYaw = -56f;
                    sPose.rHand = new Vector3(-0.28f, 0.12f, 0.62f) * s;
                    sPose.lHand = new Vector3(-0.34f, 0.02f, -0.20f) * s;
                    sPose.lFoot = new Vector3(-0.16f, 0.07f, 0.40f) * s;
                    sPose.rFoot = new Vector3(0.18f, 0.07f, -0.34f) * s;
                    sPose.squash = 1.14f;

                    p = BlendAttack(idle, wPose, sPose, wind, str, rec, active);
                    break;
                }

                case MoveAnimStyle.Uppercut:
                {
                    var wPose = idle;
                    wPose.hip.y -= 0.28f * s;
                    wPose.hipYaw = -48f; wPose.chestYaw = -36f; wPose.chestPitch = 30f;
                    wPose.rHand = new Vector3(0.24f, -0.26f, -0.06f) * s;
                    wPose.squash = 0.78f;

                    var sPose = idle;
                    sPose.hip.y += 0.14f * s;
                    sPose.hipYaw = 42f; sPose.chestYaw = 50f; sPose.chestPitch = -22f; sPose.headPitch = -24f;
                    sPose.rHand = new Vector3(0.06f, 0.68f, 0.32f) * s;
                    sPose.lHand = new Vector3(-0.30f, -0.14f, -0.18f) * s;
                    sPose.lFoot = new Vector3(-0.15f, 0.44f, 0.24f) * s;
                    sPose.rFoot = new Vector3(0.15f, 0.12f, -0.22f) * s;
                    sPose.squash = 1.28f;
                    if (mv.multiHits > 1) sPose.bodySpinY = str * 360f;

                    p = BlendAttack(idle, wPose, sPose, wind, str, rec, active);
                    break;
                }

                case MoveAnimStyle.KickFront:
                {
                    var wPose = idle;
                    wPose.hip.y -= 0.12f * s;
                    wPose.chestPitch = -10f;
                    wPose.rFoot = new Vector3(0.16f, 0.56f, 0.16f) * s;
                    wPose.squash = 0.90f;

                    var sPose = idle;
                    sPose.hip.z += 0.14f * s;
                    sPose.hipPitch = -18f; sPose.chestPitch = -22f; sPose.hipYaw = -34f;
                    sPose.lHand = new Vector3(-0.34f, 0.16f, -0.16f) * s;
                    sPose.rHand = new Vector3(0.32f, -0.08f, -0.24f) * s;
                    sPose.lFoot = new Vector3(-0.16f, 0.12f, -0.14f) * s;
                    sPose.rFoot = new Vector3(0.10f, 0.96f, 0.78f) * s;
                    sPose.squash = 1.12f;
                    sPose.keepFeetLevel = 0f;

                    p = BlendAttack(idle, wPose, sPose, wind, str, rec, active);
                    break;
                }

                case MoveAnimStyle.KickSpin:
                {
                    var sPose = idle;
                    sPose.hip.y += 0.04f * s;
                    sPose.hipPitch = -16f; sPose.chestPitch = -18f;
                    sPose.lHand = new Vector3(-0.38f, 0.12f, 0.16f) * s;
                    sPose.rHand = new Vector3(0.38f, 0.12f, -0.16f) * s;
                    sPose.rFoot = new Vector3(0.18f, 1.02f, 0.74f) * s;
                    sPose.lFoot = new Vector3(-0.16f, 0.22f, -0.14f) * s;
                    sPose.bodySpinY = EaseOutExpo(t / Mathf.Max(0.1f, mv.TotalDuration)) * 360f;
                    sPose.keepFeetLevel = 0f;
                    p = SmashPose.Lerp(idle, sPose, Mathf.Clamp01(wind + str));
                    p.trailIntensity = active ? 0.95f : 0.15f;
                    return p;
                }

                case MoveAnimStyle.KickDive:
                {
                    var sPose = idle;
                    sPose.hipPitch = 36f; sPose.chestPitch = 28f; sPose.headPitch = -28f;
                    sPose.lHand = new Vector3(-0.38f, 0.22f, -0.24f) * s;
                    sPose.rHand = new Vector3(0.38f, 0.22f, -0.24f) * s;
                    sPose.rFoot = new Vector3(0.12f, 0.22f, 0.72f) * s;
                    sPose.lFoot = new Vector3(-0.16f, 0.56f, -0.20f) * s;
                    sPose.squash = 1.18f;
                    sPose.keepFeetLevel = 0f;
                    p = BlendAttack(idle, idle, sPose, wind, str, rec, active);
                    break;
                }

                case MoveAnimStyle.KickSweep:
                {
                    var wPose = idle;
                    wPose.hip.y = H * 0.42f;
                    wPose.hipYaw = -54f; wPose.chestPitch = 36f;
                    wPose.squash = 0.80f;

                    var sPose = idle;
                    sPose.hip.y = H * 0.34f;
                    sPose.hipYaw = 72f; sPose.chestPitch = 30f;
                    sPose.lHand = new Vector3(-0.26f, -0.24f, -0.16f) * s;
                    sPose.rHand = new Vector3(0.30f, 0.08f, -0.22f) * s;
                    sPose.rFoot = new Vector3(0.12f, 0.12f, 0.82f) * s;
                    sPose.lFoot = new Vector3(-0.16f, 0.08f, -0.22f) * s;
                    sPose.keepFeetLevel = 0f;

                    p = BlendAttack(idle, wPose, sPose, wind, str, rec, active);
                    break;
                }

                // ========================================================== ARCANE STAFF MOVES
                case MoveAnimStyle.StaffCast:
                {
                    var wPose = idle;
                    wPose.hipYaw = -46f; wPose.chestYaw = -42f; wPose.headYaw = 58f;
                    wPose.rHand = new Vector3(0.32f, 0.22f, -0.22f) * s;
                    wPose.lHand = new Vector3(-0.20f, 0.14f, 0.26f) * s;
                    wPose.weaponPitch = 28f;
                    wPose.squash = 0.90f;

                    var sPose = idle;
                    sPose.hip.z += 0.14f * s;
                    sPose.hipYaw = 28f; sPose.chestYaw = 36f; sPose.chestPitch = 14f; sPose.headYaw = -34f;
                    sPose.rHand = new Vector3(0.14f, 0.16f, 0.66f) * s;
                    sPose.lHand = new Vector3(-0.34f, 0.10f, -0.18f) * s;
                    sPose.weaponPitch = 88f;
                    sPose.squash = 1.10f;

                    p = BlendAttack(idle, wPose, sPose, wind, str, rec, active);
                    break;
                }

                case MoveAnimStyle.StaffWave:
                {
                    var wPose = idle;
                    wPose.hip.y -= 0.10f * s;
                    wPose.chestPitch = 18f;
                    wPose.rHand = new Vector3(0.28f, -0.18f, 0.18f) * s;
                    wPose.weaponPitch = 115f;

                    var sPose = idle;
                    sPose.hip.y += 0.20f * s;
                    sPose.chestPitch = -20f; sPose.headPitch = -18f;
                    sPose.rHand = new Vector3(0.18f, 0.64f, 0.30f) * s;
                    sPose.lHand = new Vector3(-0.36f, 0.42f, 0.18f) * s;
                    sPose.weaponPitch = 12f;
                    sPose.squash = 1.18f;

                    p = BlendAttack(idle, wPose, sPose, wind, str, rec, active);
                    break;
                }

                case MoveAnimStyle.StaffNova:
                {
                    var wPose = idle;
                    wPose.hip.y -= 0.10f * s;
                    wPose.chestPitch = 22f;
                    wPose.lHand = new Vector3(-0.08f, 0.10f, 0.24f) * s;
                    wPose.rHand = new Vector3(0.08f, 0.10f, 0.24f) * s;
                    wPose.squash = 0.84f;

                    var sPose = idle;
                    sPose.hip.y += 0.18f * s;
                    sPose.chestPitch = -16f;
                    sPose.lHand = new Vector3(-0.56f, 0.24f, 0.08f) * s;
                    sPose.rHand = new Vector3(0.56f, 0.24f, 0.08f) * s;
                    sPose.weaponPitch = 30f; sPose.weaponRoll = -42f;
                    sPose.squash = 1.20f;

                    p = BlendAttack(idle, wPose, sPose, wind, str, rec, active);
                    break;
                }

                case MoveAnimStyle.CounterPose:
                    p = CounterReadyPose(arch, H, h, time);
                    break;

                case MoveAnimStyle.TeleportBurst:
                {
                    var sPose = idle;
                    sPose.hip.y += 0.24f * s;
                    sPose.lHand = new Vector3(-0.52f, 0.32f, 0.12f) * s;
                    sPose.rHand = new Vector3(0.52f, 0.32f, 0.12f) * s;
                    sPose.bodySpinY = str * 360f;
                    sPose.squash = active ? 1.28f : 0.82f;
                    p = SmashPose.Lerp(idle, sPose, Mathf.Clamp01(wind + str));
                    break;
                }

                // ========================================================== ULTIMATES
                case MoveAnimStyle.UltimateRush:
                case MoveAnimStyle.UltimateStorm:
                {
                    var sPose = idle;
                    sPose.hip.z += 0.24f * s;
                    sPose.chestPitch = 32f;
                    sPose.rHand = new Vector3(0.18f, 0.14f, 0.68f) * s;
                    sPose.lHand = new Vector3(-0.34f, 0.12f, -0.22f) * s;
                    sPose.weaponPitch = 92f;
                    sPose.bodySpinY = active ? Mathf.Sin(t * 42f) * 180f : 0f;
                    sPose.squash = active ? 1.18f : 0.84f;
                    p = SmashPose.Lerp(idle, sPose, Mathf.Clamp01(wind + str));
                    p.trailIntensity = active ? 1f : 0.4f;
                    return p;
                }

                case MoveAnimStyle.UltimateMeteor:
                {
                    var wPose = idle;
                    wPose.hip.y += 0.28f * s;
                    wPose.chestPitch = -26f;
                    wPose.rHand = new Vector3(0.20f, 0.72f, -0.18f) * s;
                    wPose.lHand = new Vector3(-0.20f, 0.68f, -0.16f) * s;
                    wPose.weaponPitch = -40f;
                    wPose.squash = 1.24f;

                    var sPose = idle;
                    sPose.hip.y -= 0.40f * s;
                    sPose.hipPitch = 38f; sPose.chestPitch = 52f;
                    sPose.rHand = new Vector3(0.08f, -0.46f, 0.56f) * s;
                    sPose.lHand = new Vector3(-0.10f, -0.42f, 0.46f) * s;
                    sPose.weaponPitch = 158f;
                    sPose.squash = 0.68f;

                    p = BlendAttack(idle, wPose, sPose, wind, str, rec, active);
                    break;
                }

                case MoveAnimStyle.UltimateSupernova:
                {
                    var sPose = idle;
                    sPose.hip.y += 0.42f * s;
                    sPose.chestPitch = -22f;
                    sPose.lHand = new Vector3(-0.52f, 0.58f, 0.14f) * s;
                    sPose.rHand = new Vector3(0.52f, 0.58f, 0.14f) * s;
                    sPose.weaponPitch = 0f;
                    sPose.squash = 1.20f + Mathf.Sin(time * 28f) * 0.08f;
                    p = SmashPose.Lerp(idle, sPose, Mathf.Clamp01(wind + str));
                    p.trailIntensity = 1f;
                    return p;
                }
            }

            p.trailIntensity = active ? 1f : (str > 0.25f ? str * 0.65f : 0f);
            return p;
        }

        static SmashPose BlendAttack(in SmashPose idle, in SmashPose windup, in SmashPose strike, float w, float s, float r, bool active)
        {
            if (active || s > 0.001f && r <= 0.001f)
                return SmashPose.Lerp(windup, strike, s);
            if (r > 0.001f)
                return SmashPose.Lerp(strike, idle, r);
            return SmashPose.Lerp(idle, windup, w);
        }
    }
}
