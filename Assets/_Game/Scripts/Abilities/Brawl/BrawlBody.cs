using UnityEngine;

namespace FPS
{
    /// <summary>
    /// Pose targets of one fighter, in its root frame (x right, y up, z toward the opponent). Hands are wrists
    /// relative to their own shoulder, feet are ankles relative to the root, elbows / knees are pole directions.
    /// Blended field by field, so any two poses mix smoothly (stance → punch → recoil → lying on the floor).
    /// </summary>
    public struct BrawlPose
    {
        public Vector3 hip;
        public float hipYaw, hipPitch, hipRoll;
        public float chestYaw, chestPitch, chestRoll, headPitch;
        public Vector3 lHand, rHand, lElbow, rElbow;
        public Vector3 lFoot, rFoot, lKnee, rKnee;
        /// <summary>0 on the feet … 1 lying on the back (toes point up, the head stops turning).</summary>
        public float lie;

        public static BrawlPose Lerp(in BrawlPose a, in BrawlPose b, float t)
        {
            return new BrawlPose
            {
                hip = Vector3.LerpUnclamped(a.hip, b.hip, t),
                hipYaw = Mathf.LerpUnclamped(a.hipYaw, b.hipYaw, t),
                hipPitch = Mathf.LerpUnclamped(a.hipPitch, b.hipPitch, t),
                hipRoll = Mathf.LerpUnclamped(a.hipRoll, b.hipRoll, t),
                chestYaw = Mathf.LerpUnclamped(a.chestYaw, b.chestYaw, t),
                chestPitch = Mathf.LerpUnclamped(a.chestPitch, b.chestPitch, t),
                chestRoll = Mathf.LerpUnclamped(a.chestRoll, b.chestRoll, t),
                headPitch = Mathf.LerpUnclamped(a.headPitch, b.headPitch, t),
                lHand = Vector3.LerpUnclamped(a.lHand, b.lHand, t),
                rHand = Vector3.LerpUnclamped(a.rHand, b.rHand, t),
                lElbow = Vector3.LerpUnclamped(a.lElbow, b.lElbow, t),
                rElbow = Vector3.LerpUnclamped(a.rElbow, b.rElbow, t),
                lFoot = Vector3.LerpUnclamped(a.lFoot, b.lFoot, t),
                rFoot = Vector3.LerpUnclamped(a.rFoot, b.rFoot, t),
                lKnee = Vector3.LerpUnclamped(a.lKnee, b.lKnee, t),
                rKnee = Vector3.LerpUnclamped(a.rKnee, b.rKnee, t),
                lie = Mathf.LerpUnclamped(a.lie, b.lie, t),
            };
        }
    }

    /// <summary>
    /// The visible skeleton of a fighter (the imported humanoid model if it wears one, else the procedural
    /// HumanoidRig) posed procedurally after the normal animation has run: the pelvis and the chest are turned by
    /// matching frames built from bone positions (thighs, shoulders), arms and legs are two-bone IK chains toward the
    /// pose targets. Everything works by bone positions, so any humanoid rig poses the same way.
    /// </summary>
    public class BrawlBody
    {
        readonly Combatant c;
        Animator an;
        Transform hips, spine, chest, neck, head, lUp, lLo, lHand, rUp, rLo, rHand, lTh, lSh, lFt, rTh, rSh, rFt, lToe, rToe;
        bool measured;

        public float ArmLen = 0.56f, LegLen = 0.86f, Ankle = 0.085f, HipDrop = 0.05f;
        /// <summary>Pelvis height standing with straight legs.</summary>
        public float StandHip => LegLen * 0.97f + Ankle + HipDrop;
        /// <summary>World positions after the last pose (hit effects, glow).</summary>
        public Vector3 LHandPos, RHandPos, LFootPos, RFootPos, HeadPos;

        public BrawlBody(Combatant c) { this.c = c; }

        bool Complete => hips && spine && chest && lUp && lLo && lHand && rUp && rLo && rHand && lTh && lSh && lFt && rTh && rSh && rFt;

