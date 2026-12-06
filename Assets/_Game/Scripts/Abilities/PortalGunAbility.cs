using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace FPS
{
    /// <summary>
    /// Fast glowing blue or orange energy bolt fired by the Portal Gun ability.
    /// Creates or repositions a linked oval PortalSurface on the hit wall, floor, or ceiling.
    /// </summary>
    public class PortalOrbProjectile : MonoBehaviour
    {
        Combatant owner;
        Vector3 flyDir;
        bool isOrange, visualOnly;
        float dist;
        Transform orb;
        readonly RaycastHit[] hits = new RaycastHit[12];

        static Material trailMat, shellMatBlue, shellMatOrange;

        public static PortalOrbProjectile Fire(Combatant owner, Vector3 origin, Vector3 dir, bool isOrange, bool visualOnly)
        {
            var go = new GameObject(isOrange ? "PortalOrb_Orange" : "PortalOrb_Blue");
            go.transform.position = origin;
            var p = go.AddComponent<PortalOrbProjectile>();
            p.owner = owner;
            p.flyDir = dir.normalized;
            p.isOrange = isOrange;
            p.visualOnly = visualOnly;
            p.Build();
            return p;
        }

        void Build()
        {
            if (!trailMat) trailMat = FX.MakeParticleMat("PortalOrbTrail", Texture2D.whiteTexture, false, Color.white, true);
            Color col = PortalSurface.ColorOf(isOrange);
            var mat = AbilityProps.Mat(col, 2.2f, 0.9f);
            orb = AbilityProps.Part(PrimitiveType.Sphere, transform, Vector3.zero, Vector3.one * 0.20f, mat, null, false);
            var holoSh = Shader.Find("FPS/HoloEnergy");
            if (holoSh)
            {
                ref Material shellMat = ref (isOrange ? ref shellMatOrange : ref shellMatBlue);
                if (!shellMat)
                {
                    shellMat = new Material(holoSh) { name = isOrange ? "PortalOrbShell_Orange" : "PortalOrbShell_Blue" };
                    shellMat.SetColor("_ColorA", new Color(col.r * 2.1f, col.g * 2.1f, col.b * 2.1f, 1f));
                    shellMat.SetColor("_ColorB", new Color(1.6f, 1.6f, 1.6f, 1f));
                    shellMat.SetFloat("_ScanFreq", 18f);
                }
                AbilityProps.Part(PrimitiveType.Sphere, orb, Vector3.zero, Vector3.one * 1.55f, shellMat, null, false);
            }

            var tr = gameObject.AddComponent<TrailRenderer>();
            tr.sharedMaterial = trailMat;
            tr.time = 0.22f;
            tr.startWidth = 0.22f;
            tr.endWidth = 0.02f;
            tr.shadowCastingMode = ShadowCastingMode.Off;
            tr.receiveShadows = false;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(col, 0.35f), new GradientColorKey(col, 1f) },
                new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0f, 1f) });
            tr.colorGradient = g;

            var lgo = new GameObject("OrbLight");
            lgo.transform.SetParent(transform, false);
            var l = lgo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = col;
            l.range = 4.5f;
            l.intensity = 2.6f;
            l.shadows = LightShadows.None;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            const float Speed = 58f;
            float step = Speed * dt;
            int n = Physics.RaycastNonAlloc(transform.position, flyDir, hits, step + 0.25f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

            RaycastHit best = default;
            float bestD = float.MaxValue;
            bool hitAny = false;
            Transform ownerTr = owner ? owner.transform : null;

            for (int i = 0; i < n; i++)
            {
                var h = hits[i];
                if (!h.collider || (ownerTr && h.collider.transform.IsChildOf(ownerTr))) continue;
                if (h.collider.GetComponentInParent<Combatant>()) continue;
                if (h.distance < bestD) { bestD = h.distance; best = h; hitAny = true; }
            }

            if (hitAny)
            {
                Vector3 upHint = new Vector3(flyDir.x, 0f, flyDir.z);
                upHint = upHint.sqrMagnitude > 0.01f ? upHint.normalized : Vector3.forward;
                PortalSurface.Place(owner, best.point + best.normal * 0.04f, best.normal, upHint, isOrange, visualOnly);
                Destroy(gameObject);
                return;
            }

            transform.position += flyDir * step;
            dist += step;
            if (orb) orb.Rotate(Vector3.forward, 720f * dt, Space.Self);
            if (dist >= 65f) Destroy(gameObject);
        }
    }

    /// <summary>
    /// Valve Portal-style linked oval gateway with live RenderTexture see-through camera view,
    /// momentum-preserving teleportation for players/bots/Rigidbodies, and bullet redirection.
    /// </summary>
    public class PortalSurface : MonoBehaviour
    {
        public static readonly List<PortalSurface> All = new List<PortalSurface>();
        static readonly Dictionary<int, float> warpCd = new Dictionary<int, float>();
        static readonly Collider[] sharedCols = new Collider[256];

        public const float PortalWidth = 1.45f;
        public const float PortalHeight = 2.35f;

        public Combatant Owner { get; private set; }
        public bool IsOrange { get; private set; }
        public PortalSurface Linked { get; private set; }

        static readonly RaycastHit[] portalSupportHits = new RaycastHit[8];
        bool visualOnly;
        float life, age, supportCheckT = 0.2f;
        Transform surfaceQuad;
        Material surfaceMat;
        Camera portalCam;
        RenderTexture portalRT;
        Light glow;
        ParticleSystem rimSparks;

        static Material sparkMat;

        public static Color ColorOf(bool orange)
            => orange ? new Color(1f, 0.48f, 0.08f) : new Color(0.12f, 0.65f, 1f);

        public static void ClearAll()
        {
            for (int i = All.Count - 1; i >= 0; i--)
                if (All[i]) Destroy(All[i].gameObject);
            All.Clear();
            warpCd.Clear();
        }

        public static void ClearOwner(Combatant owner)
        {
            for (int i = All.Count - 1; i >= 0; i--)
                if (All[i] && All[i].Owner == owner) Destroy(All[i].gameObject);
        }

        public static PortalSurface Place(Combatant owner, Vector3 pos, Vector3 normal, Vector3 upHint, bool isOrange, bool visualOnly)
        {
            // Replace existing portal of same color belonging to this owner
            PortalSurface partner = null;
            for (int i = All.Count - 1; i >= 0; i--)
            {
                var existing = All[i];
                if (!existing || existing.Owner != owner) continue;
                if (existing.IsOrange == isOrange) Destroy(existing.gameObject);
                else partner = existing;
            }

            Vector3 n = normal.sqrMagnitude > 0.01f ? normal.normalized : Vector3.forward;
            // On walls keep upright; on floors/ceilings align up with throw direction
            Vector3 up = Mathf.Abs(n.y) > 0.72f
                ? (upHint.sqrMagnitude > 0.01f ? upHint.normalized : Vector3.forward)
                : Vector3.up;
            // Keep wall portals slightly above floor so feet don't clip underground
            if (Mathf.Abs(n.y) < 0.55f && Physics.Raycast(pos, Vector3.down, out RaycastHit floor, 1.15f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                pos.y = Mathf.Max(pos.y, floor.point.y + 1.22f);

            var go = new GameObject(isOrange ? "Portal_Orange" : "Portal_Blue");
            go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(n, up));

            var ps = go.AddComponent<PortalSurface>();
            ps.Owner = owner;
            ps.IsOrange = isOrange;
            ps.visualOnly = visualOnly;
            ps.life = 35f;
            ps.BuildVisuals();

            if (partner)
            {
                ps.SetLinked(partner);
                partner.SetLinked(ps);
            }

            FX.Ensure().SparkBurst(pos + n * 0.1f, n, 18, 9f);
            Shockwave.Spawn(pos + n * 0.08f, 1.5f, ColorOf(isOrange));
            ProcAudio.PlayAt(Sfx.Warp, pos, 0.85f, isOrange ? 0.12f : -0.05f);
            return ps;
        }

        public static bool TryRedirectShot(Vector3 origin, Vector3 dir, float maxDist, out Vector3 hitPoint, out Vector3 outOrigin, out Vector3 outDir)
        {
            hitPoint = outOrigin = outDir = Vector3.zero;
            float bestT = maxDist;
            PortalSurface bestPortal = null;

            for (int i = 0; i < All.Count; i++)
            {
                var p = All[i];
                if (!p || !p.Linked) continue;
                float denom = Vector3.Dot(dir, p.transform.forward);
                if (denom >= -0.05f) continue; // only enter from front side
                float t = Vector3.Dot(p.transform.position - origin, p.transform.forward) / denom;
                if (t <= 0.02f || t >= bestT) continue;

                Vector3 hp = origin + dir * t;
                Vector3 local = p.transform.InverseTransformPoint(hp);
                float nx = local.x / (PortalWidth * 0.46f);
                float ny = local.y / (PortalHeight * 0.46f);
                if (nx * nx + ny * ny > 1f) continue;

                bestT = t;
                bestPortal = p;
                hitPoint = hp;
            }

            if (!bestPortal || !bestPortal.Linked) return false;

            var exit = bestPortal.Linked;
            Vector3 localHp = bestPortal.transform.InverseTransformPoint(hitPoint);
            Vector3 flippedHp = new Vector3(-localHp.x, localHp.y, 0.1f);
            outOrigin = exit.transform.TransformPoint(flippedHp);

            Vector3 localDir = bestPortal.transform.InverseTransformDirection(dir);
            Vector3 flippedDir = new Vector3(-localDir.x, localDir.y, -localDir.z).normalized;
            outDir = exit.transform.TransformDirection(flippedDir).normalized;

            FX.Ensure().SparkBurst(hitPoint, bestPortal.transform.forward, 6, 5f);
            FX.Ensure().SparkBurst(outOrigin, exit.transform.forward, 6, 5f);
            return true;
        }

        void OnEnable()
        {
            if (!All.Contains(this)) All.Add(this);
        }

        void OnDisable()
        {
            All.Remove(this);
        }

        void OnDestroy()
        {
            All.Remove(this);
            if (Linked && Linked.Linked == this) Linked.SetLinked(null);
            if (portalRT)
            {
                if (portalCam) portalCam.targetTexture = null;
                portalRT.Release();
                Destroy(portalRT);
                portalRT = null;
            }
            if (surfaceMat) Destroy(surfaceMat);
        }

        public void SetLinked(PortalSurface other)
        {
            Linked = other;
            if (surfaceMat)
            {
                surfaceMat.SetFloat("_Linked", other ? 1f : 0f);
                if (other && EnsurePortalRT())
                    surfaceMat.SetTexture("_PortalTex", portalRT);
            }
            if (!other && portalCam) portalCam.enabled = false;
        }

        bool EnsurePortalRT()
        {
            if (!portalCam)
            {
                var cgo = new GameObject("PortalCamera");
                cgo.transform.SetParent(transform, false);
                portalCam = cgo.AddComponent<Camera>();
                portalCam.enabled = false;
                portalCam.nearClipPlane = 0.08f;
                portalCam.farClipPlane = 140f;
                portalCam.depth = -12f;
                portalCam.allowHDR = true;
            }
            if (!portalRT)
            {
                float asp = Camera.main ? Mathf.Clamp(Camera.main.aspect, 0.8f, 2.5f) : 1.777f;
                portalRT = new RenderTexture(Mathf.RoundToInt(420f * asp), 420, 16, RenderTextureFormat.DefaultHDR);
                portalRT.name = "PortalRT_" + gameObject.GetInstanceID();
                portalRT.Create();
                portalCam.targetTexture = portalRT;
            }
            return portalRT != null;
        }

        void BuildVisuals()
        {
            if (!sparkMat) sparkMat = FX.MakeParticleMat("PortalSparkMat", FX.SoftCircle(32, 1.3f), true, Color.white, true);
            Color col = ColorOf(IsOrange);
            Color hdrRim = new Color(col.r * 2.25f, col.g * 2.25f, col.b * 2.25f, 1f);
            Color hdrCore = new Color(col.r * 1.15f, col.g * 1.15f, col.b * 1.15f, 1f);

            var sh = Shader.Find("FPS/PortalSurface");
            surfaceMat = sh
                ? new Material(sh) { name = "PortalSurfaceMat" }
                : FX.MakeParticleMat("PortalFallbackMat", Texture2D.whiteTexture, false, col, true);
            if (sh)
            {
                surfaceMat.SetColor("_RimColor", hdrRim);
                surfaceMat.SetColor("_CoreColor", hdrCore);
                surfaceMat.SetFloat("_Linked", 0f);
                surfaceMat.SetFloat("_Open", 1f);
            }

            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = "PortalQuad";
            Destroy(q.GetComponent<Collider>());
            q.transform.SetParent(transform, false);
            q.transform.localRotation = Quaternion.Euler(0f, 180f, 0f); // Quad front (-Z) faces outward (+transform.forward)
            q.transform.localScale = new Vector3(PortalWidth, PortalHeight, 1f);
            var r = q.GetComponent<Renderer>();
            r.sharedMaterial = surfaceMat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            surfaceQuad = q.transform;

            var lgo = new GameObject("PortalLight");
            lgo.transform.SetParent(transform, false);
            lgo.transform.localPosition = Vector3.forward * 0.45f;
            glow = lgo.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = col;
            glow.range = 6f;
            glow.intensity = 2.8f;
            glow.shadows = LightShadows.None;

            BuildRimParticles(col);
        }

        void BuildRimParticles(Color col)
        {
            var pgo = new GameObject("PortalSparks");
            pgo.transform.SetParent(transform, false);
            rimSparks = pgo.AddComponent<ParticleSystem>();

            var main = rimSparks.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.11f);
            main.maxParticles = 90;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;

            var em = rimSparks.emission;
            em.rateOverTime = 45f;

            var shape = rimSparks.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.5f;
            shape.radiusThickness = 0.08f;
            shape.scale = new Vector3(PortalWidth * 0.88f, PortalHeight * 0.88f, 1f);

            var colMod = rimSparks.colorOverLifetime;
            colMod.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(col, 0.5f), new GradientColorKey(col, 1f) },
                new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0f, 1f) });
            colMod.color = grad;

            var pr = pgo.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = sparkMat;
            pr.shadowCastingMode = ShadowCastingMode.Off;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            age += dt;
            life -= dt;
            float openT = Mathf.SmoothStep(0.05f, 1f, Mathf.Clamp01(age / 0.18f)) * Mathf.Clamp01(life / 0.35f);
            if (surfaceQuad) surfaceQuad.localScale = new Vector3(PortalWidth * openT, PortalHeight * openT, 1f);
            if (surfaceMat && surfaceMat.HasProperty("_Open")) surfaceMat.SetFloat("_Open", openT);
            if (glow) glow.intensity = (2.6f + Mathf.Sin(Time.time * 7f) * 0.45f) * openT;

            if (life <= 0f)
            {
                FX.Ensure().SparkBurst(transform.position + transform.forward * 0.1f, transform.forward, 10, 6f);
                Destroy(gameObject);
                return;
            }

            supportCheckT -= dt;
            if (supportCheckT <= 0f)
            {
                supportCheckT = 0.25f;
                if (!HasBackingSurface())
                {
                    FX.Ensure().SparkBurst(transform.position + transform.forward * 0.1f, transform.forward, 10, 6f);
                    Destroy(gameObject);
                    return;
                }
            }

            if (Linked && age > 0.15f)
                CheckCombatantTeleports();
        }

        bool HasBackingSurface()
        {
            int n = Physics.RaycastNonAlloc(transform.position + transform.forward * 0.12f, -transform.forward, portalSupportHits, 0.35f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = portalSupportHits[i].collider;
                if (!c || c.isTrigger || c.gameObject.layer == WorldDestruction.DebrisLayer) continue;
                if (c.GetComponent<WorldChunkTag>() || c.GetComponent<WalkThroughPropTag>()) continue;
                if (c.GetComponentInParent<Combatant>() || c.GetComponentInParent<CharacterController>()) continue;
                return true;
            }
            return false;
        }

        void FixedUpdate()
        {
            if (!Linked || age <= 0.15f) return;

            int n = Physics.OverlapSphereNonAlloc(transform.position, 1.35f, sharedCols, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float now = Time.time;
            for (int i = 0; i < n; i++)
            {
                var col = sharedCols[i];
                if (!col) continue;
                var rb = col.attachedRigidbody;
                if (!rb || rb.isKinematic || col.GetComponentInParent<Combatant>()) continue;
                int id = rb.gameObject.GetInstanceID();
                if (warpCd.TryGetValue(id, out float until) && now < until) continue;

                Vector3 local = transform.InverseTransformPoint(rb.worldCenterOfMass);
                if (Mathf.Abs(local.z) > 0.65f) continue;
                float nx = local.x / (PortalWidth * 0.48f);
                float ny = local.y / (PortalHeight * 0.48f);
                if (nx * nx + ny * ny > 1f) continue;

                warpCd[id] = now + 0.38f;
                Vector3 exitPos = Linked.transform.position + Linked.transform.forward * 0.9f;
                Vector3 inVel = rb.linearVelocity;
                Vector3 outVel = TransformVelThroughPortal(inVel, 5.5f);
                rb.position = exitPos;
                rb.linearVelocity = outVel;
                FX.Ensure().SparkBurst(transform.position, transform.forward, 8, 5f);
                FX.Ensure().SparkBurst(exitPos, Linked.transform.forward, 8, 5f);
                ProcAudio.PlayAt(Sfx.Warp, exitPos, 0.7f, 0.12f);
            }
        }

        void LateUpdate()
        {
            if (!Linked || !EnsurePortalRT())
            {
                if (portalCam) portalCam.enabled = false;
                return;
            }
            var mainCam = Camera.main;
            if (!mainCam || (mainCam.transform.position - transform.position).sqrMagnitude > 55f * 55f)
            {
                portalCam.enabled = false;
                return;
            }

            portalCam.enabled = true;
            portalCam.fieldOfView = mainCam.fieldOfView;
            portalCam.aspect = mainCam.aspect;
            portalCam.cullingMask = mainCam.cullingMask;
            portalCam.ResetProjectionMatrix();

            Matrix4x4 flip = Matrix4x4.Rotate(Quaternion.Euler(0f, 180f, 0f));
            Matrix4x4 virtualCamM = Linked.transform.localToWorldMatrix * flip * transform.worldToLocalMatrix * mainCam.transform.localToWorldMatrix;
            portalCam.transform.SetPositionAndRotation(virtualCamM.GetColumn(3), virtualCamM.rotation);

            if (Mathf.Abs(Vector3.Dot(portalCam.transform.forward, Linked.transform.forward)) > 0.08f)
            {
                Vector3 clipPos = Linked.transform.position + Linked.transform.forward * 0.04f;
                Vector3 cpos = portalCam.worldToCameraMatrix.MultiplyPoint(clipPos);
                Vector3 cnormal = portalCam.worldToCameraMatrix.MultiplyVector(Linked.transform.forward).normalized;
                Vector4 clipPlane = new Vector4(cnormal.x, cnormal.y, cnormal.z, -Vector3.Dot(cpos, cnormal));
                if (clipPlane.w < -0.02f)
                    portalCam.projectionMatrix = portalCam.CalculateObliqueMatrix(clipPlane);
            }
        }

        void CheckCombatantTeleports()
        {
            float now = Time.time;
            var all = Combatant.All;
            for (int i = 0; i < all.Count; i++)
            {
                var c = all[i];
                if (!c || !c.alive || c.remote) continue;
                if (MiniGames.Busy(c) || KnifeDuel.InDuel(c)) continue;
                if (c.abilities && c.abilities.Phasing) continue;

                int id = c.gameObject.GetInstanceID();
                if (warpCd.TryGetValue(id, out float until) && now < until) continue;

                Vector3 samplePos = Mathf.Abs(transform.forward.y) > 0.65f
                    ? c.transform.position + Vector3.up * 0.45f
                    : c.Chest;
                Vector3 local = transform.InverseTransformPoint(samplePos);
                if (local.z < -0.5f || local.z > 0.72f) continue;

                float nx = local.x / (PortalWidth * 0.54f);
                float ny = local.y / (PortalHeight * 0.54f);
                if (nx * nx + ny * ny > 1f) continue;

                warpCd[id] = now + 0.42f;
                TeleportCombatant(c);
            }
        }

        void TeleportCombatant(Combatant c)
        {
            Vector3 exitCenter = Linked.transform.position + Linked.transform.forward * 1.15f;
            Vector3 exitPos = exitCenter;
            if (Mathf.Abs(Linked.transform.forward.y) < 0.65f)
            {
                exitPos.y -= 0.95f;
                if (Physics.Raycast(exitPos + Vector3.up * 0.8f, Vector3.down, out RaycastHit floor, 1.4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    exitPos.y = Mathf.Max(exitPos.y, floor.point.y + 0.03f);
            }
            else if (Linked.transform.forward.y < -0.65f)
            {
                exitPos = Linked.transform.position + Linked.transform.forward * 1.95f;
            }
            else
            {
                exitPos = Linked.transform.position + Vector3.up * 0.25f;
            }

            if (c.isPlayer && PlayerHealth.Local)
            {
                var ph = PlayerHealth.Local;
                var motor = ph.motor;
                var pcam = ph.playerCam;
                Vector3 inVel = motor ? motor.Velocity : Vector3.zero;
                Vector3 outVel = TransformVelThroughPortal(inVel, 6.0f);

                if (motor)
                {
                    if (motor.IsPulled) motor.StopPull();
                    motor.Teleport(exitPos);
                    motor.AddImpulse(outVel);
                }
                else c.transform.position = exitPos;

                if (pcam && pcam.cam)
                {
                    Vector3 outFwd = TransformDirThroughPortal(pcam.cam.transform.forward);
                    if (outFwd.sqrMagnitude > 0.001f)
                    {
                        float newYaw = Mathf.Atan2(outFwd.x, outFwd.z) * Mathf.Rad2Deg;
                        float newPitch = -Mathf.Asin(Mathf.Clamp(outFwd.y, -0.96f, 0.96f)) * Mathf.Rad2Deg;
                        pcam.SetLook(newYaw, newPitch);
                    }
                    pcam.Shake(0.18f);
                }
            }
            else
            {
                var agent = c.GetComponent<NavMeshAgent>();
                if (agent && agent.enabled) agent.Warp(exitPos);
                else c.transform.position = exitPos;
                Vector3 outFwd = TransformDirThroughPortal(c.transform.forward);
                outFwd.y = 0f;
                if (outFwd.sqrMagnitude > 0.01f) c.transform.rotation = Quaternion.LookRotation(outFwd.normalized);
            }

            FX.Ensure().SparkBurst(transform.position + transform.forward * 0.2f, transform.forward, 14, 7f);
            FX.Ensure().SparkBurst(exitPos + Vector3.up * 0.9f, Linked.transform.forward, 16, 8f);
            ProcAudio.PlayAt(Sfx.Warp, transform.position, 0.7f, 0.1f);
            ProcAudio.PlayAt(Sfx.Warp, exitPos, 0.9f, 0.15f);
        }

        Vector3 TransformDirThroughPortal(Vector3 worldDir)
        {
            Vector3 local = transform.InverseTransformDirection(worldDir);
            Vector3 flipped = new Vector3(-local.x, local.y, -local.z);
            return Linked.transform.TransformDirection(flipped).normalized;
        }

        Vector3 TransformVelThroughPortal(Vector3 worldVel, float minForwardSpeed)
        {
            Vector3 local = transform.InverseTransformDirection(worldVel);
            Vector3 flipped = new Vector3(-local.x, local.y, -local.z);
            Vector3 outVel = Linked.transform.TransformDirection(flipped);
            float fwdComp = Vector3.Dot(outVel, Linked.transform.forward);
            if (fwdComp < minForwardSpeed) outVel += Linked.transform.forward * (minForwardSpeed - fwdComp);
            if (outVel.magnitude > 26f) outVel = outVel.normalized * 26f;
            return outVel;
        }
    }
}
