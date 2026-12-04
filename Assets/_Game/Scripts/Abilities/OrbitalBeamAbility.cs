using UnityEngine;
using UnityEngine.Rendering;

namespace FPS
{
    /// <summary>
    /// "Орбитальный луч": locks onto the aimed ground point with a sacred-geometry targeting mandala
    /// and 3 converging laser guide rays (1.1 s), opens a blazing sky aperture and drops 3 nested
    /// volumetric plasma columns wrapped in counter-rotating 3D energy helices, leaving a cooling
    /// molten volcanic crater on collapse.
    /// </summary>
    public class OrbitalBeamStrike : MonoBehaviour
    {
        Combatant caster;
        float radius, beamDuration, timer, dmgT, shockT;
        bool visualOnly;
        int phase; // 0 = lock-on mandala, 1 = active beam, 2 = cooling crater aftermath

        Transform outerCircle, hexMandala, designator;
        Transform outerBeam, midBeam, innerBeam, groundQuad, skyAperture, helixA, helixB;
        readonly LineRenderer[] guideRays = new LineRenderer[3];
        Material groundMat, skyMat, outerBeamMat, midBeamMat, innerBeamMat, holoMat;
        ParticleSystem sparkSystem, emberBurstSystem;
        Light glow;

        static Material lineMat;
        static readonly Collider[] sharedCols = new Collider[512];

        const float ChargeTime = 1.1f;
        const float CoolingTime = 1.3f;
        const float BeamHeight = 76f;

