using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FPS
{
    /// <summary>
    /// "Хроно-купол": throws a glowing chrono-orb that expands into a dual-lattice hexagonal geodesic
    /// time-dilation dome with an illuminated floor clockwork dial (animated hands & hour ticks),
    /// 3 counter-rotating astrolabe rings, orbiting chrono-crystals, and suspended bullet-time tracers.
    /// </summary>
    public class TimeDomeProp : MonoBehaviour
    {
        public static readonly List<TimeDomeProp> Active = new List<TimeDomeProp>();

        struct SavedBody
        {
            public bool origGravity;
            public bool inside;
        }

        Combatant caster;
        Vector3 flyDir;
        float flyDist, duration, radius, life, healT;
        bool open, visualOnly, collapsed;

        Transform orb, domeSphere, ringA, ringB, ringC, clockMinute, clockHour, crystalOrbit;
        readonly Transform[] crystals = new Transform[4];
        Material domeInstanceMat, holoMat;
        ParticleSystem dustParticles;
        Light glow;

        readonly RaycastHit[] hits = new RaycastHit[12];
        static readonly Collider[] sharedCols = new Collider[512];
        readonly Dictionary<Rigidbody, SavedBody> bodies = new Dictionary<Rigidbody, SavedBody>();
        readonly List<Rigidbody> cleanupRbs = new List<Rigidbody>();

        static Material sharedLineMat;

        public static void ClearAll()
        {
            for (int i = Active.Count - 1; i >= 0; i--)
                if (Active[i]) Destroy(Active[i].gameObject);
            Active.Clear();
        }

        public static TimeDomeProp Launch(Combatant caster, Vector3 origin, Vector3 dir, float duration, float radius, bool visualOnly)
        {
            var go = new GameObject("TimeDome");
            go.transform.position = origin;
            var td = go.AddComponent<TimeDomeProp>();
            td.caster = caster;
            td.flyDir = dir.normalized;
            td.duration = Mathf.Max(2f, duration);
            td.radius = Mathf.Max(3f, radius);
            td.visualOnly = visualOnly;
            td.BuildOrb();
            return td;
        }

        public static TimeDomeProp SpawnOpen(Combatant caster, Vector3 pos, float duration, float radius, bool visualOnly)
        {
            var go = new GameObject("TimeDome");
            go.transform.position = pos;
            var td = go.AddComponent<TimeDomeProp>();
            td.caster = caster;
            td.duration = Mathf.Max(2f, duration);
            td.radius = Mathf.Max(3f, radius);
            td.visualOnly = visualOnly;
            td.BuildOrb();
            td.OpenDome(pos);
            return td;
        }

        public static float SampleTimeScale(Combatant c, out bool slowed, out bool hasted)
        {
            slowed = false;
            hasted = false;
            if (!c || !c.alive || Active.Count == 0) return 1f;
            Vector3 p = c.Chest;
            for (int i = 0; i < Active.Count; i++)
            {
                var d = Active[i];
                if (!d || !d.open || d.collapsed) continue;
                if ((p - d.transform.position).sqrMagnitude > d.radius * d.radius) continue;
                bool ally = d.caster && (d.caster == c || Teams.Friendly(d.caster, c));
                if (!ally) slowed = true;
                else hasted = true;
            }
            if (slowed) return 0.28f;
            if (hasted) return 1.28f;
            return 1f;
        }

        public static void TrySpawnFrozenTracer(Vector3 start, Vector3 end)
        {
            if (Active.Count == 0) return;
            Vector3 seg = end - start;
            float len = seg.magnitude;
            if (len < 0.1f) return;
            Vector3 dir = seg / len;

            for (int i = 0; i < Active.Count; i++)
            {
                var d = Active[i];
                if (!d || !d.open || d.collapsed) continue;
                if (!SegmentSphere(start, dir, len, d.transform.position, d.radius, out Vector3 a, out Vector3 b)) continue;
                FrozenTracerFX.Spawn(a, b);
                break;
            }
        }

        static bool SegmentSphere(Vector3 ro, Vector3 rd, float len, Vector3 center, float r, out Vector3 a, out Vector3 b)
        {
            a = b = Vector3.zero;
            Vector3 oc = ro - center;
            float bHalf = Vector3.Dot(oc, rd);
            float c = Vector3.Dot(oc, oc) - r * r;
            float disc = bHalf * bHalf - c;
            if (disc <= 0f) return false;
            float s = Mathf.Sqrt(disc);
            float t0 = Mathf.Clamp(-bHalf - s, 0f, len);
            float t1 = Mathf.Clamp(-bHalf + s, 0f, len);
            if (t1 - t0 < 0.35f) return false;
            a = ro + rd * t0;
            b = ro + rd * t1;
            return true;
        }

        void OnEnable()
        {
            if (!Active.Contains(this)) Active.Add(this);
        }

        void OnDisable()
        {
            Active.Remove(this);
        }

        void OnDestroy()
        {
            Active.Remove(this);
            ReleaseAllBodies();
            if (domeInstanceMat) Destroy(domeInstanceMat);
            if (holoMat) Destroy(holoMat);
        }

        void BuildOrb()
        {
            if (!sharedLineMat) sharedLineMat = FX.MakeParticleMat("TimeDomeLine", FX.SoftCircle(32, 1.2f), true, Color.white, true);

            var sh = Shader.Find("FPS/HoloEnergy");
            holoMat = sh ? new Material(sh) { name = "TimeDomeHolo" } : AbilityProps.Mat(new Color(0.25f, 0.85f, 1f), 2.4f, 0.8f);
            if (sh)
            {
                holoMat.SetColor("_ColorA", new Color(0.25f, 1.95f, 2.8f, 1f));
                holoMat.SetColor("_ColorB", new Color(2.8f, 2.0f, 0.5f, 1f));
                holoMat.SetFloat("_ScanFreq", 14f);
            }

            orb = AbilityProps.Part(PrimitiveType.Sphere, transform, Vector3.zero, Vector3.one * 0.38f, holoMat, null, false);

            var lgo = new GameObject("Glow");
            lgo.transform.SetParent(transform, false);
            glow = lgo.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = new Color(0.28f, 0.85f, 1f);
            glow.range = 6f;
            glow.intensity = 2.6f;
            glow.shadows = LightShadows.None;
        }

        void OpenDome(Vector3 pos)
        {
            open = true;
            life = duration;
            if (orb) { Destroy(orb.gameObject); orb = null; }

            if (Physics.Raycast(pos + Vector3.up * 1.2f, Vector3.down, out RaycastHit floor, 3.2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                pos.y = floor.point.y + 0.15f;
            transform.position = pos;

            var domeShader = Shader.Find("FPS/ChronoDome");
            domeInstanceMat = domeShader
                ? new Material(domeShader) { name = "TimeDomeShell" }
                : FX.MakeParticleMat("TimeDomeFallback", Texture2D.whiteTexture, false, new Color(0.2f, 0.8f, 1f, 0.18f), true);

            domeSphere = AbilityProps.Part(PrimitiveType.Sphere, transform, Vector3.zero, Vector3.one * 0.1f, domeInstanceMat, null, false);

            // Ground clockwork dial: outer boundary ring, inner dial ring, 12 golden hour ticks, and clock hands
            MakeRing("FloorRingOuter", Vector3.up * 0.08f, Vector3.zero, radius * 0.98f, 0.16f, new Color(0.3f, 0.92f, 1f, 0.9f));
            MakeRing("FloorRingDial", Vector3.up * 0.08f, Vector3.zero, radius * 0.72f, 0.08f, new Color(1f, 0.82f, 0.3f, 0.75f));

            var dialRoot = AbilityProps.Root("ClockDial", transform);
            dialRoot.localPosition = Vector3.up * 0.08f;
            for (int i = 0; i < 12; i++)
            {
                float a = i / 12f * Mathf.PI * 2f;
                bool cardinal = i % 3 == 0;
                float r = radius * 0.85f;
                AbilityProps.Part(PrimitiveType.Cube, dialRoot, new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r),
                    new Vector3(cardinal ? 0.55f : 0.28f, 0.03f, cardinal ? 0.1f : 0.055f),
                    holoMat, new Vector3(0f, -a * Mathf.Rad2Deg, 0f), false);
            }

            clockMinute = MakeClockHand("ClockMinute", radius * 0.68f, 0.09f, new Color(1f, 0.86f, 0.35f, 0.92f));
            clockHour = MakeClockHand("ClockHour", radius * 0.44f, 0.13f, new Color(0.32f, 0.95f, 1f, 0.95f));

            // Glowing central clockwork hub
            AbilityProps.Part(PrimitiveType.Cylinder, transform, Vector3.up * 0.08f, new Vector3(0.55f, 0.04f, 0.55f), holoMat, null, false);

            // 3 tilted counter-rotating astrolabe rings inside dome
            ringA = MakeRing("AstrolabeA", Vector3.up * (radius * 0.38f), new Vector3(24f, 0f, -18f), radius * 0.64f, 0.09f, new Color(1f, 0.84f, 0.34f, 0.95f));
            ringB = MakeRing("AstrolabeB", Vector3.up * (radius * 0.38f), new Vector3(-28f, 45f, 22f), radius * 0.50f, 0.07f, new Color(0.35f, 0.95f, 1f, 0.9f));
            ringC = MakeRing("AstrolabeC", Vector3.up * (radius * 0.38f), new Vector3(62f, 15f, -30f), radius * 0.36f, 0.06f, new Color(1f, 0.9f, 0.55f, 0.88f));

            // 4 orbiting diamond chrono-crystals around dome equator
            crystalOrbit = AbilityProps.Root("CrystalOrbit", transform);
            crystalOrbit.localPosition = Vector3.up * 1.45f;
            var goldCoreMat = AbilityProps.Mat(new Color(1f, 0.84f, 0.32f), 1.8f, 0.85f);
            for (int i = 0; i < 4; i++)
            {
                float a = i / 4f * Mathf.PI * 2f;
                var cRoot = AbilityProps.Root("ChronoCrystal_" + i, crystalOrbit);
                cRoot.localPosition = new Vector3(Mathf.Cos(a) * radius * 0.88f, 0f, Mathf.Sin(a) * radius * 0.88f);
                AbilityProps.Part(PrimitiveType.Cube, cRoot, Vector3.zero, new Vector3(0.18f, 0.42f, 0.18f), holoMat, new Vector3(45f, a * Mathf.Rad2Deg, 45f), false);
                AbilityProps.Part(PrimitiveType.Cube, cRoot, Vector3.zero, new Vector3(0.10f, 0.24f, 0.10f), goldCoreMat, new Vector3(-45f, a * Mathf.Rad2Deg + 45f, 45f), false);
                crystals[i] = cRoot;
            }

            BuildDustParticles();

            glow.color = new Color(0.3f, 0.88f, 1f);
            glow.range = radius + 4.5f;
            glow.intensity = 4.6f;

            Shockwave.Spawn(pos + Vector3.up * 0.2f, radius, new Color(0.3f, 0.88f, 1f));
            FX.Ensure().SparkBurst(pos + Vector3.up * 0.5f, Vector3.up, 26, 9f);
            ProcAudio.PlayAt(Sfx.Warp, pos, 0.95f, 0.12f);
        }

        Transform MakeClockHand(string name, float length, float width, Color col)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = Vector3.up * 0.1f;
            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = sharedLineMat;
            lr.useWorldSpace = false;
            lr.positionCount = 2;
            lr.SetPosition(0, Vector3.zero);
            lr.SetPosition(1, new Vector3(0f, 0f, length));
            lr.startWidth = width;
            lr.endWidth = width * 0.35f;
            lr.startColor = col;
            lr.endColor = new Color(col.r, col.g, col.b, col.a * 0.45f);
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            return go.transform;
        }

        Transform MakeRing(string name, Vector3 localPos, Vector3 euler, float r, float width, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(euler);

            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = sharedLineMat;
            lr.useWorldSpace = false;
            lr.loop = true;
            const int Segs = 56;
            lr.positionCount = Segs;
            for (int i = 0; i < Segs; i++)
            {
                float a = i / (float)Segs * Mathf.PI * 2f;
                lr.SetPosition(i, new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r));
            }
            lr.startWidth = lr.endWidth = width;
            lr.startColor = lr.endColor = color;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            return go.transform;
        }

        void BuildDustParticles()
        {
            var pgo = new GameObject("ChronoDust");
            pgo.transform.SetParent(transform, false);
            pgo.transform.localPosition = Vector3.up * (radius * 0.35f);
            dustParticles = pgo.AddComponent<ParticleSystem>();

            var main = dustParticles.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.4f, 3.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.15f);
            main.maxParticles = 180;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;

            var em = dustParticles.emission;
            em.rateOverTime = 48f;

            var shape = dustParticles.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = radius * 0.85f;

            var col = dustParticles.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(new Color(0.35f, 0.92f, 1f), 0f), new GradientColorKey(new Color(1f, 0.84f, 0.35f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.88f, 0.25f), new GradientAlphaKey(0.88f, 0.75f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;

            var pr = pgo.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = sharedLineMat;
            pr.shadowCastingMode = ShadowCastingMode.Off;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (!open)
            {
                UpdateFlight(dt);
                return;
            }

            life -= dt;
            float age = duration - life;
            float grow = Mathf.SmoothStep(0.08f, 1f, Mathf.Clamp01(age / 0.35f));
            float fade = Mathf.Clamp01(life / 0.45f);
            float pulse = 1f + Mathf.Sin(Time.time * 2.8f) * 0.015f;

            if (domeSphere) domeSphere.localScale = Vector3.one * (radius * 2f * grow * pulse);
            if (domeInstanceMat && domeInstanceMat.HasProperty("_Fade")) domeInstanceMat.SetFloat("_Fade", grow * fade);
            if (holoMat && holoMat.HasProperty("_Fade")) holoMat.SetFloat("_Fade", fade);
            if (ringA) ringA.Rotate(Vector3.up, 24f * dt, Space.Self);
            if (ringB) ringB.Rotate(Vector3.up, -36f * dt, Space.Self);
            if (ringC) ringC.Rotate(Vector3.up, 52f * dt, Space.Self);
            if (clockMinute) clockMinute.Rotate(Vector3.up, 38f * dt, Space.Self);
            if (clockHour) clockHour.Rotate(Vector3.up, 11f * dt, Space.Self);
            if (crystalOrbit)
            {
                crystalOrbit.Rotate(Vector3.up, -18f * dt, Space.Self);
                for (int i = 0; i < crystals.Length; i++)
                {
                    if (!crystals[i]) continue;
                    var lp = crystals[i].localPosition;
                    lp.y = Mathf.Sin(Time.time * 3.2f + i * 1.57f) * 0.28f;
                    crystals[i].localPosition = lp;
                    crystals[i].Rotate(Vector3.up, 110f * dt, Space.Self);
                }
            }
            if (glow) glow.intensity = (4.2f + Mathf.Sin(Time.time * 4f) * 0.6f) * fade;

            UpdateCasterHeal(dt);

            if (life <= 0f)
            {
                collapsed = true;
                ReleaseAllBodies();
                FX.Ensure().SparkBurst(transform.position + Vector3.up * 0.8f, Vector3.up, 22, 8f);
                Destroy(gameObject);
            }
        }

        void FixedUpdate()
        {
            if (!open || collapsed) return;

            foreach (var key in bodies.Keys) cleanupRbs.Add(key);
            for (int i = 0; i < cleanupRbs.Count; i++)
            {
                var rb = cleanupRbs[i];
                if (!rb) { bodies.Remove(rb); continue; }
                var st = bodies[rb];
                st.inside = false;
                bodies[rb] = st;
            }
            cleanupRbs.Clear();

            int count = Physics.OverlapSphereNonAlloc(transform.position, radius, sharedCols, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float dt = Time.fixedDeltaTime;
            for (int i = 0; i < count; i++)
            {
                var col = sharedCols[i];
                if (!col) continue;
                var rb = col.attachedRigidbody;
                if (!rb || rb.isKinematic) continue;
                if (col.GetComponentInParent<Combatant>()) continue;

                if (!bodies.TryGetValue(rb, out var st))
                    st = new SavedBody { origGravity = rb.useGravity, inside = true };
                else
                    st.inside = true;
                bodies[rb] = st;

                rb.useGravity = false;
                float damp = Mathf.Exp(-14f * dt);
                rb.linearVelocity = Vector3.Lerp(new Vector3(0f, 0.16f, 0f), rb.linearVelocity * 0.25f, damp);
                rb.angularVelocity *= damp;
            }

            foreach (var kv in bodies)
                if (!kv.Value.inside || !kv.Key) cleanupRbs.Add(kv.Key);

            for (int i = 0; i < cleanupRbs.Count; i++)
            {
                var rb = cleanupRbs[i];
                if (rb && bodies.TryGetValue(rb, out var st)) rb.useGravity = st.origGravity;
                bodies.Remove(rb);
            }
            cleanupRbs.Clear();
        }

        void ReleaseAllBodies()
        {
            foreach (var kv in bodies)
                if (kv.Key) kv.Key.useGravity = kv.Value.origGravity;
            bodies.Clear();
            cleanupRbs.Clear();
        }

        void UpdateCasterHeal(float dt)
        {
            healT -= dt;
            if (healT > 0f) return;
            healT = 0.5f;
            float r2 = radius * radius;
            foreach (var c in Combatant.All)
            {
                if (!c || !c.alive || c.remote) continue;
                bool ally = caster && (c == caster || Teams.Friendly(caster, c));
                if (!ally) continue;
                if ((c.Chest - transform.position).sqrMagnitude > r2) continue;
                var ph = c.GetComponent<PlayerHealth>();
                if (ph) ph.Heal(2f);
                else
                {
                    var bot = c.GetComponent<CombatBot>();
                    if (bot) bot.Heal(2f);
                }
            }
        }

        void UpdateFlight(float dt)
        {
            const float Speed = 26f;
            float step = Speed * dt;
            Vector3 p = transform.position;
            int n = Physics.RaycastNonAlloc(p, flyDir, hits, step + 0.35f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            Transform ignore = caster ? caster.transform : null;
            float best = float.MaxValue;
            RaycastHit bestHit = default;
            bool hitAny = false;
            for (int i = 0; i < n; i++)
            {
                var h = hits[i];
                if (!h.collider || (ignore && h.collider.transform.IsChildOf(ignore))) continue;
                if (h.distance < best) { best = h.distance; bestHit = h; hitAny = true; }
            }

            if (hitAny)
            {
                OpenDome(bestHit.point + bestHit.normal * 0.4f);
                return;
            }

            transform.position = p + flyDir * step;
            flyDist += step;
            if (orb) orb.Rotate(new Vector3(120f, 180f, 60f) * dt, Space.Self);
            if (flyDist >= 16f) OpenDome(transform.position);
        }
    }

    /// <summary>Luminous golden-cyan bullet tracer suspended in slow-motion inside a TimeDome.</summary>
    public class FrozenTracerFX : MonoBehaviour
    {
        LineRenderer lr;
        Transform headTip;
        Vector3 headVel;
        float life, total = 1.65f;
        static Material mat;

        public static void Spawn(Vector3 a, Vector3 b)
        {
            if (!mat) mat = FX.MakeParticleMat("FrozenTracerMat", FX.SoftCircle(16, 1f), true, Color.white, true);
            var go = new GameObject("FrozenTracer");
            var fx = go.AddComponent<FrozenTracerFX>();
            fx.Init(a, b);
        }

        void Init(Vector3 a, Vector3 b)
        {
            life = total;
            lr = gameObject.AddComponent<LineRenderer>();
            lr.sharedMaterial = mat;
            lr.useWorldSpace = true;
            lr.positionCount = 2;
            lr.SetPosition(0, a);
            lr.SetPosition(1, b);
            lr.startWidth = 0.035f;
            lr.endWidth = 0.095f;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            ApplyColors(1f);

            headTip = AbilityProps.Part(PrimitiveType.Sphere, transform, b, Vector3.one * 0.11f,
                AbilityProps.Mat(new Color(1f, 0.88f, 0.4f), 2.8f, 0.9f), null, false);
            headVel = (b - a).normalized * 0.48f;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            life -= dt;
            if (life <= 0f) { Destroy(gameObject); return; }
            float alpha = Mathf.Clamp01(life / 0.5f);
            ApplyColors(alpha);
            if (headTip)
            {
                headTip.position += headVel * dt;
                lr.SetPosition(1, headTip.position);
                headTip.localScale = Vector3.one * (0.11f * alpha);
            }
        }

        void ApplyColors(float a)
        {
            lr.startColor = new Color(0.28f, 0.94f, 1f, 0.32f * a);
            lr.endColor = new Color(1f, 0.86f, 0.4f, 0.98f * a);
        }
    }
}