        /// <summary>Finds (again, if the model changed) the bones that are actually rendered.</summary>
        public bool Resolve()
        {
            if (!c) return false;
            if (Complete && (an == null ? true : an && an.gameObject.activeInHierarchy)) return true;
            an = null;
            foreach (var a in c.GetComponentsInChildren<Animator>())
                if (a && a.isHuman && a.avatar && a.gameObject.activeInHierarchy) { an = a; break; }
            if (an)
            {
                Transform B(HumanBodyBones b) => an.GetBoneTransform(b);
                hips = B(HumanBodyBones.Hips); spine = B(HumanBodyBones.Spine);
                chest = B(HumanBodyBones.UpperChest); if (!chest) chest = B(HumanBodyBones.Chest); if (!chest) chest = spine;
                neck = B(HumanBodyBones.Neck); head = B(HumanBodyBones.Head);
                lUp = B(HumanBodyBones.LeftUpperArm); lLo = B(HumanBodyBones.LeftLowerArm); lHand = B(HumanBodyBones.LeftHand);
                rUp = B(HumanBodyBones.RightUpperArm); rLo = B(HumanBodyBones.RightLowerArm); rHand = B(HumanBodyBones.RightHand);
                lTh = B(HumanBodyBones.LeftUpperLeg); lSh = B(HumanBodyBones.LeftLowerLeg); lFt = B(HumanBodyBones.LeftFoot); lToe = B(HumanBodyBones.LeftToes);
                rTh = B(HumanBodyBones.RightUpperLeg); rSh = B(HumanBodyBones.RightLowerLeg); rFt = B(HumanBodyBones.RightFoot); rToe = B(HumanBodyBones.RightToes);
            }
            if (!Complete)
            {
                an = null;
                var rig = c.GetComponentInChildren<HumanoidRig>();
                if (!rig) return false;
                hips = rig.hips; spine = rig.spine; chest = rig.chest; neck = rig.neck; head = rig.head;
                lUp = rig.lUpperArm; lLo = rig.lForearm; lHand = rig.lHand;
                rUp = rig.rUpperArm; rLo = rig.rForearm; rHand = rig.rHand;
                lTh = rig.lThigh; lSh = rig.lShin; lFt = rig.lFoot; lToe = null;
                rTh = rig.rThigh; rSh = rig.rShin; rFt = rig.rFoot; rToe = null;
            }
            if (!Complete) return false;
            if (!measured) Measure();
            return true;
        }

        void Measure()
        {
            measured = true;
            ArmLen = Mathf.Clamp(Vector3.Distance(lUp.position, lLo.position) + Vector3.Distance(lLo.position, lHand.position), 0.3f, 1f);
            LegLen = Mathf.Clamp(Vector3.Distance(lTh.position, lSh.position) + Vector3.Distance(lSh.position, lFt.position), 0.5f, 1.3f);
            var root = c.transform;
            HipDrop = Mathf.Clamp(Vector3.Dot(hips.position - (lTh.position + rTh.position) * 0.5f, root.up), 0f, 0.2f);
            Ankle = Mathf.Clamp(0.085f * LegLen / 0.86f, 0.05f, 0.12f);
        }

        // ------------------------------------------------------------------ posing

        static Quaternion Frame(Vector3 right, Vector3 up)
        {
            Vector3 f = Vector3.Cross(right, up);
            if (f.sqrMagnitude < 1e-8f) return Quaternion.identity;
            return Quaternion.LookRotation(f, up);
        }

        /// <summary>Turns <paramref name="bone"/> so the frame (curR, curU) becomes (wantR, wantU), by weight w.</summary>
        static void Match(Transform bone, Vector3 curR, Vector3 curU, Vector3 wantR, Vector3 wantU, float w)
        {
            if (!bone || curR.sqrMagnitude < 1e-8f || curU.sqrMagnitude < 1e-8f) return;
            Quaternion q = Frame(wantR, wantU) * Quaternion.Inverse(Frame(curR, curU));
            if (w < 0.999f) q = Quaternion.Slerp(Quaternion.identity, q, w);
            bone.rotation = q * bone.rotation;
        }

        static void Turn(Transform bone, Vector3 axis, float deg)
        {
            if (bone && Mathf.Abs(deg) > 0.01f) bone.rotation = Quaternion.AngleAxis(deg, axis) * bone.rotation;
        }

        static void Aim(Transform bone, Transform child, Vector3 dir, float w)
        {
            if (!bone || !child || w <= 0f) return;
            Vector3 cur = child.position - bone.position;
            if (cur.sqrMagnitude < 1e-8f || dir.sqrMagnitude < 1e-8f) return;
            var q = Quaternion.FromToRotation(cur, dir);
            bone.rotation = Quaternion.Slerp(Quaternion.identity, q, w) * bone.rotation;
        }

