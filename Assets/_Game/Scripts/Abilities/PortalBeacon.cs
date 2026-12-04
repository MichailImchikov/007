using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace FPS
{
    /// <summary>
    /// "Зеркальный маяк": throwable holographic emerald-gold spatial beacon (60 HP destructible by enemies)
    /// with FPS/HoloEnergy crystal core, orbiting energy rings, tall light spire, and orbiting emerald dust.
    /// </summary>
    public class PortalBeacon : MonoBehaviour, IDamageable
    {
        Combatant owner;
        Vector3 vel;
        float life, health = 60f;
        bool landed, visualOnly;
        Action onDestroyed;

        Transform crystal, pad, ringA, ringB, helix;
        Material holoMat;
        Light glow;
        SphereCollider hitCol;
        readonly RaycastHit[] hits = new RaycastHit[8];
        static Material lineMat;

        public bool Landed => landed;

        public static PortalBeacon Throw(Combatant owner, Vector3 origin, Vector3 dir, float duration, bool visualOnly, Action onDestroyed)
        {
            var go = new GameObject("PortalBeacon");
            go.transform.position = origin;
            var pb = go.AddComponent<PortalBeacon>();
            pb.owner = owner;
            pb.vel = dir.normalized * 12.5f + Vector3.up * 3.8f;
            pb.life = duration;
            pb.visualOnly = visualOnly;
            pb.onDestroyed = onDestroyed;
            pb.Build();
            return pb;
        }

        void OnDestroy()
        {
            if (holoMat) Destroy(holoMat);
        }

        void Build()
        {
            if (!lineMat) lineMat = FX.MakeParticleMat("BeaconLineMat", FX.SoftCircle(32, 1.2f), true, Color.white, true);
            var c = AbilityDB.Get(AbilityType.PortalBlink).color;
            var goldColor = new Color(1f, 0.86f, 0.35f);

            var sh = Shader.Find("FPS/HoloEnergy");
            holoMat = sh ? new Material(sh) { name = "BeaconHoloMat" } : AbilityProps.Mat(c, 2.4f, 0.7f);
            if (sh)
            {
                holoMat.SetColor("_ColorA", new Color(c.r * 2.5f, c.g * 2.5f, c.b * 2.5f, 1f));
                holoMat.SetColor("_ColorB", new Color(2.6f, 2.1f, 0.6f, 1f));
                holoMat.SetFloat("_ScanFreq", 20f);
            }

            var gold = AbilityProps.Mat(goldColor, 2.2f, 0.8f);
            var dark = AbilityProps.Mat(new Color(0.06f, 0.08f, 0.08f), 0f, 0.5f, 0.6f);

            pad = AbilityProps.Root("Pad", transform);
            AbilityProps.Part(PrimitiveType.Cylinder, pad, new Vector3(0f, 0.02f, 0f), new Vector3(0.82f, 0.02f, 0.82f), holoMat, null, false);
            AbilityProps.Part(PrimitiveType.Cylinder, pad, new Vector3(0f, 0.03f, 0f), new Vector3(0.5f, 0.02f, 0.5f), dark, null, false);

            // Tall emerald light spire
            var sgo = new GameObject("Spire");
            sgo.transform.SetParent(pad, false);
            var slr = sgo.AddComponent<LineRenderer>();
            slr.sharedMaterial = lineMat;
            slr.useWorldSpace = false;
            slr.positionCount = 2;
            slr.SetPosition(0, new Vector3(0f, 0.05f, 0f));
            slr.SetPosition(1, new Vector3(0f, 3.6f, 0f));
            slr.startWidth = 0.24f;
            slr.endWidth = 0.02f;
            slr.startColor = new Color(c.r, c.g, c.b, 0.5f);
            slr.endColor = new Color(goldColor.r, goldColor.g, goldColor.b, 0f);
            slr.shadowCastingMode = ShadowCastingMode.Off;
            slr.receiveShadows = false;

            // Spiraling emerald-gold energy helix around the light spire
            var hgo = new GameObject("SpireHelix");
            hgo.transform.SetParent(pad, false);
            var hlr = hgo.AddComponent<LineRenderer>();
            hlr.sharedMaterial = lineMat;
            hlr.useWorldSpace = false;
            const int HSegs = 36;
            hlr.positionCount = HSegs;
            for (int i = 0; i < HSegs; i++)
            {
                float t = i / (float)(HSegs - 1);
                float ang = t * Mathf.PI * 5f;
                float r = Mathf.Lerp(0.36f, 0.04f, t);
                hlr.SetPosition(i, new Vector3(Mathf.Cos(ang) * r, 0.12f + t * 3.1f, Mathf.Sin(ang) * r));
            }
            hlr.startWidth = 0.05f;
            hlr.endWidth = 0.012f;
            hlr.startColor = new Color(goldColor.r, goldColor.g, goldColor.b, 0.85f);
            hlr.endColor = new Color(c.r, c.g, c.b, 0f);
            hlr.shadowCastingMode = ShadowCastingMode.Off;
            hlr.receiveShadows = false;
            helix = hgo.transform;

            crystal = AbilityProps.Root("Crystal", transform);
            crystal.localPosition = new Vector3(0f, 0.58f, 0f);
            AbilityProps.Part(PrimitiveType.Cube, crystal, Vector3.zero, Vector3.one * 0.26f, holoMat, new Vector3(45f, 45f, 0f), false);
            AbilityProps.Part(PrimitiveType.Cube, crystal, Vector3.zero, Vector3.one * 0.16f, gold, new Vector3(0f, 45f, 45f), false);

            ringA = MakeOrbitRing("RingA", crystal, new Vector3(24f, 0f, -15f), 0.38f, 0.045f, new Color(c.r, c.g, c.b, 0.95f));
            ringB = MakeOrbitRing("RingB", crystal, new Vector3(-24f, 45f, 18f), 0.29f, 0.038f, new Color(goldColor.r, goldColor.g, goldColor.b, 0.9f));

            var pgo = new GameObject("BeaconDust");
            pgo.transform.SetParent(crystal, false);
            var ps = pgo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.7f, 1.3f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.55f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.09f);
            main.maxParticles = 45;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            var em = ps.emission; em.rateOverTime = 20f;
            var shMod = ps.shape; shMod.shapeType = ParticleSystemShapeType.Sphere; shMod.radius = 0.42f;
            var colMod = ps.colorOverLifetime; colMod.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(c, 0f), new GradientColorKey(goldColor, 1f) },
                new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
            colMod.color = grad;
            var pr = pgo.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = lineMat;
            pr.shadowCastingMode = ShadowCastingMode.Off;

            var lgo = new GameObject("Glow");
            lgo.transform.SetParent(transform, false);
            lgo.transform.localPosition = new Vector3(0f, 0.6f, 0f);
            glow = lgo.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = c;
            glow.range = 6.5f;
            glow.intensity = 2.6f;
            glow.shadows = LightShadows.None;

            hitCol = gameObject.AddComponent<SphereCollider>();
            hitCol.center = new Vector3(0f, 0.45f, 0f);
            hitCol.radius = 0.42f;
        }

        public void FizzleAndDestroy()
        {
            FizzleFX(transform.position + Vector3.up * 0.4f);
            Destroy(gameObject);
        }

        Transform MakeOrbitRing(string name, Transform parent, Vector3 euler, float r, float w, Color col)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localRotation = Quaternion.Euler(euler);
            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = lineMat;
            lr.useWorldSpace = false;
            lr.loop = true;
            const int Segs = 32;
            lr.positionCount = Segs;
            for (int i = 0; i < Segs; i++)
            {
                float a = i / (float)Segs * Mathf.PI * 2f;
                lr.SetPosition(i, new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r));
            }
            lr.startWidth = lr.endWidth = w;
            lr.startColor = lr.endColor = col;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            return go.transform;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            life -= dt;
            if (life <= 0f)
            {
                if (!visualOnly) onDestroyed?.Invoke();
                FizzleFX(transform.position + Vector3.up * 0.4f);
                Destroy(gameObject);
                return;
            }

            if (!landed) UpdateThrow(dt);

            if (crystal)
            {
                crystal.localPosition = new Vector3(0f, (landed ? 0.65f : 0.25f) + Mathf.Sin(Time.time * 4f) * 0.08f, 0f);
                crystal.Rotate(Vector3.up, 140f * dt, Space.World);
            }
            if (ringA) ringA.Rotate(Vector3.up, 220f * dt, Space.Self);
            if (ringB) ringB.Rotate(Vector3.up, -260f * dt, Space.Self);
            if (helix) helix.Rotate(Vector3.up, 180f * dt, Space.Self);
            if (pad) pad.localScale = Vector3.one * (landed ? 1f : 0.35f);
            if (glow) glow.intensity = 2.4f + Mathf.Sin(Time.time * 6f) * 0.65f;
        }

        void UpdateThrow(float dt)
        {
            vel.y -= 18f * dt;
            Vector3 p = transform.position;
            Vector3 step = vel * dt;
            float dist = step.magnitude;
            if (dist > 0.0001f)
            {
                int n = Physics.RaycastNonAlloc(p, step / dist, hits, dist + 0.15f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                RaycastHit bestHit = default;
                float best = float.MaxValue;
                bool any = false;
                Transform ownerTr = owner ? owner.transform : null;
                for (int i = 0; i < n; i++)
                {
                    var h = hits[i];
                    if (!h.collider || h.collider == hitCol || (ownerTr && h.collider.transform.IsChildOf(ownerTr))) continue;
                    if (h.collider.GetComponentInParent<Combatant>()) continue;
                    if (h.distance < best) { best = h.distance; bestHit = h; any = true; }
                }
                if (any)
                {
                    Vector3 landPos = bestHit.point + bestHit.normal * 0.05f;
                    if (bestHit.normal.y < 0.6f && Physics.Raycast(landPos + Vector3.up * 0.3f, Vector3.down, out RaycastHit down, 8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                        landPos = down.point + Vector3.up * 0.03f;
                    transform.position = landPos;
                    landed = true;
                    ProcAudio.PlayAt(Sfx.Equip, landPos, 0.8f, 0.1f);
                    FX.Ensure().SparkBurst(landPos + Vector3.up * 0.2f, Vector3.up, 12, 6f);
                    Shockwave.Spawn(landPos + Vector3.up * 0.06f, 1.4f, AbilityDB.Get(AbilityType.PortalBlink).color);
                    return;
                }
            }
            transform.position = p + step;
        }

        public DamageResult TakeDamage(DamageInfo info)
        {
            if (health <= 0f) return default;
            if (info.attacker && owner && !owner.IsEnemyOf(info.attacker) && info.attacker != owner) return default;

            if (visualOnly)
            {
                FX.Ensure().SparkBurst(info.point, info.normal, 8, 6f);
                ProcAudio.PlayAt(Sfx.ImpactMetal, info.point, 0.65f, 0.12f);
                if (Net.Active && owner && owner.remote)
                    NetGame.SendAbilityEffect(owner, info.attacker, AbilityNetEffect.PortalBlink, w => w.Write(info.amount));
                health -= info.amount;
                bool remoteKilled = health <= 0f;
                if (remoteKilled) FizzleAndDestroy();
                return new DamageResult { applied = true, killed = remoteKilled, dealt = info.amount };
            }

            health -= info.amount;
            FX.Ensure().SparkBurst(info.point, info.normal, 8, 6f);
            ProcAudio.PlayAt(Sfx.ImpactMetal, info.point, 0.65f, 0.12f);
            bool killed = health <= 0f;
            if (killed)
            {
                onDestroyed?.Invoke();
                FizzleAndDestroy();
            }
            return new DamageResult { applied = true, killed = killed, dealt = info.amount };
        }

        public static void WarpFX(Vector3 from, Vector3 to)
        {
            var c = AbilityDB.Get(AbilityType.PortalBlink).color;
            var gold = new Color(1f, 0.86f, 0.35f);
            var fx = FX.Ensure();
            foreach (var p in new[] { from, to })
            {
                fx.Chunks(p + Vector3.up * 0.8f, Vector3.up, 16, c, gold, 7.5f);
                fx.Puff(p + Vector3.up * 0.8f, Vector3.up, 10, 0.9f, new Vector2(0.5f, 2.5f), new Vector2(0.4f, 0.9f), new Vector2(0.5f, 1f),
                    new Color(c.r, c.g, c.b, 0.55f), new Color(1f, 0.9f, 0.4f, 0.4f));
                Shockwave.Spawn(p + Vector3.up * 0.1f, 2.8f, c);
                Shockwave.Spawn(p + Vector3.up * 0.15f, 1.8f, gold);
                ProcAudio.PlayAt(Sfx.Warp, p + Vector3.up, 0.9f, 0.1f);
            }
            WarpBeamFX.Spawn(from + Vector3.up * 0.9f, to + Vector3.up * 0.9f, c, gold);
        }

        static void FizzleFX(Vector3 pos)
        {
            var c = AbilityDB.Get(AbilityType.PortalBlink).color;
            FX.Ensure().SparkBurst(pos, Vector3.up, 14, 7f);
            FX.Ensure().Chunks(pos, Vector3.up, 10, c, Color.gray, 5f);
            ProcAudio.PlayAt(Sfx.WoodBreak, pos, 0.7f, 0.15f);
        }
    }

    public class WarpBeamFX : MonoBehaviour
    {
        LineRenderer lr;
        Vector3 ptA, ptB, rightAxis, upAxis;
        Color c0, c1;
        float life = 0.52f, total = 0.52f;
        const int Segs = 18;
        static Material mat;

        public static void Spawn(Vector3 a, Vector3 b, Color c0, Color c1)
        {
            if (!mat) mat = FX.MakeParticleMat("WarpBeamMat", Texture2D.whiteTexture, false, Color.white, true);
            var go = new GameObject("WarpTether");
            var wb = go.AddComponent<WarpBeamFX>();
            wb.ptA = a;
            wb.ptB = b;
            wb.c0 = c0;
            wb.c1 = c1;
            Vector3 diff = b - a;
            Vector3 fwd = diff.sqrMagnitude > 0.001f ? diff.normalized : Vector3.forward;
            wb.rightAxis = Vector3.Cross(fwd, Mathf.Abs(fwd.y) > 0.9f ? Vector3.forward : Vector3.up).normalized;
            wb.upAxis = Vector3.Cross(wb.rightAxis, fwd).normalized;

            wb.lr = go.AddComponent<LineRenderer>();
            wb.lr.sharedMaterial = mat;
            wb.lr.useWorldSpace = true;
            wb.lr.positionCount = Segs;
            wb.lr.startWidth = 0.24f;
            wb.lr.endWidth = 0.24f;
            wb.lr.shadowCastingMode = ShadowCastingMode.Off;
            wb.lr.receiveShadows = false;
            wb.UpdateCurve(1f);
        }

        void UpdateCurve(float f)
        {
            float tNow = Time.time * 18f;
            float amp = 0.34f * f;
            for (int i = 0; i < Segs; i++)
            {
                float u = i / (float)(Segs - 1);
                float env = Mathf.Sin(u * Mathf.PI);
                float phase = u * Mathf.PI * 5f - tNow;
                Vector3 p = Vector3.Lerp(ptA, ptB, u)
                          + (rightAxis * Mathf.Cos(phase) + upAxis * Mathf.Sin(phase)) * (amp * env);
                lr.SetPosition(i, p);
            }
        }

        void Update()
        {
            life -= Time.deltaTime;
            if (life <= 0f) { Destroy(gameObject); return; }
            float f = Mathf.Clamp01(life / total);
            UpdateCurve(f);
            lr.startWidth = lr.endWidth = 0.24f * f;
            lr.startColor = new Color(c0.r, c0.g, c0.b, f);
            lr.endColor = new Color(c1.r, c1.g, c1.b, f);
        }
    }
}
