using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FPS
{
    /// <summary>
    /// "Грозовой рывок": Genji-style omnidirectional high-speed lightning dash in any 3D look direction.
    /// Leaves a dissolving cyan-white holographic silhouette crackling with sparks, weaves 5 multi-layered
    /// HDR lightning bolts + branching mid-air forks + plasma-tunnel flash, zaps enemies with chain lightning,
    /// and resets cooldown instantly on kill.
    /// </summary>
    public class ThunderDashFX : MonoBehaviour
    {
        struct Bolt
        {
            public LineRenderer lr;
            public Vector3 a, b;
            public float amp;
        }

        readonly List<Bolt> bolts = new List<Bolt>();
        readonly List<Transform> machRings = new List<Transform>();
        float life, total = 0.48f, jitterT;
        Light flash;
        Transform tunnel;
        Material tunnelMat;
        static Material boltMat;

        void OnDestroy()
        {
            if (tunnelMat) Destroy(tunnelMat);
        }

        public static void SpawnDashTrail(Vector3 start, Vector3 end, Quaternion facing)
        {
            // 3-ghost electric echo trail along the dash path
            AfterimageGhost.Spawn(start, facing, 0.92f, 0f);
            if ((end - start).sqrMagnitude > 6f)
            {
                AfterimageGhost.Spawn(Vector3.Lerp(start, end, 0.36f), facing, 0.62f, 0.45f);
                AfterimageGhost.Spawn(Vector3.Lerp(start, end, 0.70f), facing, 0.40f, 0.85f);
            }

            var go = new GameObject("ThunderDashBolts");
            var fx = go.AddComponent<ThunderDashFX>();
            fx.InitBolts(start + Vector3.up * 1.0f, end + Vector3.up * 1.0f);
            SpawnArrivalNova(end);
        }

        public static void SpawnChainArc(Vector3 from, Vector3 to)
        {
            var go = new GameObject("ThunderChainArc");
            var fx = go.AddComponent<ThunderDashFX>();
            fx.total = 0.38f;
            fx.AddBolt(from, to, 0.5f, 0.16f, new Color(0.55f, 0.98f, 1f, 1f), new Color(0.2f, 0.72f, 1f, 0.95f));
            fx.AddBolt(from, to, 0.25f, 0.065f, Color.white, new Color(0.6f, 0.95f, 1f, 1f));
            FX.Ensure().SparkBurst(to, (from - to).normalized, 18, 11f);
            ProcAudio.PlayAt(Sfx.HitCrit, to, 0.75f, 0.25f);
        }

        public static void SpawnArrivalNova(Vector3 pos)
        {
            Color c = AbilityDB.Get(AbilityType.ThunderDash).color;
            Shockwave.Spawn(pos + Vector3.up * 0.2f, 4.6f, c);
            Shockwave.Spawn(pos + Vector3.up * 0.35f, 2.8f, Color.white);
            FX.Ensure().SparkBurst(pos + Vector3.up * 0.9f, Vector3.up, 30, 13f);
            ProcAudio.PlayAt(Sfx.Warp, pos, 0.85f, 0.32f);
        }

        void Awake()
        {
            if (!boltMat) boltMat = FX.MakeParticleMat("ThunderBoltMat", Texture2D.whiteTexture, false, Color.white, true);
            life = total;
        }

        void InitBolts(Vector3 a, Vector3 b)
        {
            AddBolt(a, b, 0.75f, 0.26f, new Color(0.22f, 0.78f, 1f, 0.95f), new Color(0.45f, 0.95f, 1f, 0.85f));
            AddBolt(a, b, 0.42f, 0.11f, Color.white, new Color(0.55f, 0.98f, 1f, 1f));
            AddBolt(a + Vector3.up * 0.35f, b - Vector3.up * 0.2f, 0.9f, 0.13f, new Color(0.35f, 0.85f, 1f, 0.9f), new Color(0.18f, 0.55f, 1f, 0.8f));
            AddBolt(a - Vector3.up * 0.2f, b + Vector3.up * 0.25f, 0.65f, 0.08f, new Color(0.75f, 0.98f, 1f, 0.9f), new Color(0.25f, 0.85f, 1f, 0.8f));
            AddBolt(a, b, 0.25f, 0.05f, Color.white, Color.white);

            // Branching mid-air lightning forks
            for (int f = 0; f < 4; f++)
            {
                float t = 0.2f + f * 0.2f;
                Vector3 origin = Vector3.Lerp(a, b, t);
                Vector3 forkTip = origin + Random.onUnitSphere * 2.2f + Vector3.up * 0.6f;
                AddBolt(origin, forkTip, 0.35f, 0.07f, new Color(0.45f, 0.95f, 1f, 0.9f), new Color(0.2f, 0.7f, 1f, 0f));
            }

            // Fast-fading cylindrical plasma tunnel along dash axis
            Vector3 diff = b - a;
            float len = diff.magnitude;
            if (len > 0.5f)
            {
                var sh = Shader.Find("FPS/HoloEnergy");
                tunnelMat = sh
                    ? new Material(sh) { name = "DashTunnelMat" }
                    : FX.MakeParticleMat("DashTunnelFallback", Texture2D.whiteTexture, false, new Color(0.28f, 0.9f, 1f, 0.28f), true);
                if (sh)
                {
                    tunnelMat.SetColor("_ColorA", new Color(0.25f, 1.85f, 2.45f, 1f));
                    tunnelMat.SetColor("_ColorB", new Color(1.15f, 2.15f, 2.65f, 1f));
                    tunnelMat.SetFloat("_ScanFreq", 10f);
                }
                tunnel = AbilityProps.Part(PrimitiveType.Cylinder, transform, Vector3.Lerp(a, b, 0.5f), new Vector3(0.95f, len * 0.5f, 0.95f), tunnelMat, null, false);
                tunnel.up = diff / len;

                // 3 expanding Mach shock rings perpendicular to the dash trajectory
                Vector3 axis = diff / len;
                Quaternion ringRot = Quaternion.FromToRotation(Vector3.up, axis);
                for (int r = 0; r < 3; r++)
                {
                    float frac = 0.22f + r * 0.28f;
                    var rgo = new GameObject("DashMachRing_" + r);
                    rgo.transform.SetParent(transform, false);
                    rgo.transform.position = Vector3.Lerp(a, b, frac);
                    rgo.transform.rotation = ringRot;
                    var rlr = rgo.AddComponent<LineRenderer>();
                    rlr.sharedMaterial = boltMat;
                    rlr.useWorldSpace = false;
                    rlr.loop = true;
                    const int Segs = 28;
                    rlr.positionCount = Segs;
                    for (int s = 0; s < Segs; s++)
                    {
                        float ang = s / (float)Segs * Mathf.PI * 2f;
                        rlr.SetPosition(s, new Vector3(Mathf.Cos(ang) * 0.85f, 0f, Mathf.Sin(ang) * 0.85f));
                    }
                    rlr.startWidth = rlr.endWidth = 0.085f;
                    rlr.startColor = rlr.endColor = new Color(0.42f, 0.96f, 1f, 0.9f);
                    rlr.shadowCastingMode = ShadowCastingMode.Off;
                    rlr.receiveShadows = false;
                    machRings.Add(rgo.transform);
                }
            }

            var lgo = new GameObject("ThunderLight");
            lgo.transform.SetParent(transform, false);
            lgo.transform.position = Vector3.Lerp(a, b, 0.5f);
            flash = lgo.AddComponent<Light>();
            flash.type = LightType.Point;
            flash.color = new Color(0.35f, 0.92f, 1f);
            flash.range = 15f;
            flash.intensity = 7.5f;
            flash.shadows = LightShadows.None;
        }

        void AddBolt(Vector3 a, Vector3 b, float amp, float width, Color c0, Color c1)
        {
            var go = new GameObject("Bolt");
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = boltMat;
            lr.useWorldSpace = true;
            lr.positionCount = 14;
            lr.startWidth = width;
            lr.endWidth = width * 0.65f;
            lr.startColor = c0;
            lr.endColor = c1;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            var bolt = new Bolt { lr = lr, a = a, b = b, amp = amp };
            JitterBolt(bolt);
            bolts.Add(bolt);
        }

        static void JitterBolt(Bolt bolt)
        {
            int n = bolt.lr.positionCount;
            Vector3 diff = bolt.b - bolt.a;
            Vector3 fwd = diff.sqrMagnitude > 0.001f ? diff.normalized : Vector3.forward;
            Vector3 right = Vector3.Cross(fwd, Mathf.Abs(fwd.y) > 0.9f ? Vector3.forward : Vector3.up).normalized;
            Vector3 up = Vector3.Cross(right, fwd);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)(n - 1);
                float env = Mathf.Sin(t * Mathf.PI);
                Vector3 p = Vector3.Lerp(bolt.a, bolt.b, t)
                          + right * (Random.Range(-bolt.amp, bolt.amp) * env)
                          + up * (Random.Range(-bolt.amp, bolt.amp) * 0.7f * env);
                bolt.lr.SetPosition(i, p);
            }
        }

        void Update()
        {
            float dt = Time.deltaTime;
            life -= dt;
            if (life <= 0f) { Destroy(gameObject); return; }

            float fade = Mathf.Clamp01(life / total);
            jitterT -= dt;
            bool rejitter = jitterT <= 0f;
            if (rejitter) jitterT = 0.036f;

            for (int i = 0; i < bolts.Count; i++)
            {
                var bolt = bolts[i];
                if (rejitter) JitterBolt(bolt);
                var c0 = bolt.lr.startColor; c0.a = fade;
                var c1 = bolt.lr.endColor; c1.a = fade;
                bolt.lr.startColor = c0;
                bolt.lr.endColor = c1;
                bolt.lr.widthMultiplier = fade;
            }
            if (tunnel)
            {
                Vector3 s = tunnel.localScale;
                float r = 0.95f * fade;
                tunnel.localScale = new Vector3(r, s.y, r);
            }
            float expand = 1f + (1f - fade) * 1.45f;
            for (int i = 0; i < machRings.Count; i++)
            {
                var rt = machRings[i];
                if (!rt) continue;
                rt.localScale = Vector3.one * (expand * (0.85f + i * 0.14f));
                var rlr = rt.GetComponent<LineRenderer>();
                if (rlr)
                {
                    rlr.widthMultiplier = fade;
                    var rc = rlr.startColor; rc.a = fade * 0.85f;
                    rlr.startColor = rlr.endColor = rc;
                }
            }
            if (tunnelMat && tunnelMat.HasProperty("_Fade")) tunnelMat.SetFloat("_Fade", fade * fade);
            if (flash) flash.intensity = 7.5f * fade * fade;
        }
    }

    /// <summary>Glowing cyan-white humanoid hologram crackling with sparks left at the dash takeoff point.</summary>
    public class AfterimageGhost : MonoBehaviour
    {
        Material mat;
        float life = 0.9f, total = 0.9f;
        static Material sparkMat;

        public static void Spawn(Vector3 pos, Quaternion rot, float duration = 0.9f, float hueShift = 0f)
        {
            var go = new GameObject("DashAfterimage");
            go.transform.SetPositionAndRotation(pos, rot);
            var g = go.AddComponent<AfterimageGhost>();
            g.life = g.total = Mathf.Max(0.25f, duration);
            g.Build(hueShift);
        }

        void OnDestroy()
        {
            if (mat) Destroy(mat);
        }

        void Build(float hueShift)
        {
            if (!sparkMat) sparkMat = FX.MakeParticleMat("AfterimageSparkMat", FX.SoftCircle(16, 1f), true, Color.white, true);
            var sh = Shader.Find("FPS/HoloEnergy");
            mat = sh
                ? new Material(sh) { name = "AfterimageMat" }
                : FX.MakeParticleMat("AfterimageFallback", Texture2D.whiteTexture, false, new Color(0.28f, 0.9f, 1f, 0.6f), true);
            if (sh)
            {
                Color cA = Color.Lerp(new Color(0.28f, 2.0f, 2.55f, 1f), new Color(0.65f, 1.35f, 2.55f, 1f), hueShift);
                Color cB = Color.Lerp(new Color(1.25f, 2.25f, 2.65f, 1f), new Color(1.45f, 0.65f, 2.55f, 1f), hueShift);
                mat.SetColor("_ColorA", cA);
                mat.SetColor("_ColorB", cB);
                mat.SetFloat("_ScanFreq", 30f);
                mat.SetFloat("_FresnelPow", 1.3f);
            }

            AbilityProps.Part(PrimitiveType.Sphere, transform, new Vector3(0f, 1.62f, 0f), new Vector3(0.24f, 0.27f, 0.24f), mat, null, false);
            AbilityProps.Part(PrimitiveType.Capsule, transform, new Vector3(0f, 1.12f, 0f), new Vector3(0.38f, 0.34f, 0.22f), mat, new Vector3(14f, 0f, 0f), false);
            AbilityProps.Part(PrimitiveType.Capsule, transform, new Vector3(-0.29f, 1.12f, -0.08f), new Vector3(0.12f, 0.28f, 0.12f), mat, new Vector3(-28f, 0f, 12f), false);
            AbilityProps.Part(PrimitiveType.Capsule, transform, new Vector3(0.29f, 1.12f, -0.08f), new Vector3(0.12f, 0.28f, 0.12f), mat, new Vector3(-28f, 0f, -12f), false);
            AbilityProps.Part(PrimitiveType.Capsule, transform, new Vector3(-0.12f, 0.45f, -0.05f), new Vector3(0.14f, 0.38f, 0.14f), mat, new Vector3(-16f, 0f, 0f), false);
            AbilityProps.Part(PrimitiveType.Capsule, transform, new Vector3(0.12f, 0.45f, 0.12f), new Vector3(0.14f, 0.38f, 0.14f), mat, new Vector3(22f, 0f, 0f), false);

            var pgo = new GameObject("GhostSparks");
            pgo.transform.SetParent(transform, false);
            pgo.transform.localPosition = Vector3.up * 0.9f;
            var ps = pgo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.09f);
            main.maxParticles = 45;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.rateOverTime = 40f;
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Box; shape.scale = new Vector3(0.5f, 1.4f, 0.4f);
            var colMod = ps.colorOverLifetime; colMod.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.28f, 0.92f, 1f), 1f) },
                new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0f, 1f) });
            colMod.color = grad;
            var pr = pgo.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = sparkMat;
            pr.shadowCastingMode = ShadowCastingMode.Off;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            life -= dt;
            if (life <= 0f) { Destroy(gameObject); return; }
            float fade = Mathf.Clamp01(life / total);
            transform.position += Vector3.up * (0.48f * dt);
            if (mat && mat.HasProperty("_Fade")) mat.SetFloat("_Fade", fade);
        }
    }
}
