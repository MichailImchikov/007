using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace FPS
{
    public sealed class WorldChunkTag : MonoBehaviour { }

    public sealed class SubColliderLink : MonoBehaviour
    {
        public int structureId;
    }

    public sealed class WalkThroughPropTag : MonoBehaviour { }

    /// <summary>
    /// Procedural world destruction & magnetic reassembly:
    /// - Small/medium props fracture as whole objects into 3D Voronoi shards.
    /// - Large walls, floors, buildings, trees, and props (readable or GPU-readback non-readable meshes)
    ///   carve localized pass-through holes with jagged rims and automatic floating-island collapse.
    /// - Damage effectiveness depends on weapon class and material.
    /// - Progressive radial cracks render directly on the target meshes via triplanar projection.
    /// - After ~11 seconds, chunks levitate, swirl, and snap seamlessly back into place.
    /// </summary>
    public class WorldDestruction : MonoBehaviour
    {
        public static WorldDestruction Instance { get; private set; }

        public const string HouseSceneName = "Map_House";
        public const string HammerWeaponName = "Молот";

        public static bool IsHouseMap => SceneManager.GetActiveScene().name == HouseSceneName;

        public static bool Active =>
            SceneManager.GetActiveScene().name == "ShootingRange" || IsHouseMap || MatchSettings.destructibleWorld;

        public const int DebrisLayer = 2; // Ignore Raycast
        public const float FloorHealthMultiplier = 6.0f;
        const int MaxActiveChunks = 300;
        const int MaxHolesPerStructure = 10;
        const int MaxOverlayHits = 8;

        enum StructureMode { WholeProp, BoxCarve, MeshCarve }
        enum ReasmPhase { Waiting, Telegraph, Flying }

        sealed class CrackImpact
        {
            public Vector3 localPos;
            public float worldRadius;
            public float progress;
            public float angle;
            public float heat;
            public int zoneId;
        }

        sealed class OverlayEntry
        {
            public MeshFilter targetMf;
            public GameObject go;
            public MeshFilter mf;
            public MeshRenderer mr;
            public MaterialPropertyBlock mpb;
        }

        sealed class AttachmentItem
        {
            public Renderer rend;
            public Bounds initialWorldBounds;
            public int hideCount;
        }

        sealed class MeshPartState
        {
            public MeshFilter mf;
            public MeshRenderer mr;
            public Material[] origMats;
            public FractureMeshGen.CachedMeshData cachedMesh;
            public GameObject carvedVisGO;
            public MeshCollider carvedCol;
            public Mesh runtimeMesh;
        }

        sealed class DamageZone
        {
            public int id;
            public Vector3 localCenter;
            public float localRadius;
            public float worldRadius;
            public float health;
            public float maxHealth;
            public int crackStage;
        }

        sealed class HoleEntry
        {
            public int id;
            public Bounds localBox;
            public Bounds affectedWorldBounds;
            public int thinAxis;
            public Vector3 localCenter;
            public float localRadius;
            public Vector3 impactMetric;
            public float openRadiusMetric;
            public bool isFloorBreach;
            public List<ShardMeshData> borderCells;
            public List<Bounds> extraDroppedBoxes;
            public List<AttachmentItem> hiddenAttachments;
            public GameObject borderGO;
            public Mesh borderMesh;
            public GameObject rimGO;
            public Mesh rimMesh;
        }

        sealed class StructureState
        {
            public int id;
            public Collider origCollider;
            public Renderer origRenderer;
            public Renderer[] origRenderers;
            public Collider[] extraLodCols;
            public LODGroup lodGroup;
            public Renderer[] secondaryLodRenderers;
            public MeshFilter origMeshFilter;
            public Rigidbody origRigidbody;
            public NavMeshObstacle origObstacle;
            public StructureMode mode;
            public DestructMaterial material;
            public bool isFloor;
            public bool useProceduralOuter;
            public Color baseColor;
            public Bounds origLocalBounds;
            public Vector3 absLossyScale;
            public Material[] origMaterials;
            public Mesh origColliderMesh;
            public readonly List<MeshPartState> meshParts = new List<MeshPartState>();
            public readonly List<AttachmentItem> attachments = new List<AttachmentItem>();

            // WholeProp state
            public bool wholeBroken;
            public bool loosened;
            public bool addedTempRb;
            public float wholeHealth;
            public float wholeMaxHealth;
            public int wholeCrackStage;
            public Vector3 savedPos;
            public Quaternion savedRot;
            public bool origStatic;
            public bool origRbKinematic;
            public bool hadRb;
            public GameObject tempLoosenGO;
            public List<MeshCollider> disabledConcaveCols;

            // On-mesh crack state
            public readonly List<CrackImpact> crackImpacts = new List<CrackImpact>(MaxOverlayHits);
            public readonly List<OverlayEntry> overlays = new List<OverlayEntry>();
            public bool cracksDirty;

            // Carve state
            public readonly List<DamageZone> zones = new List<DamageZone>();
            public readonly List<HoleEntry> holes = new List<HoleEntry>();
            public readonly List<GameObject> subBoxes = new List<GameObject>();
            public readonly List<Mesh> subBoxMeshes = new List<Mesh>();
        }

        sealed class CoverCrackState
        {
            public Destructible owner;
            public Renderer[] renderers;
            public Color baseColor;
            public readonly List<CrackImpact> impacts = new List<CrackImpact>(MaxOverlayHits);
            public readonly List<OverlayEntry> overlays = new List<OverlayEntry>();
            public bool dirty;
        }

        sealed class ShardItem
        {
            public GameObject go;
            public Transform tr;
            public Rigidbody rb;
            public Collider col;
            public Renderer rend;
            public Mesh mesh;
            public Vector3 targetPos;
            public Quaternion targetRot;
            public Vector3 startPos;
            public Quaternion startRot;
            public Vector3 ctrl1;
            public Vector3 ctrl2;
            public Vector3 liftPos;
            public float stagger;
            public float baseScale = 1f;
            public bool snapped;
            public MaterialPropertyBlock mpb;
        }

        sealed class ReassemblyGroup
        {
            public StructureState owner;
            public HoleEntry hole; // null when WholeProp
            public Bounds worldSafetyBounds;
            public Vector3 pushOutDir;
            public bool isFloor;
            public ReasmPhase phase;
            public float timer;
            public float waitDuration;
            public float telegraphDuration;
            public float flyDuration;
            public float ignoreWallTimer;
            public Vector3 groupCenter;
            public readonly List<Collider> ignoredWallCols = new List<Collider>();
            public readonly List<ShardItem> shards = new List<ShardItem>();
        }

        readonly Dictionary<Collider, StructureState> byCollider = new Dictionary<Collider, StructureState>();
        readonly Dictionary<int, StructureState> byId = new Dictionary<int, StructureState>();
        readonly Dictionary<Collider, List<Renderer>> uncollidedAttachments = new Dictionary<Collider, List<Renderer>>();
        readonly Dictionary<Collider, List<Renderer>> groupRenderersByCollider = new Dictionary<Collider, List<Renderer>>();
        readonly Dictionary<Destructible, CoverCrackState> coverCracks = new Dictionary<Destructible, CoverCrackState>();
        readonly List<StructureState> loosenedProps = new List<StructureState>();
        readonly List<Collider> walkThroughCols = new List<Collider>();
        readonly List<ReassemblyGroup> reassemblies = new List<ReassemblyGroup>();
        readonly List<Collider> disabledCatchFloors = new List<Collider>();

        static readonly Collider[] overlapBuf = new Collider[128];
        static readonly RaycastHit[] supportProbeHits = new RaycastHit[8];
        static readonly Vector4[] tmpHits = new Vector4[MaxOverlayHits];
        static readonly Vector4[] tmpParams = new Vector4[MaxOverlayHits];

        static readonly int IdObjScale = Shader.PropertyToID("_ObjScale");
        static readonly int IdHitCount = Shader.PropertyToID("_HitCount");
        static readonly int IdHits = Shader.PropertyToID("_Hits");
        static readonly int IdHitParams = Shader.PropertyToID("_HitParams");
        static readonly int IdTint = Shader.PropertyToID("_Tint");

        int nextStructId = 1;
        int nextHoleId = 1;
        int nextZoneId = 1;
        int activeChunkCount;
        int activeFloorBreachCount;
        int scannedSceneHandle = -1;
        Collider syncedPlayerCol;

        Material crackMaterial;
        Texture2D crackTexture;
        Mesh cachedCubeMesh;
        Mesh cachedCylinderMesh;

        struct OverlayTarget
        {
            public MeshFilter keyMf;
            public Mesh mesh;
            public Transform spaceTransform;
            public Vector3 localOffset;
            public Vector3 localScale;
        }

        static bool IsCombinedBatchMesh(Mesh m) => m != null && m.name.StartsWith("Combined Mesh");

        Mesh GetCachedCubeMesh()
        {
            if (cachedCubeMesh) return cachedCubeMesh;
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var c = tmp.GetComponent<Collider>();
            if (c) c.enabled = false;
            tmp.SetActive(false);
            cachedCubeMesh = Instantiate(tmp.GetComponent<MeshFilter>().sharedMesh);
            cachedCubeMesh.name = "ProxyCubeMesh";
            Destroy(tmp);
            return cachedCubeMesh;
        }

        Mesh GetCachedCylinderMesh()
        {
            if (cachedCylinderMesh) return cachedCylinderMesh;
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            var c = tmp.GetComponent<Collider>();
            if (c) c.enabled = false;
            tmp.SetActive(false);
            cachedCylinderMesh = Instantiate(tmp.GetComponent<MeshFilter>().sharedMesh);
            cachedCylinderMesh.name = "ProxyCylinderMesh";
            Destroy(tmp);
            return cachedCylinderMesh;
        }

        // ------------------------------------------------------------------ Lifecycle

        public static WorldDestruction Ensure()
        {
            if (Instance) return Instance;
            var existing = FindAnyObjectByType<WorldDestruction>();
            if (existing) { Instance = existing; return existing; }
            Instance = new GameObject("WorldDestruction").AddComponent<WorldDestruction>();
            return Instance;
        }

        void Awake()
        {
            if (Instance && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            InitCrackAssets();
            SceneManager.sceneLoaded += OnSceneLoaded;
            TryScanCurrentScene();
        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (Instance == this) Instance = null;
            CleanupAllRuntimeAssets();
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            TryScanCurrentScene();
        }

        void InitCrackAssets()
        {
            crackTexture = FractureMeshGen.GetCrackTexture();
            var resMat = Resources.Load<Material>("DestructionCrackMat");
            if (resMat)
            {
                crackMaterial = new Material(resMat);
            }
            else
            {
                var sh = Shader.Find("FPS/DestructionCrack");
                if (sh)
                {
                    crackMaterial = new Material(sh);
                }
                else
                {
                    var fallback = Shader.Find("Universal Render Pipeline/Unlit");
                    if (!fallback) fallback = Shader.Find("Sprites/Default");
                    crackMaterial = new Material(fallback);
                    crackMaterial.SetColor("_BaseColor", new Color(0.08f, 0.08f, 0.08f, 0.85f));
                }
            }
            if (crackMaterial.HasProperty("_CrackTex")) crackMaterial.SetTexture("_CrackTex", crackTexture);
            if (crackMaterial.HasProperty(IdObjScale)) crackMaterial.SetVector(IdObjScale, Vector4.one);
        }

        void CleanupAllRuntimeAssets()
        {
            foreach (var g in reassemblies)
                foreach (var s in g.shards)
                {
                    if (s.go) Destroy(s.go);
                    if (s.mesh) Destroy(s.mesh);
                }
            reassemblies.Clear();

            foreach (var kv in byId)
            {
                var st = kv.Value;
                foreach (var sb in st.subBoxes) if (sb) Destroy(sb);
                foreach (var m in st.subBoxMeshes) if (m) Destroy(m);
                foreach (var p in st.meshParts)
                {
                    if (p.carvedVisGO) Destroy(p.carvedVisGO);
                    if (p.runtimeMesh) Destroy(p.runtimeMesh);
                }
                foreach (var ov in st.overlays) if (ov.go) Destroy(ov.go);
                DestroyTempLoosenGO(st);
                if (st.disabledConcaveCols != null) st.disabledConcaveCols.Clear();
                foreach (var h in st.holes)
                {
                    if (h.borderGO) Destroy(h.borderGO);
                    if (h.borderMesh) Destroy(h.borderMesh);
                    if (h.borderCells != null) foreach (var bc in h.borderCells) if (bc.mesh) Destroy(bc.mesh);
                    if (h.rimGO) Destroy(h.rimGO);
                    if (h.rimMesh) Destroy(h.rimMesh);
                }
            }
            foreach (var kv in coverCracks)
                foreach (var ov in kv.Value.overlays) if (ov.go) Destroy(ov.go);
            coverCracks.Clear();

            byCollider.Clear();
            byId.Clear();
            uncollidedAttachments.Clear();
            groupRenderersByCollider.Clear();
            loosenedProps.Clear();
            walkThroughCols.Clear();
            disabledCatchFloors.Clear();

            if (crackMaterial) Destroy(crackMaterial);
            if (cachedCubeMesh) { Destroy(cachedCubeMesh); cachedCubeMesh = null; }
            if (cachedCylinderMesh) { Destroy(cachedCylinderMesh); cachedCylinderMesh = null; }
            FractureMeshGen.ClearCaches();
        }

        // ------------------------------------------------------------------ Scene Startup Scan

        void TryScanCurrentScene()
        {
            if (!Active) return;
            var sc = SceneManager.GetActiveScene();
            if (!sc.IsValid() || !sc.isLoaded || scannedSceneHandle == sc.handle) return;
            scannedSceneHandle = sc.handle;
            ScanSceneOnLoad(sc);
        }

        void ScanSceneOnLoad(Scene sc)
        {
            Physics.SyncTransforms();

            // 1. Determine playable XZ area from Bounds/Boundary (preferred) or SpawnPoints fallback
            bool hasAreaBounds = false;
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            foreach (var col in FindObjectsByType<Collider>())
            {
                if (!col || !col.enabled) continue;
                bool isBound = (col.transform.parent && col.transform.parent.name == "Bounds") || col.name == "Boundary";
                if (!isBound) continue;
                Bounds b = col.bounds;
                minX = Mathf.Min(minX, b.min.x); maxX = Mathf.Max(maxX, b.max.x);
                minZ = Mathf.Min(minZ, b.min.z); maxZ = Mathf.Max(maxZ, b.max.z);
                hasAreaBounds = true;
            }
            bool hasBounds = hasAreaBounds;
            if (!hasAreaBounds)
            {
                foreach (var sp in FindObjectsByType<SpawnPoint>())
                {
                    if (!sp) continue;
                    Vector3 p = sp.transform.position;
                    minX = Mathf.Min(minX, p.x - 18f); maxX = Mathf.Max(maxX, p.x + 18f);
                    minZ = Mathf.Min(minZ, p.z - 18f); maxZ = Mathf.Max(maxZ, p.z + 18f);
                    hasBounds = true;
                }
            }
            float pad = hasAreaBounds ? 0.5f : 6f;
            Rect playRect = hasBounds ? Rect.MinMaxRect(minX - pad, minZ - pad, maxX + pad, maxZ + pad) : default;

            // 2. Bind invisible group colliders (e.g., LogPileCollider on Map_Village) to overlapping prop renderers
            var claimedByGroup = new HashSet<Renderer>();
            foreach (var col in FindObjectsByType<Collider>())
            {
                if (!col || !col.enabled || col.isTrigger) continue;
                if (col.GetComponent<Destructible>()) continue;
                var ownR = col.GetComponent<Renderer>();
                if (ownR != null && !ownR.enabled && col.name.ToLowerInvariant().Contains("collider"))
                {
                    Bounds eb = col.bounds;
                    eb.Expand(0.25f);
                    var list = new List<Renderer>();
                    foreach (var mr in FindObjectsByType<MeshRenderer>())
                    {
                        if (!mr || !mr.enabled || !mr.gameObject.activeInHierarchy) continue;
                        if (mr.bounds.size.magnitude > 6f || !eb.Intersects(mr.bounds)) continue;
                        list.Add(mr);
                        claimedByGroup.Add(mr);
                        var subCol = mr.GetComponent<Collider>();
                        if (subCol && subCol != col) subCol.enabled = false;
                    }
                    if (list.Count > 0) groupRenderersByCollider[col] = list;
                }
            }

            var claimedByDestructible = new HashSet<Transform>();
            foreach (var d in FindObjectsByType<Destructible>())
            {
                if (!d || d.pieces == null) continue;
                for (int pi = 0; pi < d.pieces.Length; pi++)
                    if (d.pieces[pi]) claimedByDestructible.Add(d.pieces[pi]);
            }

            // 3. Collect uncollided MeshRenderers in the playable area: separate standalone props vs attachments
            var candidateAttach = new List<MeshRenderer>();
            foreach (var mr in FindObjectsByType<MeshRenderer>())
            {
                if (!mr || !mr.enabled || !mr.gameObject.activeInHierarchy) continue;
                if (mr.shadowCastingMode == ShadowCastingMode.ShadowsOnly) continue;
                if (mr.gameObject.layer == DebrisLayer || mr.gameObject.name == "MeshCrackOverlay") continue;
                if (mr.GetComponent<WorldChunkTag>() || mr.GetComponent<TextMesh>()) continue;
                if (claimedByGroup.Contains(mr)) continue;
                if (claimedByDestructible.Contains(mr.transform)) continue;
                if (ShouldIgnoreGameObject(mr.transform)) continue;
                if (HasAnyEnabledCollider(mr)) continue;

                Bounds wb = mr.bounds;
                if (hasBounds && !playRect.Overlaps(Rect.MinMaxRect(wb.min.x, wb.min.z, wb.max.x, wb.max.z)))
                    continue;
                if (SkipAutoCollider(mr.name, wb)) continue;

                string ln = mr.name.ToLowerInvariant();
                if (ln.Contains("picket") || ln.Contains("bush"))
                {
                    AddFittedBoxCollider(mr, walkThrough: true);
                    continue;
                }

                if (IsLikelyAttachment(mr))
                {
                    candidateAttach.Add(mr);
                    continue;
                }

                // Standalone prop with no collider (cardboard_box_*, chair_aluminum_*, Cone, Extinguisher, Bottle, GraveCross...)
                Vector3 sz = wb.size;
                float maxDim = Mathf.Max(sz.x, Mathf.Max(sz.y, sz.z));
                AddFittedBoxCollider(mr, walkThrough: maxDim < 1.35f);
            }

            Physics.SyncTransforms();

            // 4. Bind uncollided decorative attachments to their host collider (never Ground/Floor)
            for (int i = 0; i < candidateAttach.Count; i++)
            {
                var mr = candidateAttach[i];
                if (!mr) continue;
                Collider host = FindAttachmentHostCollider(mr);
                if (host)
                {
                    if (!uncollidedAttachments.TryGetValue(host, out var list))
                    {
                        list = new List<Renderer>(4);
                        uncollidedAttachments[host] = list;
                    }
                    list.Add(mr);
                }
                else if (!IsPureDecoName(mr.name))
                {
                    Vector3 sz = mr.bounds.size;
                    float maxDim = Mathf.Max(sz.x, Mathf.Max(sz.y, sz.z));
                    AddFittedBoxCollider(mr, walkThrough: maxDim < 1.35f);
                }
            }

            SyncPlayerWalkThroughIgnores();
        }

        void SyncPlayerWalkThroughIgnores()
        {
            var ph = PlayerHealth.Local;
            Collider playerCol = ph && ph.motor ? ph.motor.Controller : null;
            if (!playerCol) return;
            if (syncedPlayerCol == playerCol) return;
            syncedPlayerCol = playerCol;
            for (int i = 0; i < walkThroughCols.Count; i++)
                if (walkThroughCols[i]) Physics.IgnoreCollision(walkThroughCols[i], playerCol, true);
        }

        void AddFittedBoxCollider(MeshRenderer mr, bool walkThrough)
        {
            var mf = mr.GetComponent<MeshFilter>();
            if (!mf || !mf.sharedMesh) return;
            var bc = mr.GetComponent<BoxCollider>();
            if (!bc) bc = mr.gameObject.AddComponent<BoxCollider>();
            if (mr.isPartOfStaticBatch || IsCombinedBatchMesh(mf.sharedMesh))
            {
                Bounds wb = mr.bounds;
                bc.center = mr.transform.InverseTransformPoint(wb.center);
                Vector3 ax = mr.transform.InverseTransformVector(new Vector3(wb.extents.x, 0f, 0f));
                Vector3 ay = mr.transform.InverseTransformVector(new Vector3(0f, wb.extents.y, 0f));
                Vector3 az = mr.transform.InverseTransformVector(new Vector3(0f, 0f, wb.extents.z));
                Vector3 localSize = new Vector3(
                    (Mathf.Abs(ax.x) + Mathf.Abs(ay.x) + Mathf.Abs(az.x)) * 2f,
                    (Mathf.Abs(ax.y) + Mathf.Abs(ay.y) + Mathf.Abs(az.y)) * 2f,
                    (Mathf.Abs(ax.z) + Mathf.Abs(ay.z) + Mathf.Abs(az.z)) * 2f);
                bc.size = Vector3.Max(localSize, Vector3.one * 0.02f);
            }
            else
            {
                Bounds mb = mf.sharedMesh.bounds;
                bc.center = mb.center;
                bc.size = Vector3.Max(mb.size, Vector3.one * 0.02f);
            }
            bc.enabled = true;
            if (walkThrough)
            {
                if (!mr.GetComponent<WalkThroughPropTag>()) mr.gameObject.AddComponent<WalkThroughPropTag>();
                walkThroughCols.Add(bc);
                if (syncedPlayerCol) Physics.IgnoreCollision(bc, syncedPlayerCol, true);
            }
        }

        static bool ShouldIgnoreGameObject(Transform t)
        {
            return t.GetComponentInParent<ParticleSystem>() != null ||
                   t.GetComponentInParent<Combatant>() != null ||
                   t.GetComponentInParent<HumanoidRig>() != null ||
                   t.GetComponentInParent<WeaponController>() != null ||
                   t.GetComponentInParent<WorldWeapon>() != null ||
                   t.GetComponentInParent<WeaponPickup>() != null ||
                   t.GetComponentInParent<AbilityPickup>() != null ||
                   t.GetComponentInParent<Target>() != null ||
                   t.GetComponentInParent<MovingTarget>() != null ||
                   t.GetComponentInParent<Destructible>() != null ||
                   t.GetComponentInParent<DiscoHead>() != null ||
                   t.GetComponentInParent<Drone>() != null ||
                   t.GetComponentInParent<Grenade>() != null ||
                   t.GetComponentInParent<RocketProjectile>() != null ||
                   t.GetComponentInParent<PortalSurface>() != null ||
                   t.GetComponentInParent<PortalBeacon>() != null ||
                   t.GetComponentInParent<TimeDomeProp>() != null ||
                   t.GetComponentInParent<BounceZoneProp>() != null ||
                   t.GetComponentInParent<ZoneRing>() != null;
        }

        static bool HasAnyEnabledCollider(MeshRenderer mr)
        {
            foreach (var c in mr.GetComponentsInParent<Collider>())
                if (c != null && c.enabled && !c.isTrigger) return true;
            foreach (var c in mr.GetComponentsInChildren<Collider>())
                if (c != null && c.enabled && !c.isTrigger) return true;
            var lod = mr.GetComponentInParent<LODGroup>();
            if (lod != null)
            {
                foreach (var c in lod.GetComponentsInChildren<Collider>())
                    if (c != null && c.enabled && !c.isTrigger) return true;
            }
            return false;
        }

        static bool SkipAutoCollider(string name, Bounds wb)
        {
            Vector3 sz = wb.size;
            float maxD = Mathf.Max(sz.x, Mathf.Max(sz.y, sz.z));
            if (maxD < 0.10f || maxD > 18f) return true;
            if (sz.y < 0.08f && Mathf.Max(sz.x, sz.z) > 0.5f) return true;

            string n = (name ?? "").ToLowerInvariant();
            if (n.Contains("road") || n.Contains("lane") || n.Contains("stripe") || n.Contains("rut") ||
                n.Contains("puddle") || n.Contains("pond") || n.Contains("sea") || n.Contains("water") ||
                n.Contains("carpet") || n.Contains("neon") || n.Contains("ledwall") || n.Contains("wash") ||
                n.Contains("laser") || n.Contains("wire") || n.Contains("cable") || n.Contains("rope") ||
                n.Contains("ringline") || n.Contains("ringcircle") || n.Contains("quayedge") ||
                n.Contains("sleeper") || n.Contains("hazard") || n.Contains("shadow") ||
                n.Contains("decal") || n.Contains("lightcone") || n.Contains("fx_") ||
                n.Contains("ground_") || n.Contains("sand_") || n.Contains("reed"))
            {
                return true;
            }
            return false;
        }

        static bool IsLikelyAttachment(MeshRenderer mr)
        {
            if (IsAssemblyParent(mr.transform.parent))
            {
                Transform p = mr.transform.parent;
                for (int i = 0; i < p.childCount; i++)
                {
                    var ch = p.GetChild(i);
                    if (ch != mr.transform && ch.TryGetComponent<Collider>(out var c) && c.enabled && !c.isTrigger)
                        return true;
                }
            }
            return IsAttachmentPartName(mr.name);
        }

        static bool IsAssemblyParent(Transform p)
        {
            if (!p || p.childCount > 35) return false;
            string n = p.name.ToLowerInvariant();
            if (n == "environment" || n == "range" || n == "obstaclecourse" || n == "port" || n == "town" ||
                n == "warehouse" || n == "plant" || n == "village" || n == "disco" || n == "factory" ||
                n == "lobby" || n == "vipgallery" || n == "vipbalcony" || n == "room_main" || n == "room_red" ||
                n == "room_blue" || n == "dancefloor" || n == "ship" || n == "bounds" || n == "demonstration")
                return false;
            return true;
        }

        static bool IsAttachmentPartName(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            return n.Contains("rib") || n.Contains("frame") || n.Contains("doorbar") ||
                   n.Contains("crown") || n.Contains("needles") || n.Contains("leaf") || n.Contains("haytop") ||
                   n.Contains("boilerdome") || n.Contains("boilerband") || n.Contains("firebox") ||
                   n.Contains("fireglow") || n.Contains("gauge") || n.Contains("tankcap") ||
                   n.Contains("silotop") || n.Contains("siloladder") || n.Contains("siloring") ||
                   n.Contains("chimneyband") || n.Contains("chimneylight") ||
                   n.Contains("railmid") || n.Contains("railpost") || n.Contains("fencerail") ||
                   n.Contains("lamphead") || n.Contains("crossbar") || n.Contains("insulator") ||
                   n.Contains("bollardcap") || n.Contains("conestripe") || n.Contains("conebase") ||
                   n.Contains("exthead") || n.Contains("elecsign") || n.Contains("conduit") ||
                   n.Contains("windshield") || n.Contains("wheel") || n.Contains("chassis") ||
                   n.Contains("exhaust") || n.Contains("woofer") || n.Contains("flue") ||
                   n.Contains("shutter") || n.Contains("gable") || n.Contains("bellopening") ||
                   n.Contains("spire") || n.Contains("smalldome") || n.Contains("bridgewindows") ||
                   n.Contains("boothstripe") || n.Contains("windlass") || n.Contains("canopy") ||
                   n.Contains("goods") || n.Contains("deck") || n.Contains("mixer");
        }

        static bool IsPureDecoName(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            return n.Contains("crown") || n.Contains("needles") || n.Contains("leaf") || n.Contains("neon") ||
                   n.Contains("wire") || n.Contains("rope");
        }

        static Collider FindAttachmentHostCollider(MeshRenderer mr)
        {
            if (IsAssemblyParent(mr.transform.parent))
            {
                Transform p = mr.transform.parent;
                Collider bestSib = null;
                float bestDist = float.MaxValue;
                for (int i = 0; i < p.childCount; i++)
                {
                    var ch = p.GetChild(i);
                    if (ch == mr.transform) continue;
                    if (!ch.TryGetComponent<Collider>(out var c) || !c.enabled || c.isTrigger) continue;
                    if (IsLargeFloorCollider(c)) continue;
                    float d = (c.bounds.center - mr.bounds.center).sqrMagnitude;
                    if (d < bestDist) { bestDist = d; bestSib = c; }
                }
                if (bestSib) return bestSib;
            }

            Bounds wb = mr.bounds;
            string n = (mr.name ?? "").ToLowerInvariant();
            bool verticalSearch = n.Contains("crown") || n.Contains("needles") || n.Contains("leaf") ||
                                  n.Contains("crossbar") || n.Contains("insulator") || n.Contains("lamphead") ||
                                  n.Contains("chimney") || n.Contains("silo") || n.Contains("spire") ||
                                  n.Contains("smalldome") || n.Contains("bellopening");

            Vector3 searchCenter = wb.center;
            Vector3 searchHalf = wb.extents + Vector3.one * 0.35f;
            if (verticalSearch)
            {
                searchCenter += Vector3.down * 2.5f;
                searchHalf.y += 3.5f;
            }

            int cnt = Physics.OverlapBoxNonAlloc(searchCenter, searchHalf, overlapBuf, Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            Collider best = null;
            float bestD2 = float.MaxValue;
            for (int i = 0; i < cnt; i++)
            {
                var c = overlapBuf[i];
                if (!c || !c.enabled || c.isTrigger || c is TerrainCollider || c is CharacterController) continue;
                if (c.gameObject.layer == DebrisLayer) continue;
                if (IsLargeFloorCollider(c)) continue;
                if (c.GetComponentInParent<Combatant>() || c.GetComponentInParent<Destructible>()) continue;
                Vector3 cp = c is MeshCollider mc && !mc.convex ? c.bounds.ClosestPoint(wb.center) : c.ClosestPoint(wb.center);
                float d2 = (cp - wb.center).sqrMagnitude;
                if (d2 < bestD2) { bestD2 = d2; best = c; }
            }
            return best;
        }

        static bool IsLargeFloorCollider(Collider c)
        {
            if (c.transform.parent && c.transform.parent.name == "Bounds") return true;
            string n = c.name.ToLowerInvariant();
            if (n == "ground" || n == "floor" || n == "boundary") return true;
            Vector3 s = c.bounds.size;
            return s.x >= 12f && s.z >= 12f && s.y <= 1.5f;
        }

        // ------------------------------------------------------------------ Public Hooks

        public static void OnHit(RaycastHit hit, float rawDamage, Vector3 dir, Combatant attacker, string weapon, bool fromNetwork = false)
        {
            if (!Active || !hit.collider || rawDamage <= 0f) return;
            Ensure().ProcessHit(hit.collider, hit.point, hit.normal, dir, rawDamage, weapon, false, 0f, fromNetwork, attacker);
        }

        public static void OnExplosion(Vector3 pos, float radius, float damage, float push, Combatant attacker, string weapon, bool fromNetwork = false)
        {
            if (!Active || damage <= 0f || radius <= 0.05f) return;
            Ensure().ProcessExplosion(pos, radius, damage, push, weapon, fromNetwork, attacker);
        }

        public static void NotifyBreach(Combatant attacker, Vector3 pos)
        {
            if (!attacker) return;
            var root = attacker.Root;
            root.lastBreachTime = Time.time;
            root.lastBreachPos = pos;
        }

        public static void ApplyNetworkDamage(Vector3 point, Vector3 normal, Vector3 dir, float amount, string weapon, bool isBlast, float radius)
        {
            if (!Active) return;
            var wd = Ensure();
            if (isBlast)
            {
                wd.ProcessExplosion(point, radius, amount, 10f, weapon, true);
                return;
            }
            Vector3 origin = point - dir.normalized * 0.25f;
            if (Physics.Raycast(origin, dir.normalized, out RaycastHit hit, 1.2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                wd.ProcessHit(hit.collider, hit.point, hit.normal, dir, amount, weapon, false, 0f, true);
        }

        public static void EnsureSolidGroundAt(Vector3 pos)
        {
            if (!Instance) return;
            for (int i = Instance.reassemblies.Count - 1; i >= 0; i--)
            {
                var g = Instance.reassemblies[i];
                if (!g.isFloor) continue;
                Bounds b = g.worldSafetyBounds;
                if (pos.x >= b.min.x - 1f && pos.x <= b.max.x + 1f &&
                    pos.z >= b.min.z - 1f && pos.z <= b.max.z + 1f &&
                    Mathf.Abs(pos.y - b.max.y) < 3f)
                {
                    Instance.FinishReassembly(i);
                }
            }
        }

        public static void RecordCoverCrack(Destructible d, Renderer[] renderers, Vector3 worldPoint, float radius, float progress, bool heat, Color baseColor)
        {
            if (!Active || !d || renderers == null || renderers.Length == 0) return;
            Ensure().RecordCoverCrackInternal(d, renderers, worldPoint, radius, progress, heat, baseColor);
        }

        public static void UpdateCoverCrackProgress(Destructible d, float progress)
        {
            if (!Instance || !d) return;
            if (Instance.coverCracks.TryGetValue(d, out var cs))
            {
                for (int i = 0; i < cs.impacts.Count; i++)
                    cs.impacts[i].progress = Mathf.Clamp01(0.22f + progress * 0.78f);
                cs.dirty = true;
            }
        }

        public static void ClearCoverCracks(Destructible d)
        {
            if (!Instance || !d) return;
            if (Instance.coverCracks.TryGetValue(d, out var cs))
            {
                foreach (var ov in cs.overlays) if (ov.go) Destroy(ov.go);
                cs.overlays.Clear();
                cs.impacts.Clear();
                Instance.coverCracks.Remove(d);
            }
        }

        public static void NotifyStructureBrokenAbove(Bounds worldBounds)
        {
            if (Instance) Instance.TriggerSupportCascadeAbove(worldBounds, null);
        }

        // ------------------------------------------------------------------ Weapon & Material Tuning

        public static float GetWeaponMultiplier(string weapon, DestructMaterial mat, bool isExplosion)
        {
            var catDef = WeaponCatalog.Get(weapon);
            if (weapon == "РПГ-7" || weapon == "Ягодичная ракета" || weapon == DiscoClub.RocketWeapon ||
                weapon == AbilityDB.BombHeadWeapon || (catDef != null && catDef.category == WeaponCategory.Launcher))
            {
                return mat switch
                {
                    DestructMaterial.Glass => 5.5f,
                    DestructMaterial.Wood => 4.2f,
                    DestructMaterial.Metal => 3.2f,
                    _ => 3.6f
                };
            }
            if (isExplosion || weapon == "Граната" || weapon == Drone.WeaponBoom || weapon == BombMode.BombWeapon ||
                (!string.IsNullOrEmpty(weapon) && weapon.Contains("Гранат")))
            {
                return mat switch
                {
                    DestructMaterial.Glass => 5.0f,
                    DestructMaterial.Wood => 3.8f,
                    DestructMaterial.Metal => 2.8f,
                    _ => 3.2f
                };
            }
            if (weapon == AbilityDB.OrbitalBeamWeapon || weapon == AbilityDB.BlackHoleWeapon)
                return mat == DestructMaterial.Glass ? 5.5f : 3.5f;

            if (weapon == "Лазерный взгляд")
            {
                return mat switch
                {
                    DestructMaterial.Glass => 4.2f,
                    DestructMaterial.Wood => 2.6f,
                    DestructMaterial.Metal => 2.4f,
                    _ => 2.0f
                };
            }

            if (weapon == HammerWeaponName)
                return 40f;

            if (weapon == "Меч")
            {
                return mat switch
                {
                    DestructMaterial.Glass => 4.5f,
                    DestructMaterial.Wood => 2.8f,
                    DestructMaterial.PlasterBrick => 0.75f,
                    DestructMaterial.Concrete => 0.45f,
                    DestructMaterial.Metal => 0.28f,
                    _ => 1f
                };
            }

            if (weapon == "Нож" || weapon == "Боевой нож" || weapon == "Штык-нож")
            {
                return mat switch
                {
                    DestructMaterial.Glass => 4.0f,
                    DestructMaterial.Wood => 2.0f,
                    DestructMaterial.PlasterBrick => 0.5f,
                    DestructMaterial.Concrete => 0.3f,
                    DestructMaterial.Metal => 0.16f,
                    _ => 0.6f
                };
            }

            var def = catDef;
            if (def != null)
            {
                switch (def.category)
                {
                    case WeaponCategory.Launcher:
                        return mat == DestructMaterial.Glass ? 5.0f : 3.2f;
                    case WeaponCategory.Shotgun:
                        return mat switch
                        {
                            DestructMaterial.Glass => 3.6f,
                            DestructMaterial.Wood => 2.25f,
                            DestructMaterial.Metal => 0.9f,
                            _ => 1.75f
                        };
                    case WeaponCategory.Marksman:
                        return mat switch
                        {
                            DestructMaterial.Glass => 3.2f,
                            DestructMaterial.Wood => 1.85f,
                            DestructMaterial.Metal => 1.45f,
                            _ => 1.6f
                        };
                    case WeaponCategory.Assault:
                        return mat switch
                        {
                            DestructMaterial.Glass => 2.5f,
                            DestructMaterial.Wood => 1.3f,
                            DestructMaterial.Metal => 0.72f,
                            _ => 1.0f
                        };
                    case WeaponCategory.SMG:
                        return mat switch
                        {
                            DestructMaterial.Glass => 2.2f,
                            DestructMaterial.Wood => 1.0f,
                            DestructMaterial.Metal => 0.45f,
                            _ => 0.72f
                        };
                    case WeaponCategory.Pistol:
                        bool heavy = weapon == "Desert Eagle" || weapon == "R-357" || weapon == "Kimber K6s" || weapon == "Ракетница";
                        float baseMul = heavy ? 1.1f : 0.55f;
                        return mat switch
                        {
                            DestructMaterial.Glass => 2.4f,
                            DestructMaterial.Wood => baseMul * 1.35f,
                            DestructMaterial.Metal => baseMul * 0.5f,
                            _ => baseMul
                        };
                }
            }

            return mat == DestructMaterial.Glass ? 2.5f : 1f;
        }

        public static float GetBreachRadius(string weapon, bool isExplosion, float blastRadius = 0f)
        {
            if (weapon == BombMode.BombWeapon || weapon == AbilityDB.OrbitalBeamWeapon || weapon == AbilityDB.BlackHoleWeapon)
                return 3.15f;
            if (weapon == "РПГ-7" || weapon == "Ягодичная ракета" || weapon == DiscoClub.RocketWeapon || weapon == AbilityDB.BombHeadWeapon)
                return 2.65f;
            if (weapon == "Граната" || weapon == Drone.WeaponBoom || (!string.IsNullOrEmpty(weapon) && weapon.Contains("Гранат")))
                return 1.75f;

            var def = WeaponCatalog.Get(weapon);
            if (def != null)
            {
                switch (def.category)
                {
                    case WeaponCategory.Launcher: return 2.65f;
                    case WeaponCategory.Shotgun: return 1.22f;
                    case WeaponCategory.Marksman: return weapon == "Barrett M82" ? 1.25f : 1.05f;
                    case WeaponCategory.Assault: return weapon == "M249" ? 1.05f : 0.92f;
                    case WeaponCategory.SMG: return 0.66f;
                    case WeaponCategory.Pistol:
                        bool heavy = weapon == "Desert Eagle" || weapon == "R-357" || weapon == "Kimber K6s" || weapon == "Ракетница";
                        return heavy ? 0.68f : 0.50f;
                }
            }

            if (isExplosion)
                return blastRadius > 0.1f ? Mathf.Clamp(blastRadius * 0.28f, 1.45f, 2.50f) : 1.75f;
            if (weapon == "Лазерный взгляд")
                return 1.05f;
            if (weapon == HammerWeaponName)
                return 1.38f;
            if (weapon == "Меч")
                return 0.62f;
            if (weapon == "Нож" || weapon == "Боевой нож" || weapon == "Штык-нож")
                return 0.45f;

            return 0.65f;
        }

        static float BaseHealthForMaterial(DestructMaterial mat) => mat switch
        {
            DestructMaterial.Glass => 32f,
            DestructMaterial.Wood => 92f,
            DestructMaterial.PlasterBrick => 142f,
            DestructMaterial.Concrete => 210f,
            DestructMaterial.Metal => 295f,
            _ => 180f
        };

        // ------------------------------------------------------------------ Filtering & Classification

        static bool IsDestructibleCollider(Collider col)
        {
            if (!col || !col.enabled || col.isTrigger) return false;
            if (col is TerrainCollider || col is CharacterController) return false;
            if (col.gameObject.layer == DebrisLayer || col.gameObject.name == "MeshCrackOverlay") return false;
            if (col.GetComponent<WorldChunkTag>()) return false;
            if (col.GetComponent<SubColliderLink>()) return true;

            var lod = col.GetComponentInParent<LODGroup>();
            if (lod != null)
            {
                string cname = col.name;
                if (cname.EndsWith("_LOD1") || cname.EndsWith("_LOD2") || cname.EndsWith("_LOD3"))
                    return false;
                var selfRend = col.GetComponent<Renderer>();
                if (selfRend != null)
                {
                    var lods = lod.GetLODs();
                    if (lods != null && lods.Length > 1 && lods[0].renderers != null && lods[0].renderers.Length > 0)
                    {
                        if (System.Array.IndexOf(lods[0].renderers, selfRend) < 0)
                            return false;
                    }
                }
            }

            // Never break invisible arena Bounds walls/catch floor or Map_House solid earth foundation
            if (col.transform.parent && col.transform.parent.name == "Bounds") return false;
            string n = col.name;
            if (n == "BaseGround") return false;
            if (n == "Floor" || n == "North" || n == "South" || n == "East" || n == "West" || n == "Boundary")
            {
                if (!col.GetComponent<Renderer>() && !col.GetComponentInChildren<Renderer>())
                    return false;
            }

            bool hasGroupRends = Instance != null && Instance.groupRenderersByCollider.ContainsKey(col);
            if (!hasGroupRends && FindVisualRenderer(col) == null)
                return false;

            if (col.GetComponentInParent<Combatant>() ||
                col.GetComponentInParent<HumanoidRig>() ||
                col.GetComponent<Hitbox>() ||
                col.GetComponentInParent<PlayerMotor>() ||
                col.GetComponentInParent<CharacterController>() ||
                col.GetComponentInParent<CombatBot>() ||
                col.GetComponentInParent<TrainingBot>() ||
                col.GetComponentInParent<NetProxy>() ||
                col.GetComponentInParent<Ragdoll>() ||
                col.GetComponentInParent<Target>() ||
                col.GetComponentInParent<MovingTarget>() ||
                col.GetComponentInParent<WeaponPickup>() ||
                col.GetComponentInParent<AbilityPickup>() ||
                col.GetComponentInParent<WorldWeapon>() ||
                col.GetComponentInParent<Destructible>() ||
                col.GetComponentInParent<Drone>() ||
                col.GetComponentInParent<Grenade>() ||
                col.GetComponentInParent<RocketProjectile>() ||
                col.GetComponentInParent<PortalSurface>() ||
                col.GetComponentInParent<PortalBeacon>() ||
                col.GetComponentInParent<TimeDomeProp>() ||
                col.GetComponentInParent<BounceZoneProp>() ||
                col.GetComponentInParent<ZoneRing>() ||
                col.GetComponentInParent<DiscoHead>() ||
                col.GetComponentInParent<PhysicsDebris>())
            {
                return false;
            }

            return true;
        }

        static Renderer FindVisualRenderer(Collider col)
        {
            if (Instance != null && Instance.groupRenderersByCollider.TryGetValue(col, out var grp) && grp.Count > 0)
            {
                for (int i = 0; i < grp.Count; i++) if (grp[i] && grp[i].enabled) return grp[i];
            }
            var r = col.GetComponent<Renderer>();
            if (r && r.enabled) return r;
            foreach (var cr in col.GetComponentsInChildren<Renderer>())
                if (cr && cr.enabled && cr.gameObject.name != "MeshCrackOverlay") return cr;
            var lod = col.GetComponentInParent<LODGroup>();
            if (lod != null)
            {
                var lods = lod.GetLODs();
                if (lods != null && lods.Length > 0 && lods[0].renderers != null)
                    for (int i = 0; i < lods[0].renderers.Length; i++)
                        if (lods[0].renderers[i] && lods[0].renderers[i].enabled) return lods[0].renderers[i];
            }
            if (col.transform.parent)
            {
                r = col.transform.parent.GetComponent<Renderer>();
                if (r && r.enabled) return r;
            }
            return null;
        }

        static DestructMaterial ClassifyMaterial(Collider col, Renderer rend)
        {
            var tag = col.GetComponentInParent<SurfaceTag>();
            if (tag)
            {
                if (tag.kind == SurfaceKind.Wood) return DestructMaterial.Wood;
                if (tag.kind == SurfaceKind.Metal) return DestructMaterial.Metal;
            }

            Material mat = rend ? rend.sharedMaterial : null;
            if (mat)
            {
                if (mat.HasProperty("_Surface") && mat.GetFloat("_Surface") > 0.5f)
                    return DestructMaterial.Glass;
                if (mat.renderQueue >= 2900)
                    return DestructMaterial.Glass;
            }

            string combined = (col.name + " " + (rend ? rend.name : "") + " " + (mat ? mat.name : "")).ToLowerInvariant();
            if (combined.Contains("glass") || combined.Contains("window") || combined.Contains("pane"))
                return DestructMaterial.Glass;
            if (combined.Contains("wood") || combined.Contains("crate") || combined.Contains("plank") ||
                combined.Contains("pallet") || combined.Contains("table") || combined.Contains("fence") ||
                combined.Contains("picket") || combined.Contains("door") || combined.Contains("chair") ||
                combined.Contains("bench") || combined.Contains("tree") || combined.Contains("pine") ||
                combined.Contains("palm") || combined.Contains("log") || combined.Contains("box_") ||
                combined.Contains("cardboard") || combined.Contains("parcel") || combined.Contains("hay"))
                return DestructMaterial.Wood;
            if (combined.Contains("metal") || combined.Contains("steel") || combined.Contains("iron") ||
                combined.Contains("container") || combined.Contains("barrel") || combined.Contains("tank") ||
                combined.Contains("pipe") || combined.Contains("rail") || combined.Contains("truss") ||
                combined.Contains("beam") || combined.Contains("car") || combined.Contains("truck") ||
                combined.Contains("heli") || combined.Contains("crane") || combined.Contains("shelf") ||
                combined.Contains("shelving") || combined.Contains("boiler") || combined.Contains("silo") ||
                combined.Contains("conveyor") || combined.Contains("generator") || combined.Contains("locker"))
                return DestructMaterial.Metal;
            if (combined.Contains("brick") || combined.Contains("plaster") || combined.Contains("sand") ||
                combined.Contains("clay") || combined.Contains("tile") || combined.Contains("wall"))
                return combined.Contains("brick") || combined.Contains("sand") || combined.Contains("plaster")
                    ? DestructMaterial.PlasterBrick : DestructMaterial.Concrete;

            if (mat && mat.HasProperty("_Metallic") && mat.GetFloat("_Metallic") > 0.55f)
                return DestructMaterial.Metal;

            return DestructMaterial.Concrete;
        }

        static bool IsAtlasOrUnwrappedMaterial(Material mat, Collider col)
        {
            if (!mat) return true;
            Texture tex = mat.HasProperty("_BaseMap") ? mat.GetTexture("_BaseMap")
                        : (mat.HasProperty("_MainTex") ? mat.GetTexture("_MainTex") : null);
            if (!tex) return false;

            string combined = (mat.name + " " + tex.name).ToLowerInvariant();
            if (combined.Contains("lowpoly") || combined.Contains("fpsmap") || combined.Contains("lp_fps") ||
                combined.Contains("palette") || combined.Contains("atlas") || combined.Contains("textures") ||
                combined.Contains("_main") || combined.Contains("_diff") || combined.Contains("albedo"))
            {
                return true;
            }

            if (col is MeshCollider) return true;
            if (col is BoxCollider)
            {
                var mf = col.GetComponent<MeshFilter>();
                if (mf && mf.sharedMesh && mf.sharedMesh.name != "Cube")
                    return true;
            }
            return false;
        }

        static Color GuessNaturalColor(string objName, DestructMaterial mat, Color rawColor)
        {
            if (mat == DestructMaterial.Glass)
                return new Color(0.72f, 0.88f, 0.96f, 0.72f);

            string n = (objName ?? "").ToLowerInvariant();
            Color guessed;
            if (n.Contains("plant") || n.Contains("bush") || n.Contains("flower") || n.Contains("grass") || n.Contains("leaf") || n.Contains("hedge"))
                guessed = new Color(0.36f, 0.44f, 0.26f, 1f);
            else if (n.Contains("palm") || n.Contains("tree") || n.Contains("pine") || n.Contains("log") || n.Contains("trunk"))
                guessed = new Color(0.46f, 0.33f, 0.21f, 1f);
            else if (mat == DestructMaterial.Wood || n.Contains("box") || n.Contains("crate") || n.Contains("pallet") ||
                     n.Contains("desk") || n.Contains("door") || n.Contains("window") || n.Contains("fence") ||
                     n.Contains("bench") || n.Contains("chair") || n.Contains("table") || n.Contains("plank"))
                guessed = new Color(0.58f, 0.42f, 0.26f, 1f);
            else if (n.Contains("pot") || n.Contains("jug") || n.Contains("vase") || n.Contains("brick") || n.Contains("tile") || n.Contains("roof"))
                guessed = new Color(0.68f, 0.45f, 0.32f, 1f);
            else if (mat == DestructMaterial.PlasterBrick || n.Contains("house") || n.Contains("wall") || n.Contains("sand") ||
                     n.Contains("bazaar") || n.Contains("well") || n.Contains("arch") || n.Contains("market") || n.Contains("stair") || n.Contains("bag"))
                guessed = new Color(0.74f, 0.63f, 0.48f, 1f);
            else if (mat == DestructMaterial.Metal || n.Contains("car") || n.Contains("truck") || n.Contains("container") ||
                     n.Contains("barrel") || n.Contains("pipe") || n.Contains("pole") || n.Contains("power") || n.Contains("lamp") ||
                     n.Contains("sign") || n.Contains("atm") || n.Contains("barrier") || n.Contains("shelf") || n.Contains("tank"))
                guessed = new Color(0.43f, 0.46f, 0.50f, 1f);
            else
                guessed = new Color(0.57f, 0.55f, 0.51f, 1f);

            bool tintedRaw = (Mathf.Abs(rawColor.r - 1f) + Mathf.Abs(rawColor.g - 1f) + Mathf.Abs(rawColor.b - 1f)) > 0.15f;
            return tintedRaw ? Color.Lerp(guessed, rawColor, 0.5f) : guessed;
        }

        static bool HasStructuralKeyword(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            return n.Contains("wall") || n.Contains("floor") || n.Contains("ground") || n.Contains("road") ||
                   n.Contains("street") || n.Contains("asphalt") || n.Contains("slab") || n.Contains("deck") ||
                   n.Contains("roof") || n.Contains("ceiling") || n.Contains("house") || n.Contains("building") ||
                   n.Contains("corridor") || n.Contains("hangar") || n.Contains("tent") || n.Contains("mountain") ||
                   n.Contains("hill") || n.Contains("cliff") || n.Contains("rock_") || n.Contains("bridge") ||
                   n.Contains("platform") || n.Contains("train") || n.Contains("wagon") || n.Contains("trailer") ||
                   n.Contains("container") || n.Contains("tank") || n.Contains("chimney") || n.Contains("boiler") ||
                   n.Contains("silo") || n.Contains("reservoir") || n.Contains("conveyor") || n.Contains("stair");
        }

        StructureState GetOrCreateState(Collider col)
        {
            if (col.TryGetComponent<SubColliderLink>(out var link) && byId.TryGetValue(link.structureId, out var linked))
                return linked;

            if (byCollider.TryGetValue(col, out var existing))
                return existing;

            var rend = FindVisualRenderer(col);
            if (!rend) return null;

            Bounds wb = col.bounds;
            Vector3 ws = wb.size;
            float maxDim = Mathf.Max(ws.x, Mathf.Max(ws.y, ws.z));
            float boxVol = ws.x * ws.y * ws.z;

            var mc = col as MeshCollider;
            var bc = col as BoxCollider;
            var lod = col.GetComponentInParent<LODGroup>();

            Vector3 ls = col.transform.lossyScale;
            Vector3 absScale = new Vector3(Mathf.Max(0.01f, Mathf.Abs(ls.x)), Mathf.Max(0.01f, Mathf.Abs(ls.y)), Mathf.Max(0.01f, Mathf.Abs(ls.z)));

            Bounds origLocal;
            if (bc != null)
            {
                origLocal = new Bounds(bc.center, bc.size);
            }
            else if (mc != null && mc.sharedMesh != null)
            {
                origLocal = mc.sharedMesh.bounds;
            }
            else
            {
                Vector3 localSize = new Vector3(ws.x / absScale.x, ws.y / absScale.y, ws.z / absScale.z);
                Vector3 localCenter = col.transform.InverseTransformPoint(wb.center);
                origLocal = new Bounds(localCenter, localSize);
            }

            bool isStructural = maxDim > 2.2f && (HasStructuralKeyword(col.name) || HasStructuralKeyword(rend.name));
            var ownMf = col.GetComponent<MeshFilter>();
            int activeChildRends = 0;
            bool hasIndividualMesh = false;
            foreach (var cr in col.GetComponentsInChildren<MeshRenderer>(false))
            {
                if (!cr || !cr.enabled || cr.gameObject.name == "MeshCrackOverlay") continue;
                activeChildRends++;
                if (!hasIndividualMesh)
                {
                    if (cr.TryGetComponent<MeshCollider>(out var cmc) && cmc.sharedMesh && !IsCombinedBatchMesh(cmc.sharedMesh))
                        hasIndividualMesh = true;
                    else if (cr.TryGetComponent<MeshFilter>(out var cmf) && cmf.sharedMesh && !IsCombinedBatchMesh(cmf.sharedMesh))
                        hasIndividualMesh = true;
                }
            }
            if (!hasIndividualMesh && mc != null && mc.sharedMesh != null && !IsCombinedBatchMesh(mc.sharedMesh))
                hasIndividualMesh = true;

            bool singleBoxMesh = bc != null && !groupRenderersByCollider.ContainsKey(col) &&
                                 ((ownMf != null && ownMf.sharedMesh != null && !IsCombinedBatchMesh(ownMf.sharedMesh) &&
                                   ownMf.sharedMesh.vertexCount <= 24 && activeChildRends <= 1) ||
                                  !hasIndividualMesh);

            StructureMode mode;
            if (!isStructural && maxDim <= 3.2f && boxVol <= 12.0f)
            {
                mode = StructureMode.WholeProp;
            }
            else if (singleBoxMesh)
            {
                mode = StructureMode.BoxCarve;
            }
            else
            {
                mode = StructureMode.MeshCarve;
            }

            var matKind = ClassifyMaterial(col, rend);
            Material primaryMat = rend.sharedMaterial;
            Color baseCol = new Color(0.6f, 0.6f, 0.6f, 1f);
            if (primaryMat)
            {
                if (primaryMat.HasProperty("_BaseColor")) baseCol = primaryMat.GetColor("_BaseColor");
                else if (primaryMat.HasProperty("_Color")) baseCol = primaryMat.GetColor("_Color");
            }
            bool useProcOuter = IsAtlasOrUnwrappedMaterial(primaryMat, col);
            if (useProcOuter)
                baseCol = GuessNaturalColor(col.name + " " + rend.name, matKind, baseCol);

            float vol = Mathf.Clamp(boxVol, 0.25f, 12f);
            float propScale = mode == StructureMode.WholeProp ? Mathf.Lerp(0.6f, 1.35f, Mathf.InverseLerp(0.3f, 8f, vol)) : 1f;
            float baseHp = BaseHealthForMaterial(matKind) * propScale;

            var st = new StructureState
            {
                id = nextStructId++,
                origCollider = col,
                origRenderer = rend,
                lodGroup = lod,
                origMeshFilter = ownMf ? ownMf : rend.GetComponent<MeshFilter>(),
                origRigidbody = col.GetComponent<Rigidbody>(),
                origObstacle = col.GetComponent<NavMeshObstacle>(),
                mode = mode,
                material = matKind,
                isFloor = IsFloorStructure(col, origLocal, absScale, mode),
                useProceduralOuter = useProcOuter,
                baseColor = baseCol,
                origLocalBounds = origLocal,
                absLossyScale = absScale,
                origMaterials = rend.sharedMaterials,
                origColliderMesh = mc ? mc.sharedMesh : null,
                wholeHealth = baseHp,
                wholeMaxHealth = baseHp,
                savedPos = col.transform.position,
                savedRot = col.transform.rotation,
                origStatic = col.gameObject.isStatic,
            };

            // Collect renderers/colliders for LODs, group colliders, and MeshCarve parts
            if (groupRenderersByCollider.TryGetValue(col, out var grpRends))
            {
                st.origRenderers = grpRends.ToArray();
            }
            else if (lod != null)
            {
                var allRends = lod.GetComponentsInChildren<Renderer>(true);
                st.origRenderers = allRends;
                st.extraLodCols = lod.GetComponentsInChildren<Collider>(true);
                var lods = lod.GetLODs();
                var lod0Set = new HashSet<Renderer>();
                if (lods != null && lods.Length > 0 && lods[0].renderers != null)
                    foreach (var r0 in lods[0].renderers) if (r0) lod0Set.Add(r0);
                var sec = new List<Renderer>();
                foreach (var r in allRends) if (r && !lod0Set.Contains(r)) sec.Add(r);
                st.secondaryLodRenderers = sec.ToArray();
            }
            else
            {
                var childRends = new List<Renderer>();
                foreach (var r in col.GetComponentsInChildren<Renderer>(true))
                    if (r && r.enabled && r.gameObject.name != "MeshCrackOverlay") childRends.Add(r);
                st.origRenderers = childRends.Count > 0 ? childRends.ToArray() : new[] { rend };
            }

            if (uncollidedAttachments.TryGetValue(col, out var attachList))
            {
                for (int i = 0; i < attachList.Count; i++)
                {
                    var ar = attachList[i];
                    if (ar && ar.enabled)
                        st.attachments.Add(new AttachmentItem { rend = ar, initialWorldBounds = ar.bounds });
                }
            }

            if (mode == StructureMode.MeshCarve)
            {
                PopulateMeshCarveParts(st);
                if (st.meshParts.Count == 0)
                {
                    st.mode = StructureMode.WholeProp;
                    st.isFloor = false;
                }
            }

            byCollider[col] = st;
            byId[st.id] = st;
            return st;
        }

        static void PopulateMeshCarveParts(StructureState st)
        {
            var uniqueMfs = new List<MeshFilter>();
            var seen = new HashSet<MeshFilter>();

            void TryAddMf(MeshFilter mf, MeshRenderer mr)
            {
                if (!mf || !mr || !mr.enabled) return;
                if (mf.gameObject.name == "MeshCrackOverlay") return;
                if (seen.Add(mf))
                {
                    Mesh srcMesh = mf.sharedMesh;
                    if (!srcMesh || IsCombinedBatchMesh(srcMesh))
                    {
                        srcMesh = null;
                        if (mf.TryGetComponent<MeshCollider>(out var pmc) && pmc.sharedMesh && !IsCombinedBatchMesh(pmc.sharedMesh))
                            srcMesh = pmc.sharedMesh;
                        else if (mf == st.origMeshFilter && st.origColliderMesh && !IsCombinedBatchMesh(st.origColliderMesh))
                            srcMesh = st.origColliderMesh;
                        else if ((mf == st.origMeshFilter || mf.transform == st.origCollider.transform) && st.origCollider is CapsuleCollider)
                            srcMesh = Instance != null ? Instance.GetCachedCylinderMesh() : null;
                    }
                    if (!srcMesh) return;

                    var cached = FractureMeshGen.CaptureMeshData(srcMesh);
                    if (cached != null)
                    {
                        uniqueMfs.Add(mf);
                        st.meshParts.Add(new MeshPartState
                        {
                            mf = mf,
                            mr = mr,
                            origMats = mr.sharedMaterials,
                            cachedMesh = cached
                        });
                    }
                }
            }

            if (groupRenderersByColliderAvailable(st))
            {
                for (int i = 0; i < st.origRenderers.Length; i++)
                {
                    var mr = st.origRenderers[i] as MeshRenderer;
                    if (mr) TryAddMf(mr.GetComponent<MeshFilter>(), mr);
                }
                return;
            }

            if (st.lodGroup != null)
            {
                var lods = st.lodGroup.GetLODs();
                if (lods != null && lods.Length > 0 && lods[0].renderers != null)
                {
                    for (int i = 0; i < lods[0].renderers.Length; i++)
                    {
                        var mr = lods[0].renderers[i] as MeshRenderer;
                        if (mr) TryAddMf(mr.GetComponent<MeshFilter>(), mr);
                    }
                }
            }

            if (st.meshParts.Count == 0)
            {
                var col = st.origCollider;
                var ownMr = col.GetComponent<MeshRenderer>();
                var ownMf = col.GetComponent<MeshFilter>();
                if (ownMr && ownMr.enabled && ownMf) TryAddMf(ownMf, ownMr);

                foreach (var mr in col.GetComponentsInChildren<MeshRenderer>(false))
                {
                    if (!mr || !mr.enabled || mr.gameObject.name == "MeshCrackOverlay") continue;
                    var ownC = mr.GetComponent<Collider>();
                    if (ownC && ownC != col) continue;
                    TryAddMf(mr.GetComponent<MeshFilter>(), mr);
                }

                if (st.meshParts.Count == 0 && col.transform.parent)
                {
                    var pMr = col.transform.parent.GetComponent<MeshRenderer>();
                    var pMf = col.transform.parent.GetComponent<MeshFilter>();
                    if (pMr && pMr.enabled && pMf) TryAddMf(pMf, pMr);
                }
            }

            static bool groupRenderersByColliderAvailable(StructureState s) =>
                Instance != null && Instance.groupRenderersByCollider.ContainsKey(s.origCollider);
        }

        // ------------------------------------------------------------------ Hit & Explosion Handling

        void ProcessHit(Collider col, Vector3 point, Vector3 normal, Vector3 dir, float rawDamage, string weapon, bool isBlast, float blastRadius, bool fromNetwork, Combatant attacker = null)
        {
            if (!IsDestructibleCollider(col)) return;
            var st = GetOrCreateState(col);
            if (st == null) return;
            if (st.mode == StructureMode.WholeProp && st.wholeBroken) return;

            if (!fromNetwork && Net.Active)
                NetGame.SendWorldDamage(point, normal, dir, rawDamage, weapon, isBlast, blastRadius);

            bool isHammer = weapon == HammerWeaponName;
            float mult = GetWeaponMultiplier(weapon, st.material, isBlast);
            float dmg = isHammer ? Mathf.Max(rawDamage * mult, 10000f) : rawDamage * mult;
            float rad = GetBreachRadius(weapon, isBlast, blastRadius);
            bool heat = isBlast || weapon == "Лазерный взгляд" || weapon == AbilityDB.OrbitalBeamWeapon;

            if (st.mode == StructureMode.WholeProp)
            {
                st.wholeHealth -= dmg;
                float prog = 1f - Mathf.Clamp01(st.wholeHealth / st.wholeMaxHealth);
                SpawnHitChips(point, normal, st.material, st.baseColor, 4);
                float crackR = Mathf.Max(0.45f, Mathf.Min(1.25f, col.bounds.size.magnitude * 0.42f));
                AddOrUpdateCrackImpact(st, point, crackR, prog, heat, 0);

                int stage = prog >= 0.68f ? 2 : prog >= 0.32f ? 1 : 0;
                if (stage > st.wholeCrackStage && st.wholeHealth > 0f)
                {
                    st.wholeCrackStage = stage;
                    ProcAudio.PlayAt(Sfx.Crack, point, 0.55f, 0.1f);
                }

                if (st.wholeHealth <= 0f)
                {
                    BreakWholeProp(st, dir, point, dmg);
                    NotifyBreach(attacker, point);
                }
                return;
            }

            // Partial destruction: find or create DamageZone
            Transform tr = st.origCollider.transform;
            Vector3 localPt = tr.InverseTransformPoint(point);
            DamageZone zone = null;
            float bestD2 = float.MaxValue;
            for (int i = 0; i < st.zones.Count; i++)
            {
                var z = st.zones[i];
                float d2 = (Vector3.Scale(z.localCenter - localPt, st.absLossyScale)).sqrMagnitude;
                float mergeR = Mathf.Max(z.worldRadius, rad) * 0.9f;
                if (d2 <= mergeR * mergeR && d2 < bestD2)
                {
                    bestD2 = d2;
                    zone = z;
                }
            }

            if (zone == null)
            {
                float floorMult = IsHouseMap ? 1.4f : FloorHealthMultiplier;
                float zoneHp = BaseHealthForMaterial(st.material) * (st.isFloor ? floorMult : 1f);
                float avgScale = (st.absLossyScale.x + st.absLossyScale.y + st.absLossyScale.z) / 3f;
                zone = new DamageZone
                {
                    id = nextZoneId++,
                    localCenter = localPt,
                    localRadius = rad / Mathf.Max(0.01f, avgScale),
                    worldRadius = rad,
                    health = zoneHp,
                    maxHealth = zoneHp
                };
                st.zones.Add(zone);
            }
            else if (rad > zone.worldRadius)
            {
                float avgScale = (st.absLossyScale.x + st.absLossyScale.y + st.absLossyScale.z) / 3f;
                zone.worldRadius = rad;
                zone.localRadius = rad / Mathf.Max(0.01f, avgScale);
            }

            zone.health -= dmg;
            float zProg = 1f - Mathf.Clamp01(zone.health / zone.maxHealth);
            SpawnHitChips(point, normal, st.material, st.baseColor, 4);
            AddOrUpdateCrackImpact(st, tr.TransformPoint(zone.localCenter), zone.worldRadius * 0.95f, zProg, heat, zone.id);

            int zStage = zProg >= 0.68f ? 2 : zProg >= 0.32f ? 1 : 0;
            if (zStage > zone.crackStage && zone.health > 0f)
            {
                zone.crackStage = zStage;
                ProcAudio.PlayAt(Sfx.Crack, point, 0.6f, 0.1f);
            }

            if (zone.health <= 0f)
            {
                st.zones.Remove(zone);
                RemoveCrackImpactsForZone(st, zone.id);
                CarveHole(st, point, normal, dir, zone.worldRadius, dmg, isBlast);
                NotifyBreach(attacker, point);
            }
        }

        void ProcessExplosion(Vector3 pos, float radius, float damage, float push, string weapon, bool fromNetwork, Combatant attacker = null)
        {
            if (!fromNetwork && Net.Active)
                NetGame.SendWorldDamage(pos, Vector3.up, Vector3.down, damage, weapon, true, radius);

            int count = Physics.OverlapSphereNonAlloc(pos, radius * 1.15f, overlapBuf, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var visitedStructures = new HashSet<int>();
            var candidates = new List<(Collider col, StructureState st, Vector3 cp, float dist)>(16);

            for (int i = 0; i < count; i++)
            {
                var c = overlapBuf[i];
                if (!IsDestructibleCollider(c)) continue;

                var st = GetOrCreateState(c);
                if (st == null || !visitedStructures.Add(st.id)) continue;

                Vector3 cp = c is MeshCollider mc && !mc.convex ? c.bounds.ClosestPoint(pos) : c.ClosestPoint(pos);
                float dist = Vector3.Distance(pos, cp);
                if (dist > radius * 1.15f) continue;

                candidates.Add((c, st, cp, dist));
            }

            candidates.Sort((a, b) => a.dist.CompareTo(b.dist));
            int limit = Mathf.Min(candidates.Count, 28);
            for (int i = 0; i < limit; i++)
            {
                var item = candidates[i];
                var c = item.col;
                var st = item.st;
                Vector3 cp = item.cp;
                float dist = item.dist;

                float f = 1f - Mathf.Clamp01(dist / (radius * 1.15f));
                float amt = damage * Mathf.Pow(f, 1.1f);
                if (amt < 6f) continue;

                Vector3 dir = (cp - pos).sqrMagnitude > 1e-4f ? (cp - pos).normalized : Vector3.down;
                Vector3 norm = -dir;
                if (Physics.Raycast(pos, dir, out RaycastHit rh, dist + 0.35f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                    (rh.collider == c || (rh.collider.TryGetComponent<SubColliderLink>(out var sLink) && sLink.structureId == st.id)))
                {
                    cp = rh.point;
                    norm = rh.normal;
                }

                ProcessHit(c, cp, norm, dir, amt, weapon, true, radius, true, attacker);
            }

            // Scatter already-detached physical shards nearby
            float r2 = radius * radius * 1.3f;
            float blastPush = Mathf.Max(6f, Mathf.Abs(push));
            for (int g = 0; g < reassemblies.Count; g++)
            {
                var grp = reassemblies[g];
                if (grp.phase != ReasmPhase.Waiting) continue;
                for (int s = 0; s < grp.shards.Count; s++)
                {
                    var sh = grp.shards[s];
                    if (!sh.rb || sh.rb.isKinematic) continue;
                    if ((sh.tr.position - pos).sqrMagnitude <= r2)
                        sh.rb.AddExplosionForce(blastPush, pos, radius * 1.15f, 0.8f, ForceMode.VelocityChange);
                }
            }
        }

        // ------------------------------------------------------------------ On-Mesh Crack Overlay System

        void AddOrUpdateCrackImpact(StructureState st, Vector3 worldHit, float worldRadius, float progress, bool heat, int zoneId)
        {
            Vector3 localPos = st.origCollider.transform.InverseTransformPoint(worldHit);
            float pVal = Mathf.Clamp01(0.22f + progress * 0.78f);
            CrackImpact target = null;

            if (zoneId > 0)
            {
                for (int i = 0; i < st.crackImpacts.Count; i++)
                    if (st.crackImpacts[i].zoneId == zoneId) { target = st.crackImpacts[i]; break; }
            }
            else
            {
                float mergeR = worldRadius * 0.38f;
                for (int i = 0; i < st.crackImpacts.Count; i++)
                {
                    Vector3 wp = st.origCollider.transform.TransformPoint(st.crackImpacts[i].localPos);
                    if ((wp - worldHit).sqrMagnitude <= mergeR * mergeR) { target = st.crackImpacts[i]; break; }
                }
            }

            if (target == null)
            {
                if (st.crackImpacts.Count >= MaxOverlayHits)
                    st.crackImpacts.RemoveAt(0);
                target = new CrackImpact
                {
                    localPos = localPos,
                    worldRadius = worldRadius,
                    progress = pVal,
                    angle = Random.Range(0f, Mathf.PI * 2f),
                    heat = heat ? 1f : 0f,
                    zoneId = zoneId
                };
                st.crackImpacts.Add(target);
            }
            else
            {
                target.worldRadius = Mathf.Max(target.worldRadius, worldRadius);
                target.progress = Mathf.Max(target.progress, pVal);
                if (heat) target.heat = 1f;
            }

            st.cracksDirty = true;
            SyncCrackOverlays(st);
        }

        void RemoveCrackImpactsForZone(StructureState st, int zoneId)
        {
            for (int i = st.crackImpacts.Count - 1; i >= 0; i--)
                if (st.crackImpacts[i].zoneId == zoneId) st.crackImpacts.RemoveAt(i);
            st.cracksDirty = true;
            SyncCrackOverlays(st);
        }

        void PruneZoneCracksInBounds(StructureState st, Bounds localBox)
        {
            for (int i = st.crackImpacts.Count - 1; i >= 0; i--)
                if (localBox.Contains(st.crackImpacts[i].localPos)) st.crackImpacts.RemoveAt(i);
            st.cracksDirty = true;
        }

        void ClearAllCracks(StructureState st)
        {
            st.crackImpacts.Clear();
            st.cracksDirty = false;
            for (int i = 0; i < st.overlays.Count; i++)
            {
                var ov = st.overlays[i];
                if (ov.mr) ov.mr.enabled = false;
            }
        }

        bool TryResolveOverlayTarget(MeshFilter mf, Renderer mr, Collider fallbackCol, out OverlayTarget target)
        {
            target = default;
            if (!mf || !mf.sharedMesh) return false;
            if (!IsCombinedBatchMesh(mf.sharedMesh))
            {
                target = new OverlayTarget
                {
                    keyMf = mf,
                    mesh = mf.sharedMesh,
                    spaceTransform = mf.transform,
                    localOffset = Vector3.zero,
                    localScale = Vector3.one
                };
                return true;
            }

            if (mf.TryGetComponent<MeshCollider>(out var pmc) && pmc.sharedMesh && !IsCombinedBatchMesh(pmc.sharedMesh))
            {
                target = new OverlayTarget
                {
                    keyMf = mf,
                    mesh = pmc.sharedMesh,
                    spaceTransform = mf.transform,
                    localOffset = Vector3.zero,
                    localScale = Vector3.one
                };
                return true;
            }

            if (mf.TryGetComponent<BoxCollider>(out var pbc) && pbc.enabled)
            {
                target = new OverlayTarget
                {
                    keyMf = mf,
                    mesh = GetCachedCubeMesh(),
                    spaceTransform = mf.transform,
                    localOffset = pbc.center,
                    localScale = Vector3.Max(pbc.size, Vector3.one * 0.02f)
                };
                return true;
            }

            if (fallbackCol is BoxCollider fbc && fbc.transform == mf.transform)
            {
                target = new OverlayTarget
                {
                    keyMf = mf,
                    mesh = GetCachedCubeMesh(),
                    spaceTransform = mf.transform,
                    localOffset = fbc.center,
                    localScale = Vector3.Max(fbc.size, Vector3.one * 0.02f)
                };
                return true;
            }

            if ((mf.TryGetComponent<CapsuleCollider>(out var pcc) && pcc.enabled) ||
                (fallbackCol is CapsuleCollider fcc && fcc.transform == mf.transform && (pcc = fcc) != null))
            {
                float d = pcc.radius * 2f;
                target = new OverlayTarget
                {
                    keyMf = mf,
                    mesh = GetCachedCylinderMesh(),
                    spaceTransform = mf.transform,
                    localOffset = pcc.center,
                    localScale = new Vector3(d, pcc.height * 0.5f, d)
                };
                return true;
            }

            if (mr)
            {
                Bounds wb = mr.bounds;
                Vector3 ax = mf.transform.InverseTransformVector(new Vector3(wb.extents.x, 0f, 0f));
                Vector3 ay = mf.transform.InverseTransformVector(new Vector3(0f, wb.extents.y, 0f));
                Vector3 az = mf.transform.InverseTransformVector(new Vector3(0f, 0f, wb.extents.z));
                Vector3 localSize = new Vector3(
                    (Mathf.Abs(ax.x) + Mathf.Abs(ay.x) + Mathf.Abs(az.x)) * 2f,
                    (Mathf.Abs(ax.y) + Mathf.Abs(ay.y) + Mathf.Abs(az.y)) * 2f,
                    (Mathf.Abs(ax.z) + Mathf.Abs(ay.z) + Mathf.Abs(az.z)) * 2f);
                target = new OverlayTarget
                {
                    keyMf = mf,
                    mesh = GetCachedCubeMesh(),
                    spaceTransform = mf.transform,
                    localOffset = mf.transform.InverseTransformPoint(wb.center),
                    localScale = Vector3.Max(localSize, Vector3.one * 0.02f)
                };
                return true;
            }

            return false;
        }

        void SyncCrackOverlays(StructureState st)
        {
            st.cracksDirty = false;
            if (st.crackImpacts.Count == 0 || (st.mode == StructureMode.WholeProp && st.wholeBroken))
            {
                for (int i = 0; i < st.overlays.Count; i++)
                    if (st.overlays[i].mr) st.overlays[i].mr.enabled = false;
                return;
            }

            var targets = new List<OverlayTarget>(8);
            if (st.mode == StructureMode.WholeProp)
            {
                if (st.origRenderers != null && st.origRenderers.Length > 0)
                {
                    for (int i = 0; i < st.origRenderers.Length; i++)
                    {
                        var r = st.origRenderers[i];
                        if (r && r.enabled && r.TryGetComponent<MeshFilter>(out var mf) &&
                            TryResolveOverlayTarget(mf, r, st.origCollider, out var ot))
                            targets.Add(ot);
                    }
                }
                else if (st.origMeshFilter && TryResolveOverlayTarget(st.origMeshFilter, st.origRenderer, st.origCollider, out var ot))
                {
                    targets.Add(ot);
                }
            }
            else if (st.mode == StructureMode.BoxCarve)
            {
                if (st.holes.Count == 0)
                {
                    if (st.origRenderers != null && st.origRenderers.Length > 0)
                    {
                        for (int i = 0; i < st.origRenderers.Length; i++)
                        {
                            var r = st.origRenderers[i];
                            if (r && r.enabled && r.TryGetComponent<MeshFilter>(out var mf) &&
                                TryResolveOverlayTarget(mf, r, st.origCollider, out var ot))
                                targets.Add(ot);
                        }
                    }
                    else if (st.origMeshFilter && TryResolveOverlayTarget(st.origMeshFilter, st.origRenderer, st.origCollider, out var ot))
                    {
                        targets.Add(ot);
                    }
                }
                else
                {
                    for (int i = 0; i < st.subBoxes.Count; i++)
                        if (st.subBoxes[i] && st.subBoxes[i].TryGetComponent<MeshFilter>(out var mf) &&
                            TryResolveOverlayTarget(mf, null, null, out var ot))
                            targets.Add(ot);
                    for (int i = 0; i < st.holes.Count; i++)
                        if (st.holes[i].borderGO && st.holes[i].borderGO.TryGetComponent<MeshFilter>(out var bmf) &&
                            TryResolveOverlayTarget(bmf, null, null, out var ot))
                            targets.Add(ot);
                }
            }
            else // MeshCarve
            {
                if (st.holes.Count == 0)
                {
                    for (int i = 0; i < st.meshParts.Count; i++)
                    {
                        var p = st.meshParts[i];
                        if (p.mf && p.mr && p.mr.enabled && TryResolveOverlayTarget(p.mf, p.mr, st.origCollider, out var ot))
                            targets.Add(ot);
                    }
                }
                else
                {
                    for (int i = 0; i < st.meshParts.Count; i++)
                    {
                        var p = st.meshParts[i];
                        if (p.carvedVisGO && p.carvedVisGO.TryGetComponent<MeshFilter>(out var cmf) &&
                            TryResolveOverlayTarget(cmf, null, null, out var ot))
                            targets.Add(ot);
                    }
                }
            }

            SyncOverlayList(st.origCollider.transform, st.crackImpacts, st.baseColor, st.overlays, targets);
        }

        void RecordCoverCrackInternal(Destructible d, Renderer[] renderers, Vector3 worldPoint, float radius, float progress, bool heat, Color baseColor)
        {
            if (!coverCracks.TryGetValue(d, out var cs))
            {
                cs = new CoverCrackState { owner = d, renderers = renderers, baseColor = baseColor };
                coverCracks[d] = cs;
            }

            Vector3 localPos = d.transform.InverseTransformPoint(worldPoint);
            float pVal = Mathf.Clamp01(0.22f + progress * 0.78f);
            CrackImpact target = null;
            float mergeR = radius * 0.45f;
            for (int i = 0; i < cs.impacts.Count; i++)
            {
                Vector3 wp = d.transform.TransformPoint(cs.impacts[i].localPos);
                if ((wp - worldPoint).sqrMagnitude <= mergeR * mergeR) { target = cs.impacts[i]; break; }
            }

            if (target == null)
            {
                if (cs.impacts.Count >= MaxOverlayHits) cs.impacts.RemoveAt(0);
                target = new CrackImpact
                {
                    localPos = localPos,
                    worldRadius = radius,
                    progress = pVal,
                    angle = Random.Range(0f, Mathf.PI * 2f),
                    heat = heat ? 1f : 0f
                };
                cs.impacts.Add(target);
            }
            else
            {
                target.worldRadius = Mathf.Max(target.worldRadius, radius);
                target.progress = Mathf.Max(target.progress, pVal);
                if (heat) target.heat = 1f;
            }
            SyncCoverCracks(cs);
        }

        void SyncCoverCracks(CoverCrackState cs)
        {
            cs.dirty = false;
            if (!cs.owner || cs.owner.Broken || cs.impacts.Count == 0)
            {
                for (int i = 0; i < cs.overlays.Count; i++)
                    if (cs.overlays[i].mr) cs.overlays[i].mr.enabled = false;
                return;
            }
            var targets = new List<OverlayTarget>(cs.renderers.Length);
            Collider fallbackCol = cs.owner ? cs.owner.GetComponent<Collider>() : null;
            for (int i = 0; i < cs.renderers.Length; i++)
            {
                var r = cs.renderers[i];
                if (r && r.enabled && r.TryGetComponent<MeshFilter>(out var mf) &&
                    TryResolveOverlayTarget(mf, r, fallbackCol, out var ot))
                    targets.Add(ot);
            }
            SyncOverlayList(cs.owner.transform, cs.impacts, cs.baseColor, cs.overlays, targets);
        }

        void SyncOverlayList(Transform impactFrame, List<CrackImpact> impacts, Color baseColor, List<OverlayEntry> overlays, List<OverlayTarget> targets)
        {
            for (int i = overlays.Count - 1; i >= 0; i--)
            {
                var ov = overlays[i];
                bool stillValid = false;
                if (ov.go && ov.targetMf)
                {
                    for (int j = 0; j < targets.Count; j++)
                        if (targets[j].keyMf == ov.targetMf) { stillValid = true; break; }
                }
                if (!stillValid)
                {
                    if (ov.go) Destroy(ov.go);
                    overlays.RemoveAt(i);
                }
            }

            if (targets.Count == 0 || impacts.Count == 0 || !crackMaterial) return;

            int count = Mathf.Min(impacts.Count, MaxOverlayHits);
            Color tintCol = Color.Lerp(baseColor, Color.white, 0.35f);

            for (int t = 0; t < targets.Count; t++)
            {
                var tgt = targets[t];
                OverlayEntry ov = null;
                for (int i = 0; i < overlays.Count; i++)
                    if (overlays[i].targetMf == tgt.keyMf) { ov = overlays[i]; break; }

                if (ov == null)
                {
                    var go = new GameObject("MeshCrackOverlay");
                    go.layer = DebrisLayer;
                    go.transform.SetParent(tgt.spaceTransform, false);
                    go.transform.localPosition = tgt.localOffset;
                    go.transform.localRotation = Quaternion.identity;
                    go.transform.localScale = tgt.localScale;

                    var omf = go.AddComponent<MeshFilter>();
                    omf.sharedMesh = tgt.mesh;
                    var omr = go.AddComponent<MeshRenderer>();
                    int subs = Mathf.Max(1, tgt.mesh.subMeshCount);
                    var mats = new Material[subs];
                    for (int s = 0; s < subs; s++) mats[s] = crackMaterial;
                    omr.sharedMaterials = mats;
                    omr.shadowCastingMode = ShadowCastingMode.Off;
                    omr.receiveShadows = false;

                    ov = new OverlayEntry { targetMf = tgt.keyMf, go = go, mf = omf, mr = omr, mpb = new MaterialPropertyBlock() };
                    overlays.Add(ov);
                }
                else
                {
                    ov.go.transform.localPosition = tgt.localOffset;
                    ov.go.transform.localScale = tgt.localScale;
                    if (ov.mf.sharedMesh != tgt.mesh)
                    {
                        ov.mf.sharedMesh = tgt.mesh;
                        int subs = Mathf.Max(1, tgt.mesh.subMeshCount);
                        var mats = new Material[subs];
                        for (int s = 0; s < subs; s++) mats[s] = crackMaterial;
                        ov.mr.sharedMaterials = mats;
                    }
                    ov.mr.enabled = true;
                }

                Transform ovTr = ov.go.transform;
                Vector3 tls = ovTr.lossyScale;
                Vector3 absScale = new Vector3(
                    Mathf.Max(0.01f, Mathf.Abs(tls.x)),
                    Mathf.Max(0.01f, Mathf.Abs(tls.y)),
                    Mathf.Max(0.01f, Mathf.Abs(tls.z)));

                for (int k = 0; k < MaxOverlayHits; k++)
                {
                    if (k < count)
                    {
                        var imp = impacts[k];
                        Vector3 worldPt = impactFrame.TransformPoint(imp.localPos);
                        Vector3 targetLocalPt = ovTr.InverseTransformPoint(worldPt);
                        Vector3 metricPt = Vector3.Scale(targetLocalPt, absScale);
                        tmpHits[k] = new Vector4(metricPt.x, metricPt.y, metricPt.z, 1f / Mathf.Max(0.05f, imp.worldRadius));
                        tmpParams[k] = new Vector4(imp.progress, imp.angle, imp.heat, 1f);
                    }
                    else
                    {
                        tmpHits[k] = Vector4.zero;
                        tmpParams[k] = Vector4.zero;
                    }
                }

                ov.mpb.SetVector(IdObjScale, new Vector4(absScale.x, absScale.y, absScale.z, 1f));
                ov.mpb.SetInt(IdHitCount, count);
                ov.mpb.SetVectorArray(IdHits, tmpHits);
                ov.mpb.SetVectorArray(IdHitParams, tmpParams);
                ov.mpb.SetColor(IdTint, tintCol);
                ov.mr.SetPropertyBlock(ov.mpb);
            }
        }

        // ------------------------------------------------------------------ Fracture: Whole Prop & Support Cascade

        void BreakWholeProp(StructureState st, Vector3 dir, Vector3 point, float dmg)
        {
            if (st.wholeBroken) return;
            st.wholeBroken = true;
            ClearAllCracks(st);

            Transform tr = st.origCollider.transform;
            if (!st.loosened)
            {
                st.savedPos = tr.position;
                st.savedRot = tr.rotation;
            }
            Bounds preBreakBounds = st.origCollider.bounds;

            if (st.origRenderers != null && st.origRenderers.Length > 0)
            {
                for (int ri = 0; ri < st.origRenderers.Length; ri++)
                    if (st.origRenderers[ri]) st.origRenderers[ri].enabled = false;
            }
            else if (st.origRenderer)
            {
                st.origRenderer.enabled = false;
            }
            for (int ai = 0; ai < st.attachments.Count; ai++)
                if (st.attachments[ai].rend) st.attachments[ai].rend.enabled = false;

            st.origCollider.enabled = false;
            if (st.extraLodCols != null)
            {
                for (int ci = 0; ci < st.extraLodCols.Length; ci++)
                    if (st.extraLodCols[ci]) st.extraLodCols[ci].enabled = false;
            }
            if (st.origObstacle) st.origObstacle.enabled = false;
            DestroyTempLoosenGO(st);
            FX.PruneFloatingDecals(preBreakBounds);
            TriggerSupportCascadeAbove(preBreakBounds, st);

            if (st.origRigidbody)
            {
                st.hadRb = true;
                st.origRbKinematic = st.origRigidbody.isKinematic;
                st.origRigidbody.isKinematic = true;
                st.origRigidbody.detectCollisions = false;
            }

            Vector3 metricSize = Vector3.Scale(st.origLocalBounds.size, st.absLossyScale);
            Vector3 metricCenter = Vector3.Scale(st.origLocalBounds.center, st.absLossyScale);
            Bounds origMetric = new Bounds(metricCenter, metricSize);

            Vector3 localImpact = tr.InverseTransformPoint(point);
            Vector3 metricImpact = Vector3.Scale(localImpact, st.absLossyScale);

            float maxSpan = Mathf.Max(metricSize.x, Mathf.Max(metricSize.y, metricSize.z));
            int shardCount = maxSpan < 0.45f ? 5 : Mathf.Clamp(Mathf.RoundToInt(8f + maxSpan * 5.0f), 8, 18);
            var shards = FractureMeshGen.GenerateVoronoiShards(
                origMetric, origMetric.min, origMetric.max, metricImpact, shardCount, st.id * 919 + 17);

            var group = new ReassemblyGroup
            {
                owner = st,
                hole = null,
                worldSafetyBounds = preBreakBounds,
                pushOutDir = Vector3.up,
                isFloor = false,
                phase = ReasmPhase.Waiting,
                waitDuration = Random.Range(10.5f, 12.5f),
                telegraphDuration = 0.55f,
                flyDuration = 1.9f,
                groupCenter = preBreakBounds.center
            };

            SpawnShardObjects(st, shards, tr, point, dir, dmg, false, group);
            RegisterReassemblyGroup(group);
            PlayBreakFX(group.groupCenter, st.material, st.baseColor, metricSize.magnitude);
        }

        void TriggerSupportCascadeAbove(Bounds brokenBounds, StructureState brokenOwner)
        {
            Physics.SyncTransforms();
            float minY = (brokenOwner != null && brokenOwner.mode == StructureMode.WholeProp)
                ? brokenBounds.min.y + 0.05f
                : brokenBounds.max.y - 0.12f;
            float maxY = brokenBounds.max.y + 0.45f;
            Vector3 center = new Vector3(brokenBounds.center.x, (minY + maxY) * 0.5f, brokenBounds.center.z);
            Vector3 halfExt = new Vector3(brokenBounds.extents.x + 0.06f, Mathf.Max(0.18f, (maxY - minY) * 0.5f), brokenBounds.extents.z + 0.06f);
            int cnt = Physics.OverlapBoxNonAlloc(center, halfExt, overlapBuf, Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

            for (int i = 0; i < cnt; i++)
            {
                var hc = overlapBuf[i];
                if (!hc || !hc.enabled || hc.isTrigger || hc.gameObject.layer == DebrisLayer) continue;

                var dest = hc.GetComponentInParent<Destructible>();
                if (dest && !dest.Broken)
                {
                    dest.Loosen();
                    continue;
                }

                if (!IsDestructibleCollider(hc)) continue;
                var stAbove = GetOrCreateState(hc);
                if (stAbove == null || stAbove == brokenOwner || stAbove.mode != StructureMode.WholeProp || stAbove.wholeBroken || stAbove.loosened)
                    continue;
                if (HasSupportUnderneath(stAbove.origCollider)) continue;

                Bounds ab = stAbove.origCollider.bounds;
                float mag = ab.size.magnitude;
                if (stAbove.material == DestructMaterial.Glass || mag < 0.65f || ab.size.y < 0.12f)
                {
                    BreakWholeProp(stAbove, Vector3.down, ab.center, 50f);
                }
                else
                {
                    LoosenWholeProp(stAbove);
                }
            }
        }

        static bool HasSupportUnderneath(Collider col)
        {
            if (!col) return true;
            Bounds b = col.bounds;
            float y = b.min.y + 0.04f;
            float rx = b.extents.x * 0.65f;
            float rz = b.extents.z * 0.65f;
            Vector3[] pts =
            {
                new Vector3(b.center.x, y, b.center.z),
                new Vector3(b.center.x + rx, y, b.center.z + rz),
                new Vector3(b.center.x - rx, y, b.center.z + rz),
                new Vector3(b.center.x + rx, y, b.center.z - rz),
                new Vector3(b.center.x - rx, y, b.center.z - rz)
            };
            for (int p = 0; p < pts.Length; p++)
            {
                int n = Physics.RaycastNonAlloc(pts[p], Vector3.down, supportProbeHits, 0.16f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++)
                {
                    var h = supportProbeHits[i].collider;
                    if (!h || h == col || h.transform.IsChildOf(col.transform)) continue;
                    if (h.gameObject.layer == DebrisLayer || h.GetComponent<WorldChunkTag>() || h.GetComponent<WalkThroughPropTag>()) continue;
                    if (h.GetComponentInParent<Combatant>() || h.GetComponentInParent<CharacterController>()) continue;
                    return true;
                }
            }
            return false;
        }

        void DestroyTempLoosenGO(StructureState st)
        {
            if (!st.tempLoosenGO) return;
            if (st.tempLoosenGO.TryGetComponent<Collider>(out var tc)) tc.enabled = false;
            Destroy(st.tempLoosenGO);
            st.tempLoosenGO = null;
        }

        void RestoreDisabledConcaveCols(StructureState st)
        {
            if (st.disabledConcaveCols == null) return;
            for (int i = 0; i < st.disabledConcaveCols.Count; i++)
                if (st.disabledConcaveCols[i]) st.disabledConcaveCols[i].enabled = true;
            st.disabledConcaveCols.Clear();
        }

        void LoosenWholeProp(StructureState st)
        {
            if (st.loosened || st.wholeBroken) return;
            st.loosened = true;
            Transform tr = st.origCollider.transform;
            st.savedPos = tr.position;
            st.savedRot = tr.rotation;
            FX.PruneFloatingDecals(st.origCollider.bounds);

            // Dynamic Rigidbodies in PhysX do not support concave MeshColliders: swap temporarily for a BoxCollider proxy.
            foreach (var mc in tr.GetComponentsInChildren<MeshCollider>(true))
            {
                if (!mc || !mc.enabled || mc.convex) continue;
                mc.enabled = false;
                if (st.disabledConcaveCols == null) st.disabledConcaveCols = new List<MeshCollider>(2);
                st.disabledConcaveCols.Add(mc);
            }
            if (st.disabledConcaveCols != null && st.disabledConcaveCols.Count > 0 && !st.tempLoosenGO)
            {
                var proxy = new GameObject("TempLoosenCollider");
                proxy.layer = st.origCollider.gameObject.layer;
                proxy.transform.SetParent(tr, false);
                proxy.transform.localPosition = Vector3.zero;
                proxy.transform.localRotation = Quaternion.identity;
                proxy.transform.localScale = Vector3.one;
                var bc = proxy.AddComponent<BoxCollider>();
                bc.center = st.origLocalBounds.center;
                bc.size = Vector3.Max(st.origLocalBounds.size, Vector3.one * 0.04f);
                proxy.AddComponent<SubColliderLink>().structureId = st.id;
                st.tempLoosenGO = proxy;
            }

            if (!st.origRigidbody)
            {
                tr.gameObject.isStatic = false;
                var rb = tr.gameObject.AddComponent<Rigidbody>();
                rb.mass = st.material == DestructMaterial.Metal ? 35f : 15f;
                rb.angularVelocity = Random.insideUnitSphere * 1.4f;
                st.origRigidbody = rb;
                st.addedTempRb = true;
            }
            else if (st.origRigidbody.isKinematic)
            {
                st.hadRb = true;
                st.origRbKinematic = true;
                st.origRigidbody.isKinematic = false;
            }
            loosenedProps.Add(st);
        }

        void RestoreLoosenedPropsOver(Bounds healedWorldBounds)
        {
            Bounds expanded = healedWorldBounds;
            expanded.Expand(new Vector3(0.4f, 2.2f, 0.4f));
            for (int i = loosenedProps.Count - 1; i >= 0; i--)
            {
                var st = loosenedProps[i];
                if (st == null || !st.origCollider) { loosenedProps.RemoveAt(i); continue; }
                if (st.wholeBroken) continue;
                if (!expanded.Contains(st.savedPos) && !expanded.Intersects(new Bounds(st.savedPos, Vector3.one * 0.5f)))
                    continue;

                loosenedProps.RemoveAt(i);
                st.loosened = false;
                if (st.addedTempRb && st.origRigidbody)
                {
                    Destroy(st.origRigidbody);
                    st.origRigidbody = null;
                    st.addedTempRb = false;
                }
                else if (st.hadRb && st.origRigidbody)
                {
                    st.origRigidbody.isKinematic = st.origRbKinematic;
                }
                DestroyTempLoosenGO(st);
                RestoreDisabledConcaveCols(st);
                st.origCollider.transform.SetPositionAndRotation(st.savedPos, st.savedRot);
                st.origCollider.gameObject.isStatic = st.origStatic;
                FX.PruneFloatingDecals(st.origCollider.bounds);
            }
        }

        // ------------------------------------------------------------------ Fracture: Partial Hole Carving

        static int ThinAxisOf(StructureState st)
        {
            Vector3 ws = Vector3.Scale(st.origLocalBounds.size, st.absLossyScale);
            if (ws.x <= ws.y && ws.x <= ws.z) return 0;
            return ws.y <= ws.z ? 1 : 2;
        }

        static bool IsFloorStructure(Collider col, Bounds origLocal, Vector3 absScale, StructureMode mode)
        {
            if (!col || mode == StructureMode.WholeProp) return false;

            Vector3 metricSize = Vector3.Scale(origLocal.size, absScale);
            int thinAxis = metricSize.x <= metricSize.y && metricSize.x <= metricSize.z ? 0 : (metricSize.y <= metricSize.z ? 1 : 2);
            int uAxis = (thinAxis + 1) % 3;
            int vAxis = (thinAxis + 2) % 3;

            Transform tr = col.transform;
            Vector3 thinWorldAxis = (thinAxis == 0 ? tr.right : thinAxis == 1 ? tr.up : tr.forward).normalized;
            if (Mathf.Abs(thinWorldAxis.y) > 0.65f && metricSize[uAxis] >= 2.5f && metricSize[vAxis] >= 2.5f)
                return true;

            string n = col.name.ToLowerInvariant();
            if (n.Contains("ground") || n.Contains("floor") || n.Contains("asphalt") || n.Contains("terrain") ||
                n.Contains("slab") || n.Contains("deck") || n.Contains("road") || n.Contains("street"))
            {
                Vector3 ws = col.bounds.size;
                if (ws.x >= 3.5f && ws.z >= 3.5f && ws.y <= Mathf.Min(ws.x, ws.z) * 0.5f)
                    return true;
            }
            return false;
        }

        static Bounds TransformLocalBounds(Transform tr, Bounds localB)
        {
            Vector3 c = tr.TransformPoint(localB.center);
            Vector3 ext = localB.extents;
            Vector3 ax = tr.TransformVector(new Vector3(ext.x, 0f, 0f));
            Vector3 ay = tr.TransformVector(new Vector3(0f, ext.y, 0f));
            Vector3 az = tr.TransformVector(new Vector3(0f, 0f, ext.z));
            Vector3 worldExt = new Vector3(
                Mathf.Abs(ax.x) + Mathf.Abs(ay.x) + Mathf.Abs(az.x),
                Mathf.Abs(ax.y) + Mathf.Abs(ay.y) + Mathf.Abs(az.y),
                Mathf.Abs(ax.z) + Mathf.Abs(ay.z) + Mathf.Abs(az.z));
            return new Bounds(c, worldExt * 2f);
        }

        void CarveHole(StructureState st, Vector3 hitPoint, Vector3 hitNormal, Vector3 dir, float radius, float dmg, bool isBlast)
        {
            if (st.holes.Count >= MaxHolesPerStructure)
                ForceEarliestReassemblyFor(st);

            Transform tr = st.origCollider.transform;
            Vector3 localHit = tr.InverseTransformPoint(hitPoint);
            int thinAxis = ThinAxisOf(st);

            Vector3 ws = Vector3.Scale(st.origLocalBounds.size, st.absLossyScale);
            bool deepThrough = ws[thinAxis] <= 1.15f;
            int depthAxis = thinAxis;
            if (!deepThrough)
            {
                Vector3 localNorm = tr.InverseTransformDirection(hitNormal.sqrMagnitude > 1e-4f ? hitNormal : -dir);
                float ax = Mathf.Abs(localNorm.x), ay = Mathf.Abs(localNorm.y), az = Mathf.Abs(localNorm.z);
                depthAxis = ax >= ay && ax >= az ? 0 : (ay >= az ? 1 : 2);
            }
            int uAxis = (depthAxis + 1) % 3;
            int vAxis = (depthAxis + 2) % 3;

            Bounds orig = st.origLocalBounds;
            float regionRadius = st.mode == StructureMode.BoxCarve ? (deepThrough ? radius * 1.32f : radius * 1.05f) : radius;
            float radU = regionRadius / st.absLossyScale[uAxis];
            float radV = regionRadius / st.absLossyScale[vAxis];
            if (!deepThrough)
            {
                radU = Mathf.Min(radU, orig.size[uAxis] * 0.34f);
                radV = Mathf.Min(radV, orig.size[vAxis] * 0.34f);
            }

            Vector3 hMin = orig.min;
            Vector3 hMax = orig.max;

            float edgeSnapU = 0.20f / st.absLossyScale[uAxis];
            float edgeSnapV = 0.20f / st.absLossyScale[vAxis];

            hMin[uAxis] = Mathf.Max(orig.min[uAxis], localHit[uAxis] - radU);
            hMax[uAxis] = Mathf.Min(orig.max[uAxis], localHit[uAxis] + radU);
            if (hMin[uAxis] - orig.min[uAxis] < edgeSnapU) hMin[uAxis] = orig.min[uAxis];
            if (orig.max[uAxis] - hMax[uAxis] < edgeSnapU) hMax[uAxis] = orig.max[uAxis];

            hMin[vAxis] = Mathf.Max(orig.min[vAxis], localHit[vAxis] - radV);
            hMax[vAxis] = Mathf.Min(orig.max[vAxis], localHit[vAxis] + radV);
            if (hMin[vAxis] - orig.min[vAxis] < edgeSnapV) hMin[vAxis] = orig.min[vAxis];
            if (orig.max[vAxis] - hMax[vAxis] < edgeSnapV) hMax[vAxis] = orig.max[vAxis];

            if (deepThrough)
            {
                hMin[depthAxis] = orig.min[depthAxis] - 0.02f;
                hMax[depthAxis] = orig.max[depthAxis] + 0.02f;
            }
            else
            {
                float depthLocal = Mathf.Min(orig.size[depthAxis] * 0.58f, radius * 0.95f / st.absLossyScale[depthAxis]);
                if (localHit[depthAxis] >= orig.center[depthAxis])
                {
                    hMax[depthAxis] = orig.max[depthAxis] + 0.02f;
                    hMin[depthAxis] = Mathf.Max(orig.min[depthAxis], orig.max[depthAxis] - depthLocal);
                }
                else
                {
                    hMin[depthAxis] = orig.min[depthAxis] - 0.02f;
                    hMax[depthAxis] = Mathf.Min(orig.max[depthAxis], orig.min[depthAxis] + depthLocal);
                }
            }

            Bounds holeLocal = new Bounds();
            holeLocal.SetMinMax(hMin, hMax);

            Vector3 thinWorldAxis = (depthAxis == 0 ? tr.right : depthAxis == 1 ? tr.up : tr.forward).normalized;
            bool isFloor = st.isFloor || (Mathf.Abs(thinWorldAxis.y) > 0.65f && deepThrough);

            Vector3 clampedMin = Vector3.Max(orig.min, holeLocal.min);
            Vector3 clampedMax = Vector3.Min(orig.max, holeLocal.max);
            Vector3 metricMin = Vector3.Scale(clampedMin, st.absLossyScale);
            Vector3 metricMax = Vector3.Scale(clampedMax, st.absLossyScale);
            Bounds origMetric = new Bounds(Vector3.Scale(orig.center, st.absLossyScale), Vector3.Scale(orig.size, st.absLossyScale));
            Vector3 metricImpact = Vector3.Scale(localHit, st.absLossyScale);

            var hole = new HoleEntry
            {
                id = nextHoleId++,
                localBox = holeLocal,
                thinAxis = depthAxis,
                localCenter = localHit,
                localRadius = radius / Mathf.Max(0.01f, (st.absLossyScale.x + st.absLossyScale.y + st.absLossyScale.z) / 3f),
                impactMetric = metricImpact,
                openRadiusMetric = radius,
                isFloorBreach = isFloor
            };
            st.holes.Add(hole);
            if (isFloor) RegisterFloorBreach(1);

            for (int zi = st.zones.Count - 1; zi >= 0; zi--)
            {
                var z = st.zones[zi];
                if (holeLocal.Contains(z.localCenter))
                {
                    RemoveCrackImpactsForZone(st, z.id);
                    st.zones.RemoveAt(zi);
                }
            }
            PruneZoneCracksInBounds(st, holeLocal);

            Bounds affectedWorld = TransformLocalBounds(tr, holeLocal);
            List<ShardMeshData> shards;

            if (st.mode == StructureMode.BoxCarve)
            {
                int totalCells = Mathf.Clamp(Mathf.RoundToInt(12f + radius * 6f), 14, 28);
                FractureMeshGen.GenerateVoronoiBreach(
                    origMetric, metricMin, metricMax, metricImpact, depthAxis, radius, totalCells,
                    hole.id * 631 + st.id, out shards, out var borderCells);
                hole.borderCells = borderCells;

                var boxes = new List<Bounds> { st.origLocalBounds };
                for (int i = 0; i < st.holes.Count; i++)
                {
                    var h = st.holes[i];
                    FractureMeshGen.SubtractBox(boxes, h.localBox);
                    if (h.extraDroppedBoxes != null)
                        for (int eb = 0; eb < h.extraDroppedBoxes.Count; eb++)
                            FractureMeshGen.SubtractBox(boxes, h.extraDroppedBoxes[eb]);
                }

                var floatingBoxes = new List<Bounds>();
                FractureMeshGen.PruneFloatingRemainderBoxes(
                    tr, st.origLocalBounds, st.absLossyScale, isFloor, st.origCollider, st.id, boxes, floatingBoxes);

                if (floatingBoxes.Count > 0)
                {
                    hole.extraDroppedBoxes = floatingBoxes;
                    for (int fb = 0; fb < floatingBoxes.Count; fb++)
                    {
                        Bounds fBox = floatingBoxes[fb];
                        affectedWorld.Encapsulate(TransformLocalBounds(tr, fBox));

                        for (int zi = st.zones.Count - 1; zi >= 0; zi--)
                        {
                            var z = st.zones[zi];
                            if (fBox.Contains(z.localCenter))
                            {
                                RemoveCrackImpactsForZone(st, z.id);
                                st.zones.RemoveAt(zi);
                            }
                        }
                        PruneZoneCracksInBounds(st, fBox);

                        Vector3 fMinM = Vector3.Scale(Vector3.Max(orig.min, fBox.min), st.absLossyScale);
                        Vector3 fMaxM = Vector3.Scale(Vector3.Min(orig.max, fBox.max), st.absLossyScale);
                        float fVol = (fMaxM.x - fMinM.x) * (fMaxM.y - fMinM.y) * (fMaxM.z - fMinM.z);
                        int fCount = Mathf.Clamp(Mathf.RoundToInt(4f + fVol * 2.5f), 4, 10);
                        var fShards = FractureMeshGen.GenerateVoronoiShards(
                            origMetric, fMinM, fMaxM, metricImpact, fCount, hole.id * 977 + fb * 37);
                        shards.AddRange(fShards);
                    }
                }

                var remainderMetric = new List<Bounds>(boxes.Count);
                for (int i = 0; i < boxes.Count; i++)
                    remainderMetric.Add(new Bounds(
                        Vector3.Scale(boxes[i].center, st.absLossyScale),
                        Vector3.Scale(boxes[i].size, st.absLossyScale)));

                FractureMeshGen.PruneUnsupportedBorderCells(remainderMetric, hole.borderCells, shards);
                for (int hi = 0; hi < st.holes.Count; hi++)
                {
                    var otherH = st.holes[hi];
                    if (otherH != hole && otherH.borderCells != null && otherH.borderCells.Count > 0)
                        FractureMeshGen.PruneUnsupportedBorderCells(remainderMetric, otherH.borderCells, shards);
                }

                RebuildCarvedBoxGeometry(st);
            }
            else // StructureMode.MeshCarve
            {
                shards = new List<ShardMeshData>();
                int holeIdx = st.holes.Count - 1;
                RebuildCarvedReadableMesh(st, holeIdx, out Bounds removedWorld, out bool anyRemoved, out List<Bounds> islandWorlds, out List<(MeshPartState part, Bounds metricIsland)> metricIslands);

                if (anyRemoved)
                    affectedWorld = removedWorld;
                else
                    affectedWorld = new Bounds(hitPoint, Vector3.one * (radius * 1.8f));

                // Clamp localized breach shard region to realistic wall/surface thickness around hitPoint
                float tanCap = Mathf.Clamp(radius * 1.35f, 0.50f, 1.85f);
                const float depthCap = 0.34f;
                Vector3 bMin, bMax;
                if (anyRemoved)
                {
                    Vector3 rMinM = Vector3.Scale(tr.InverseTransformPoint(removedWorld.min), st.absLossyScale);
                    Vector3 rMaxM = Vector3.Scale(tr.InverseTransformPoint(removedWorld.max), st.absLossyScale);
                    bMin = Vector3.Min(rMinM, rMaxM);
                    bMax = Vector3.Max(rMinM, rMaxM);
                }
                else
                {
                    Vector3 halfSpan = Vector3.one * (tanCap * 0.5f);
                    bMin = metricImpact - halfSpan;
                    bMax = metricImpact + halfSpan;
                }
                for (int a = 0; a < 3; a++)
                {
                    float cap = a == depthAxis ? depthCap : tanCap;
                    float minThick = a == depthAxis ? 0.12f : 0.18f;
                    if (bMax[a] - bMin[a] > cap)
                    {
                        bMin[a] = metricImpact[a] - cap * 0.5f;
                        bMax[a] = metricImpact[a] + cap * 0.5f;
                    }
                    else if (bMax[a] - bMin[a] < minThick)
                    {
                        float mid = (bMin[a] + bMax[a]) * 0.5f;
                        bMin[a] = mid - minThick * 0.5f;
                        bMax[a] = mid + minThick * 0.5f;
                    }
                }
                Bounds shardBoxM = new Bounds();
                shardBoxM.SetMinMax(bMin, bMax);

                int count = Mathf.Clamp(Mathf.RoundToInt(10f + radius * 3.5f), 10, 18);
                shards.AddRange(FractureMeshGen.GenerateVoronoiShards(
                    origMetric, shardBoxM.min, shardBoxM.max, metricImpact, count, hole.id * 631 + st.id));

                for (int ii = 0; ii < islandWorlds.Count; ii++)
                    affectedWorld.Encapsulate(islandWorlds[ii]);

                // Spawn falling Voronoi shards for severed mesh islands (clamped to realistic slab thickness)
                for (int mi = 0; mi < metricIslands.Count; mi++)
                {
                    var (part, islandM) = metricIslands[mi];
                    Transform pTr = part.mf.transform;
                    Vector3 pls = pTr.lossyScale;
                    Vector3 pAbs = new Vector3(Mathf.Max(0.01f, Mathf.Abs(pls.x)), Mathf.Max(0.01f, Mathf.Abs(pls.y)), Mathf.Max(0.01f, Mathf.Abs(pls.z)));

                    Vector3 iSize = islandM.size;
                    int iThin = iSize.x <= iSize.y && iSize.x <= iSize.z ? 0 : (iSize.y <= iSize.z ? 1 : 2);
                    Vector3 iMin = islandM.min;
                    Vector3 iMax = islandM.max;
                    Vector3 iCen = islandM.center;
                    for (int a = 0; a < 3; a++)
                    {
                        float cap = a == iThin ? 0.32f : 1.65f;
                        if (iMax[a] - iMin[a] > cap)
                        {
                            iMin[a] = iCen[a] - cap * 0.5f;
                            iMax[a] = iCen[a] + cap * 0.5f;
                        }
                    }

                    Bounds partOrigM = new Bounds(
                        Vector3.Scale(part.cachedMesh.localBounds.center, pAbs),
                        Vector3.Scale(part.cachedMesh.localBounds.size, pAbs));
                    var islandShards = FractureMeshGen.GenerateVoronoiShards(
                        partOrigM, iMin, iMax, iCen, 8, hole.id * 977 + mi * 41);

                    // Convert island shards from part metric space into st.origCollider metric space
                    for (int si = 0; si < islandShards.Count; si++)
                    {
                        var isd = islandShards[si];
                        Vector3 partLocal = new Vector3(isd.metricCentroid.x / pAbs.x, isd.metricCentroid.y / pAbs.y, isd.metricCentroid.z / pAbs.z);
                        Vector3 worldPos = pTr.TransformPoint(partLocal);
                        isd.metricCentroid = Vector3.Scale(tr.InverseTransformPoint(worldPos), st.absLossyScale);
                        shards.Add(isd);
                    }
                }

                bool anyPartVis = false;
                for (int pi = 0; pi < st.meshParts.Count; pi++)
                    if (st.meshParts[pi].carvedVisGO != null) { anyPartVis = true; break; }
                if (!anyPartVis)
                    affectedWorld.Encapsulate(TransformLocalBounds(tr, st.origLocalBounds));
            }

            hole.affectedWorldBounds = affectedWorld;
            HideOverlappingAttachments(st, hole);
            SyncCrackOverlays(st);
            FX.PruneFloatingDecals(affectedWorld);
            TriggerSupportCascadeAbove(affectedWorld, st);

            Vector3 worldHoleCenter = affectedWorld.center;
            Bounds safetyBounds = st.mode == StructureMode.BoxCarve
                ? new Bounds(tr.TransformPoint(holeLocal.center), Vector3.Scale(holeLocal.size, st.absLossyScale))
                : affectedWorld;

            var group = new ReassemblyGroup
            {
                owner = st,
                hole = hole,
                worldSafetyBounds = safetyBounds,
                pushOutDir = isFloor ? Vector3.up : hitNormal,
                isFloor = isFloor,
                phase = ReasmPhase.Waiting,
                waitDuration = Random.Range(10.5f, 12.5f),
                telegraphDuration = 0.55f,
                flyDuration = 1.95f,
                groupCenter = worldHoleCenter
            };

            SpawnShardObjects(st, shards, tr, hitPoint, dir, dmg, isBlast, group);
            RegisterReassemblyGroup(group);
            PlayBreakFX(worldHoleCenter, st.material, st.baseColor, radius * 2f);
        }

        void HideOverlappingAttachments(StructureState st, HoleEntry hole)
        {
            if (st.attachments.Count == 0) return;
            Bounds checkB = hole.affectedWorldBounds;
            checkB.Expand(0.12f);
            for (int i = 0; i < st.attachments.Count; i++)
            {
                var att = st.attachments[i];
                if (!att.rend) continue;
                if (checkB.Intersects(att.initialWorldBounds))
                {
                    if (hole.hiddenAttachments == null) hole.hiddenAttachments = new List<AttachmentItem>();
                    if (!hole.hiddenAttachments.Contains(att))
                    {
                        hole.hiddenAttachments.Add(att);
                        att.hideCount++;
                        att.rend.enabled = false;
                    }
                }
            }
        }

        static void RestoreAttachmentsForHole(HoleEntry hole)
        {
            if (hole.hiddenAttachments == null) return;
            for (int i = 0; i < hole.hiddenAttachments.Count; i++)
            {
                var att = hole.hiddenAttachments[i];
                att.hideCount = Mathf.Max(0, att.hideCount - 1);
                if (att.hideCount == 0 && att.rend) att.rend.enabled = true;
            }
            hole.hiddenAttachments.Clear();
        }

        void RebuildCarvedBoxGeometry(StructureState st)
        {
            foreach (var sb in st.subBoxes)
            {
                if (!sb) continue;
                if (sb.TryGetComponent<Collider>(out var sbc)) sbc.enabled = false;
                Destroy(sb);
            }
            st.subBoxes.Clear();
            foreach (var m in st.subBoxMeshes) if (m) Destroy(m);
            st.subBoxMeshes.Clear();

            for (int i = 0; i < st.holes.Count; i++)
            {
                var h = st.holes[i];
                if (h.borderGO)
                {
                    if (h.borderGO.TryGetComponent<Collider>(out var hbc)) hbc.enabled = false;
                    Destroy(h.borderGO);
                    h.borderGO = null;
                }
                if (h.borderMesh) { Destroy(h.borderMesh); h.borderMesh = null; }
            }

            if (st.holes.Count == 0)
            {
                if (st.origRenderers != null && st.origRenderers.Length > 0)
                {
                    for (int ri = 0; ri < st.origRenderers.Length; ri++)
                        if (st.origRenderers[ri]) st.origRenderers[ri].enabled = true;
                }
                else if (st.origRenderer)
                {
                    st.origRenderer.enabled = true;
                }
                st.origCollider.enabled = true;
                if (st.origObstacle) st.origObstacle.enabled = true;
                return;
            }

            if (st.origRenderers != null && st.origRenderers.Length > 0)
            {
                for (int ri = 0; ri < st.origRenderers.Length; ri++)
                    if (st.origRenderers[ri]) st.origRenderers[ri].enabled = false;
            }
            else if (st.origRenderer)
            {
                st.origRenderer.enabled = false;
            }
            st.origCollider.enabled = false;
            if (st.origObstacle) st.origObstacle.enabled = false;

            var boxes = new List<Bounds> { st.origLocalBounds };
            for (int i = 0; i < st.holes.Count; i++)
            {
                var h = st.holes[i];
                FractureMeshGen.SubtractBox(boxes, h.localBox);
                if (h.extraDroppedBoxes != null)
                    for (int eb = 0; eb < h.extraDroppedBoxes.Count; eb++)
                        FractureMeshGen.SubtractBox(boxes, h.extraDroppedBoxes[eb]);
            }

            Material outerMat = st.useProceduralOuter
                ? FractureMeshGen.GetExteriorMaterial(st.material, st.baseColor)
                : (st.origMaterials != null && st.origMaterials.Length > 0 ? st.origMaterials[0] : null);
            Material innerMat = FractureMeshGen.GetInteriorMaterial(st.material, st.baseColor);
            Transform parent = st.origCollider.transform;

            for (int i = 0; i < boxes.Count; i++)
            {
                Bounds sub = boxes[i];
                Mesh m = FractureMeshGen.BuildSubBoxMesh(sub, st.origLocalBounds, st.absLossyScale);
                st.subBoxMeshes.Add(m);

                var go = new GameObject("CarvedPart_" + i);
                go.layer = st.origCollider.gameObject.layer;
                go.transform.SetParent(parent, false);
                go.transform.localPosition = Vector3.zero;
                go.transform.localRotation = Quaternion.identity;
                go.transform.localScale = Vector3.one;

                go.AddComponent<MeshFilter>().sharedMesh = m;
                go.AddComponent<MeshRenderer>().sharedMaterials = new[] { outerMat, innerMat };

                var bc = go.AddComponent<BoxCollider>();
                bc.center = sub.center;
                bc.size = sub.size;

                go.AddComponent<SubColliderLink>().structureId = st.id;
                st.subBoxes.Add(go);
            }

            Vector3 ls = parent.lossyScale;
            Vector3 signScale = new Vector3(ls.x < 0 ? -1f : 1f, ls.y < 0 ? -1f : 1f, ls.z < 0 ? -1f : 1f);

            for (int hi = 0; hi < st.holes.Count; hi++)
            {
                var h = st.holes[hi];
                if (h.borderCells == null || h.borderCells.Count == 0) continue;

                var keptCells = new List<ShardMeshData>(h.borderCells.Count);
                for (int ci = 0; ci < h.borderCells.Count; ci++)
                {
                    var cell = h.borderCells[ci];
                    Vector3 localPos = new Vector3(
                        cell.metricCentroid.x / st.absLossyScale.x,
                        cell.metricCentroid.y / st.absLossyScale.y,
                        cell.metricCentroid.z / st.absLossyScale.z);

                    bool masked = false;
                    for (int oi = 0; oi < st.holes.Count; oi++)
                    {
                        if (oi == hi) continue;
                        var other = st.holes[oi];
                        if (oi > hi && other.localBox.Contains(localPos)) { masked = true; break; }

                        int uA = (other.thinAxis + 1) % 3, vA = (other.thinAxis + 2) % 3;
                        float du = cell.metricCentroid[uA] - other.impactMetric[uA];
                        float dv = cell.metricCentroid[vA] - other.impactMetric[vA];
                        if (du * du + dv * dv <= other.openRadiusMetric * other.openRadiusMetric) { masked = true; break; }
                    }
                    if (!masked) keptCells.Add(cell);
                }

                if (keptCells.Count == 0) continue;

                Mesh borderMesh = FractureMeshGen.CombineBorderCellsToLocalMesh(keptCells, st.absLossyScale, signScale);
                if (borderMesh.vertexCount == 0) { Destroy(borderMesh); continue; }
                h.borderMesh = borderMesh;

                var bgo = new GameObject("BreachBorder_" + h.id);
                bgo.layer = st.origCollider.gameObject.layer;
                bgo.transform.SetParent(parent, false);
                bgo.transform.localPosition = Vector3.zero;
                bgo.transform.localRotation = Quaternion.identity;
                bgo.transform.localScale = Vector3.one;

                bgo.AddComponent<MeshFilter>().sharedMesh = borderMesh;
                bgo.AddComponent<MeshRenderer>().sharedMaterials = new[] { outerMat ? outerMat : innerMat, innerMat };

                var mc = bgo.AddComponent<MeshCollider>();
                mc.sharedMesh = borderMesh;
                bgo.AddComponent<SubColliderLink>().structureId = st.id;

                h.borderGO = bgo;
            }
        }

        void RebuildCarvedReadableMesh(
            StructureState st,
            int newestHoleIdx,
            out Bounds removedWorldBounds,
            out bool anyRemovedForNewest,
            out List<Bounds> islandWorldBounds,
            out List<(MeshPartState part, Bounds metricIsland)> metricIslands)
        {
            removedWorldBounds = default;
            anyRemovedForNewest = false;
            islandWorldBounds = new List<Bounds>();
            metricIslands = new List<(MeshPartState, Bounds)>();

            for (int i = 0; i < st.meshParts.Count; i++)
            {
                var p = st.meshParts[i];
                if (p.carvedCol) p.carvedCol.enabled = false;
                if (p.carvedVisGO) Destroy(p.carvedVisGO);
                if (p.runtimeMesh) Destroy(p.runtimeMesh);
                p.carvedVisGO = null;
                p.carvedCol = null;
                p.runtimeMesh = null;
            }

            if (st.holes.Count == 0)
            {
                if (st.lodGroup) st.lodGroup.enabled = true;
                if (st.secondaryLodRenderers != null)
                {
                    for (int i = 0; i < st.secondaryLodRenderers.Length; i++)
                        if (st.secondaryLodRenderers[i]) st.secondaryLodRenderers[i].enabled = true;
                }
                for (int i = 0; i < st.meshParts.Count; i++)
                    if (st.meshParts[i].mr) st.meshParts[i].mr.enabled = true;
                if (st.origRenderer) st.origRenderer.enabled = true;
                var origMc = st.origCollider as MeshCollider;
                if (origMc && st.origColliderMesh) origMc.sharedMesh = st.origColliderMesh;
                st.origCollider.enabled = true;
                if (st.origObstacle) st.origObstacle.enabled = true;
                return;
            }

            if (st.lodGroup) st.lodGroup.enabled = false;
            if (st.secondaryLodRenderers != null)
            {
                for (int i = 0; i < st.secondaryLodRenderers.Length; i++)
                    if (st.secondaryLodRenderers[i]) st.secondaryLodRenderers[i].enabled = false;
            }
            if (st.origRenderer) st.origRenderer.enabled = false;
            st.origCollider.enabled = false;
            if (st.origObstacle) st.origObstacle.enabled = false;

            Transform structTr = st.origCollider.transform;
            var holesForPart = new List<FractureMeshGen.MeshHoleSpec>(st.holes.Count);

            for (int pi = 0; pi < st.meshParts.Count; pi++)
            {
                var part = st.meshParts[pi];
                if (part.mr) part.mr.enabled = false;
                if (part.cachedMesh == null || !part.mf) continue;

                Transform pTr = part.mf.transform;
                Vector3 pls = pTr.lossyScale;
                Vector3 pAbs = new Vector3(
                    Mathf.Max(0.01f, Mathf.Abs(pls.x)),
                    Mathf.Max(0.01f, Mathf.Abs(pls.y)),
                    Mathf.Max(0.01f, Mathf.Abs(pls.z)));

                holesForPart.Clear();
                for (int hi = 0; hi < st.holes.Count; hi++)
                {
                    var h = st.holes[hi];
                    Vector3 wCenter = structTr.TransformPoint(h.localCenter);
                    Vector3 pLocal = pTr.InverseTransformPoint(wCenter);
                    holesForPart.Add(new FractureMeshGen.MeshHoleSpec
                    {
                        metricCenter = Vector3.Scale(pLocal, pAbs),
                        worldRadius = h.openRadiusMetric,
                        seed = h.id * 631 + st.id
                    });
                }

                Mesh carved = FractureMeshGen.CarveReadableMesh(
                    part.cachedMesh,
                    pAbs,
                    st.isFloor,
                    pTr,
                    st.origCollider,
                    st.id,
                    holesForPart,
                    newestHoleIdx,
                    out Bounds partRemM,
                    out bool partRemAny,
                    out List<Bounds> partIslandsM);

                if (partRemAny)
                {
                    Bounds localRem = new Bounds(
                        new Vector3(partRemM.center.x / pAbs.x, partRemM.center.y / pAbs.y, partRemM.center.z / pAbs.z),
                        new Vector3(partRemM.size.x / pAbs.x, partRemM.size.y / pAbs.y, partRemM.size.z / pAbs.z));
                    Bounds wRem = TransformLocalBounds(pTr, localRem);
                    if (!anyRemovedForNewest) { removedWorldBounds = wRem; anyRemovedForNewest = true; }
                    else removedWorldBounds.Encapsulate(wRem);
                }

                for (int ii = 0; ii < partIslandsM.Count; ii++)
                {
                    Bounds im = partIslandsM[ii];
                    metricIslands.Add((part, im));
                    Bounds localIsl = new Bounds(
                        new Vector3(im.center.x / pAbs.x, im.center.y / pAbs.y, im.center.z / pAbs.z),
                        new Vector3(im.size.x / pAbs.x, im.size.y / pAbs.y, im.size.z / pAbs.z));
                    islandWorldBounds.Add(TransformLocalBounds(pTr, localIsl));
                }

                bool hasTris = false;
                for (int s = 0; s < carved.subMeshCount; s++)
                    if (carved.GetIndexCount(s) >= 3) { hasTris = true; break; }

                if (!hasTris)
                {
                    Destroy(carved);
                    continue;
                }

                part.runtimeMesh = carved;
                var visGO = new GameObject("CarvedMeshVisual");
                visGO.layer = st.origCollider.gameObject.layer;
                visGO.transform.SetParent(pTr, false);
                visGO.transform.localPosition = Vector3.zero;
                visGO.transform.localRotation = Quaternion.identity;
                visGO.transform.localScale = Vector3.one;

                visGO.AddComponent<MeshFilter>().sharedMesh = carved;
                visGO.AddComponent<MeshRenderer>().sharedMaterials = part.origMats;

                var mc = visGO.AddComponent<MeshCollider>();
                mc.sharedMesh = carved;
                mc.convex = false;
                visGO.AddComponent<SubColliderLink>().structureId = st.id;

                part.carvedVisGO = visGO;
                part.carvedCol = mc;
            }
        }

        // ------------------------------------------------------------------ Shard Spawning & Physics

        void SpawnShardObjects(
            StructureState st,
            List<ShardMeshData> shards,
            Transform srcTr,
            Vector3 hitPoint,
            Vector3 dir,
            float dmg,
            bool isBlast,
            ReassemblyGroup group)
        {
            Material outerMat = st.useProceduralOuter
                ? FractureMeshGen.GetExteriorMaterial(st.material, st.baseColor)
                : (st.origMaterials != null && st.origMaterials.Length > 0 ? st.origMaterials[0] : null);
            Material innerMat = FractureMeshGen.GetInteriorMaterial(st.material, st.baseColor);
            Collider playerCol = PlayerHealth.Local && PlayerHealth.Local.motor ? PlayerHealth.Local.motor.Controller : null;

            var wallCols = group.ignoredWallCols;
            wallCols.Clear();
            for (int i = 0; i < st.subBoxes.Count; i++)
                if (st.subBoxes[i] && st.subBoxes[i].TryGetComponent<Collider>(out var wc)) wallCols.Add(wc);
            for (int i = 0; i < st.holes.Count; i++)
                if (st.holes[i].borderGO && st.holes[i].borderGO.TryGetComponent<Collider>(out var bc2)) wallCols.Add(bc2);
            for (int i = 0; i < st.meshParts.Count; i++)
                if (st.meshParts[i].carvedCol) wallCols.Add(st.meshParts[i].carvedCol);

            group.ignoreWallTimer = wallCols.Count > 0 ? 0.28f : 0f;

            float forceMul = isBlast ? 1.85f : (dmg >= 110f ? 1.35f : 1.1f);
            Vector3 shootDir = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.down;

            Vector3 ejectNormal = shootDir;
            if (group.hole != null)
            {
                int ta = group.hole.thinAxis;
                ejectNormal = (ta == 0 ? srcTr.right : ta == 1 ? srcTr.up : srcTr.forward).normalized;
                if (Vector3.Dot(ejectNormal, shootDir) < 0f) ejectNormal = -ejectNormal;
            }

            for (int i = 0; i < shards.Count; i++)
            {
                var sd = shards[i];
                Vector3 localFromMetric = new Vector3(
                    sd.metricCentroid.x / st.absLossyScale.x,
                    sd.metricCentroid.y / st.absLossyScale.y,
                    sd.metricCentroid.z / st.absLossyScale.z);
                Vector3 targetPos = srcTr.TransformPoint(localFromMetric);
                Quaternion worldRot = srcTr.rotation;

                Vector3 away = targetPos - hitPoint;
                Vector3 radial = new Vector3(away.x, away.y * 0.5f, away.z);
                Vector3 radialDir = radial.sqrMagnitude > 1e-4f ? radial.normalized : Random.onUnitSphere;

                Vector3 spawnPos = targetPos;
                Vector3 vel;
                if (group.hole == null)
                {
                    Vector3 upAway = (away.sqrMagnitude > 1e-4f ? away.normalized : Vector3.up);
                    spawnPos += upAway * 0.05f;
                    vel = (upAway * Random.Range(4.0f, 8.2f) + shootDir * Random.Range(2.2f, 4.5f) + Vector3.up * Random.Range(1.2f, 2.8f)) * forceMul;
                }
                else if (group.isFloor)
                {
                    bool dropDown = (i % 5) != 0;
                    Vector3 horiz = new Vector3(away.x, 0f, away.z);
                    Vector3 horizDir = horiz.sqrMagnitude > 1e-4f ? horiz.normalized : new Vector3(Random.Range(-1f, 1f), 0f, Random.Range(-1f, 1f)).normalized;
                    if (dropDown)
                    {
                        spawnPos -= Vector3.up * 0.12f;
                        vel = (-Vector3.up * Random.Range(3.2f, 6.8f) * forceMul) + horizDir * Random.Range(1.2f, 3.0f);
                    }
                    else
                    {
                        spawnPos += Vector3.up * 0.08f;
                        vel = (Vector3.up * Random.Range(2.4f, 4.4f) + horizDir * Random.Range(2.5f, 4.5f)) * forceMul;
                    }
                }
                else
                {
                    bool forwardSide = (i % 4) != 0;
                    if (forwardSide)
                    {
                        spawnPos += ejectNormal * Random.Range(0.08f, 0.20f);
                        vel = ejectNormal * (Random.Range(5.0f, 9.8f) * forceMul)
                            + radialDir * Random.Range(1.6f, 3.8f)
                            + Vector3.up * Random.Range(0.9f, 2.4f);
                    }
                    else
                    {
                        spawnPos -= ejectNormal * Random.Range(0.08f, 0.16f);
                        vel = -ejectNormal * (Random.Range(3.2f, 6.5f) * forceMul)
                            + radialDir * Random.Range(1.5f, 3.5f)
                            + Vector3.up * Random.Range(0.8f, 2.0f);
                    }
                }

                if (st.material == DestructMaterial.Glass) vel *= 1.3f;

                var go = new GameObject("WorldShard");
                go.layer = DebrisLayer;
                go.AddComponent<WorldChunkTag>();
                go.transform.position = spawnPos;
                const float MaxShardDim = 0.62f;
                float maxDim = Mathf.Max(sd.size.x, Mathf.Max(sd.size.y, sd.size.z));
                float baseScale = maxDim > MaxShardDim ? (MaxShardDim / maxDim) : 1f;

                go.transform.rotation = worldRot;
                go.transform.localScale = Vector3.one * (0.90f * baseScale);

                go.AddComponent<MeshFilter>().sharedMesh = sd.mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = new[] { outerMat ? outerMat : innerMat, innerMat };

                Collider shardCol;
                float minSide = Mathf.Min(sd.size.x, Mathf.Min(sd.size.y, sd.size.z));
                if (minSide >= 0.025f && sd.mesh.vertexCount >= 4)
                {
                    var mc = go.AddComponent<MeshCollider>();
                    mc.sharedMesh = sd.mesh;
                    mc.convex = true;
                    shardCol = mc;
                }
                else
                {
                    var bc = go.AddComponent<BoxCollider>();
                    bc.size = Vector3.Max(sd.size, Vector3.one * 0.03f);
                    shardCol = bc;
                }
                if (playerCol) Physics.IgnoreCollision(shardCol, playerCol, true);
                for (int w = 0; w < wallCols.Count; w++)
                    if (wallCols[w]) Physics.IgnoreCollision(shardCol, wallCols[w], true);

                var rb = go.AddComponent<Rigidbody>();
                float density = st.material == DestructMaterial.Metal ? 2.8f : st.material == DestructMaterial.Wood ? 0.9f : 1.8f;
                float volScale = baseScale * baseScale * baseScale;
                rb.mass = Mathf.Clamp(sd.approxVolume * volScale * density * 8f, 0.35f, 18f);
                rb.linearDamping = 0.15f;
                rb.angularDamping = 0.45f;
                rb.sleepThreshold = 0.12f;

                rb.linearVelocity = Vector3.ClampMagnitude(vel, 22f);
                rb.angularVelocity = Random.insideUnitSphere * Random.Range(5f, 13f);

                var snd = go.AddComponent<PhysicsDebris>();
                snd.sound = st.material == DestructMaterial.Metal ? Sfx.ImpactMetal : Sfx.ImpactConcrete;
                snd.volume = 0.2f;
                snd.maxSounds = 1;

                group.shards.Add(new ShardItem
                {
                    go = go,
                    tr = go.transform,
                    rb = rb,
                    col = shardCol,
                    rend = mr,
                    mesh = sd.mesh,
                    targetPos = targetPos,
                    targetRot = worldRot,
                    baseScale = baseScale,
                    mpb = new MaterialPropertyBlock()
                });
                activeChunkCount++;
            }

            group.shards.Sort((a, b) =>
            {
                float da = (a.targetPos - group.groupCenter).sqrMagnitude;
                float db = (b.targetPos - group.groupCenter).sqrMagnitude;
                return db.CompareTo(da);
            });
            for (int i = 0; i < group.shards.Count; i++)
                group.shards[i].stagger = group.shards.Count > 1 ? (i / (float)(group.shards.Count - 1)) * 0.38f : 0f;
        }

        void RegisterReassemblyGroup(ReassemblyGroup g)
        {
            reassemblies.Add(g);

            int clearingChunks = 0;
            for (int i = 0; i < reassemblies.Count - 1; i++)
            {
                if (reassemblies[i].phase != ReasmPhase.Waiting)
                    clearingChunks += reassemblies[i].shards.Count;
            }

            while (activeChunkCount - clearingChunks > MaxActiveChunks && reassemblies.Count > 1)
            {
                float minAge = (activeChunkCount - clearingChunks) > MaxActiveChunks * 1.6f ? 2.5f : 5.0f;
                ReassemblyGroup oldestWait = null;
                float bestTimer = -1f;
                for (int i = 0; i < reassemblies.Count - 1; i++)
                {
                    var rg = reassemblies[i];
                    if (rg.phase == ReasmPhase.Waiting && rg.timer >= minAge && rg.timer > bestTimer)
                    {
                        bestTimer = rg.timer;
                        oldestWait = rg;
                    }
                }
                if (oldestWait == null) break;
                BeginTelegraph(oldestWait);
                clearingChunks += oldestWait.shards.Count;
            }
        }

        void ForceEarliestReassemblyFor(StructureState st)
        {
            for (int i = 0; i < reassemblies.Count; i++)
            {
                if (reassemblies[i].owner == st)
                {
                    FinishReassembly(i);
                    return;
                }
            }
        }

        // ------------------------------------------------------------------ Update & Reassembly Animation

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (!syncedPlayerCol && walkThroughCols.Count > 0)
                SyncPlayerWalkThroughIgnores();

            // Decay ember heat on active on-mesh crack impacts
            foreach (var kv in byId)
            {
                var st = kv.Value;
                if (st.crackImpacts.Count == 0) continue;
                bool changed = st.cracksDirty;
                for (int i = 0; i < st.crackImpacts.Count; i++)
                {
                    if (st.crackImpacts[i].heat > 0f)
                    {
                        st.crackImpacts[i].heat = Mathf.MoveTowards(st.crackImpacts[i].heat, 0f, dt * 0.45f);
                        changed = true;
                    }
                }
                if (changed) SyncCrackOverlays(st);
            }

            foreach (var kv in coverCracks)
            {
                var cs = kv.Value;
                if (cs.impacts.Count == 0) continue;
                bool changed = cs.dirty;
                for (int i = 0; i < cs.impacts.Count; i++)
                {
                    if (cs.impacts[i].heat > 0f)
                    {
                        cs.impacts[i].heat = Mathf.MoveTowards(cs.impacts[i].heat, 0f, dt * 0.45f);
                        changed = true;
                    }
                }
                if (changed) SyncCoverCracks(cs);
            }

            for (int i = reassemblies.Count - 1; i >= 0; i--)
            {
                var g = reassemblies[i];
                g.timer += dt;

                if (g.ignoreWallTimer > 0f)
                {
                    g.ignoreWallTimer -= dt;
                    if (g.ignoreWallTimer <= 0f)
                    {
                        for (int s = 0; s < g.shards.Count; s++)
                        {
                            var sc = g.shards[s].col;
                            if (!sc) continue;
                            for (int w = 0; w < g.ignoredWallCols.Count; w++)
                                if (g.ignoredWallCols[w]) Physics.IgnoreCollision(sc, g.ignoredWallCols[w], false);
                        }
                        g.ignoredWallCols.Clear();
                    }
                }

                if (g.phase == ReasmPhase.Waiting)
                {
                    if (g.timer >= g.waitDuration)
                        BeginTelegraph(g);
                }
                else if (g.phase == ReasmPhase.Telegraph)
                {
                    float u = Mathf.Clamp01(g.timer / g.telegraphDuration);
                    UpdateTelegraph(g, u);
                    if (g.timer >= g.telegraphDuration)
                        BeginFlight(g);
                }
                else
                {
                    float u = Mathf.Clamp01(g.timer / g.flyDuration);
                    UpdateFlight(g, u);
                    if (g.timer >= g.flyDuration)
                        FinishReassembly(i);
                }
            }
        }

        void BeginTelegraph(ReassemblyGroup g)
        {
            g.phase = ReasmPhase.Telegraph;
            g.timer = 0f;
        }

        void UpdateTelegraph(ReassemblyGroup g, float u)
        {
            Color glow = new Color(1f, 0.68f, 0.22f) * (Mathf.Sin(u * Mathf.PI) * 1.4f);
            for (int i = 0; i < g.shards.Count; i++)
            {
                var s = g.shards[i];
                if (!s.tr) continue;
                if (s.rb && !s.rb.isKinematic)
                {
                    s.rb.AddForce(Vector3.up * (1.2f * s.rb.mass * Time.deltaTime), ForceMode.Impulse);
                    s.tr.position += Random.insideUnitSphere * 0.012f * u;
                }
                if (s.rend)
                {
                    s.mpb.SetColor("_EmissionColor", glow);
                    s.rend.SetPropertyBlock(s.mpb, 1);
                }
            }
        }

        void BeginFlight(ReassemblyGroup g)
        {
            g.phase = ReasmPhase.Flying;
            g.timer = 0f;
            for (int i = 0; i < g.shards.Count; i++)
            {
                var s = g.shards[i];
                if (!s.tr) continue;
                if (s.col) s.col.enabled = false;
                if (s.rb)
                {
                    s.rb.linearVelocity = Vector3.zero;
                    s.rb.angularVelocity = Vector3.zero;
                    s.rb.isKinematic = true;
                }
                s.startPos = s.tr.position;
                s.startRot = s.tr.rotation;

                float liftH = Random.Range(0.45f, 0.95f);
                s.liftPos = s.startPos + Vector3.up * liftH;
                Vector3 mid = Vector3.Lerp(s.liftPos, s.targetPos, 0.5f);
                Vector3 tangent = Vector3.Cross(Vector3.up, (s.targetPos - s.startPos).sqrMagnitude > 0.01f ? (s.targetPos - s.startPos).normalized : Vector3.forward);
                if (tangent.sqrMagnitude < 0.01f) tangent = Vector3.right;
                float swirl = (i % 2 == 0 ? 1f : -1f) * Random.Range(0.25f, 0.7f);
                s.ctrl1 = Vector3.Lerp(s.liftPos, mid, 0.55f) + Vector3.up * 0.6f + tangent * swirl;
                s.ctrl2 = Vector3.Lerp(mid, s.targetPos, 0.6f) + Vector3.up * 0.35f - tangent * (swirl * 0.4f);
            }
        }

        void UpdateFlight(ReassemblyGroup g, float u)
        {
            for (int i = 0; i < g.shards.Count; i++)
            {
                var s = g.shards[i];
                if (!s.tr) continue;

                float su = Mathf.Clamp01((u - s.stagger) / Mathf.Max(0.05f, 1f - s.stagger));
                if (su <= 0f) continue;

                Vector3 pos;
                Quaternion rot;
                float scale = 1f;

                if (su < 0.22f)
                {
                    float p = Anim.Smooth(su / 0.22f);
                    pos = Vector3.Lerp(s.startPos, s.liftPos, p);
                    rot = Quaternion.Slerp(s.startRot, s.targetRot, p * 0.25f);
                    scale = Mathf.Lerp(0.90f, 0.94f, p);
                }
                else if (su < 0.92f)
                {
                    float p = Anim.Smooth((su - 0.22f) / 0.70f);
                    pos = CubicBezier(s.liftPos, s.ctrl1, s.ctrl2, s.targetPos, p);
                    rot = Quaternion.Slerp(s.startRot, s.targetRot, 0.25f + p * 0.75f);
                    scale = Mathf.Lerp(0.94f, 1.0f, p);
                }
                else
                {
                    float p = (su - 0.92f) / 0.08f;
                    pos = s.targetPos;
                    rot = s.targetRot;
                    scale = 1f + Mathf.Sin(p * Mathf.PI) * 0.05f;

                    if (!s.snapped)
                    {
                        s.snapped = true;
                        if (s.rend)
                        {
                            s.mpb.SetColor("_EmissionColor", Color.black);
                            s.rend.SetPropertyBlock(s.mpb, 1);
                        }
                    }
                }

                s.tr.position = pos;
                s.tr.rotation = rot;
                s.tr.localScale = Vector3.one * (scale * s.baseScale);
            }
        }

        static Vector3 CubicBezier(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float it = 1f - t;
            return (it * it * it) * p0 + (3f * it * it * t) * p1 + (3f * it * t * t) * p2 + (t * t * t) * p3;
        }

        void FinishReassembly(int index)
        {
            var g = reassemblies[index];
            reassemblies.RemoveAt(index);

            EnsurePlayerNotTrapped(g.worldSafetyBounds, g.pushOutDir, g.isFloor);

            for (int i = 0; i < g.shards.Count; i++)
            {
                var s = g.shards[i];
                if (s.go) Destroy(s.go);
                if (s.mesh) Destroy(s.mesh);
                activeChunkCount = Mathf.Max(0, activeChunkCount - 1);
            }

            var st = g.owner;
            if (st != null && st.origCollider)
            {
                if (g.hole == null)
                {
                    st.wholeBroken = false;
                    st.wholeHealth = st.wholeMaxHealth;
                    st.wholeCrackStage = 0;
                    if (st.loosened)
                    {
                        st.loosened = false;
                        loosenedProps.Remove(st);
                        if (st.addedTempRb && st.origRigidbody)
                        {
                            Destroy(st.origRigidbody);
                            st.origRigidbody = null;
                            st.addedTempRb = false;
                        }
                        st.origCollider.gameObject.isStatic = st.origStatic;
                    }
                    DestroyTempLoosenGO(st);
                    RestoreDisabledConcaveCols(st);
                    st.origCollider.transform.SetPositionAndRotation(st.savedPos, st.savedRot);
                    if (st.origRenderers != null && st.origRenderers.Length > 0)
                    {
                        for (int ri = 0; ri < st.origRenderers.Length; ri++)
                            if (st.origRenderers[ri]) st.origRenderers[ri].enabled = true;
                    }
                    else if (st.origRenderer)
                    {
                        st.origRenderer.enabled = true;
                    }
                    for (int ai = 0; ai < st.attachments.Count; ai++)
                        if (st.attachments[ai].rend && st.attachments[ai].hideCount == 0)
                            st.attachments[ai].rend.enabled = true;
                    st.origCollider.enabled = true;
                    if (st.extraLodCols != null)
                    {
                        for (int ci = 0; ci < st.extraLodCols.Length; ci++)
                            if (st.extraLodCols[ci]) st.extraLodCols[ci].enabled = true;
                    }
                    if (st.origObstacle) st.origObstacle.enabled = true;
                    if (st.hadRb && st.origRigidbody)
                    {
                        st.origRigidbody.isKinematic = st.origRbKinematic;
                        st.origRigidbody.detectCollisions = true;
                    }
                    SyncCrackOverlays(st);
                    RestoreLoosenedPropsOver(st.origCollider.bounds);
                }
                else
                {
                    if (g.hole.borderGO) Destroy(g.hole.borderGO);
                    if (g.hole.borderMesh) Destroy(g.hole.borderMesh);
                    if (g.hole.borderCells != null)
                        foreach (var bc in g.hole.borderCells) if (bc.mesh) Destroy(bc.mesh);
                    if (g.hole.rimGO) Destroy(g.hole.rimGO);
                    if (g.hole.rimMesh) Destroy(g.hole.rimMesh);
                    RestoreAttachmentsForHole(g.hole);
                    st.holes.Remove(g.hole);

                    if (g.hole.isFloorBreach) RegisterFloorBreach(-1);

                    if (st.mode == StructureMode.BoxCarve)
                        RebuildCarvedBoxGeometry(st);
                    else if (st.mode == StructureMode.MeshCarve)
                        RebuildCarvedReadableMesh(st, -1, out _, out _, out _, out _);

                    SyncCrackOverlays(st);
                    RestoreLoosenedPropsOver(g.worldSafetyBounds);
                }
            }
        }

        // ------------------------------------------------------------------ Safety & Catch-Floor

        void RegisterFloorBreach(int delta)
        {
            activeFloorBreachCount = Mathf.Max(0, activeFloorBreachCount + delta);
            if (activeFloorBreachCount > 0 && disabledCatchFloors.Count == 0)
            {
                foreach (var c in FindObjectsByType<Collider>())
                {
                    if (!c || !c.enabled) continue;
                    if (c.name == "Floor" && c.transform.parent && c.transform.parent.name == "Bounds" &&
                        !c.GetComponent<Renderer>() && !c.GetComponentInChildren<Renderer>())
                    {
                        c.enabled = false;
                        disabledCatchFloors.Add(c);
                    }
                }
            }
            else if (activeFloorBreachCount == 0 && disabledCatchFloors.Count > 0)
            {
                foreach (var c in disabledCatchFloors)
                    if (c) c.enabled = true;
                disabledCatchFloors.Clear();
            }
        }

        static void EnsurePlayerNotTrapped(Bounds healedBounds, Vector3 pushDir, bool isFloor)
        {
            var ph = PlayerHealth.Local;
            if (!ph || ph.IsDead || !ph.motor) return;
            var cc = ph.motor.Controller;
            if (!cc) return;

            Vector3 p = ph.transform.position;
            Bounds playerBounds = new Bounds(p + Vector3.up * (cc.height * 0.5f), new Vector3(cc.radius * 2f, cc.height, cc.radius * 2f));
            if (!healedBounds.Intersects(playerBounds)) return;

            if (isFloor)
            {
                ph.motor.Teleport(new Vector3(p.x, healedBounds.max.y + 0.08f, p.z));
            }
            else
            {
                Vector3 n = new Vector3(pushDir.x, 0f, pushDir.z);
                if (n.sqrMagnitude < 0.01f) n = Vector3.forward;
                n.Normalize();
                float dist = Mathf.Max(healedBounds.extents.x, healedBounds.extents.z) + cc.radius + 0.25f;
                ph.motor.Teleport(new Vector3(healedBounds.center.x, p.y, healedBounds.center.z) + n * dist);
            }
        }

        // ------------------------------------------------------------------ VFX & SFX Helpers

        static void SpawnHitChips(Vector3 p, Vector3 n, DestructMaterial mat, Color baseCol, int count)
        {
            var fx = FX.Ensure();
            switch (mat)
            {
                case DestructMaterial.Wood:
                    fx.Chunks(p, n, count, new Color(0.55f, 0.4f, 0.24f), new Color(0.38f, 0.27f, 0.15f), 3.2f);
                    break;
                case DestructMaterial.Metal:
                    fx.SparkBurst(p, n, count + 2, 5.5f);
                    break;
                case DestructMaterial.Glass:
                    fx.Chunks(p, n, count + 2, new Color(0.75f, 0.92f, 1f), new Color(0.55f, 0.8f, 0.95f), 4f);
                    break;
                default:
                    Color a = Color.Lerp(baseCol, new Color(0.52f, 0.5f, 0.47f), 0.5f);
                    fx.Chunks(p, n, count, a, a * 0.7f, 3.2f);
                    break;
            }
        }

        static void PlayBreakFX(Vector3 center, DestructMaterial mat, Color baseCol, float scale)
        {
            var fx = FX.Ensure();
            float s = Mathf.Clamp(scale, 1f, 3f);
            switch (mat)
            {
                case DestructMaterial.Wood:
                    fx.Chunks(center, Vector3.up, Mathf.RoundToInt(18 * s), new Color(0.6f, 0.45f, 0.27f), new Color(0.35f, 0.24f, 0.13f), 5.5f);
                    fx.DustBurst(center, Vector3.up, 7, new Color(0.55f, 0.48f, 0.38f, 0.5f), new Color(0.45f, 0.4f, 0.32f, 0.4f), 0.9f);
                    ProcAudio.PlayAt(Sfx.WoodBreak, center, 0.85f, 0.1f);
                    break;
                case DestructMaterial.Metal:
                    fx.SparkBurst(center, Vector3.up, Mathf.RoundToInt(22 * s), 7f);
                    fx.Chunks(center, Vector3.up, Mathf.RoundToInt(12 * s), new Color(0.5f, 0.52f, 0.55f), new Color(0.32f, 0.34f, 0.36f), 5f);
                    ProcAudio.PlayAt(Sfx.MetalBreak, center, 0.85f, 0.1f);
                    break;
                case DestructMaterial.Glass:
                    fx.Chunks(center, Vector3.up, Mathf.RoundToInt(22 * s), new Color(0.8f, 0.94f, 1f), new Color(0.58f, 0.82f, 0.95f), 6.5f);
                    ProcAudio.PlayAt(Sfx.GlassBreak, center, 0.85f, 0.1f);
                    break;
                default:
                    Color a = Color.Lerp(baseCol, new Color(0.55f, 0.53f, 0.5f), 0.5f);
                    fx.Puff(center, Vector3.up, Mathf.RoundToInt(10 * s), 0.8f, new Vector2(0.4f, 2f), new Vector2(0.8f, 2f), new Vector2(1.4f, 2.8f),
                            new Color(a.r, a.g, a.b, 0.52f), new Color(a.r * 0.8f, a.g * 0.8f, a.b * 0.8f, 0.4f));
                    fx.Chunks(center, Vector3.up, Mathf.RoundToInt(18 * s), a, a * 0.65f, 5.5f);
                    ProcAudio.PlayAt(Sfx.ConcreteBreak, center, 0.85f, 0.1f);
                    break;
            }

            AIEvents.Emit(center, 15f, null);

            var pc = PlayerHealth.Local ? PlayerHealth.Local.playerCam : null;
            if (pc)
            {
                float d = Vector3.Distance(pc.transform.position, center);
                if (d < 15f) pc.Shake(Mathf.Clamp01((1f - d / 15f) * 0.45f));
            }
        }
    }
}