        public static Vector3 FindTargetPoint(Vector3 origin, Vector3 dir, Transform ignore)
        {
            if (Physics.Raycast(origin, dir, out RaycastHit hit, 48f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (!ignore || !hit.collider.transform.IsChildOf(ignore))
                {
                    Vector3 p = hit.point + hit.normal * 0.25f;
                    if (Physics.Raycast(p + Vector3.up * 0.8f, Vector3.down, out RaycastHit down, 12f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                        return down.point;
                    return hit.point;
                }
            }
            Vector3 far = origin + dir * 22f;
            if (Physics.Raycast(far + Vector3.up * 12f, Vector3.down, out RaycastHit floor, 40f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                return floor.point;
            return new Vector3(far.x, origin.y - 1f, far.z);
        }

        public static OrbitalBeamStrike Call(Combatant caster, Vector3 pos, float radius, float beamDuration, bool visualOnly)
        {
            var go = new GameObject("OrbitalBeamStrike");
            go.transform.position = pos + Vector3.up * 0.05f;
            var ob = go.AddComponent<OrbitalBeamStrike>();
            ob.caster = caster;
            ob.radius = Mathf.Max(3f, radius);
            ob.beamDuration = Mathf.Max(1.5f, beamDuration);
            ob.visualOnly = visualOnly;
            ob.BuildChargePhase();
            return ob;
        }

        void OnDestroy()
        {
            if (groundMat) Destroy(groundMat);
            if (skyMat) Destroy(skyMat);
            if (outerBeamMat) Destroy(outerBeamMat);
            if (midBeamMat) Destroy(midBeamMat);
            if (innerBeamMat) Destroy(innerBeamMat);
            if (holoMat) Destroy(holoMat);
        }

        void BuildChargePhase()
        {
            if (!lineMat) lineMat = FX.MakeParticleMat("OrbitalLineMat", FX.SoftCircle(32, 1.2f), true, Color.white, true);

            var groundShader = Shader.Find("FPS/OrbitalGround");
            groundMat = groundShader
                ? new Material(groundShader) { name = "OrbitalGroundMat" }
                : FX.MakeParticleMat("OrbitalGroundFallback", Texture2D.whiteTexture, false, new Color(1f, 0.6f, 0.15f, 0.65f), true);

            skyMat = groundShader
                ? new Material(groundShader) { name = "OrbitalSkyMat" }
                : groundMat;
            if (groundShader && skyMat != groundMat)
            {
                skyMat.SetColor("_CoreColor", new Color(5.5f, 4.8f, 3.2f, 1f));
                skyMat.SetColor("_RingColor", new Color(3.2f, 1.6f, 0.45f, 1f));
                skyMat.SetColor("_EmberColor", new Color(2.6f, 0.4f, 1.2f, 1f));
                skyMat.SetFloat("_Burn", 0.9f);
                skyMat.SetFloat("_Charge", 1f);
            }

            var holoShader = Shader.Find("FPS/HoloEnergy");
            holoMat = holoShader
                ? new Material(holoShader) { name = "OrbitalMandalaMat" }
                : AbilityProps.Mat(new Color(1f, 0.72f, 0.18f), 2.4f, 0.6f);
            if (holoShader)
            {
                holoMat.SetColor("_ColorA", new Color(3.2f, 1.55f, 0.25f, 1f));
                holoMat.SetColor("_ColorB", new Color(2.8f, 0.35f, 0.95f, 1f));
                holoMat.SetFloat("_ScanFreq", 8f);
            }

            outerCircle = MakePolyRing("OuterMandala", 56, radius, 0.14f, new Color(1f, 0.7f, 0.18f, 0.95f));
            hexMandala = MakePolyRing("HexMandala", 6, radius * 0.88f, 0.11f, new Color(1f, 0.92f, 0.5f, 0.95f));

            groundQuad = MakeDiscQuad("OrbitalGroundShaderQuad", Vector3.up * 0.04f, radius * 2.35f, groundMat);
            skyAperture = MakeDiscQuad("SkyAperture", Vector3.up * 62f, radius * 4.2f, skyMat);

            designator = AbilityProps.Part(PrimitiveType.Cylinder, transform, Vector3.up * (BeamHeight * 0.5f),
                new Vector3(0.11f, BeamHeight * 0.5f, 0.11f), holoMat, null, false);

            for (int i = 0; i < 3; i++)
            {
                var rgo = new GameObject("GuideRay_" + i);
                rgo.transform.SetParent(transform, false);
                var lr = rgo.AddComponent<LineRenderer>();
                lr.sharedMaterial = lineMat;
                lr.useWorldSpace = false;
                lr.positionCount = 2;
                lr.startWidth = 0.06f;
                lr.endWidth = 0.14f;
                lr.startColor = new Color(1f, 0.9f, 0.45f, 0.9f);
                lr.endColor = new Color(1f, 0.45f, 0.15f, 0.2f);
                lr.shadowCastingMode = ShadowCastingMode.Off;
                lr.receiveShadows = false;
                guideRays[i] = lr;
            }

            var lgo = new GameObject("OrbitalLight");
            lgo.transform.SetParent(transform, false);
            lgo.transform.localPosition = Vector3.up * 1.8f;
            glow = lgo.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = new Color(1f, 0.65f, 0.18f);
            glow.range = radius * 2.8f;
            glow.intensity = 2.8f;
            glow.shadows = LightShadows.None;

            BuildSparkSystem(false);
            ProcAudio.PlayAt(Sfx.Warp, transform.position, 0.9f, 0.2f);
            timer = ChargeTime;
        }

        Transform MakeDiscQuad(string name, Vector3 localPos, float diameter, Material mat)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = name;
            Destroy(q.GetComponent<Collider>());
            q.transform.SetParent(transform, false);
            q.transform.localPosition = localPos;
            q.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            q.transform.localScale = Vector3.one * diameter;
            var r = q.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return q.transform;
        }

        void IgniteBeam()
        {
            phase = 1;
            timer = beamDuration;
            dmgT = 0.05f;
            if (designator) { Destroy(designator.gameObject); designator = null; }
            for (int i = 0; i < guideRays.Length; i++)
                if (guideRays[i]) Destroy(guideRays[i].gameObject);
            if (sparkSystem) Destroy(sparkSystem.gameObject);

            var beamShader = Shader.Find("FPS/OrbitalBeam");
            if (beamShader)
            {
                outerBeamMat = new Material(beamShader) { name = "OrbitalCoronaMat" };
                outerBeamMat.SetColor("_CoreColor", new Color(2.8f, 1.4f, 0.45f, 1f));
                outerBeamMat.SetColor("_OuterColor", new Color(2.2f, 0.42f, 0.12f, 1f));
                outerBeamMat.SetColor("_AccentColor", new Color(2.4f, 0.22f, 0.95f, 1f));
                outerBeamMat.SetFloat("_ScrollSpeed", 7f);
                outerBeamMat.SetFloat("_Intensity", 0.95f);

                midBeamMat = new Material(beamShader) { name = "OrbitalMidMat" };
                midBeamMat.SetFloat("_ScrollSpeed", -11f);
                midBeamMat.SetFloat("_Intensity", 1.55f);

                innerBeamMat = new Material(beamShader) { name = "OrbitalInnerMat" };
                innerBeamMat.SetColor("_CoreColor", new Color(6f, 5.2f, 3.8f, 1f));
                innerBeamMat.SetColor("_OuterColor", new Color(4.2f, 2.4f, 0.7f, 1f));
                innerBeamMat.SetColor("_AccentColor", new Color(3.8f, 1.4f, 0.55f, 1f));
                innerBeamMat.SetFloat("_ScrollSpeed", 16f);
                innerBeamMat.SetFloat("_Intensity", 2.1f);
            }
            else
            {
                outerBeamMat = FX.MakeParticleMat("OrbitalFallback", Texture2D.whiteTexture, false, new Color(1f, 0.55f, 0.18f, 0.4f), true);
                midBeamMat = FX.MakeParticleMat("OrbitalMidFallback", Texture2D.whiteTexture, false, new Color(1f, 0.75f, 0.22f, 0.65f), true);
                innerBeamMat = FX.MakeParticleMat("OrbitalCoreFallback", Texture2D.whiteTexture, false, new Color(1f, 0.96f, 0.8f, 0.95f), true);
            }

            outerBeam = AbilityProps.Part(PrimitiveType.Cylinder, transform, Vector3.up * (BeamHeight * 0.5f),
                new Vector3(radius * 2.1f, BeamHeight * 0.5f, radius * 2.1f), outerBeamMat, null, false);
            midBeam = AbilityProps.Part(PrimitiveType.Cylinder, transform, Vector3.up * (BeamHeight * 0.5f),
                new Vector3(radius * 1.18f, BeamHeight * 0.5f, radius * 1.18f), midBeamMat, null, false);
            innerBeam = AbilityProps.Part(PrimitiveType.Cylinder, transform, Vector3.up * (BeamHeight * 0.5f),
                new Vector3(radius * 0.44f, BeamHeight * 0.5f, radius * 0.44f), innerBeamMat, null, false);

            helixA = MakeHelixRibbon("HelixA", radius * 0.98f, 1f, 0.16f, new Color(1f, 0.88f, 0.35f, 0.9f), new Color(1f, 0.38f, 0.12f, 0.85f));
            helixB = MakeHelixRibbon("HelixB", radius * 0.74f, -1.4f, 0.12f, new Color(1f, 0.32f, 0.85f, 0.85f), new Color(1f, 0.95f, 0.65f, 0.9f));

            BuildSparkSystem(true);
            BuildGroundEmberBurst();

            if (groundMat && groundMat.HasProperty("_Burn")) groundMat.SetFloat("_Burn", 1f);
            if (groundQuad) groundQuad.localScale = Vector3.one * (radius * 2.95f);

            glow.range = radius * 4f;
            glow.intensity = 11.5f;

            Shockwave.Spawn(transform.position + Vector3.up * 0.15f, radius * 1.65f, new Color(1f, 0.72f, 0.18f));
            FX.Ensure().SparkBurst(transform.position + Vector3.up * 0.4f, Vector3.up, 42, 16f);
            ProcAudio.PlayAt(Sfx.Explosion, transform.position, 1f, 0.08f);

            var local = PlayerHealth.Local;
            if (local && local.playerCam)
            {
                float dist = Vector3.Distance(local.transform.position, transform.position);
                if (dist < 26f) local.playerCam.Shake(Mathf.Lerp(0.72f, 0.1f, dist / 26f));
            }
        }

        Transform MakeHelixRibbon(string name, float r, float twistSign, float width, Color c0, Color c1)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = lineMat;
            lr.useWorldSpace = false;
            const int Pts = 56;
            lr.positionCount = Pts;
            for (int i = 0; i < Pts; i++)
            {
                float u = i / (float)(Pts - 1);
                float h = u * 64f;
                float a = u * Mathf.PI * 10f * twistSign;
                float rad = r * Mathf.Lerp(1.12f, 0.85f, u);
                lr.SetPosition(i, new Vector3(Mathf.Cos(a) * rad, h, Mathf.Sin(a) * rad));
            }
            lr.startWidth = width * 1.35f;
            lr.endWidth = width * 0.55f;
            lr.startColor = c0;
            lr.endColor = c1;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            return go.transform;
        }

        Transform MakePolyRing(string name, int sides, float r, float width, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = Vector3.up * 0.08f;

            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = lineMat;
            lr.useWorldSpace = false;
            lr.loop = true;
            lr.positionCount = sides;
            for (int i = 0; i < sides; i++)
            {
                float a = i / (float)sides * Mathf.PI * 2f;
                lr.SetPosition(i, new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r));
            }
            lr.startWidth = lr.endWidth = width;
            lr.startColor = lr.endColor = color;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            return go.transform;
        }

        void BuildSparkSystem(bool erupting)
        {
            var pgo = new GameObject(erupting ? "BeamEmbers" : "ChargeSparks");
            pgo.transform.SetParent(transform, false);
            sparkSystem = pgo.AddComponent<ParticleSystem>();

            var main = sparkSystem.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(erupting ? 0.85f : 0.65f, erupting ? 1.6f : 1.0f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(erupting ? 10f : 4f, erupting ? 22f : 8f);
            main.startSize = new ParticleSystem.MinMaxCurve(erupting ? 0.14f : 0.09f, erupting ? 0.3f : 0.16f);
            main.maxParticles = erupting ? 300 : 100;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;

            var em = sparkSystem.emission;
            em.rateOverTime = erupting ? 140f : 48f;

            var shape = sparkSystem.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = erupting ? radius * 0.85f : radius * 0.9f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var col = sparkSystem.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.96f, 0.7f), 0f), new GradientColorKey(new Color(1f, 0.45f, 0.12f), 0.55f), new GradientColorKey(new Color(0.95f, 0.18f, 0.55f), 1f) },
                new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.85f, 0.65f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;

            var pr = pgo.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = lineMat;
            pr.renderMode = ParticleSystemRenderMode.Stretch;
            pr.lengthScale = 3.6f;
            pr.shadowCastingMode = ShadowCastingMode.Off;
        }

