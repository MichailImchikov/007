using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace FPS
{
    /// <summary>
    /// Breakable cover (wooden crates, sandbag walls). Takes damage from bullets, knives and explosions,
    /// darkens and wobbles as it weakens, then bursts into physical debris. A carving NavMeshObstacle
    /// keeps bots pathing around it while intact (MatchManager bakes the NavMesh without these colliders),
    /// so the walkable area opens up once the cover is gone. Cover stacked on top falls down.
    /// </summary>
    public class Destructible : MonoBehaviour, IDamageable
    {
        public enum Kind { Wood, Sand }
        public static readonly List<Destructible> All = new List<Destructible>();

        public Kind kind = Kind.Wood;
        public float maxHealth = 120f;
        /// <summary>Visual pieces that fly off when broken (sandbag bags). Empty = procedural chunks from own mesh.</summary>
        public Transform[] pieces;
        /// <summary>Renderer that visualizes damage (defaults to own renderer).</summary>
        public Renderer visual;

        public float Health { get; private set; }
        public bool Broken { get; private set; }
        /// <summary>Network id: scene cover gets one from its position at load, built walls from their creator.</summary>
        public int netId;

        Collider col;
        NavMeshObstacle obstacle;
        MaterialPropertyBlock mpb;
        Color baseColor = Color.white;
        Renderer[] tintRenderers;
        float wobble;
        Vector3 restPos;
        Quaternion restRot;
        Transform wobbleTarget;
        bool restSaved;
        Vector3 savedObjPos;
        Quaternion savedObjRot;
        bool savedHadRb, savedRbKin;
        Transform[] pieceParents;
        Vector3[] pieceLocalPos;
        Quaternion[] pieceLocalRot;
        readonly List<Mesh> spawnedMeshes = new List<Mesh>();

        void Awake()
        {
            Health = maxHealth;
            col = GetComponent<Collider>();
            if (!visual) visual = GetComponent<Renderer>();
            var list = new List<Renderer>();
            if (visual && visual.enabled) list.Add(visual);
            if (pieces != null) foreach (var p in pieces) if (p && p.TryGetComponent(out Renderer r)) list.Add(r);
            tintRenderers = list.ToArray();
            if (tintRenderers.Length > 0 && tintRenderers[0].sharedMaterial && tintRenderers[0].sharedMaterial.HasProperty("_BaseColor"))
                baseColor = tintRenderers[0].sharedMaterial.GetColor("_BaseColor");
            mpb = new MaterialPropertyBlock();
            wobbleTarget = pieces != null && pieces.Length > 0 && pieces[0] ? pieces[0].parent : transform;
            if (GetComponent<Rigidbody>()) wobbleTarget = null; // physics props move on their own
            if (pieces != null && pieces.Length > 0)
            {
                pieceParents = new Transform[pieces.Length];
                pieceLocalPos = new Vector3[pieces.Length];
                pieceLocalRot = new Quaternion[pieces.Length];
                for (int i = 0; i < pieces.Length; i++)
                {
                    if (!pieces[i]) continue;
                    pieceParents[i] = pieces[i].parent;
                    pieceLocalPos[i] = pieces[i].localPosition;
                    pieceLocalRot[i] = pieces[i].localRotation;
                }
            }
        }

        void OnDestroy()
        {
            WorldDestruction.ClearCoverCracks(this);
            foreach (var m in spawnedMeshes) if (m) Destroy(m);
            spawnedMeshes.Clear();
        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        void Start()
        {
            // bots walk around intact cover; the hole closes when it breaks
            if (col && !GetComponent<NavMeshObstacle>())
            {
                obstacle = gameObject.AddComponent<NavMeshObstacle>();
                obstacle.shape = NavMeshObstacleShape.Box;
                if (col is BoxCollider bc) { obstacle.center = bc.center; obstacle.size = bc.size; }
                else { obstacle.center = Vector3.zero; obstacle.size = Vector3.one; }
                obstacle.carving = true;
                obstacle.carveOnlyStationary = true;
                obstacle.carvingMoveThreshold = 0.2f;
            }
        }

        /// <summary>Colliders are excluded from the NavMesh bake (obstacles carve instead).</summary>
        public static void SetCollidersForBake(bool enabled)
        {
            foreach (var d in All) if (d && d.col && !d.Broken) d.col.enabled = enabled;
        }

        public DamageResult TakeDamage(DamageInfo info)
        {
            if (Broken || !WorldDestruction.Active) return default;
            if (Net.IsClient && netId != 0)
            {
                // the host owns cover health: show the splinters now, the host decides when it breaks
                NetGame.SendCoverDamage(this, info);
                HitFX(info);
                wobble = Mathf.Min(1f, wobble + 0.3f);
                float cProg = 1f - Mathf.Clamp01(Health / maxHealth);
                float cRad = Mathf.Max(0.45f, Mathf.Min(1.25f, col ? col.bounds.size.magnitude * 0.42f : 0.7f));
                WorldDestruction.RecordCoverCrack(this, tintRenderers, info.point, cRad, cProg, false, baseColor);
                return default;
            }
            bool isBlast = info.weapon == "Граната" || info.weapon == "Ягодичная ракета"
                        || info.weapon == AbilityDB.OrbitalBeamWeapon || info.weapon == AbilityDB.BlackHoleWeapon;
            float mult = WorldDestruction.GetWeaponMultiplier(info.weapon, kind == Kind.Wood ? DestructMaterial.Wood : DestructMaterial.PlasterBrick, isBlast);
            float amount = info.amount * mult;
            Health -= amount;
            wobble = Mathf.Min(1f, wobble + Mathf.Clamp(amount / 40f, 0.15f, 1f));
            if (!info.fromNetwork) HitFX(info);
            UpdateTint();
            if (Health > 0f)
            {
                float prog = 1f - Mathf.Clamp01(Health / maxHealth);
                bool heat = isBlast || info.weapon == "Лазерный взгляд";
                float crackR = Mathf.Max(0.45f, Mathf.Min(1.25f, col ? col.bounds.size.magnitude * 0.42f : 0.7f));
                WorldDestruction.RecordCoverCrack(this, tintRenderers, info.point, crackR, prog, heat, baseColor);
            }
            NetGame.CoverChanged(this);
            if (Health <= 0f)
            {
                Break(info.direction.sqrMagnitude > 0.01f ? info.direction : Vector3.down, info.point);
                WorldDestruction.NotifyBreach(info.attacker, info.point);
            }
            return default; // not "applied": cover hits don't show hitmarkers
        }

        void HitFX(DamageInfo info)
        {
            var p = info.point;
            Vector3 n = info.normal.sqrMagnitude > 0.01f ? info.normal : -info.direction;
            if (kind == Kind.Wood) FX.Ensure().Chunks(p, n, 4, new Color(0.55f, 0.4f, 0.24f), new Color(0.38f, 0.27f, 0.15f), 3.5f);
            else FX.Ensure().DustBurst(p, n, 3, new Color(0.62f, 0.56f, 0.42f, 0.55f), new Color(0.5f, 0.45f, 0.33f, 0.45f), 0.35f);
        }

        /// <summary>Host → client: replicated health.</summary>
        public void SetNetHealth(float h)
        {
            if (Broken) return;
            if (h < Health - 0.5f) wobble = Mathf.Min(1f, wobble + 0.25f);
            Health = h;
            UpdateTint();
            WorldDestruction.UpdateCoverCrackProgress(this, 1f - Mathf.Clamp01(Health / maxHealth));
        }

        void UpdateTint()
        {
            float h = Mathf.Clamp01(Health / maxHealth);
            Color c = Color.Lerp(baseColor * new Color(0.45f, 0.4f, 0.38f, 1f), baseColor, h);
            mpb.SetColor("_BaseColor", c);
            foreach (var r in tintRenderers) if (r) r.SetPropertyBlock(mpb);
        }

        void Update()
        {
            if (wobble <= 0f || Broken || !wobbleTarget) return;
            if (!restSaved) { restSaved = true; restPos = wobbleTarget.localPosition; restRot = wobbleTarget.localRotation; }
            wobble = Mathf.MoveTowards(wobble, 0f, Time.deltaTime * 4f);
            float t = Time.time * 45f;
            wobbleTarget.localPosition = restPos + new Vector3(Mathf.Sin(t), 0f, Mathf.Cos(t * 1.3f)) * 0.012f * wobble;
            wobbleTarget.localRotation = restRot * Quaternion.Euler(Mathf.Sin(t * 0.9f) * 2.5f * wobble, 0f, Mathf.Cos(t) * 2.5f * wobble);
            if (wobble <= 0f) { wobbleTarget.localPosition = restPos; wobbleTarget.localRotation = restRot; }
        }

        public void Break(Vector3 dir, Vector3 point)
        {
            if (Broken) return;
            Broken = true;
            Health = 0f;
            WorldDestruction.ClearCoverCracks(this);
            NetGame.CoverBroken(this, dir, point);
            Bounds b = col ? col.bounds : new Bounds(transform.position, Vector3.one);
            LoosenStackAbove(b);

            if (col) col.enabled = false;
            if (obstacle) obstacle.enabled = false;
            FX.PruneFloatingDecals(b);
            WorldDestruction.NotifyStructureBrokenAbove(b);
            savedObjPos = transform.position;
            savedObjRot = transform.rotation;
            var rb = GetComponent<Rigidbody>();
            if (rb) { savedHadRb = true; savedRbKin = rb.isKinematic; rb.isKinematic = true; rb.detectCollisions = false; }

            Collider playerCol = PlayerHealth.Local && PlayerHealth.Local.motor ? PlayerHealth.Local.motor.Controller : null;
            var debris = new List<Rigidbody>();
            var targetPos = new List<Vector3>();
            var targetRot = new List<Quaternion>();
            var isPrebuilt = pieces != null && pieces.Length > 0;

            if (isPrebuilt)
            {
                foreach (var p in pieces)
                {
                    if (!p) continue;
                    targetPos.Add(p.position);
                    targetRot.Add(p.rotation);
                    p.SetParent(null, true);
                    p.gameObject.layer = WorldDestruction.DebrisLayer;
                    var bc = p.gameObject.GetComponent<BoxCollider>();
                    if (!bc) bc = p.gameObject.AddComponent<BoxCollider>();
                    bc.enabled = true;
                    if (playerCol) Physics.IgnoreCollision(bc, playerCol, true);
                    var prb = p.gameObject.GetComponent<Rigidbody>();
                    if (!prb) prb = p.gameObject.AddComponent<Rigidbody>();
                    prb.isKinematic = false;
                    prb.mass = 4f;
                    debris.Add(prb);
                }
            }
            else
            {
                if (visual) visual.enabled = false;
                SpawnVoronoiChunks(point, debris, targetPos, targetRot, playerCol);
            }

            foreach (var d in debris)
            {
                Vector3 away = (d.position - point); away.y = Mathf.Abs(away.y) + 0.45f;
                d.linearVelocity = (dir.normalized * 3.5f + away.normalized * Random.Range(2.8f, 6.2f)) * (kind == Kind.Sand ? 0.6f : 1.15f);
                d.angularVelocity = Random.insideUnitSphere * 10f;
                var snd = d.gameObject.GetComponent<PhysicsDebris>();
                if (!snd) snd = d.gameObject.AddComponent<PhysicsDebris>();
                snd.sound = kind == Kind.Wood ? Sfx.ImpactConcrete : Sfx.Land; snd.volume = 0.25f; snd.maxSounds = 1;
                snd.ResetSounds();
            }

            Vector3 c = b.center;
            if (kind == Kind.Wood)
            {
                FX.Ensure().Chunks(c, Vector3.up, 30, new Color(0.6f, 0.45f, 0.27f), new Color(0.35f, 0.24f, 0.13f), 6f);
                FX.Ensure().DustBurst(c, Vector3.up, 8, new Color(0.55f, 0.48f, 0.38f, 0.5f), new Color(0.45f, 0.4f, 0.32f, 0.4f), 0.9f);
                ProcAudio.PlayAt(Sfx.WoodBreak, c, 0.9f, 0.1f);
            }
            else
            {
                FX.Ensure().Puff(c, Vector3.up, 14, 0.9f, new Vector2(0.5f, 2.5f), new Vector2(1f, 2.2f), new Vector2(1.5f, 3f),
                                 new Color(0.66f, 0.6f, 0.46f, 0.55f), new Color(0.55f, 0.5f, 0.38f, 0.45f));
                FX.Ensure().Chunks(c, Vector3.up, 25, new Color(0.7f, 0.63f, 0.45f), new Color(0.55f, 0.48f, 0.33f), 4f);
                ProcAudio.PlayAt(Sfx.SandBreak, c, 0.9f, 0.1f);
            }
            AIEvents.Emit(c, 15f, null);
            StartCoroutine(ReassembleRoutine(debris, targetPos, targetRot, isPrebuilt, c));
        }

        void SpawnVoronoiChunks(Vector3 hitPoint, List<Rigidbody> outList, List<Vector3> targetPos, List<Quaternion> targetRot, Collider playerCol)
        {
            Material outerMat = visual ? visual.sharedMaterial : null;
            Material innerMat = FractureMeshGen.GetInteriorMaterial(kind == Kind.Wood ? DestructMaterial.Wood : DestructMaterial.PlasterBrick, baseColor);
            Vector3 ls = transform.lossyScale;
            Vector3 absScale = new Vector3(Mathf.Max(0.01f, Mathf.Abs(ls.x)), Mathf.Max(0.01f, Mathf.Abs(ls.y)), Mathf.Max(0.01f, Mathf.Abs(ls.z)));
            Bounds localB = col is BoxCollider bc ? new Bounds(bc.center, bc.size) : new Bounds(Vector3.zero, Vector3.one);
            Bounds origMetric = new Bounds(Vector3.Scale(localB.center, absScale), Vector3.Scale(localB.size, absScale));
            Vector3 metricImpact = Vector3.Scale(transform.InverseTransformPoint(hitPoint), absScale);

            var shards = FractureMeshGen.GenerateVoronoiShards(origMetric, origMetric.min, origMetric.max, metricImpact, 12, GetHashCode() ^ (int)(Time.time * 100f));
            Vector3 signScale = new Vector3(ls.x < 0 ? -1f : 1f, ls.y < 0 ? -1f : 1f, ls.z < 0 ? -1f : 1f);

            for (int i = 0; i < shards.Count; i++)
            {
                var sd = shards[i];
                spawnedMeshes.Add(sd.mesh);
                Vector3 localFromMetric = new Vector3(
                    sd.metricCentroid.x / absScale.x * signScale.x,
                    sd.metricCentroid.y / absScale.y * signScale.y,
                    sd.metricCentroid.z / absScale.z * signScale.z);
                Vector3 wp = transform.TransformPoint(localFromMetric);
                Quaternion wr = transform.rotation;

                var go = new GameObject("Debris");
                go.layer = WorldDestruction.DebrisLayer;
                go.AddComponent<WorldChunkTag>();
                go.transform.SetPositionAndRotation(wp, wr);
                go.transform.localScale = Vector3.one * 0.90f;
                go.AddComponent<MeshFilter>().sharedMesh = sd.mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterials = new[] { outerMat ? outerMat : innerMat, innerMat };
                r.SetPropertyBlock(mpb);

                Collider c;
                float minSide = Mathf.Min(sd.size.x, Mathf.Min(sd.size.y, sd.size.z));
                if (minSide >= 0.025f && sd.mesh.vertexCount >= 4)
                {
                    var mc = go.AddComponent<MeshCollider>();
                    mc.sharedMesh = sd.mesh;
                    mc.convex = true;
                    c = mc;
                }
                else
                {
                    var box = go.AddComponent<BoxCollider>();
                    box.size = Vector3.Max(sd.size, Vector3.one * 0.03f);
                    c = box;
                }
                if (playerCol) Physics.IgnoreCollision(c, playerCol, true);

                var drb = go.AddComponent<Rigidbody>();
                drb.mass = Mathf.Clamp(sd.approxVolume * 8f, 0.5f, 8f);
                outList.Add(drb);
                targetPos.Add(wp);
                targetRot.Add(wr);
            }
        }

        void LoosenStackAbove(Bounds b)
        {
            var hits = Physics.OverlapBox(new Vector3(b.center.x, b.max.y + 0.15f, b.center.z), new Vector3(b.extents.x * 0.9f, 0.2f, b.extents.z * 0.9f),
                                          Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            foreach (var h in hits)
            {
                if (!h || h.transform.IsChildOf(transform)) continue;
                var d = h.GetComponentInParent<Destructible>();
                if (!d || d.Broken || d == this) continue;
                d.Loosen();
            }
        }

        /// <summary>Lost its support: becomes a physics body and tumbles down.</summary>
        public void Loosen()
        {
            if (Broken || GetComponent<Rigidbody>()) return;
            var rb = gameObject.AddComponent<Rigidbody>();
            rb.mass = kind == Kind.Sand ? 60f : 15f;
            rb.angularVelocity = Random.insideUnitSphere * 1.5f;
            gameObject.isStatic = false;
            wobbleTarget = null;
        }

        IEnumerator ReassembleRoutine(List<Rigidbody> debris, List<Vector3> targetPos, List<Quaternion> targetRot, bool isPrebuilt, Vector3 center)
        {
            yield return new WaitForSeconds(10.5f + Random.value * 1.5f);

            float tele = 0f;
            while (tele < 0.55f)
            {
                tele += Time.deltaTime;
                for (int i = 0; i < debris.Count; i++)
                {
                    var d = debris[i];
                    if (!d) continue;
                    d.AddForce(Vector3.up * (1.2f * d.mass * Time.deltaTime), ForceMode.Impulse);
                    d.transform.position += Random.insideUnitSphere * (0.012f * (tele / 0.55f));
                }
                yield return null;
            }

            var startPos = new Vector3[debris.Count];
            var startRot = new Quaternion[debris.Count];
            var liftPos = new Vector3[debris.Count];
            var ctrl1 = new Vector3[debris.Count];
            var ctrl2 = new Vector3[debris.Count];

            for (int i = 0; i < debris.Count; i++)
            {
                var d = debris[i];
                if (!d) continue;
                var c = d.GetComponent<Collider>();
                if (c) c.enabled = false;
                d.linearVelocity = Vector3.zero;
                d.angularVelocity = Vector3.zero;
                d.isKinematic = true;
                startPos[i] = d.transform.position;
                startRot[i] = d.transform.rotation;
                liftPos[i] = startPos[i] + Vector3.up * Random.Range(0.45f, 0.85f);
                Vector3 mid = Vector3.Lerp(liftPos[i], targetPos[i], 0.5f);
                Vector3 tangent = Vector3.Cross(Vector3.up, (targetPos[i] - startPos[i]).sqrMagnitude > 0.01f ? (targetPos[i] - startPos[i]).normalized : Vector3.forward);
                if (tangent.sqrMagnitude < 0.01f) tangent = Vector3.right;
                float swirl = (i % 2 == 0 ? 1f : -1f) * Random.Range(0.25f, 0.6f);
                ctrl1[i] = Vector3.Lerp(liftPos[i], mid, 0.55f) + Vector3.up * 0.5f + tangent * swirl;
                ctrl2[i] = Vector3.Lerp(mid, targetPos[i], 0.6f) + Vector3.up * 0.3f - tangent * (swirl * 0.4f);
            }

            float fly = 0f;
            while (fly < 1.85f)
            {
                fly += Time.deltaTime;
                float u = Mathf.Clamp01(fly / 1.85f);
                for (int i = 0; i < debris.Count; i++)
                {
                    var d = debris[i];
                    if (!d) continue;
                    float stagger = debris.Count > 1 ? (i / (float)(debris.Count - 1)) * 0.32f : 0f;
                    float su = Mathf.Clamp01((u - stagger) / Mathf.Max(0.05f, 1f - stagger));
                    if (su <= 0f) continue;

                    if (su < 0.22f)
                    {
                        float p = Anim.Smooth(su / 0.22f);
                        d.transform.position = Vector3.Lerp(startPos[i], liftPos[i], p);
                        d.transform.rotation = Quaternion.Slerp(startRot[i], targetRot[i], p * 0.25f);
                        if (!isPrebuilt) d.transform.localScale = Vector3.one * Mathf.Lerp(0.90f, 0.94f, p);
                    }
                    else if (su < 0.92f)
                    {
                        float p = Anim.Smooth((su - 0.22f) / 0.70f);
                        float it = 1f - p;
                        d.transform.position = (it * it * it) * liftPos[i] +
                                               (3f * it * it * p) * ctrl1[i] + (3f * it * p * p) * ctrl2[i] + (p * p * p) * targetPos[i];
                        d.transform.rotation = Quaternion.Slerp(startRot[i], targetRot[i], 0.25f + p * 0.75f);
                        if (!isPrebuilt) d.transform.localScale = Vector3.one * Mathf.Lerp(0.94f, 1.0f, p);
                    }
                    else
                    {
                        d.transform.position = targetPos[i];
                        d.transform.rotation = targetRot[i];
                        if (!isPrebuilt) d.transform.localScale = Vector3.one;
                    }
                }
                yield return null;
            }

            if (isPrebuilt)
            {
                for (int i = 0; i < pieces.Length; i++)
                {
                    var p = pieces[i];
                    if (!p) continue;
                    var pc = p.GetComponent<Collider>(); if (pc) Destroy(pc);
                    var prb = p.GetComponent<Rigidbody>(); if (prb) Destroy(prb);
                    p.SetParent(pieceParents[i], false);
                    p.localPosition = pieceLocalPos[i];
                    p.localRotation = pieceLocalRot[i];
                }
            }
            else
            {
                foreach (var d in debris) if (d) Destroy(d.gameObject);
                foreach (var m in spawnedMeshes) if (m) Destroy(m);
                spawnedMeshes.Clear();
            }

            transform.SetPositionAndRotation(savedObjPos, savedObjRot);
            Broken = false;
            Health = maxHealth;
            UpdateTint();
            if (visual) visual.enabled = true;
            if (col) col.enabled = true;
            if (obstacle) obstacle.enabled = true;
            if (savedHadRb && TryGetComponent<Rigidbody>(out var ownRb))
            {
                ownRb.isKinematic = savedRbKin;
                ownRb.detectCollisions = true;
            }
        }
    }
}