        /// <summary>Two-bone IK: a (shoulder / hip) → b (elbow / knee) → c (wrist / ankle) toward target, bending toward pole.</summary>
        static void TwoBone(Transform a, Transform b, Transform cEnd, Vector3 target, Vector3 pole)
        {
            Vector3 pa = a.position, pb = b.position, pc = cEnd.position;
            float la = Vector3.Distance(pa, pb), lb = Vector3.Distance(pb, pc);
            if (la < 1e-4f || lb < 1e-4f) return;
            Vector3 to = target - pa;
            float d = to.magnitude;
            if (d < 1e-4f) return;
            Vector3 dir = to / d;
            d = Mathf.Clamp(d, Mathf.Abs(la - lb) + 0.01f, (la + lb) * 0.999f);
            Vector3 h = pole - Vector3.Dot(pole, dir) * dir;
            if (h.sqrMagnitude < 1e-6f)
            {
                h = (pb - pa) - Vector3.Dot(pb - pa, dir) * dir;
                if (h.sqrMagnitude < 1e-6f) h = Vector3.Cross(dir, Vector3.right);
            }
            h.Normalize();
            float cosA = Mathf.Clamp((la * la + d * d - lb * lb) / (2f * la * d), -1f, 1f);
            float sinA = Mathf.Sqrt(Mathf.Max(0f, 1f - cosA * cosA));
            Vector3 knee = pa + dir * (la * cosA) + h * (la * sinA);
            Vector3 end = pa + dir * d;
            a.rotation = Quaternion.FromToRotation(pb - pa, knee - pa) * a.rotation;
            pb = b.position; pc = cEnd.position;
            b.rotation = Quaternion.FromToRotation(pc - pb, end - pb) * b.rotation;
        }

        /// <summary>Poses the bones (call after CharacterAnimator / SkinnedBody have run this frame).</summary>
        public void Apply(in BrawlPose p)
        {
            if (!Resolve()) return;
            var root = c.transform;
            Vector3 R = root.right, U = root.up, F = root.forward;
            Vector3 W(Vector3 v) => R * v.x + U * v.y + F * v.z;

            // pelvis
            Quaternion D = root.rotation * Quaternion.Euler(p.hipPitch, p.hipYaw, p.hipRoll);
            Vector3 thighMid = (lTh.position + rTh.position) * 0.5f;
            Match(hips, rTh.position - lTh.position, spine.position - thighMid, D * Vector3.right, D * Vector3.up, 1f);
            hips.position = root.position + W(p.hip);

            // torso: half on the spine, the rest on the chest
            Quaternion D2 = root.rotation * Quaternion.Euler(p.chestPitch, p.chestYaw, p.chestRoll);
            Vector3 wantR = D2 * Vector3.right, wantU = D2 * Vector3.up;
            Transform top = neck ? neck : head;
            if (top)
            {
                Match(spine, rUp.position - lUp.position, top.position - spine.position, wantR, wantU, chest != spine ? 0.5f : 1f);
                if (chest != spine) Match(chest, rUp.position - lUp.position, top.position - chest.position, wantR, wantU, 1f);
            }
            // the head keeps looking at the opponent
            Transform hb = head ? head : neck;
            float upright = 1f - Mathf.Clamp01(p.lie);
            Turn(hb, U, -p.chestYaw * 0.75f * upright);
            Turn(neck ? neck : hb, wantR, p.headPitch);

            // arms
            TwoBone(lUp, lLo, lHand, lUp.position + W(p.lHand), W(p.lElbow));
            TwoBone(rUp, rLo, rHand, rUp.position + W(p.rHand), W(p.rElbow));
            // legs (never under the floor)
            Vector3 lf = p.lFoot, rf = p.rFoot;
            lf.y = Mathf.Max(lf.y, Ankle * 0.8f); rf.y = Mathf.Max(rf.y, Ankle * 0.8f);
            TwoBone(lTh, lSh, lFt, root.position + W(lf), W(p.lKnee));
            TwoBone(rTh, rSh, rFt, root.position + W(rf), W(p.rKnee));
            // planted feet lie flat (toes forward, up when lying)
            Vector3 flat = Vector3.Slerp(F, U, Mathf.Clamp01(p.lie));
            if (lToe && lf.y < Ankle + 0.12f) Aim(lFt, lToe, flat - U * 0.12f * upright, 0.85f);
            if (rToe && rf.y < Ankle + 0.12f) Aim(rFt, rToe, flat - U * 0.12f * upright, 0.85f);

            LHandPos = lHand.position; RHandPos = rHand.position;
            LFootPos = lFt.position; RFootPos = rFt.position;
            HeadPos = head ? head.position : top ? top.position : hips.position + U * 0.7f;
        }
    }
}