        void BuildGroundEmberBurst()
        {
            var pgo = new GameObject("GroundSparks");
            pgo.transform.SetParent(transform, false);
            pgo.transform.localPosition = Vector3.up * 0.25f;
            emberBurstSystem = pgo.AddComponent<ParticleSystem>();

            var main = emberBurstSystem.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(6f, 15f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.18f);
            main.gravityModifier = 0.85f;
            main.maxParticles = 180;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;

            var em = emberBurstSystem.emission;
            em.rateOverTime = 85f;

            var shape = emberBurstSystem.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 65f;
            shape.radius = radius * 0.4f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var col = emberBurstSystem.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.58f, 0.12f), 0.5f), new GradientColorKey(new Color(0.85f, 0.15f, 0.05f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;

            var pr = pgo.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = lineMat;
            pr.renderMode = ParticleSystemRenderMode.Stretch;
            pr.lengthScale = 2.5f;
            pr.shadowCastingMode = ShadowCastingMode.Off;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (outerCircle) outerCircle.Rotate(Vector3.up, 45f * dt, Space.Self);
            if (hexMandala) hexMandala.Rotate(Vector3.up, -85f * dt, Space.Self);
            if (skyAperture) skyAperture.Rotate(Vector3.up, 30f * dt, Space.Self);

            timer -= dt;
            if (phase == 0)
            {
                float t = 1f - Mathf.Clamp01(timer / ChargeTime);
                if (groundMat && groundMat.HasProperty("_Charge")) groundMat.SetFloat("_Charge", t);
                if (designator) designator.localScale = new Vector3(Mathf.Lerp(0.06f, 0.34f, t), BeamHeight * 0.5f, Mathf.Lerp(0.06f, 0.34f, t));
                for (int i = 0; i < guideRays.Length; i++)
                {
                    var lr = guideRays[i];
                    if (!lr) continue;
                    float a = Time.time * 4.5f + i * (Mathf.PI * 2f / 3f);
                    float r = radius * Mathf.Lerp(1.0f, 0.12f, t);
                    lr.SetPosition(0, new Vector3(Mathf.Cos(a) * r, 0.15f, Mathf.Sin(a) * r));
                    lr.SetPosition(1, new Vector3(Mathf.Cos(a + 0.5f) * (r * 0.35f), 26f, Mathf.Sin(a + 0.5f) * (r * 0.35f)));
                }
                if (glow) glow.intensity = Mathf.Lerp(2.5f, 8f, t);
                if (timer <= 0f) IgniteBeam();
                return;
            }

            if (phase == 1)
            {
                float age = beamDuration - timer;
                float punch = Mathf.SmoothStep(0.2f, 1f, Mathf.Clamp01(age / 0.14f));
                float pulse = 1f + Mathf.Sin(Time.time * 26f) * 0.06f;
                if (outerBeam) outerBeam.localScale = new Vector3(radius * 2.1f * punch * pulse, BeamHeight * 0.5f, radius * 2.1f * punch * pulse);
                if (midBeam) midBeam.localScale = new Vector3(radius * 1.18f * punch * pulse, BeamHeight * 0.5f, radius * 1.18f * punch * pulse);
                if (innerBeam) innerBeam.localScale = new Vector3(radius * 0.44f * punch * pulse, BeamHeight * 0.5f, radius * 0.44f * punch * pulse);
                if (helixA) helixA.Rotate(Vector3.up, 320f * dt, Space.Self);
                if (helixB) helixB.Rotate(Vector3.up, -420f * dt, Space.Self);
                if (glow) glow.intensity = 10.5f + Mathf.Sin(Time.time * 34f) * 2.4f;

                shockT -= dt;
                if (shockT <= 0f)
                {
                    shockT = 0.42f;
                    Shockwave.Spawn(transform.position + Vector3.up * 0.12f, radius * 1.25f, new Color(1f, 0.65f, 0.18f));
                }

                if (!visualOnly) UpdateDamage(dt);

                if (timer <= 0f)
                {
                    phase = 2;
                    timer = CoolingTime;
                    if (sparkSystem) sparkSystem.Stop();
                    if (emberBurstSystem) emberBurstSystem.Stop();
                    if (helixA) Destroy(helixA.gameObject);
                    if (helixB) Destroy(helixB.gameObject);
                    Shockwave.Spawn(transform.position + Vector3.up * 0.2f, radius * 1.35f, new Color(1f, 0.9f, 0.4f));
                }
                return;
            }

            // Phase 2: beam pinches quickly in first 0.35s, then molten crater cools over 1.3s
            float coolFade = Mathf.Clamp01(timer / CoolingTime);
            float beamPinch = Mathf.Clamp01((timer - (CoolingTime - 0.35f)) / 0.35f);
            float pinchScale = Mathf.Max(0.02f, beamPinch * beamPinch);

            if (outerBeam) outerBeam.localScale = new Vector3(radius * 2.1f * pinchScale, BeamHeight * 0.5f, radius * 2.1f * pinchScale);
            if (midBeam) midBeam.localScale = new Vector3(radius * 1.18f * pinchScale, BeamHeight * 0.5f, radius * 1.18f * pinchScale);
            if (innerBeam) innerBeam.localScale = new Vector3(radius * 0.44f * pinchScale, BeamHeight * 0.5f, radius * 0.44f * pinchScale);
            if (beamPinch <= 0f)
            {
                if (outerBeam) { Destroy(outerBeam.gameObject); outerBeam = null; }
                if (midBeam) { Destroy(midBeam.gameObject); midBeam = null; }
                if (innerBeam) { Destroy(innerBeam.gameObject); innerBeam = null; }
            }

            if (outerBeamMat && outerBeamMat.HasProperty("_Fade")) outerBeamMat.SetFloat("_Fade", beamPinch);
            if (midBeamMat && midBeamMat.HasProperty("_Fade")) midBeamMat.SetFloat("_Fade", beamPinch);
            if (innerBeamMat && innerBeamMat.HasProperty("_Fade")) innerBeamMat.SetFloat("_Fade", beamPinch);
            if (skyMat && skyMat.HasProperty("_Fade")) skyMat.SetFloat("_Fade", coolFade);
            if (groundMat && groundMat.HasProperty("_Burn")) groundMat.SetFloat("_Burn", coolFade);
            if (groundMat && groundMat.HasProperty("_Fade")) groundMat.SetFloat("_Fade", coolFade);
            if (glow) glow.intensity = 9.5f * coolFade * coolFade;

            if (timer <= 0f) Destroy(gameObject);
        }

        void FixedUpdate()
        {
            if (phase != 1 || visualOnly) return;

            Vector3 center = transform.position;
            int n = Physics.OverlapSphereNonAlloc(center + Vector3.up * 2f, radius + 1.5f, sharedCols, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var col = sharedCols[i];
                if (!col) continue;
                var rb = col.attachedRigidbody;
                if (!rb || rb.isKinematic) continue;
                if (col.GetComponentInParent<Combatant>()) continue;

                Vector3 delta = rb.worldCenterOfMass - center;
                delta.y = 0f;
                Vector3 tangent = delta.sqrMagnitude > 0.02f ? Vector3.Cross(Vector3.up, delta.normalized) : Vector3.forward;
                Vector3 radial = delta.sqrMagnitude > 0.02f ? delta.normalized : Vector3.zero;
                rb.AddForce(Vector3.up * 34f + tangent * 18f + radial * 7f, ForceMode.Acceleration);
                rb.AddTorque(tangent * 8f, ForceMode.Acceleration);
            }
        }

        void UpdateDamage(float dt)
        {
            dmgT -= dt;
            if (dmgT > 0f) return;
            dmgT = 0.25f;

            Vector3 pos = transform.position;
            float r2 = radius * radius;
            foreach (var c in Combatant.All)
            {
                if (!c || !c.alive || c.remote) continue;
                if (caster && (c == caster || Teams.Friendly(caster, c))) continue;
                Vector3 p = c.Chest;
                if (p.y < pos.y - 1.5f || p.y > pos.y + 18f) continue;
                Vector3 d = p - pos;
                d.y = 0f;
                if (d.sqrMagnitude > r2) continue;

                var dmg = c.GetComponent<IDamageable>() ?? c.GetComponentInParent<IDamageable>();
                if (dmg == null) continue;
                var res = dmg.TakeDamage(new DamageInfo
                {
                    amount = 28f,
                    point = p,
                    normal = Vector3.up,
                    direction = Vector3.down,
                    attacker = caster,
                    weapon = AbilityDB.OrbitalBeamWeapon
                });
                if (res.applied && caster && caster.isPlayer)
                    HUD.Ensure().ShowHitmarker(res.killed, false);
            }

            float dr2 = (radius + 1f) * (radius + 1f);
            for (int i = Destructible.All.Count - 1; i >= 0; i--)
            {
                var dest = Destructible.All[i];
                if (!dest) continue;
                Vector3 d = dest.transform.position - pos;
                d.y = 0f;
                if (d.sqrMagnitude > dr2) continue;
                dest.TakeDamage(new DamageInfo
                {
                    amount = 45f,
                    point = dest.transform.position,
                    normal = Vector3.up,
                    direction = Vector3.down,
                    attacker = caster,
                    weapon = AbilityDB.OrbitalBeamWeapon
                });
            }
        }
    }
}
