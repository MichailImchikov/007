using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FPS
{
    /// <summary>
    /// "Чёрная дыра": Interstellar-style black hole with event-horizon core shader, dual swirling accretion disks,
    /// camera-facing gravitational lensing Einstein halo, and inward vortex particle stream.
    /// Physically lifts and orbits nearby Rigidbodies (crates, barrels, grenades, debris), crushes Destructible cover,
    /// rips material shards off nearby surfaces, and pulls enemies into the vortex before blasting everything outward.
    /// </summary>
    public class BlackHoleVortex : MonoBehaviour
    {
        Combatant caster;
        Vector3 flyDir;
        float flyDist, duration, radius, life, tickT, fxT, netT, crushT, ripT;
        bool open, visualOnly, collapsed;

        Transform core, flightDisk, primaryDisk, secondaryDisk, lensHalo, polarJets;
        ParticleSystem vortexParticles;
        Light glow;

        const float CoreTouchRadius = 1.15f;

        readonly RaycastHit[] hits = new RaycastHit[12];
        static readonly Collider[] sharedCols = new Collider[512];
        readonly HashSet<CombatBot> pulledBots = new HashSet<CombatBot>();
        readonly Dictionary<Rigidbody, bool> grabbedBodies = new Dictionary<Rigidbody, bool>();
        readonly List<Rigidbody> rbCleanup = new List<Rigidbody>();
        readonly List<GameObject> rippedShards = new List<GameObject>();
        readonly List<Combatant> combatantBuf = new List<Combatant>();
        readonly List<Destructible> destBuf = new List<Destructible>();

        static Material coreMat, diskPrimaryMat, diskSecondaryMat, haloMat, vortexParticleMat;

        public static BlackHoleVortex Launch(Combatant caster, Vector3 origin, Vector3 dir, float duration, float radius, bool visualOnly)
        {
            var go = new GameObject("BlackHoleVortex");
            go.transform.position = origin;
            var bh = go.AddComponent<BlackHoleVortex>();
            bh.caster = caster;
            bh.flyDir = dir.normalized;
            bh.duration = Mathf.Max(1.5f, duration);
            bh.radius = Mathf.Max(4f, radius);
            bh.visualOnly = visualOnly;
            bh.BuildFlight();
            return bh;
        }

        public static BlackHoleVortex SpawnOpen(Combatant caster, Vector3 pos, float duration, float radius, bool visualOnly)
        {
            var go = new GameObject("BlackHoleVortex");
            go.transform.position = pos;
            var bh = go.AddComponent<BlackHoleVortex>();
            bh.caster = caster;
            bh.duration = Mathf.Max(1.5f, duration);
            bh.radius = Mathf.Max(4f, radius);
            bh.visualOnly = visualOnly;
            bh.BuildFlight();
            bh.OpenSingularity(pos);
            return bh;
        }

        static void EnsureMaterials()
        {
            if (!coreMat)
            {
                var sh = Shader.Find("FPS/BlackHoleCore");
                coreMat = sh ? new Material(sh) { name = "BH_Core" } : AbilityProps.Mat(new Color(0.01f, 0.01f, 0.02f), 0f, 0.1f);
            }
            if (!diskPrimaryMat)
            {
                var sh = Shader.Find("FPS/BlackHoleDisk");
                if (sh)
                {
                    diskPrimaryMat = new Material(sh) { name = "BH_DiskPrimary" };
                    diskPrimaryMat.SetColor("_InnerColor", new Color(2.35f, 1.5f, 0.45f, 1f));
                    diskPrimaryMat.SetColor("_MidColor", new Color(1.55f, 0.32f, 0.78f, 1f));
                    diskPrimaryMat.SetColor("_OuterColor", new Color(0.42f, 0.12f, 1.18f, 1f));
                    diskPrimaryMat.SetColor("_DarkColor", new Color(0.04f, 0.01f, 0.06f, 1f));
                    diskPrimaryMat.SetFloat("_InnerR", 0.22f);
                    diskPrimaryMat.SetFloat("_SwirlSpeed", 4.4f);
                    diskPrimaryMat.SetFloat("_ArmCount", 3f);
                    diskPrimaryMat.SetFloat("_Intensity", 1.18f);
                }
                else diskPrimaryMat = FX.MakeParticleMat("BH_DiskFallback", FX.SoftCircle(64, 1.4f), true, new Color(0.75f, 0.3f, 1f), true);
            }
            if (!diskSecondaryMat)
            {
                var sh = Shader.Find("FPS/BlackHoleDisk");
                if (sh)
                {
                    diskSecondaryMat = new Material(sh) { name = "BH_DiskSecondary" };
                    diskSecondaryMat.SetColor("_InnerColor", new Color(2.0f, 1.15f, 0.38f, 1f));
                    diskSecondaryMat.SetColor("_MidColor", new Color(1.15f, 0.26f, 0.95f, 1f));
                    diskSecondaryMat.SetColor("_OuterColor", new Color(0.32f, 0.09f, 0.92f, 1f));
                    diskSecondaryMat.SetColor("_DarkColor", new Color(0.03f, 0.01f, 0.05f, 1f));
                    diskSecondaryMat.SetFloat("_InnerR", 0.26f);
                    diskSecondaryMat.SetFloat("_SwirlSpeed", -3.2f);
                    diskSecondaryMat.SetFloat("_ArmCount", 4f);
                    diskSecondaryMat.SetFloat("_Intensity", 0.92f);
                }
                else diskSecondaryMat = diskPrimaryMat;
            }
            if (!haloMat)
            {
                var sh = Shader.Find("FPS/BlackHoleDisk");
                if (sh)
                {
                    haloMat = new Material(sh) { name = "BH_EinsteinHalo" };
                    haloMat.SetColor("_InnerColor", new Color(2.4f, 1.6f, 0.65f, 1f));
                    haloMat.SetColor("_MidColor", new Color(1.1f, 0.36f, 1.25f, 1f));
                    haloMat.SetColor("_OuterColor", new Color(0.32f, 0.1f, 0.95f, 1f));
                    haloMat.SetColor("_DarkColor", new Color(0.02f, 0.01f, 0.04f, 1f));
                    haloMat.SetFloat("_InnerR", 0.34f);
                    haloMat.SetFloat("_SwirlSpeed", 2.4f);
                    haloMat.SetFloat("_ArmCount", 2f);
                    haloMat.SetFloat("_Intensity", 0.95f);
                }
                else haloMat = diskPrimaryMat;
            }
            if (!vortexParticleMat)
                vortexParticleMat = FX.MakeParticleMat("BH_VortexParticle", FX.SoftCircle(32, 1.3f), true, Color.white, true);
        }

        void BuildFlight()
        {
            EnsureMaterials();
            core = AbilityProps.Part(PrimitiveType.Sphere, transform, Vector3.zero, Vector3.one * 0.42f, coreMat, null, false);
            flightDisk = MakeDiskQuad("FlightDisk", new Vector3(22f, 0f, -15f), 1.35f, diskPrimaryMat);

            var lgo = new GameObject("Glow");
            lgo.transform.SetParent(transform, false);
            glow = lgo.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = new Color(0.72f, 0.35f, 1f);
            glow.range = 6.5f;
            glow.intensity = 2.8f;
            glow.shadows = LightShadows.None;
        }

        void OpenSingularity(Vector3 pos)
        {
            open = true;
            life = duration;
            transform.position = pos;
            if (flightDisk) { Destroy(flightDisk.gameObject); flightDisk = null; }

            primaryDisk = MakeDiskQuad("PrimaryDisk", new Vector3(18f, 0f, -14f), 6.2f, diskPrimaryMat);
            secondaryDisk = MakeDiskQuad("SecondaryDisk", new Vector3(-16f, 35f, 14f), 4.6f, diskSecondaryMat);
            BuildPolarJets();

            var haloGo = GameObject.CreatePrimitive(PrimitiveType.Quad);
            haloGo.name = "EinsteinHalo";
            Destroy(haloGo.GetComponent<Collider>());
            haloGo.transform.SetParent(transform, false);
            haloGo.transform.localScale = Vector3.one * 3.35f;
            var hr = haloGo.GetComponent<Renderer>();
            hr.sharedMaterial = haloMat;
            hr.shadowCastingMode = ShadowCastingMode.Off;
            hr.receiveShadows = false;
            lensHalo = haloGo.transform;

            BuildVortexParticles();

            glow.range = radius + 4.5f;
            glow.intensity = 5.5f;

            Shockwave.Spawn(pos, radius * 0.7f, new Color(0.65f, 0.25f, 1f));
            FX.Ensure().SparkBurst(pos, Vector3.up, 24, 10f);
            ProcAudio.PlayAt(Sfx.Warp, pos, 1f, -0.18f);
        }

        Transform MakeDiskQuad(string name, Vector3 eulerTilt, float size, Material mat)
        {
            var pivot = AbilityProps.Root(name, transform);
            pivot.localRotation = Quaternion.Euler(eulerTilt);

            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(q.GetComponent<Collider>());
            q.transform.SetParent(pivot, false);
            q.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            q.transform.localScale = Vector3.one * size;
            var r = q.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return pivot;
        }

        void BuildPolarJets()
        {
            polarJets = AbilityProps.Root("PolarJets", transform);
            polarJets.localRotation = Quaternion.Euler(18f, 0f, -14f);
            for (int dir = -1; dir <= 1; dir += 2)
            {
                var jgo = new GameObject(dir > 0 ? "PolarJetTop" : "PolarJetBot");
                jgo.transform.SetParent(polarJets, false);
                var lr = jgo.AddComponent<LineRenderer>();
                lr.sharedMaterial = vortexParticleMat;
                lr.useWorldSpace = false;
                lr.positionCount = 2;
                lr.SetPosition(0, Vector3.up * (dir * 0.55f));
                lr.SetPosition(1, Vector3.up * (dir * 4.4f));
                lr.startWidth = 0.24f;
                lr.endWidth = 0.02f;
                lr.startColor = new Color(1f, 0.78f, 0.38f, 0.72f);
                lr.endColor = new Color(0.55f, 0.2f, 1f, 0f);
                lr.shadowCastingMode = ShadowCastingMode.Off;
                lr.receiveShadows = false;
            }
        }

        void BuildVortexParticles()
        {
            var pgo = new GameObject("VortexParticles");
            pgo.transform.SetParent(transform, false);
            vortexParticles = pgo.AddComponent<ParticleSystem>();

            var main = vortexParticles.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.45f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.18f);
            main.maxParticles = 240;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;

            var em = vortexParticles.emission;
            em.rateOverTime = 95f;

            var shape = vortexParticles.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = Mathf.Min(6.5f, radius * 0.7f);
            shape.radiusThickness = 0.45f;

            var vol = vortexParticles.velocityOverLifetime;
            vol.enabled = true;
            vol.space = ParticleSystemSimulationSpace.Local;
            vol.radial = new ParticleSystem.MinMaxCurve(-6.5f);
            vol.orbitalY = new ParticleSystem.MinMaxCurve(4.2f);
            vol.orbitalX = new ParticleSystem.MinMaxCurve(0.9f);

            var col = vortexParticles.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.55f, 0.25f, 1f), 0f),
                    new GradientColorKey(new Color(1f, 0.5f, 0.85f), 0.55f),
                    new GradientColorKey(new Color(1f, 0.9f, 0.55f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.9f, 0.2f),
                    new GradientAlphaKey(0.95f, 0.85f),
                    new GradientAlphaKey(0f, 1f)
                });
            col.color = grad;

            var pr = pgo.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = vortexParticleMat;
            pr.renderMode = ParticleSystemRenderMode.Stretch;
            pr.lengthScale = 2.6f;
            pr.velocityScale = 0.28f;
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
            UpdateVisuals(dt);
            if (!visualOnly)
            {
                UpdatePullAndDamage(dt);
                UpdateWorldInteraction(dt);
            }
            if (life <= 0f) Collapse();
        }

        void LateUpdate()
        {
            if (!open || !lensHalo) return;
            var cam = Camera.main;
            if (cam) lensHalo.rotation = Quaternion.LookRotation(lensHalo.position - cam.transform.position);
        }

        void UpdateFlight(float dt)
        {
            const float Speed = 24f;
            float step = Speed * dt;
            Vector3 p = transform.position;
            int n = Physics.RaycastNonAlloc(p, flyDir, hits, step + 0.35f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            RaycastHit bestHit = default;
            float best = float.MaxValue;
            bool hitAny = false;
            Transform casterTr = caster ? caster.transform : null;
            for (int i = 0; i < n; i++)
            {
                var h = hits[i];
                if (!h.collider || (casterTr && h.collider.transform.IsChildOf(casterTr))) continue;
                if (h.distance < best) { best = h.distance; bestHit = h; hitAny = true; }
            }

            if (hitAny)
            {
                Vector3 openPos = bestHit.point + bestHit.normal * 1.35f;
                if (Physics.Raycast(openPos + Vector3.up * 0.5f, Vector3.down, out RaycastHit floor, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    openPos.y = Mathf.Max(openPos.y, floor.point.y + 1.45f);
                OpenSingularity(openPos);
                return;
            }

            transform.position = p + flyDir * step;
            flyDist += step;
            if (flightDisk) flightDisk.Rotate(Vector3.up, 340f * dt, Space.Self);
            fxT -= dt;
            if (fxT <= 0f)
            {
                fxT = 0.05f;
                FX.Ensure().Puff(transform.position, -flyDir, 1, 0.3f, new Vector2(0.4f, 1.2f), new Vector2(0.3f, 0.6f), new Vector2(0.5f, 0.8f),
                    new Color(0.55f, 0.2f, 1f, 0.55f), new Color(0.15f, 0.05f, 0.35f, 0.45f));
            }
            if (flyDist >= 22f) OpenSingularity(transform.position);
        }

        void UpdateVisuals(float dt)
        {
            float age = duration - life;
            float openIn = Mathf.SmoothStep(0.08f, 1f, Mathf.Clamp01(age / 0.22f));
            // Implosion pinch in the final 0.25s before collapse
            float closeOut = life < 0.25f ? Mathf.Pow(Mathf.Clamp01(life / 0.25f), 1.6f) : 1f;
            float scale = openIn * closeOut;
            float pulse = 1f + Mathf.Sin(Time.time * 10f) * 0.045f;
            if (core) core.localScale = Vector3.one * (1.12f * scale * pulse);
            if (primaryDisk)
            {
                primaryDisk.Rotate(Vector3.up, 82f * dt, Space.Self);
                primaryDisk.localScale = Vector3.one * scale;
            }
            if (secondaryDisk)
            {
                secondaryDisk.Rotate(Vector3.up, -118f * dt, Space.Self);
                secondaryDisk.localScale = Vector3.one * scale;
            }
            if (polarJets)
            {
                polarJets.Rotate(Vector3.up, 65f * dt, Space.Self);
                polarJets.localScale = new Vector3(scale, scale * (0.92f + Mathf.Sin(Time.time * 14f) * 0.12f), scale);
            }
            if (lensHalo) lensHalo.localScale = Vector3.one * (3.55f * scale * (1f + Mathf.Sin(Time.time * 7f) * 0.035f));
            if (glow) glow.intensity = (4.8f + Mathf.Sin(Time.time * 13f) * 0.85f) * scale;

            fxT -= dt;
            if (fxT <= 0f)
            {
                fxT = 0.16f;
                Vector3 rnd = Random.onUnitSphere * Random.Range(2.4f, radius * 0.65f);
                Vector3 sp = transform.position + new Vector3(rnd.x, Mathf.Abs(rnd.y) * 0.45f, rnd.z);
                FX.Ensure().SparkBurst(sp, (transform.position - sp).normalized, 2, 7.5f);
            }
        }

        static float DistancePointToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            if (lenSq < 1e-5f) return Vector3.Distance(p, a);
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / lenSq);
            return Vector3.Distance(p, a + ab * t);
        }

        static bool HasCombatantInParent(Transform t)
        {
            while (t)
            {
                if (t.TryGetComponent<Combatant>(out _)) return true;
                t = t.parent;
            }
            return false;
        }

        void UpdatePullAndDamage(float dt)
        {
            Vector3 center = transform.position;
            bool doDamage = false;
            tickT -= dt;
            if (tickT <= 0f) { tickT = 0.35f; doDamage = true; }
            bool doNet = false;
            netT -= dt;
            if (netT <= 0f) { netT = 0.15f; doNet = true; }

            combatantBuf.Clear();
            foreach (var item in Combatant.All) combatantBuf.Add(item);
            for (int i = 0; i < combatantBuf.Count; i++)
            {
                var c = combatantBuf[i];
                if (!c || !c.alive || c == caster || (caster && !caster.IsEnemyOf(c))) continue;
                if (MiniGames.Busy(c) || KnifeDuel.InDuel(c)) continue;
                if (c.abilities && c.abilities.Phasing) continue;

                Vector3 toCore = center - c.Chest;
                float dist = toCore.magnitude;
                if (dist > radius || dist < 0.01f) continue;

                float falloff = 1f - dist / radius;
                Vector3 radial = toCore / dist;
                Vector3 tangent = Vector3.Cross(Vector3.up, radial).normalized;
                Vector3 pullDir = (radial * 1.45f + tangent * 0.32f).normalized;

                if (c.isPlayer && c.abilities && c.abilities.Motor)
                {
                    var m = c.abilities.Motor;
                    if (m.IsPulled) m.StopPull();
                    float str = Mathf.Lerp(13f, 28f, falloff);
                    m.AddImpulse(pullDir * (str * dt));
                    if (c.TryGetComponent<PlayerCamera>(out var pcam)) pcam.Shake(0.16f * falloff);
                }
                else if (c.remote && doNet && caster && caster.abilities)
                {
                    Vector3 imp = pullDir * (Mathf.Lerp(11f, 24f, falloff) * 0.15f);
                    caster.abilities.SendBlackHolePull(c, imp);
                }
                else
                {
                    c.TryGetComponent<CombatBot>(out var cb);
                    c.TryGetComponent<TrainingBot>(out var tb);
                    if (cb || tb)
                    {
                        float pullSpeed = Mathf.Lerp(6f, 13.5f, falloff);
                        Vector3 step = pullDir * (pullSpeed * dt);
                        Vector3 next = c.transform.position + step;
                        if (dist < 1.35f) next = Vector3.Lerp(c.transform.position, center - Vector3.up * 0.75f, 5.5f * dt);
                        if (!Physics.Linecast(c.Chest, next + Vector3.up * 0.9f, out RaycastHit block, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                            || block.collider.transform.IsChildOf(c.transform))
                        {
                            c.transform.position = next;
                        }
                        else
                        {
                            Vector3 liftNext = c.transform.position + new Vector3(step.x, Mathf.Max(step.y, 1.8f * dt), step.z);
                            if (!Physics.Linecast(c.Chest + Vector3.up * 0.25f, liftNext + Vector3.up * 0.9f, out RaycastHit liftBlock, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                                || liftBlock.collider.transform.IsChildOf(c.transform))
                            {
                                c.transform.position = liftNext;
                            }
                        }
                        if (cb && !pulledBots.Contains(cb))
                        {
                            pulledBots.Add(cb);
                            cb.Stun(0.55f);
                        }
                        else if (cb && doDamage) cb.Stun(0.55f);
                        else if (tb && doDamage) tb.Stun(0.55f);
                    }
                }

                // Damage is applied ONLY when the combatant physically touches the black hole core
                Vector3 feet = c.transform.position + Vector3.up * 0.2f;
                float touchDist = DistancePointToSegment(center, feet, c.Head);
                if (doDamage && touchDist <= CoreTouchRadius && !PinheadMode.Active)
                {
                    if (c.TryGetComponent<IDamageable>(out var d))
                    {
                        var res = d.TakeDamage(new DamageInfo
                        {
                            amount = 10f,
                            point = c.Chest,
                            normal = -radial,
                            direction = radial,
                            attacker = caster,
                            weapon = AbilityDB.BlackHoleWeapon
                        });
                        if (res.applied)
                        {
                            FX.Ensure().SparkBurst(c.Chest, -radial, 6, 7f);
                            if (caster && caster.isPlayer && HUD.Instance)
                            {
                                HUD.Instance.ShowHitmarker(res.killed, false);
                                HUD.Instance.RegisterHit(res.killed);
                            }
                        }
                    }
                }
            }
        }

        /// <summary>Crushes nearby Destructible cover, lifts & orbits all Rigidbodies, and rips shards off walls/floors.</summary>
        void UpdateWorldInteraction(float dt)
        {
            Vector3 center = transform.position;

            // 1. Crush destructible cover & world props -> turns them into pullable flying debris
            crushT -= dt;
            if (crushT <= 0f)
            {
                crushT = 0.22f;
                destBuf.Clear();
                foreach (var item in Destructible.All) destBuf.Add(item);
                for (int i = 0; i < destBuf.Count; i++)
                {
                    var d = destBuf[i];
                    if (!d || d.Broken) continue;
                    Vector3 dp = d.transform.position;
                    float dist = Vector3.Distance(dp, center);
                    if (dist > radius * 1.1f) continue;
                    float mult = Mathf.Lerp(0.75f, 1.8f, 1f - Mathf.Clamp01(dist / (radius * 1.1f)));
                    Vector3 dir = (center - dp).normalized;
                    d.TakeDamage(new DamageInfo
                    {
                        amount = 65f * mult,
                        point = dp,
                        normal = -dir,
                        direction = dir,
                        attacker = caster,
                        weapon = AbilityDB.BlackHoleWeapon
                    });
                }
                WorldDestruction.OnExplosion(center, radius * 1.05f, 110f, -8f, caster, AbilityDB.BlackHoleWeapon);
            }

            // 2. Lift and pull ALL nearby Rigidbodies (including debris/shards on Ignore Raycast layer)
            float physRad = radius * 1.35f;
            int colCount = Physics.OverlapSphereNonAlloc(center, physRad, sharedCols, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < colCount; i++)
            {
                var col = sharedCols[i];
                var rb = col ? col.attachedRigidbody : null;
                if (!rb || rb.isKinematic) continue;
                if (HasCombatantInParent(rb.transform)) continue;

                if (!grabbedBodies.ContainsKey(rb))
                {
                    grabbedBodies[rb] = rb.useGravity;
                    rb.useGravity = false;
                }
                rb.WakeUp();

                Vector3 to = center - rb.position;
                float d = to.magnitude;
                Vector3 radial = d > 0.05f ? to / d : Vector3.up;
                Vector3 flatRad = new Vector3(radial.x, 0f, radial.z);
                Vector3 flatDir = flatRad.sqrMagnitude > 0.001f ? flatRad.normalized : Vector3.forward;
                Vector3 tangent = Vector3.Cross(Vector3.up, flatDir);

                float falloff = 1f - Mathf.Clamp01(d / physRad);
                float targetOrbitR = 1.05f;
                float radialSpeed = d > targetOrbitR ? Mathf.Lerp(9f, 19f, falloff) : -2.2f;
                float swirlSpeed = Mathf.Lerp(6.5f, 14f, falloff);
                float verticalHold = Mathf.Clamp((center.y + Mathf.Sin(Time.time * 3.5f + rb.GetInstanceID()) * 0.4f - rb.position.y) * 6f, -8f, 10f);

                Vector3 targetVel = flatDir * radialSpeed + tangent * swirlSpeed + Vector3.up * verticalHold;
                rb.linearVelocity = Vector3.Lerp(rb.linearVelocity, targetVel, Mathf.Clamp01(dt * 8.5f));
                rb.AddTorque(new Vector3(1.5f, 2.3f, 1.1f) * (14f * dt), ForceMode.VelocityChange);
            }

            // Clean up any grabbed Rigidbodies that drifted too far or were destroyed
            rbCleanup.Clear();
            foreach (var kv in grabbedBodies)
            {
                if (!kv.Key || Vector3.Distance(kv.Key.position, center) > physRad * 1.35f)
                    rbCleanup.Add(kv.Key);
            }
            for (int i = 0; i < rbCleanup.Count; i++)
            {
                var rb = rbCleanup[i];
                if (rb && grabbedBodies.TryGetValue(rb, out bool grav)) rb.useGravity = grav;
                grabbedBodies.Remove(rb);
            }

            // 3. Rip physical shards off nearby floors & walls to visibly feed the vortex
            ripT -= dt;
            if (ripT <= 0f)
            {
                ripT = 0.22f;
                rippedShards.RemoveAll(s => !s);
                if (rippedShards.Count < 14) SpawnSurfaceShard(center);
            }
        }

        void SpawnSurfaceShard(Vector3 center)
        {
            Vector3 probeDir = Random.value < 0.5f ? Vector3.down : new Vector3(Random.Range(-1f, 1f), Random.Range(-0.4f, 0.35f), Random.Range(-1f, 1f)).normalized;
            Vector3 origin = center + new Vector3(Random.Range(-3.5f, 3.5f), 0.3f, Random.Range(-3.5f, 3.5f));
            if (!Physics.Raycast(origin, probeDir, out RaycastHit h, radius * 0.85f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return;
            if (h.collider.GetComponentInParent<Combatant>()) return;

            Color col = new Color(0.45f, 0.44f, 0.46f);
            var rend = h.collider.GetComponent<Renderer>();
            if (rend && rend.sharedMaterial && rend.sharedMaterial.HasProperty("_BaseColor"))
                col = rend.sharedMaterial.GetColor("_BaseColor");

            var shard = GameObject.CreatePrimitive(PrimitiveType.Cube);
            shard.name = "BH_RippedShard";
            shard.transform.position = h.point + h.normal * 0.18f;
            shard.transform.rotation = Random.rotation;
            float sx = Random.Range(0.14f, 0.34f);
            shard.transform.localScale = new Vector3(sx, sx * Random.Range(0.5f, 1.3f), sx * Random.Range(0.6f, 1.4f));
            shard.GetComponent<Renderer>().sharedMaterial = AbilityProps.Mat(col, 0f, 0.3f);

            var colComp = shard.GetComponent<Collider>();
            if (PlayerHealth.Local && PlayerHealth.Local.motor && colComp)
                Physics.IgnoreCollision(colComp, PlayerHealth.Local.motor.Controller, true);

            var rb = shard.AddComponent<Rigidbody>();
            rb.mass = 1.5f;
            rb.useGravity = false;
            rb.linearVelocity = h.normal * 3.5f + Vector3.up * 2.5f;
            rb.angularVelocity = Random.insideUnitSphere * 6f;
            grabbedBodies[rb] = true;

            FX.Ensure().DustBurst(h.point, h.normal, 3, new Color(col.r, col.g, col.b, 0.55f), new Color(0.4f, 0.4f, 0.4f, 0.4f), 0.45f);
            rippedShards.Add(shard);
            Destroy(shard, 8f);
        }

        void ReleaseGrabbedBodies(bool flingOutward)
        {
            Vector3 center = transform.position;
            foreach (var kv in grabbedBodies)
            {
                var rb = kv.Key;
                if (!rb) continue;
                rb.useGravity = kv.Value;
                if (flingOutward)
                {
                    Vector3 outDir = rb.position - center;
                    outDir = outDir.sqrMagnitude > 0.01f ? outDir.normalized : Random.onUnitSphere;
                    rb.AddForce(outDir * 14f + Vector3.up * 6f, ForceMode.VelocityChange);
                }
            }
            grabbedBodies.Clear();
        }

        void Collapse()
        {
            if (collapsed) return;
            collapsed = true;
            Vector3 pos = transform.position;
            Shockwave.Spawn(pos, radius * 0.65f, new Color(0.75f, 0.35f, 1f));
            FX.Ensure().SparkBurst(pos, Vector3.up, 30, 14f);
            FX.Ensure().Puff(pos, Vector3.up, 12, 1f, new Vector2(1.5f, 4.5f), new Vector2(0.8f, 1.5f), new Vector2(1f, 2f),
                new Color(0.6f, 0.25f, 1f, 0.65f), new Color(0.12f, 0.05f, 0.25f, 0.5f));
            ProcAudio.PlayAt(Sfx.Explosion, pos, 0.75f, 0.25f);

            if (!visualOnly)
            {
                ReleaseGrabbedBodies(true);
                foreach (var c in Combatant.All)
                {
                    if (!c || !c.alive || c == caster) continue;
                    Vector3 d = c.Chest - pos;
                    float dist = d.magnitude;
                    if (dist > 4.5f || dist < 0.01f) continue;
                    if (c.isPlayer && c.abilities && c.abilities.Motor)
                        c.abilities.Motor.AddImpulse((d / dist) * 5.5f + Vector3.up * 3f);
                }
            }
            Destroy(gameObject);
        }

        void OnDestroy()
        {
            if (!collapsed) ReleaseGrabbedBodies(false);
            pulledBots.Clear();
            rippedShards.Clear();
        }
    }
}
