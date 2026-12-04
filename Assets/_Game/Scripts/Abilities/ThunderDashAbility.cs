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
            AfterimageGhost.Spawn(start, facing);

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
                    tunnelMat.SetColor("_ColorA", new Color(0.35f, 2.4f, 3.2f, 1f));
                    tunnelMat.SetColor("_ColorB", new Color(1.8f, 2.8f, 3.5f, 1f));
                    tunnelMat.SetFloat("_ScanFreq", 8f);
                }
                tunnel = AbilityProps.Part(PrimitiveType.Cylinder, transform, Vector3.Lerp(a, b, 0.5f), new Vector3(0.95f, len * 0.5f, 0.95f), tunnelMat, null, false);
                tunnel.up = diff / len;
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

        public static void Spawn(Vector3 pos, Quaternion rot)
        {
            var go = new GameObject("DashAfterimage");
            go.transform.SetPositionAndRotation(pos, rot);
            var g = go.AddComponent<AfterimageGhost>();
            g.Build();
        }

        void OnDestroy()
        {
            if (mat) Destroy(mat);
        }

        void Build()
        {
            if (!sparkMat) sparkMat = FX.MakeParticleMat("AfterimageSparkMat", FX.SoftCircle(16, 1f), true, Color.white, true);
            var sh = Shader.Find("FPS/HoloEnergy");
            mat = sh
                ? new Material(sh) { name = "AfterimageMat" }
                : FX.MakeParticleMat("AfterimageFallback", Texture2D.whiteTexture, false, new Color(0.28f, 0.9f, 1f, 0.6f), true);
            if (sh)
            {
                mat.SetColor("_ColorA", new Color(0.35f, 2.8f, 3.5f, 1f));
                mat.SetColor("_ColorB", new Color(1.8f, 3.1f, 3.8f, 1f));
                mat.SetFloat("_ScanFreq", 30f);
                mat.SetFloat("_FresnelPow", 1.2f);
            }

            AbilityProps.Part(PrimitiveType.Sphere, transform, new Vector3(0f, 1.62f, 0f), new Vector3(0.24f, 0.27f, 0.24f), mat, null, false);
            AbilityProps.Part(PrimitiveType.Cube, transform, new Vector3(0f, 1.12f, 0f), new Vector3(0.42f, 0.62f, 0.22f), mat, new Vector3(14f, 0f, 0f), false);
            AbilityProps.Part(PrimitiveType.Cube, transform, new Vector3(-0.29f, 1.12f, -0.08f), new Vector3(0.13f, 0.52f, 0.13f), mat, new Vector3(-28f, 0f, 12f), false);
            AbilityProps.Part(PrimitiveType.Cube, transform, new Vector3(0.29f, 1.12f, -0.08f), new Vector3(0.13f, 0.52f, 0.13f), mat, new Vector3(-28f, 0f, -12f), false);
            AbilityProps.Part(PrimitiveType.Cube, transform, new Vector3(-0.12f, 0.45f, -0.05f), new Vector3(0.15f, 0.72f, 0.15f), mat, new Vector3(-16f, 0f, 0f), false);
            AbilityProps.Part(PrimitiveType.Cube, transform, new Vector3(0.12f, 0.45f, 0.12f), new Vector3(0.15f, 0.72f, 0.15f), mat, new Vector3(22f, 0f, 0f), false);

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
