using UnityEngine;

namespace FPS
{
    /// <summary>
    /// Readable, snappy fighting poses built from the fighter's state: a bouncing guard stance, shuffling steps,
    /// crouch, guard, jab / cross / uppercut, low jab, high front kick, sweep, jumping punch and flying kick, the
    /// charged dash punch, recoil from high and low hits, the knockdown arc, lying on the floor, getting up and the
    /// round's victory / defeat poses. Every machine poses from the same state, so the mirror shows what the
    /// authority simulates.
    /// </summary>
    public partial class Brawl
    {
        static float Ext(float su, float ac, float re, float t)
        {
            if (t < su) return Anim.Smooth(t / Mathf.Max(0.001f, su));
            if (t < su + ac) return 1f;
            return 1f - Anim.Smooth((t - su - ac) / Mathf.Max(0.001f, re));
        }

        static BrawlPose Stance(BrawlBody b, float time, float seed)
        {
            float H = b.StandHip, A = b.Ankle, s = b.LegLen / 0.86f;
            float bob = Mathf.Sin(time * 10.5f + seed) * 0.018f;
            return new BrawlPose
            {
                hip = new Vector3(0f, H - 0.1f * s + bob, 0f),
                hipYaw = 28f, hipPitch = 4f,
                chestYaw = 32f, chestPitch = 10f, headPitch = -6f,
                lHand = new Vector3(0.1f, 0.1f, 0.3f) * s, rHand = new Vector3(-0.05f, 0.06f, 0.2f) * s,
                lElbow = new Vector3(-0.5f, -1f, -0.1f), rElbow = new Vector3(0.5f, -1f, -0.1f),
                lFoot = new Vector3(-0.12f * s, A, 0.22f * s), rFoot = new Vector3(0.14f * s, A, -0.24f * s),
                lKnee = new Vector3(-0.25f, 0f, 1f), rKnee = new Vector3(0.3f, 0f, 1f),
            };
        }

        static void Crouched(ref BrawlPose p, BrawlBody b)
        {
            float H = b.StandHip, A = b.Ankle, s = b.LegLen / 0.86f;
            p.hip = new Vector3(0f, H * 0.6f, -0.04f * s);
            p.hipPitch = 14f; p.chestPitch = 30f; p.headPitch = -18f;
            p.lFoot = new Vector3(-0.16f * s, A, 0.3f * s);
            p.rFoot = new Vector3(0.17f * s, A, -0.3f * s);
            p.lHand += new Vector3(0f, -0.04f, 0f);
        }

        static void Guarded(ref BrawlPose p, BrawlBody b)
        {
            float s = b.LegLen / 0.86f;
            p.lHand = new Vector3(0.13f, 0.2f, 0.22f) * s;
            p.rHand = new Vector3(-0.1f, 0.2f, 0.16f) * s;
            p.lElbow = new Vector3(-0.2f, -1f, 0.1f);
            p.rElbow = new Vector3(0.2f, -1f, 0.1f);
            p.chestPitch += 6f;
            p.hip.z -= 0.04f;
        }

        static BrawlPose Lying(BrawlBody b, float time)
        {
            float A = b.Ankle, s = b.LegLen / 0.86f;
            return new BrawlPose
            {
                hip = new Vector3(0f, 0.16f * s, 0f),
                hipPitch = -88f, chestPitch = -92f, headPitch = 18f,
                lHand = new Vector3(-0.45f, -0.08f, 0.1f) * s, rHand = new Vector3(0.45f, -0.08f, 0.05f) * s,
                lElbow = new Vector3(0f, -1f, 0f), rElbow = new Vector3(0f, -1f, 0f),
                lFoot = new Vector3(-0.15f * s, A, b.LegLen * 0.95f), rFoot = new Vector3(0.12f * s, A + 0.05f, b.LegLen * 0.85f),
                lKnee = new Vector3(0f, 1f, 0.2f), rKnee = new Vector3(0f, 1f, 0.2f),
                lie = 1f,
            };
        }

