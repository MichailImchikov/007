using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FPS
{
    /// <summary>
    /// "Батутная сфера": wobbling elastic force-sphere (FPS/BounceBubble) with smooth glowing orbital rings,
    /// rising energy particles, and holographic launch pad.
    /// Allies/caster get a high trampoline launch; enemies and loose grenades/objects bounce off like a pinball bumper.
    /// </summary>
    public class BounceZoneProp : MonoBehaviour
    {
        Combatant caster;
        float radius, life, total, wobble, impactFlash;
        bool visualOnly;
        Transform shell, ringA, ringB;
        readonly Transform[] liftRings = new Transform[3];
        readonly float[] liftPhase = new float[3];
        Material bubbleMat, padHoloMat;
        Light glow;
        readonly Dictionary<Combatant, float> cd = new Dictionary<Combatant, float>();
        readonly Dictionary<Rigidbody, float> rbCd = new Dictionary<Rigidbody, float>();
        static readonly Collider[] sharedCols = new Collider[256];
        static Material lineMat;

        public static BounceZoneProp Spawn(Combatant caster, Vector3 pos, float radius, float duration, bool visualOnly)
        {
            var go = new GameObject("BounceZone");
            go.transform.position = pos;
            var bz = go.AddComponent<BounceZoneProp>();
            bz.caster = caster;
            bz.radius = Mathf.Max(2f, radius);
            bz.life = bz.total = Mathf.Max(2f, duration);
            bz.visualOnly = visualOnly;
            bz.Build();
            return bz;
        }

        void OnDestroy()
        {
            if (bubbleMat) Destroy(bubbleMat);
            if (padHoloMat) Destroy(padHoloMat);
        }

        void Build()
        {
            if (!lineMat) lineMat = FX.MakeParticleMat("BounceLineMat", FX.SoftCircle(32, 1.2f), true, Color.white, true);
            var c = AbilityDB.Get(AbilityType.BounceZone).color;
            var lime = new Color(0.65f, 1f, 0.22f);

            var bShader = Shader.Find("FPS/BounceBubble");
            bubbleMat = bShader
                ? new Material(bShader) { name = "BounceBubbleMat" }
                : FX.MakeParticleMat("BounceBubbleFallback", Texture2D.whiteTexture, false, new Color(c.r, c.g, c.b, 0.22f), true);

            shell = AbilityProps.Part(PrimitiveType.Sphere, transform, new Vector3(0f, 0.5f, 0f), Vector3.one * (radius * 2f), bubbleMat, null, false);

            var holoSh = Shader.Find("FPS/HoloEnergy");
            padHoloMat = holoSh
                ? new Material(holoSh) { name = "BouncePadHoloMat" }
                : AbilityProps.Mat(c, 2.2f, 0.6f);
            if (holoSh)
            {
                padHoloMat.SetColor("_ColorA", new Color(2.4f, 1.65f, 0.25f, 1f));
                padHoloMat.SetColor("_ColorB", new Color(1.2f, 2.5f, 0.35f, 1f));
                padHoloMat.SetFloat("_ScanFreq", 12f);
            }

            AbilityProps.Part(PrimitiveType.Cylinder, transform, new Vector3(0f, 0.03f, 0f), new Vector3(radius * 1.35f, 0.025f, radius * 1.35f), padHoloMat, null, false);
            MakeRing("BaseGlowRing", Vector3.up * 0.06f, Vector3.zero, radius * 0.96f, 0.12f, new Color(c.r, c.g, c.b, 0.9f));

            ringA = MakeRing("OrbitalRingA", new Vector3(0f, 0.5f, 0f), new Vector3(32f, 0f, -18f), radius * 0.92f, 0.09f, new Color(c.r, c.g, c.b, 0.95f));
            ringB = MakeRing("OrbitalRingB", new Vector3(0f, 0.5f, 0f), new Vector3(-35f, 45f, 20f), radius * 0.78f, 0.075f, new Color(lime.r, lime.g, lime.b, 0.92f));

            // 3 rising trampoline launch rings telegraphing upward boost
            for (int i = 0; i < liftRings.Length; i++)
            {
                liftPhase[i] = i / (float)liftRings.Length;
                liftRings[i] = MakeRing("LiftRing_" + i, Vector3.up * 0.1f, Vector3.zero, radius * 0.72f, 0.065f,
                    Color.Lerp(c, lime, i * 0.4f));
            }

            BuildUpwardParticles(c, lime);

            var lgo = new GameObject("Glow");
            lgo.transform.SetParent(transform, false);
            lgo.transform.localPosition = new Vector3(0f, 1.2f, 0f);
            glow = lgo.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = c;
            glow.range = radius + 3.5f;
            glow.intensity = 3.2f;
            glow.shadows = LightShadows.None;

            Shockwave.Spawn(transform.position + Vector3.up * 0.1f, radius, c);
            ProcAudio.PlayAt(Sfx.Boing, transform.position + Vector3.up, 0.9f, 0.1f);
        }

        Transform MakeRing(string name, Vector3 pos, Vector3 euler, float r, float width, Color col)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(euler);
            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = lineMat;
            lr.useWorldSpace = false;
            lr.loop = true;
            const int Segs = 48;
            lr.positionCount = Segs;
            for (int i = 0; i < Segs; i++)
            {
                float a = i / (float)Segs * Mathf.PI * 2f;
                lr.SetPosition(i, new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r));
            }
            lr.startWidth = lr.endWidth = width;
            lr.startColor = lr.endColor = col;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            return go.transform;
        }

        void BuildUpwardParticles(Color c0, Color c1)
        {
            var pgo = new GameObject("BounceSparks");
            pgo.transform.SetParent(transform, false);
            pgo.transform.localPosition = Vector3.up * 0.25f;
            var ps = pgo.AddComponent<ParticleSystem>();

            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.3f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 4.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.12f);
            main.maxParticles = 90;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;

            var em = ps.emission;
            em.rateOverTime = 28f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = radius * 0.62f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(c0, 0f), new GradientColorKey(c1, 1f) },
                new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;

            var pr = pgo.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = lineMat;
            pr.renderMode = ParticleSystemRenderMode.Stretch;
            pr.lengthScale = 2.4f;
            pr.shadowCastingMode = ShadowCastingMode.Off;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            life -= dt;
            if (life <= 0f)
            {
                FX.Ensure().Puff(transform.position + Vector3.up, Vector3.up, 8, 1f, new Vector2(1f, 3f), new Vector2(0.5f, 1f), new Vector2(0.8f, 1.5f),
                    new Color(1f, 0.75f, 0.2f, 0.4f), new Color(0.7f, 1f, 0.2f, 0.3f));
                Destroy(gameObject);
                return;
            }

            wobble = Mathf.MoveTowards(wobble, 0f, dt * 3.5f);
            impactFlash = Mathf.MoveTowards(impactFlash, 0f, dt * 2.8f);
            float appear = Mathf.Clamp01((total - life) / 0.2f) * Mathf.Clamp01(life / 0.3f);
            float squash = 1f + Mathf.Sin(wobble * Mathf.PI * 5f) * wobble * 0.18f;
            if (shell) shell.localScale = new Vector3(radius * 2f * squash, radius * 2f / Mathf.Max(0.75f, squash), radius * 2f * squash) * appear;
            if (bubbleMat && bubbleMat.HasProperty("_Impact")) bubbleMat.SetFloat("_Impact", impactFlash);
            if (bubbleMat && bubbleMat.HasProperty("_Fade")) bubbleMat.SetFloat("_Fade", appear);
            if (padHoloMat && padHoloMat.HasProperty("_Fade")) padHoloMat.SetFloat("_Fade", appear);
            if (glow) glow.intensity = (3.2f + impactFlash * 3.5f) * appear;
            if (ringA) { ringA.Rotate(Vector3.up, 105f * dt); ringA.localScale = Vector3.one * appear; }
            if (ringB) { ringB.Rotate(Vector3.up, -135f * dt); ringB.localScale = Vector3.one * appear; }

            for (int i = 0; i < liftRings.Length; i++)
            {
                if (!liftRings[i]) continue;
                liftPhase[i] = (liftPhase[i] + dt * (0.72f + impactFlash * 0.9f)) % 1f;
                float t = liftPhase[i];
                liftRings[i].localPosition = Vector3.up * (0.08f + t * radius * 1.15f);
                float rScale = Mathf.Lerp(0.45f, 1.05f, Mathf.Sin(t * Mathf.PI)) * appear;
                liftRings[i].localScale = Vector3.one * rScale;
            }

            if (!visualOnly) CheckBounces();
        }

        void CheckBounces()
        {
            Vector3 center = transform.position + Vector3.up * 0.6f;
            float now = Time.time;
            var all = Combatant.All;
            for (int i = 0; i < all.Count; i++)
            {
                var c = all[i];
                if (!c || !c.alive || MiniGames.Busy(c) || KnifeDuel.InDuel(c)) continue;
                if (c.abilities && c.abilities.Phasing) continue;
                if (cd.TryGetValue(c, out float until) && now < until) continue;

                Vector3 d = c.Chest - center;
                if (d.magnitude > radius) continue;

                cd[c] = now + 0.55f;
                bool ally = !caster || !caster.IsEnemyOf(c);
                Vector3 impulse;
                if (ally)
                {
                    Vector3 fwd = c.transform.forward; fwd.y = 0f;
                    if (fwd.sqrMagnitude > 0.01f) fwd.Normalize();
                    impulse = fwd * 5.8f + Vector3.up * 14.5f;
                }
                else
                {
                    Vector3 flat = new Vector3(d.x, 0f, d.z);
                    flat = flat.sqrMagnitude > 0.01f ? flat.normalized : Vector3.forward;
                    impulse = flat * 15f + Vector3.up * 8.5f;
                    Shockwave.Spawn(transform.position + Vector3.up * 0.15f, radius * 0.9f, AbilityDB.Get(AbilityType.BounceZone).color);
                }

                TriggerWobble(c.Chest);
                if (c.remote && caster && caster.abilities)
                {
                    caster.abilities.SendBounceImpulse(c, impulse);
                }
                else if (c.abilities)
                {
                    c.abilities.ApplyBounceImpulse(impulse);
                }
            }

            // Pinball-reflect grenades and loose physics props
            int colCount = Physics.OverlapSphereNonAlloc(center, radius, sharedCols, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < colCount; i++)
            {
                var rb = sharedCols[i] ? sharedCols[i].attachedRigidbody : null;
                if (!rb || rb.isKinematic || rb.GetComponentInParent<Combatant>()) continue;
                if (rbCd.TryGetValue(rb, out float until) && now < until) continue;
                rbCd[rb] = now + 0.35f;
                Vector3 outDir = rb.position - center;
                outDir.y = 0f;
                outDir = outDir.sqrMagnitude > 0.01f ? outDir.normalized : Vector3.forward;
                rb.linearVelocity = outDir * 16f + Vector3.up * 9f;
                TriggerWobble(rb.position);
            }
        }

        void TriggerWobble(Vector3 hitPos)
        {
            wobble = 1f;
            impactFlash = 1f;
            FX.Ensure().SparkBurst(hitPos, Vector3.up, 14, 9f);
            ProcAudio.PlayAt(Sfx.Boing, hitPos, 1f, 0.12f);
        }
    }
}
