using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FPS
{
    /// <summary>
    /// "Камикадзе" prop: the big round black bomb that replaces a fighter's head — painted angry eyes and a screaming
    /// mouth, a rope fuse that burns down with the time left (sparks, glow, smoke), a looping procedural scream and a
    /// fuse hiss. It hangs under the rig's neck and every frame (after CharacterAnimator) keeps the real head shrunk
    /// away and poses the arms raised forward, flailing. For the local player it also runs a high chase camera, shows
    /// the player's own body and hides the held guns. Pure visuals: the run, the contact checks and the blast live in
    /// AbilityUser.BombHead.
    /// </summary>
    [DefaultExecutionOrder(210)]
    public class KamikazeBomb : MonoBehaviour
    {
        /// <summary>Scale of the real head bone while the bomb sits there (≈ gone; zero would break its colliders).</summary>
        public const float HeadScale = 0.02f;
        const float Radius = 0.29f;
        const int FuseSegs = 10;

        HumanoidRig rig;
        CharacterAnimator anim;
        PlayerCamera pcam;
        Loadout loadout;
        float duration = 8f, t;
        bool local, fallbackBody, bodyShown, ownShown = true;

        Transform shell, mouth, tip;
        readonly Transform[] fuse = new Transform[FuseSegs];
        readonly Vector3[] fusePts = new Vector3[FuseSegs + 1];
        Light glow;
        AudioSource scream, hiss;
        Renderer[] own;
        readonly List<Renderer> hiddenGuns = new List<Renderer>();
        float sparkT, smokeT, gunT, tp;
        readonly RaycastHit[] camHits = new RaycastHit[8];

        static AudioClip screamClip, hissClip;

        /// <summary>World center of the bomb (the blast flourish starts here).</summary>
        public Vector3 Center => shell ? shell.position : transform.position;

        /// <summary>
        /// Builds the bomb on <paramref name="rig"/>'s neck. <paramref name="cam"/> / <paramref name="lo"/> only for the
        /// local player (chase camera, own body and guns); <paramref name="hitbox"/>: the bomb becomes the head hit box
        /// (bots, network mirrors — rigs that have hit boxes).
        /// </summary>
        public static KamikazeBomb Create(HumanoidRig rig, CharacterAnimator anim, float duration, PlayerCamera cam, Loadout lo, bool hitbox)
        {
            var root = new GameObject("KamikazeBomb");
            root.transform.SetParent(rig.neck, false);
            root.transform.localPosition = new Vector3(0f, 0.27f, 0.02f);
            var b = root.AddComponent<KamikazeBomb>();
            b.rig = rig; b.anim = anim; b.duration = Mathf.Max(1f, duration);
            b.pcam = cam; b.loadout = lo; b.local = cam;
            if (b.local)
            {
                var pb = rig.GetComponentInParent<PlayerBody>();
                b.fallbackBody = pb && !pb.TrueFirstPerson && pb.firstPersonShadowsOnly;
            }
            b.Build(hitbox);
            b.StartAudio();
            return b;
        }

        // ------------------------------------------------------------------ model

        void Build(bool hitbox)
        {
            var black = AbilityProps.Mat(new Color(0.055f, 0.055f, 0.065f), 0f, 0.85f, 0.25f);
            var metal = AbilityProps.Mat(new Color(0.28f, 0.28f, 0.3f), 0f, 0.6f, 0.9f);
            var rope = AbilityProps.Mat(new Color(0.62f, 0.5f, 0.32f), 0f, 0.15f);
            var white = AbilityProps.Mat(new Color(0.95f, 0.95f, 0.9f), 0f, 0.5f);
            var dark = AbilityProps.Mat(new Color(0.02f, 0.02f, 0.02f), 0f, 0.6f);
            var mouthMat = AbilityProps.Mat(new Color(0.45f, 0.04f, 0.05f), 0f, 0.3f);

            shell = AbilityProps.Root("Shell", transform);
            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ball.name = "BombBall";
            ball.transform.SetParent(shell, false);
            ball.transform.localScale = Vector3.one * Radius * 2f;
            ball.GetComponent<Renderer>().sharedMaterial = black;
            if (hitbox)
            {
                var hb = ball.AddComponent<Hitbox>();
                hb.multiplier = 2.2f;
                hb.critical = true; // the bomb is the head now
            }
            else Destroy(ball.GetComponent<Collider>());

            AbilityProps.Part(PrimitiveType.Cylinder, shell, Vector3.zero, new Vector3(Radius * 2.06f, 0.012f, Radius * 2.06f), metal);   // band
            AbilityProps.Part(PrimitiveType.Cylinder, shell, new Vector3(0f, Radius + 0.005f, 0f), new Vector3(0.15f, 0.035f, 0.15f), metal); // cap

            // the face: angry eyes, brows and a screaming mouth on the front (+Z)
            for (int s = -1; s <= 1; s += 2)
            {
                OnSurface(PrimitiveType.Sphere, new Vector2(0.085f * s, 0.06f), new Vector3(0.085f, 0.1f, 0.03f), white, 0f, -0.004f);
                OnSurface(PrimitiveType.Sphere, new Vector2(0.075f * s, 0.05f), new Vector3(0.035f, 0.045f, 0.02f), dark, 0f, 0.008f);
                OnSurface(PrimitiveType.Cube, new Vector2(0.085f * s, 0.135f), new Vector3(0.1f, 0.02f, 0.015f), white, -22f * s, 0f);
            }
            mouth = OnSurface(PrimitiveType.Sphere, new Vector2(0f, -0.09f), new Vector3(0.14f, 0.09f, 0.03f), mouthMat, 0f, -0.002f);
            OnSurface(PrimitiveType.Cube, new Vector2(0f, -0.06f), new Vector3(0.1f, 0.018f, 0.012f), white, 0f, 0.006f);

            // the fuse: a rope curving up and back out of the cap
            for (int i = 0; i <= FuseSegs; i++)
            {
                float s = i / (float)FuseSegs;
                fusePts[i] = new Vector3(0.05f * Mathf.Sin(s * Mathf.PI), Radius + 0.03f + 0.16f * s, -0.12f * s * s);
            }
            for (int i = 0; i < FuseSegs; i++)
            {
                Vector3 a = fusePts[i], c = fusePts[i + 1];
                var seg = AbilityProps.Part(PrimitiveType.Cylinder, shell, (a + c) * 0.5f, new Vector3(0.022f, (c - a).magnitude * 0.55f, 0.022f), rope);
                seg.localRotation = Quaternion.FromToRotation(Vector3.up, (c - a).normalized);
                fuse[i] = seg;
            }
            tip = AbilityProps.Part(PrimitiveType.Sphere, shell, fusePts[FuseSegs], Vector3.one * 0.05f, AbilityProps.Mat(new Color(1f, 0.6f, 0.15f), 6f), null, false);
            var lg = new GameObject("FuseGlow");
            lg.transform.SetParent(tip, false);
            glow = lg.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = new Color(1f, 0.6f, 0.25f);
            glow.range = 2.4f;
            glow.intensity = 2.5f;
            glow.shadows = LightShadows.None;

            own = GetComponentsInChildren<Renderer>(true);
            shell.localScale = Vector3.one * 0.05f; // pops in (LateUpdate)
        }

        /// <summary>A flat decal-like part lying on the ball's surface at (x, y) of the front hemisphere.</summary>
        Transform OnSurface(PrimitiveType type, Vector2 xy, Vector3 scale, Material m, float roll, float lift)
        {
            float z = Mathf.Sqrt(Mathf.Max(0.0001f, Radius * Radius - xy.x * xy.x - xy.y * xy.y));
            Vector3 p = new Vector3(xy.x, xy.y, z);
            var part = AbilityProps.Part(type, shell, p + p.normalized * lift, scale, m, null, false);
            part.localRotation = Quaternion.LookRotation(p.normalized) * Quaternion.Euler(0f, 0f, roll);
            return part;
        }

        // ------------------------------------------------------------------ audio

        void StartAudio()
        {
            if (!screamClip) { screamClip = MakeScreamLoop(); hissClip = MakeHissLoop(); }
            scream = MakeSource(screamClip, 0.9f, 5f, 75f);
            scream.pitch = Random.Range(0.95f, 1.08f);
            scream.time = Random.Range(0f, screamClip.length * 0.9f);
            scream.Play();
            hiss = MakeSource(hissClip, 0.35f, 1.5f, 18f);
            hiss.Play();
        }

        AudioSource MakeSource(AudioClip clip, float vol, float min, float max)
        {
            var a = gameObject.AddComponent<AudioSource>();
            a.clip = clip; a.loop = true; a.playOnAwake = false;
            a.spatialBlend = 1f; a.minDistance = min; a.maxDistance = max;
            a.rolloffMode = AudioRolloffMode.Logarithmic; a.dopplerLevel = 0f;
            a.volume = vol * ProcAudio.MasterVolume;
            return a;
        }

        /// <summary>
        /// A seamless 2 s "AAAAAAA!": a high voice (harmonics shaped by the formants of an open A) with a fast vibrato,
        /// a slow wail, a rough growl and breath noise. All modulations fit a whole number of times into the loop.
        /// </summary>
        static AudioClip MakeScreamLoop()
        {
            const int SR = 44100;
            const float len = 2f, f0 = 610f;
            int n = (int)(SR * len);
            var d = new float[n];
            var rnd = new System.Random(77);
            double ph = 0.0;
            float lp = 0f, peak = 0.001f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                float vib = Mathf.Sin(2f * Mathf.PI * 6.5f * t) * 0.035f + Mathf.Sin(2f * Mathf.PI * 1f * t) * 0.06f;
                float f = f0 * (1f + vib);
                ph += f / SR;
                float s = 0f;
                for (int k = 1; k <= 8; k++)
                {
                    float fk = k * f;
                    float a = (0.25f + Mathf.Exp(-Sq((fk - 850f) / 260f)) + 0.8f * Mathf.Exp(-Sq((fk - 1250f) / 300f)) + 0.5f * Mathf.Exp(-Sq((fk - 2600f) / 420f))) / Mathf.Pow(k, 0.6f);
                    s += a * Mathf.Sin((float)(2.0 * System.Math.PI * ((k * ph) % 1.0)));
                }
                s *= 0.8f + 0.2f * Mathf.Sin(2f * Mathf.PI * 75f * t); // growl
                lp += ((float)(rnd.NextDouble() * 2.0 - 1.0) - lp) * 0.35f;
                s = (float)System.Math.Tanh((s * 0.5f + lp * 0.35f) * 1.6f);
                d[i] = s;
                peak = Mathf.Max(peak, Mathf.Abs(s));
            }
            for (int i = 0; i < n; i++) d[i] *= 0.8f / peak;
            var c = AudioClip.Create("KamikazeScream", n, 1, SR, false);
            c.SetData(d, 0);
            return c;
        }

        static float Sq(float x) => x * x;

        /// <summary>A burning fuse: high hiss with crackling pops (1 s loop).</summary>
        static AudioClip MakeHissLoop()
        {
            const int SR = 44100;
            int n = SR;
            var d = new float[n];
            var rnd = new System.Random(5);
            float prev = 0f, pop = 0f;
            for (int i = 0; i < n; i++)
            {
                float w = (float)(rnd.NextDouble() * 2.0 - 1.0);
                float hp = w - prev; prev = w;
                if (rnd.NextDouble() < 0.0006) pop = 1f;
                pop *= 0.992f;
                d[i] = hp * 0.25f * (0.7f + 0.3f * Mathf.Sin(i * 0.002f)) + w * pop * 0.6f;
            }
            var c = AudioClip.Create("KamikazeFuse", n, 1, SR, false);
            c.SetData(d, 0);
            return c;
        }

        // ------------------------------------------------------------------ per frame

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || !rig) return;
            t += dt;
            float left = Mathf.Clamp01(1f - t / duration);

            // the real head stays gone (big heads and snapshots would scale it back)
            if (rig.head) rig.head.localScale = Vector3.one * HeadScale;

            PoseArms();

            // pop in, then throb faster and faster as the fuse runs out
            float pop = t < 0.3f ? Mathf.Lerp(0.05f, 1.15f, Anim.Smooth(t / 0.22f)) - Mathf.Clamp01((t - 0.22f) / 0.08f) * 0.15f : 1f;
            float throb = 1f + Mathf.Sin(t * Mathf.Lerp(6f, 34f, 1f - left)) * Mathf.Lerp(0.015f, 0.05f, 1f - left);
            shell.localScale = Vector3.one * pop * throb;
            if (mouth)
            {
                float open = 0.6f + 0.4f * Mathf.Abs(Mathf.Sin(t * 9f)) * (0.7f + 0.3f * Mathf.PerlinNoise(t * 5f, 0.3f));
                mouth.localScale = new Vector3(0.14f, 0.1f * open, 0.03f);
            }

            // fuse burns down with the time left
            float pos = left * FuseSegs;
            for (int i = 0; i < FuseSegs; i++) if (fuse[i]) fuse[i].gameObject.SetActive(i < Mathf.CeilToInt(pos));
            int si = Mathf.Clamp(Mathf.FloorToInt(pos), 0, FuseSegs - 1);
            tip.localPosition = Vector3.Lerp(fusePts[si], fusePts[si + 1], pos - si);
            float flick = 0.7f + 0.6f * Mathf.PerlinNoise(t * 25f, 1.7f);
            tip.localScale = Vector3.one * 0.05f * flick;
            if (glow) glow.intensity = 2.5f * flick;
            sparkT -= dt;
            if (sparkT <= 0f)
            {
                sparkT = 0.05f;
                FX.Ensure().SparkBurst(tip.position, (Vector3.up + Random.insideUnitSphere * 0.6f).normalized, 3, 3.5f);
            }
            smokeT -= dt;
            if (smokeT <= 0f)
            {
                smokeT = 0.14f;
                FX.Ensure().Puff(tip.position, Vector3.up, 1, 0.3f, new Vector2(0.3f, 0.8f), new Vector2(0.12f, 0.22f), new Vector2(0.5f, 0.9f),
                                 new Color(0.25f, 0.24f, 0.23f, 0.45f), new Color(0.4f, 0.39f, 0.37f, 0.35f));
            }
            if (scream) scream.pitch = Mathf.Lerp(scream.pitch, (0.97f + 0.12f * (1f - left)) * (1f + 0.03f * Mathf.Sin(t * 3.1f)), dt * 3f);

            gunT -= dt;
            if (gunT <= 0f) { gunT = 0.25f; HideGuns(); }

            if (local) LocalView(dt, left);
        }

        /// <summary>Arms thrown up and forward in a V, flailing; the skinned body takes them (anim.blind group weights).</summary>
        void PoseArms()
        {
            if (anim && anim.dead > 0.001f) return;
            float raise = Anim.Smooth(Mathf.Clamp01(t / 0.25f));
            float fl = Mathf.Sin(t * 13f);
            Pose(rig.rUpperArm, Quaternion.Euler(-150f + fl * 14f, 0f, 24f), raise);
            Pose(rig.lUpperArm, Quaternion.Euler(-150f - fl * 14f, 0f, -24f), raise);
            Pose(rig.rForearm, Quaternion.Euler(-18f - fl * 10f, 0f, 0f), raise);
            Pose(rig.lForearm, Quaternion.Euler(-18f + fl * 10f, 0f, 0f), raise);
            if (anim) anim.blind = 1f; // (read after this by SkinnedBody: the arm bone groups follow the procedural rig)
        }

        static void Pose(Transform b, Quaternion q, float w)
        {
            if (b) b.localRotation = w >= 0.999f ? q : Quaternion.Slerp(b.localRotation, q, w);
        }

        /// <summary>The guns are put away: hands up (forceRenderingOff — doesn't fight the weapons' own toggles).</summary>
        void HideGuns()
        {
            if (rig.weaponSocket) foreach (var r in rig.weaponSocket.GetComponentsInChildren<Renderer>(true)) HideGun(r);
            if (loadout && loadout.weapons != null)
                foreach (var w in loadout.weapons) if (w) foreach (var r in w.GetComponentsInChildren<Renderer>(true)) HideGun(r);
        }

        void HideGun(Renderer r)
        {
            if (!r || r.forceRenderingOff || r.transform.IsChildOf(transform)) return;
            r.forceRenderingOff = true;
            hiddenGuns.Add(r);
        }

        /// <summary>Local player: a high chase camera (the bomb sits under the view), the own body shown, speed FOV and tremble.</summary>
        void LocalView(float dt, float left)
        {
            if (!pcam || !pcam.cam || !pcam.fxPivot) return;
            tp = Mathf.MoveTowards(tp, 1f, dt * 4f);
            float k = Anim.Smooth(tp);
            pcam.ThirdPerson = Mathf.Max(pcam.ThirdPerson, tp); // (AbilityUser writes its own blend every Update; PlayerCamera reads this next frame)
            Vector3 off = new Vector3(0f, 1.05f, -3.4f);
            Vector3 dirW = pcam.fxPivot.TransformDirection(off);
            float len = dirW.magnitude;
            dirW /= len;
            float allowed = len;
            int n = Physics.SphereCastNonAlloc(pcam.fxPivot.position, 0.2f, dirW, camHits, len, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (!camHits[i].collider.transform.IsChildOf(pcam.transform) && camHits[i].distance < allowed) allowed = Mathf.Max(0.2f, camHits[i].distance - 0.05f);
            pcam.cam.transform.localPosition = off / len * allowed * k;
            pcam.cam.transform.localRotation = Quaternion.Euler(11f * k, 0f, 0f);
            pcam.FovAdd += 9f * k;
            pcam.Shake(0.1f + 0.3f * (1f - left) * (1f - left));

            bool show = k > 0.35f;
            if (show != ownShown)
            {
                ownShown = show;
                foreach (var r in own) if (r) r.shadowCastingMode = show ? ShadowCastingMode.On : ShadowCastingMode.ShadowsOnly;
            }
            if (fallbackBody && show != bodyShown)
            {
                bodyShown = show;
                rig.SetShadowsOnly(!show);
            }
        }

        // ------------------------------------------------------------------ end

        /// <summary>The run ended without a blast (killed, status cleared): a puff of black smoke and a hiss.</summary>
        public void Fizzle()
        {
            Vector3 c = Center;
            FX.Ensure().Puff(c, Vector3.up, 10, 0.8f, new Vector2(0.5f, 2f), new Vector2(0.4f, 0.9f), new Vector2(0.8f, 1.6f),
                             new Color(0.1f, 0.1f, 0.1f, 0.6f), new Color(0.25f, 0.25f, 0.25f, 0.5f));
            ProcAudio.PlayAt(Sfx.Slide, c, 0.6f, 0.1f);
        }

        void OnDestroy()
        {
            foreach (var r in hiddenGuns) if (r) r.forceRenderingOff = false;
            hiddenGuns.Clear();
            if (bodyShown && rig) rig.SetShadowsOnly(true);
            if (local)
            {
                // the player object may go away mid-run (scene change): never leave the forced run behind
                GameInput.ForceMove = Vector2.zero;
                GameInput.ForceSprint = false;
            }
        }
    }
}