        BrawlPose TargetPose(Fighter f, float time)
        {
            var b = f.body;
            float H = b.StandHip, A = b.Ankle, s = b.LegLen / 0.86f, arm = b.ArmLen, leg = b.LegLen;
            float seed = f == F[0] ? 0f : 1.9f;
            var p = Stance(b, time, seed);
            var guardL = p.lHand; var guardR = p.rHand;
            float t = f.actT;
            switch (f.act)
            {
                case BrawlAct.Idle:
                    if (f.guard) Guarded(ref p, b);
                    break;
                case BrawlAct.Walk:
                {
                    float ph = f.walkPhase;
                    p.lFoot.z += Mathf.Sin(ph) * 0.1f * s; p.lFoot.y += Mathf.Max(0f, Mathf.Cos(ph)) * 0.06f;
                    p.rFoot.z += Mathf.Sin(ph + Mathf.PI) * 0.1f * s; p.rFoot.y += Mathf.Max(0f, Mathf.Cos(ph + Mathf.PI)) * 0.06f;
                    p.hip.y += Mathf.Abs(Mathf.Sin(ph)) * 0.02f;
                    break;
                }
                case BrawlAct.Crouch:
                    Crouched(ref p, b);
                    if (f.guard) Guarded(ref p, b);
                    break;
                case BrawlAct.Jump:
                    Air(ref p, b);
                    break;
                case BrawlAct.Jab:
                {
                    var m = M(f.act); float e = Ext(m.su, m.ac, m.re, t);
                    p.lHand = Vector3.Lerp(guardL, new Vector3(0.1f, 0.06f, arm * 0.95f), e);
                    p.lElbow = Vector3.Lerp(p.lElbow, new Vector3(-1f, -0.3f, 0f), e);
                    p.chestYaw = Mathf.Lerp(32f, 12f, e);
                    p.hip.z += 0.06f * e;
                    break;
                }
                case BrawlAct.Cross:
                {
                    var m = M(f.act); float e = Ext(m.su, m.ac, m.re, t);
                    p.rHand = Vector3.Lerp(guardR, new Vector3(-0.12f, 0.08f, arm * 0.97f), e);
                    p.rElbow = Vector3.Lerp(p.rElbow, new Vector3(1f, -0.3f, 0f), e);
                    p.lHand = Vector3.Lerp(guardL, new Vector3(0.12f, 0.18f, 0.18f) * s, e);
                    p.chestYaw = Mathf.Lerp(32f, -30f, e);
                    p.hipYaw = Mathf.Lerp(28f, -2f, e);
                    p.hip.z += 0.1f * e;
                    p.rFoot.z -= 0.05f * e;
                    break;
                }
                case BrawlAct.Upper:
                {
                    var m = M(f.act);
                    float dip = t < m.su ? Anim.Smooth(t / m.su) : 1f - Anim.Smooth((t - m.su) / (m.ac * 0.6f));
                    float e = Ext(m.su, m.ac, m.re, t);
                    float rise = t < m.su ? 0f : e;
                    p.rHand = Vector3.Lerp(Vector3.Lerp(guardR, new Vector3(-0.04f, -0.25f, 0.22f), dip), new Vector3(-0.04f, arm * 0.8f, arm * 0.4f), rise);
                    p.rElbow = new Vector3(0.6f, -1f, 0.4f);
                    p.chestPitch = 10f + 18f * dip - 22f * rise;
                    p.chestYaw = Mathf.Lerp(32f, -18f, e);
                    p.hip.y += -0.08f * dip + 0.08f * rise;
                    break;
                }
                case BrawlAct.LowPunch:
                {
                    var m = M(f.act); float e = Ext(m.su, m.ac, m.re, t);
                    Crouched(ref p, b);
                    p.lHand = Vector3.Lerp(p.lHand, new Vector3(0.1f, -0.3f, arm * 0.9f), e);
                    p.chestYaw = Mathf.Lerp(32f, 14f, e);
                    p.chestPitch += 6f * e;
                    break;
                }
                case BrawlAct.Kick:
                {
                    var m = M(f.act);
                    Vector3 chamber = new Vector3(0.06f * s, H * 0.72f, 0.3f * s), ext = new Vector3(0.04f * s, H + 0.28f * s, leg + 0.1f);
                    Vector3 rest = p.rFoot;
                    Vector3 foot;
                    if (t < m.su * 0.55f) foot = Vector3.Lerp(rest, chamber, Anim.Smooth(t / (m.su * 0.55f)));
                    else if (t < m.su) foot = Vector3.Lerp(chamber, ext, Anim.Smooth((t - m.su * 0.55f) / (m.su * 0.45f)));
                    else if (t < m.su + m.ac) foot = ext;
                    else { float k = Anim.Smooth((t - m.su - m.ac) / m.re); foot = k < 0.5f ? Vector3.Lerp(ext, chamber, k * 2f) : Vector3.Lerp(chamber, rest, k * 2f - 1f); }
                    float e = Ext(m.su, m.ac, m.re, t);
                    p.rFoot = foot;
                    p.rKnee = new Vector3(0.2f, 1f, 0.6f);
                    p.hipPitch = Mathf.Lerp(4f, -24f, e);
                    p.chestPitch = Mathf.Lerp(10f, -14f, e);
                    p.hipYaw = Mathf.Lerp(28f, 50f, e);
                    p.lFoot = new Vector3(-0.06f * s, A, 0.05f * s);
                    p.lHand = Vector3.Lerp(guardL, new Vector3(0.05f, 0.25f, 0.2f) * s, e);
                    p.rHand = Vector3.Lerp(guardR, new Vector3(0.2f, -0.35f, -0.25f) * s, e);
                    break;
                }
                case BrawlAct.Sweep:
                {
                    var m = M(f.act); float e = Ext(m.su, m.ac, m.re, t);
                    Crouched(ref p, b);
                    p.hip.y = Mathf.Lerp(H * 0.6f, H * 0.48f, e);
                    p.lFoot = Vector3.Lerp(p.lFoot, new Vector3(-0.08f * s, A, leg * 1.05f), e);
                    p.lKnee = new Vector3(-0.3f, 1f, 0.3f);
                    p.rFoot = new Vector3(0.22f * s, A, -0.12f * s);
                    p.rHand = Vector3.Lerp(p.rHand, new Vector3(0.12f, -0.5f, 0.15f) * s, e);
                    p.chestPitch += 8f * e;
                    p.chestYaw = Mathf.Lerp(32f, 50f, e);
                    break;
                }
                case BrawlAct.AirPunch:
                {
                    var m = M(f.act); float e = Ext(m.su, m.ac, m.re, t);
                    Air(ref p, b);
                    p.lHand = Vector3.Lerp(guardL, new Vector3(0.1f, -0.35f, arm * 0.85f), e);
                    p.chestPitch += 14f * e;
                    break;
                }
                case BrawlAct.AirKick:
                {
                    var m = M(f.act); float e = Ext(m.su, m.ac, m.re, t);
                    Air(ref p, b);
                    p.lFoot = Vector3.Lerp(p.lFoot, new Vector3(-0.05f * s, H * 0.45f, leg * 0.95f), e);
                    p.lKnee = new Vector3(0f, 1f, 0.2f);
                    p.hipPitch = Mathf.Lerp(p.hipPitch, -18f, e);
                    p.chestPitch = Mathf.Lerp(p.chestPitch, -8f, e);
                    break;
                }
                case BrawlAct.Special:
                {
                    var m = M(f.act);
                    if (t < m.su)
                    {
                        float k = Anim.Smooth(t / m.su);
                        p.rHand = Vector3.Lerp(guardR, new Vector3(0.05f, -0.05f, -0.28f) * s, k);
                        p.chestYaw = Mathf.Lerp(32f, 70f, k);
                        p.hip.y -= 0.12f * k;
                        p.chestPitch += 6f * k;
                    }
                    else
                    {
                        float k = t < m.su + m.ac ? Anim.Smooth((t - m.su) / 0.06f) : 1f - Anim.Smooth((t - m.su - m.ac) / m.re);
                        p.rHand = Vector3.Lerp(guardR, new Vector3(-0.1f, 0.05f, arm * 0.98f), k);
                        p.rElbow = new Vector3(1f, -0.2f, 0f);
                        p.chestYaw = Mathf.Lerp(32f, -35f, k);
                        p.chestPitch = Mathf.Lerp(10f, 24f, k);
                        p.hipPitch = Mathf.Lerp(4f, 16f, k);
                        p.hip.y -= 0.08f * k;
                        p.rFoot = Vector3.Lerp(p.rFoot, new Vector3(0.14f * s, A, -0.55f * s), k);
                    }
                    break;
                }
                case BrawlAct.DashF:
                    p.chestPitch = 22f; p.hip.z += 0.05f; p.rFoot.z -= 0.25f * s; p.lFoot.y += 0.05f;
                    break;
                case BrawlAct.DashB:
                    p.chestPitch = -6f; p.lFoot.z += 0.15f * s; p.rFoot.y += 0.06f;
                    break;
                case BrawlAct.Block:
                    if (f.crouch) Crouched(ref p, b);
                    Guarded(ref p, b);
                    p.hip.z -= 0.06f * Mathf.Clamp01(f.stun / Mathf.Max(0.05f, f.stunMax));
                    break;
                case BrawlAct.Hit:
                {
                    float k = Mathf.Clamp01(f.stun / Mathf.Max(0.05f, f.stunMax));
                    k = Mathf.Sqrt(k);
                    if (f.lowHit) { p.chestPitch += 32f * k; p.headPitch += 15f * k; p.hip.z -= 0.05f * k; p.hip.y -= 0.06f * k; }
                    else { p.chestPitch -= 32f * k; p.headPitch -= 30f * k; p.hip.z -= 0.1f * k; p.hipPitch -= 8f * k; }
                    p.lHand += new Vector3(-0.1f, 0.12f, -0.2f) * k;
                    p.rHand += new Vector3(0.1f, 0.05f, -0.15f) * k;
                    p.chestYaw -= 15f * k;
                    break;
                }
                case BrawlAct.Knock:
                {
                    float k = Anim.Smooth(t / 0.4f);
                    var l = Lying(b, time);
                    p = BrawlPose.Lerp(p, l, k * 0.85f);
                    p.hip.y = Mathf.Lerp(H - 0.1f, H * 0.55f, k);
                    p.lFoot = new Vector3(-0.12f * s, H * 0.5f, 0.45f * s); p.rFoot = new Vector3(0.12f * s, H * 0.6f, 0.35f * s);
                    p.lHand = new Vector3(-0.4f, 0.25f, -0.15f) * s; p.rHand = new Vector3(0.4f, 0.3f, -0.1f) * s;
                    break;
                }
                case BrawlAct.KO:
                case BrawlAct.Down:
                {
                    var l = Lying(b, time);
                    if (f.y > 0.02f)
                    {
                        float k = Anim.Smooth(t / 0.45f);
                        p = BrawlPose.Lerp(p, l, k * 0.85f);
                        p.hip.y = Mathf.Lerp(H - 0.1f, H * 0.55f, k);
                        p.lHand = new Vector3(-0.4f, 0.3f, -0.15f) * s; p.rHand = new Vector3(0.4f, 0.3f, -0.1f) * s;
                    }
                    else p = l;
                    break;
                }
                case BrawlAct.GetUp:
                {
                    var l = Lying(b, time);
                    var c = p; Crouched(ref c, b);
                    float k = Anim.Smooth(t / 0.42f);
                    p = k < 0.6f ? BrawlPose.Lerp(l, c, k / 0.6f) : BrawlPose.Lerp(c, p, (k - 0.6f) / 0.4f);
                    break;
                }
                case BrawlAct.Win:
                {
                    p.hip.y = H - 0.03f + Mathf.Abs(Mathf.Sin(time * 5f)) * 0.03f;
                    p.hipYaw = 12f; p.chestYaw = 8f; p.chestPitch = -6f; p.headPitch = -14f;
                    p.rHand = new Vector3(0.05f, arm * 0.95f, 0.08f);
                    p.rElbow = new Vector3(1f, 0f, 0f);
                    p.lHand = new Vector3(0.12f, -0.3f, 0.05f) * s;
                    p.lFoot = new Vector3(-0.12f * s, A, 0.08f * s); p.rFoot = new Vector3(0.12f * s, A, -0.08f * s);
                    break;
                }
                case BrawlAct.Lose:
                    p.hip.y = H - 0.14f; p.chestPitch = 42f; p.headPitch = 10f; p.chestYaw = 10f;
                    p.lHand = new Vector3(0.12f, -0.55f, 0.32f) * s; p.rHand = new Vector3(-0.12f, -0.55f, 0.32f) * s;
                    p.lFoot = new Vector3(-0.15f * s, A, 0.1f * s); p.rFoot = new Vector3(0.15f * s, A, -0.1f * s);
                    break;
            }
            if (f.shake > 0f) p.hip.x += Mathf.Sin(Time.unscaledTime * 90f) * 0.03f;
            return p;
        }

        static void Air(ref BrawlPose p, BrawlBody b)
        {
            float H = b.StandHip, s = b.LegLen / 0.86f;
            p.hip.y = H - 0.05f;
            p.lFoot = new Vector3(-0.12f * s, H * 0.42f, 0.22f * s);
            p.rFoot = new Vector3(0.12f * s, H * 0.32f, -0.12f * s);
            p.lKnee = new Vector3(0f, 0.4f, 1f); p.rKnee = new Vector3(0f, 0.2f, 1f);
            p.chestPitch = 14f;
        }
    }
}
