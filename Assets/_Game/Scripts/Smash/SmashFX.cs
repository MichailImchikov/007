using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FPS.Smash
{
    /// <summary>
    /// Shader-driven 2.5D fighting VFX manager powered by custom URP HLSL shaders:
    /// - FPS/Smash/ImpactBurst    (anime starburst flashes)
    /// - FPS/Smash/ShockwaveRing  (expanding plasma ripple waves)
    /// - FPS/Smash/EnergyBeam     (crackling laser beams, sky pillars, plasma streaks, pickup beacons)
    /// - FPS/Smash/EnergyOrb      (swirling volumetric projectiles, gravity runes, pickups, afterimages)
    /// - FPS/Smash/EnergySlash    (scrolling plasma weapon smear ribbons)
    /// - FPS/Smash/HexShield      (hexagonal energy shields & boundary walls)
    /// </summary>
    public class SmashFX : MonoBehaviour
    {
        public static SmashFX I { get; private set; }

        enum FxMode { StandardFade, ShaderProgress }

        class BurstItem
        {
            public Transform tr;
            public Renderer rend;
            public Material mat;
            public FxMode mode;
            public Vector3 vel;
            public Vector3 startScale;
            public Vector3 endScale;
            public Color color;
            public float age;
            public float life;
            public float drag;
            public float gravity;
            public float rotSpeed;
        }

        readonly List<BurstItem> items = new List<BurstItem>(180);
        readonly List<ChainFx> chains = new List<ChainFx>(12);
        readonly Dictionary<int, ChainFx> liveChains = new Dictionary<int, ChainFx>();
        int nextChainId = 1;
        readonly List<MeshPopFx> meshPops = new List<MeshPopFx>(48);
        readonly Dictionary<string, GameObject> vfxPrefabs = new Dictionary<string, GameObject>();
        readonly List<SpriteBurst2D> spriteBursts = new List<SpriteBurst2D>(64);
        readonly Queue<GameObject> bloodDecals = new Queue<GameObject>(48);
        const int MaxBloodDecals = 42;
        static Sprite sprBloodSplash, sprInkSlash, sprBloodPool, sprInquisitionCross;
        static Sprite sprInkSmoke, sprOccultSigil, sprCursedBolt;
        static Sprite sprClawSwipe, sprHammerArc;
        static readonly Dictionary<FighterId, Sprite> fighterImpactSprites = new Dictionary<FighterId, Sprite>();
        static Sprite sprRelicHeal, sprRelicPower, sprRelicSpeed, sprRelicUlt, sprRelicBomb;
        static bool loaded2DSprites;
        MaterialPropertyBlock mpb;

        class SpriteBurst2D
        {
            public Transform tr;
            public SpriteRenderer sr;
            public Vector3 vel;
            public Vector3 startScale;
            public Vector3 endScale;
            public Color color;
            public float age;
            public float life;
            public float gravity;
            public float rotSpeed;
        }

        static void Ensure2DVfxSprites()
        {
            if (loaded2DSprites) return;
            loaded2DSprites = true;
            sprBloodSplash      = LoadVfxSprite("VFX_BloodSplash");
            sprInkSlash         = LoadVfxSprite("VFX_InkSlash");
            sprBloodPool        = LoadVfxSprite("VFX_BloodPool");
            sprInquisitionCross = LoadVfxSprite("VFX_InquisitionCross");
            sprInkSmoke         = LoadVfxSprite("VFX_InkSmoke");
            sprOccultSigil      = LoadVfxSprite("VFX_OccultSigil");
            sprCursedBolt       = LoadVfxSprite("VFX_CursedBolt");
            sprClawSwipe        = LoadVfxSprite("VFX_ClawSwipe");
            sprHammerArc        = LoadVfxSprite("VFX_HammerArc");
            sprRelicHeal        = LoadVfxSprite("Relic_BloodChalice");
            sprRelicPower       = LoadVfxSprite("Relic_BurningSkull");
            sprRelicSpeed       = LoadVfxSprite("Relic_RavenVial");
            sprRelicUlt         = LoadVfxSprite("Relic_ReliquaryCross");
            sprRelicBomb        = LoadVfxSprite("Relic_AlchemicalBomb");

            fighterImpactSprites.Clear();
            fighterImpactSprites[FighterId.Ronin]    = sprInquisitionCross;
            fighterImpactSprites[FighterId.Titan]    = LoadVfxSprite("VFX_Impact_Titan");
            fighterImpactSprites[FighterId.Spark]    = LoadVfxSprite("VFX_Impact_Spark");
            fighterImpactSprites[FighterId.Arcanus]  = LoadVfxSprite("VFX_Impact_Arcanus");
            fighterImpactSprites[FighterId.Phantom]  = LoadVfxSprite("VFX_Impact_Phantom");
            fighterImpactSprites[FighterId.Valkyrie] = LoadVfxSprite("VFX_Impact_Valkyrie");
            fighterImpactSprites[FighterId.Pyro]     = LoadVfxSprite("VFX_Impact_Pyro");
            fighterImpactSprites[FighterId.Frost]    = LoadVfxSprite("VFX_Impact_Frost");
            fighterImpactSprites[FighterId.Vector]   = LoadVfxSprite("VFX_Impact_Vector");
            fighterImpactSprites[FighterId.Chronos]  = LoadVfxSprite("VFX_Impact_Chronos");
            fighterImpactSprites[FighterId.Berserk]  = LoadVfxSprite("VFX_Impact_Berserk");
        }

        public static Sprite GetFighterImpactSprite(FighterId? id)
        {
            Ensure2DVfxSprites();
            if (id.HasValue && fighterImpactSprites.TryGetValue(id.Value, out var spr) && spr != null)
                return spr;
            return null;
        }

        public static Sprite GetOccultSigilSprite()
        {
            Ensure2DVfxSprites();
            return sprOccultSigil;
        }

        static Sprite LoadVfxSprite(string name)
        {
            var tex = Resources.Load<Texture2D>($"Smash/DarkFantasy2D/VFX/{name}");
            if (!tex) return null;
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;
            return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 256f);
        }

        class ChainFx
        {
            public Transform root;
            public Transform hook;
            public Transform[] links;
            public Vector3 start;
            public Vector3 end;
            public float age;
            public float life;
            public float linkSpacing;
            public bool retract;
            public bool grapple;
        }

        class MeshPopFx
        {
            public Transform tr;
            public Vector3 startPos;
            public Vector3 endPos;
            public Vector3 startScale;
            public Vector3 peakScale;
            public Vector3 endScale;
            public Vector3 rotSpeed;
            public float age;
            public float life;
            public float riseFrac;
            public float holdFrac;
        }

        public GameObject LoadVfxPrefab(string name)
        {
            if (vfxPrefabs.TryGetValue(name, out var cached))
                return cached;
            var go = Resources.Load<GameObject>($"Smash/VFX/{name}");
            vfxPrefabs[name] = go;
            return go;
        }

        GameObject InstantiateVfx(string name, Transform parent = null)
        {
            var prefab = LoadVfxPrefab(name);
            if (!prefab) return null;
            var inst = Instantiate(prefab, parent ? parent : transform, false);
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            return inst;
        }

        static Shader shSlash, shShockwave, shImpact, shHexShield, shBeam, shOrb;

        static Shader GetShader(ref Shader cache, string name)
        {
            if (!cache) cache = Shader.Find(name);
            return cache;
        }

        public static Material MakeSlashMat(Color color)
        {
            var sh = GetShader(ref shSlash, "FPS/Smash/EnergySlash");
            if (sh)
            {
                var m = new Material(sh);
                m.SetColor("_BaseColor", color);
                m.SetFloat("_Speed", 7.5f);
                m.SetFloat("_NoiseScale", 8.5f);
                m.SetFloat("_Intensity", 2.8f);
                return m;
            }
            return SmashRig.MakeTransparentMat(color, color * 2.2f, true);
        }

        public static Material MakeHexShieldMat(Color color, float hexScale = 9.0f)
        {
            var sh = GetShader(ref shHexShield, "FPS/Smash/HexShield");
            if (sh)
            {
                var m = new Material(sh);
                m.SetColor("_BaseColor", color);
                m.SetFloat("_HexScale", hexScale);
                m.SetFloat("_FresnelPower", 2.4f);
                m.SetFloat("_PulseSpeed", 3.5f);
                m.SetFloat("_Overdrive", 0f);
                return m;
            }
            return SmashRig.MakeTransparentMat(color, color * 1.4f, true);
        }

        public static Material MakeShockwaveMat(Color color, float thickness = 0.14f, float spikes = 14f, float intensity = 2.8f)
        {
            var sh = GetShader(ref shShockwave, "FPS/Smash/ShockwaveRing");
            if (sh)
            {
                var m = new Material(sh);
                m.SetColor("_BaseColor", color);
                m.SetFloat("_Progress", 0.05f);
                m.SetFloat("_Thickness", thickness);
                m.SetFloat("_Spikes", spikes);
                m.SetFloat("_Intensity", intensity);
                return m;
            }
            return SmashRig.MakeTransparentMat(color, color * 2.0f, true);
        }

        public static Material MakeImpactMat(Color color, float rays = 10f, float intensity = 3.2f)
        {
            var sh = GetShader(ref shImpact, "FPS/Smash/ImpactBurst");
            if (sh)
            {
                var m = new Material(sh);
                m.SetColor("_BaseColor", color);
                m.SetFloat("_Progress", 0.05f);
                m.SetFloat("_Rays", rays);
                m.SetFloat("_Intensity", intensity);
                return m;
            }
            return SmashRig.MakeTransparentMat(color, color * 2.4f, true);
        }

        public static Material MakeBeamMat(Color color, float speed = 12f, float intensity = 3.2f)
        {
            var sh = GetShader(ref shBeam, "FPS/Smash/EnergyBeam");
            if (sh)
            {
                var m = new Material(sh);
                m.SetColor("_BaseColor", color);
                m.SetFloat("_Speed", speed);
                m.SetFloat("_Intensity", intensity);
                return m;
            }
            return SmashRig.MakeTransparentMat(color, color * 2.2f, true);
        }

        public static Material MakeOrbMat(Color core, Color rim, float intensity = 2.6f, float speed = 4.5f)
        {
            var sh = GetShader(ref shOrb, "FPS/Smash/EnergyOrb");
            if (sh)
            {
                var m = new Material(sh);
                m.SetColor("_BaseColor", core);
                m.SetColor("_RimColor", rim);
                m.SetFloat("_Speed", speed);
                m.SetFloat("_Intensity", intensity);
                return m;
            }
            return SmashRig.MakeTransparentMat(core, core * 2.0f, true);
        }

        public static SmashFX Ensure()
        {
            if (I) return I;
            var go = new GameObject("SmashFX");
            I = go.AddComponent<SmashFX>();
            return I;
        }

        void Awake()
        {
            I = this;
            mpb = new MaterialPropertyBlock();
        }

        void OnDestroy()
        {
            if (I == this) I = null;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            for (int i = items.Count - 1; i >= 0; i--)
            {
                var it = items[i];
                it.age += dt;
                if (it.age >= it.life || !it.tr)
                {
                    if (it.tr) Destroy(it.tr.gameObject);
                    if (it.mat) Destroy(it.mat);
                    items.RemoveAt(i);
                    continue;
                }
                float u = it.age / it.life;
                it.vel.y -= it.gravity * dt;
                it.vel *= Mathf.Pow(it.drag, dt * 60f);
                it.tr.position += it.vel * dt;
                float ease = 1f - (1f - u) * (1f - u);
                it.tr.localScale = Vector3.Lerp(it.startScale, it.endScale, ease);
                if (Mathf.Abs(it.rotSpeed) > 0.1f)
                    it.tr.Rotate(0f, 0f, it.rotSpeed * dt, Space.Self);

                if (it.rend)
                {
                    it.rend.GetPropertyBlock(mpb);
                    if (it.mode == FxMode.ShaderProgress)
                    {
                        mpb.SetFloat("_Progress", u);
                        mpb.SetColor("_BaseColor", it.color);
                    }
                    else
                    {
                        Color c = it.color;
                        c.a *= (1f - u);
                        mpb.SetColor("_Color", c);
                        mpb.SetColor("_BaseColor", c);
                    }
                    it.rend.SetPropertyBlock(mpb);
                }
            }

            // Update live 3D interlocked chains (Phantom Spectral Chain & Vector Grapple Cable)
            for (int i = chains.Count - 1; i >= 0; i--)
            {
                var ch = chains[i];
                ch.age += dt;
                if (ch.age >= ch.life || !ch.root)
                {
                    if (ch.root) Destroy(ch.root.gameObject);
                    chains.RemoveAt(i);
                    continue;
                }
                UpdateChainPose(ch, ch.age / ch.life);
            }

            // Update 3D Blender mesh pop-in/out VFX (EarthSpikes, LightningBolts, HeavenSpears, IcePrison, ChronoGear, RageSpikes)
            for (int i = meshPops.Count - 1; i >= 0; i--)
            {
                var mp = meshPops[i];
                mp.age += dt;
                if (mp.age >= mp.life || !mp.tr)
                {
                    if (mp.tr) Destroy(mp.tr.gameObject);
                    meshPops.RemoveAt(i);
                    continue;
                }
                float u = mp.age / mp.life;
                if (u < mp.riseFrac)
                {
                    float t = Mathf.Clamp01(u / Mathf.Max(0.01f, mp.riseFrac));
                    float ease = 1f - (1f - t) * (1f - t) * (1f - t);
                    mp.tr.position = Vector3.Lerp(mp.startPos, mp.endPos, ease);
                    mp.tr.localScale = Vector3.Lerp(mp.startScale, mp.peakScale, ease);
                }
                else if (u < mp.holdFrac)
                {
                    mp.tr.position = mp.endPos;
                    mp.tr.localScale = mp.peakScale;
                }
                else
                {
                    float t = Mathf.Clamp01((u - mp.holdFrac) / Mathf.Max(0.01f, 1f - mp.holdFrac));
                    float ease = t * t;
                    mp.tr.localScale = Vector3.Lerp(mp.peakScale, mp.endScale, ease);
                }
                if (mp.rotSpeed.sqrMagnitude > 0.01f)
                    mp.tr.Rotate(mp.rotSpeed * dt, Space.Self);
            }

            // Update hand-drawn 2D Darkest Dungeon blood & ink sprite bursts
            for (int i = spriteBursts.Count - 1; i >= 0; i--)
            {
                var sb = spriteBursts[i];
                sb.age += dt;
                if (sb.age >= sb.life || !sb.tr)
                {
                    if (sb.tr) Destroy(sb.tr.gameObject);
                    spriteBursts.RemoveAt(i);
                    continue;
                }
                float u = sb.age / sb.life;
                sb.vel.y -= sb.gravity * dt;
                sb.tr.position += sb.vel * dt;
                float ease = 1f - (1f - u) * (1f - u);
                sb.tr.localScale = Vector3.Lerp(sb.startScale, sb.endScale, ease);
                if (Mathf.Abs(sb.rotSpeed) > 0.1f)
                    sb.tr.Rotate(0f, 0f, sb.rotSpeed * dt, Space.Self);
                if (sb.sr)
                {
                    Color c = sb.color;
                    // Sharp pop-in, lingering brutal impact, smooth fade at tail
                    float fade = u < 0.55f ? 1f : Mathf.Clamp01(1f - (u - 0.55f) / 0.45f);
                    c.a *= fade;
                    sb.sr.color = c;
                }
            }
        }

        void UpdateChainPose(ChainFx ch, float u)
        {
            // Phase 1 (0..0.28): explosive whip-out!
            // Phase 2 (0.28..0.55): taut bite/anchor hold!
            // Phase 3 (0.55..1.0): rapid metallic reel-back into hand!
            float extend;
            float whipAmp;
            if (u < 0.28f)
            {
                float t = u / 0.28f;
                extend = 1f - (1f - t) * (1f - t) * (1f - t);
                whipAmp = Mathf.Sin(t * Mathf.PI) * 0.42f;
            }
            else if (u < 0.56f)
            {
                extend = 1f;
                whipAmp = Mathf.Sin((u - 0.28f) * 32f) * 0.06f;
            }
            else
            {
                float t = (u - 0.56f) / 0.44f;
                extend = ch.retract ? (1f - t * t) : 1f;
                whipAmp = 0.05f * (1f - t);
            }

            Vector3 dir = ch.end - ch.start;
            float fullLen = Mathf.Max(0.3f, dir.magnitude);
            Vector3 fwd = dir / fullLen;
            float curLen = Mathf.Max(0.25f, fullLen * extend);
            PositionChainGeometry(ch, ch.start, ch.start + fwd * curLen, whipAmp, u * 22f,
                ch.retract ? Mathf.Lerp(1.15f, 0.25f, Mathf.Clamp01((u - 0.85f) / 0.15f)) : 1.0f);
        }

        void PositionChainGeometry(ChainFx ch, Vector3 p0, Vector3 p1, float whipAmp, float phase, float hookScaleMult)
        {
            Vector3 dir = p1 - p0;
            float curLen = Mathf.Max(0.18f, dir.magnitude);
            Vector3 fwd = dir / curLen;
            Vector3 perp = new Vector3(-fwd.y, fwd.x, 0f);
            float baseAng = Mathf.Atan2(fwd.y, fwd.x) * Mathf.Rad2Deg;

            int count = ch.links.Length;
            for (int k = 0; k < count; k++)
            {
                var lk = ch.links[k];
                if (!lk) continue;
                float dist = (k + 0.5f) * ch.linkSpacing;
                if (dist > curLen - 0.12f)
                {
                    lk.gameObject.SetActive(false);
                    continue;
                }
                lk.gameObject.SetActive(true);
                float frac = dist / curLen;
                float wave = Mathf.Sin(frac * Mathf.PI * 2.5f - phase) * Mathf.Sin(frac * Mathf.PI) * whipAmp;
                lk.position = p0 + fwd * dist + perp * wave;
                // Alternate 0° and 90° axial roll so consecutive iron chain links interlock physically!
                float roll = (k % 2 == 0) ? 0f : 90f;
                lk.rotation = Quaternion.Euler(0f, 0f, baseAng) * Quaternion.Euler(roll, 0f, 0f);
            }

            if (ch.hook)
            {
                ch.hook.position = p1;
                ch.hook.rotation = Quaternion.Euler(0f, 0f, baseAng);
                ch.hook.localScale = Vector3.one * ((ch.grapple ? 1.05f : 1.18f) * hookScaleMult);
            }
        }

        /// <summary>Spawns a live simulation-driven 3D spectral chain (Phantom HookPull) whose tip moves in exact lockstep with the dragged enemy.</summary>
        public int SpawnLiveSpectralChain(Vector2 start, Vector2 tipPos, Color accent)
        {
            var linkPrefab = LoadVfxPrefab("ChainLink");
            var hookPrefab = LoadVfxPrefab("ReaperHook");
            if (!linkPrefab || !hookPrefab)
                return -1;

            const float spacing = 0.25f;
            const float linkScale = 0.88f;
            const int maxLinks = 38;

            var root = new GameObject("FX_LiveSpectralChain").transform;
            root.SetParent(transform, false);

            var links = new Transform[maxLinks];
            for (int k = 0; k < maxLinks; k++)
            {
                var lk = InstantiateVfx("ChainLink", root);
                lk.transform.localScale = Vector3.one * linkScale;
                lk.SetActive(false);
                links[k] = lk.transform;
            }

            var hk = InstantiateVfx("ReaperHook", root);
            hk.transform.localScale = Vector3.one * 1.18f;

            var ch = new ChainFx
            {
                root = root,
                hook = hk.transform,
                links = links,
                start = new Vector3(start.x, start.y, -0.18f),
                end = new Vector3(tipPos.x, tipPos.y, -0.18f),
                linkSpacing = spacing,
                retract = true,
                grapple = false,
            };

            int id = nextChainId++;
            liveChains[id] = ch;
            PositionChainGeometry(ch, ch.start, ch.end, 0f, 0f, 1f);
            SpawnHitBurst(start, accent, false, false);
            return id;
        }

        public void UpdateLiveSpectralChain(int handle, Vector2 start, Vector2 tipPos, float whipAmp, float phase, float hookScale = 1f)
        {
            if (handle < 0 || !liveChains.TryGetValue(handle, out var ch) || !ch.root)
                return;
            PositionChainGeometry(ch, new Vector3(start.x, start.y, -0.18f), new Vector3(tipPos.x, tipPos.y, -0.18f), whipAmp, phase, hookScale);
        }

        public void DestroyLiveSpectralChain(int handle)
        {
            if (handle < 0 || !liveChains.TryGetValue(handle, out var ch))
                return;
            if (ch.root) Destroy(ch.root.gameObject);
            liveChains.Remove(handle);
        }

        // ------------------------------------------------------------------ public FX spawners

        void Spawn2DSpriteBurst(Sprite spr, Vector3 pos, Vector3 vel, Vector3 startScale, Vector3 endScale,
                                Color col, float life, float gravity, float rotDeg, float rotSpeed, int order = 35)
        {
            if (!spr) return;
            var go = new GameObject("FX2D_" + spr.name);
            go.transform.SetParent(transform, false);
            go.transform.position = pos;
            go.transform.localScale = startScale;
            go.transform.rotation = Quaternion.Euler(0f, 0f, rotDeg);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = spr;
            sr.color = col;
            sr.sortingOrder = order;
            spriteBursts.Add(new SpriteBurst2D
            {
                tr = go.transform, sr = sr, vel = vel,
                startScale = startScale, endScale = endScale, color = col,
                life = life, gravity = gravity, rotSpeed = rotSpeed,
            });
        }

        public void SpawnInkSlash(Vector2 pos, int facing, bool heavy, FighterId attackerId = FighterId.Ronin)
        {
            Ensure2DVfxSprites();
            Sprite spr = sprInkSlash;
            Color tint = Color.white;
            float scMult = 1f;
            float rotSpeed = -facing * 45f;

            switch (attackerId)
            {
                case FighterId.Spark:
                    spr = sprClawSwipe ? sprClawSwipe : (GetFighterImpactSprite(FighterId.Spark) ?? sprInkSlash);
                    scMult = 1.08f;
                    rotSpeed = -facing * 28f;
                    break;
                case FighterId.Titan:
                    spr = sprHammerArc ? sprHammerArc : sprInkSlash;
                    scMult = 1.18f;
                    rotSpeed = -facing * 55f;
                    break;
                case FighterId.Phantom:
                    spr = GetFighterImpactSprite(FighterId.Phantom) ?? sprInkSlash;
                    scMult = 1.16f;
                    rotSpeed = -facing * 65f;
                    break;
                case FighterId.Berserk:
                    spr = heavy ? (GetFighterImpactSprite(FighterId.Berserk) ?? sprInkSlash) : sprInkSlash;
                    scMult = 1.12f;
                    break;
                case FighterId.Frost:
                    tint = new Color(0.68f, 0.88f, 0.98f, 1f);
                    break;
                case FighterId.Valkyrie:
                    tint = new Color(1.0f, 0.86f, 0.48f, 1f);
                    break;
                case FighterId.Pyro:
                    spr = sprHammerArc ? sprHammerArc : sprInkSlash;
                    tint = new Color(1.0f, 0.72f, 0.34f, 1f);
                    break;
                case FighterId.Chronos:
                    tint = new Color(0.96f, 0.80f, 0.38f, 1f);
                    break;
                case FighterId.Arcanus:
                    tint = new Color(0.86f, 0.42f, 0.68f, 1f);
                    break;
                case FighterId.Vector:
                    spr = GetFighterImpactSprite(FighterId.Vector) ?? sprInkSlash;
                    scMult = 0.88f;
                    rotSpeed = 0f;
                    break;
            }

            if (!spr) return;
            float sc = (heavy ? 1.50f : 1.08f) * scMult;
            Vector3 s0 = new Vector3(facing * sc * 0.72f, sc * 0.72f, 1f);
            Vector3 s1 = new Vector3(facing * sc * 1.25f, sc * 1.18f, 1f);
            float ang = facing > 0 ? Random.Range(-16f, 14f) : Random.Range(-14f, 16f);
            Spawn2DSpriteBurst(spr, new Vector3(pos.x, pos.y, -0.32f), new Vector3(facing * 1.8f, 0f, 0f),
                s0, s1, tint, heavy ? 0.24f : 0.17f, 0f, ang, rotSpeed, order: 36);
        }

        public void SpawnGroundBloodPool(Vector2 hitPos, bool heavy)
        {
            Ensure2DVfxSprites();
            if (!sprBloodPool) return;
            float surfaceY = 0f;
            if (SmashMode.Instance && SmashMode.Instance.Arena)
                surfaceY = SmashMode.Instance.Arena.SampleSurfaceBelow(hitPos.x, hitPos.y + 0.5f, Time.time);

            var go = new GameObject("BloodPoolDecal2D");
            go.transform.SetParent(transform, false);
            float xOff = Random.Range(-0.45f, 0.45f);
            go.transform.position = new Vector3(hitPos.x + xOff, surfaceY + 0.04f, 0.09f);
            float sc = heavy ? Random.Range(0.95f, 1.45f) : Random.Range(0.55f, 0.88f);
            go.transform.localScale = new Vector3((Random.value > 0.5f ? sc : -sc), sc * 0.42f, 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprBloodPool;
            sr.color = new Color(0.88f, 0.82f, 0.82f, heavy ? 0.90f : 0.76f);
            sr.sortingOrder = 6;

            bloodDecals.Enqueue(go);
            while (bloodDecals.Count > MaxBloodDecals)
            {
                var old = bloodDecals.Dequeue();
                if (old) Destroy(old);
            }
        }

        public void SpawnHitBurst(Vector2 pos, Color accent, bool heavy, bool blocked)
        {
            SpawnHitBurst(pos, accent, heavy, blocked, null, 1);
        }

        public void SpawnHitBurst(Vector2 pos, Color accent, bool heavy, bool blocked, FighterId? attackerId, int facing = 1)
        {
            Ensure2DVfxSprites();
            Vector3 p = new Vector3(pos.x, pos.y, -0.40f);
            int dir = facing >= 0 ? 1 : -1;

            if (blocked)
            {
                // Hand-drawn tarnished gold occult ward clash + ash puff (ZERO neon starburst!)
                Color wardGold = new Color(0.96f, 0.78f, 0.36f, 0.92f);
                if (sprOccultSigil)
                    Spawn2DSpriteBurst(sprOccultSigil, p, Vector3.zero, Vector3.one * 0.45f, Vector3.one * 1.15f, wardGold, 0.22f, 0f, Random.Range(0f, 360f), 110f, order: 42);
                if (sprInkSmoke)
                    Spawn2DSpriteBurst(sprInkSmoke, p, new Vector3(Random.Range(-1f, 1f), 0.8f, 0f), Vector3.one * 0.35f, Vector3.one * 0.95f, new Color(0.75f, 0.68f, 0.58f, 0.70f), 0.24f, 0f, Random.Range(-30f, 30f), 40f, order: 39);
                return;
            }

            // 1. Hand-drawn Darkest Dungeon Crimson Arterial Blood Splash!
            if (sprBloodSplash)
            {
                float sc = heavy ? 1.42f : 0.88f;
                float flipX = Random.value > 0.5f ? 1f : -1f;
                Spawn2DSpriteBurst(sprBloodSplash, p, new Vector3(flipX * 1.4f, 0.8f, 0f),
                    new Vector3(flipX * sc * 0.52f, sc * 0.52f, 1f),
                    new Vector3(flipX * sc * 1.25f, sc * 1.18f, 1f),
                    Color.white, heavy ? 0.36f : 0.24f, 2.5f, Random.Range(-28f, 28f), flipX * -25f, order: 40);

                // Secondary dark arterial blood droplets flying under gravity (hand-drawn ink drops, zero neon!)
                int drops = heavy ? 5 : 3;
                for (int i = 0; i < drops; i++)
                {
                    float ang = Random.Range(-0.3f, Mathf.PI + 0.3f);
                    float spd = Random.Range(heavy ? 5.5f : 3.5f, heavy ? 11.5f : 7.5f);
                    Vector3 vel = new Vector3(Mathf.Cos(ang) * spd, Mathf.Sin(ang) * spd + 1.5f, 0f);
                    float dsc = heavy ? Random.Range(0.24f, 0.42f) : Random.Range(0.18f, 0.30f);
                    Color bCol = i % 2 == 0 ? new Color(0.95f, 0.90f, 0.90f, 0.95f) : new Color(0.68f, 0.22f, 0.22f, 0.90f);
                    Spawn2DSpriteBurst(sprBloodSplash, p, vel, Vector3.one * dsc, Vector3.one * (dsc * 0.45f),
                        bCol, Random.Range(0.24f, 0.42f), 22f, Random.Range(0f, 360f), Random.Range(-220f, 220f), order: 39);
                }
            }

            // 2. Signature per-fighter hand-drawn damage impact sprite (claw gouges, molten hammer, scythe crescent, ice shatter, etc.)!
            Sprite sigSpr = GetFighterImpactSprite(attackerId);
            if (sigSpr != null)
            {
                bool directional = attackerId == FighterId.Spark
                    || attackerId == FighterId.Phantom
                    || attackerId == FighterId.Valkyrie
                    || attackerId == FighterId.Vector
                    || attackerId == FighterId.Berserk;
                float sxSign = directional ? dir : (Random.value > 0.5f ? 1f : -1f);
                float s0 = heavy ? 0.68f : 0.46f;
                float s1 = heavy ? 1.56f : 1.02f;
                float life = heavy ? 0.32f : 0.21f;
                float ang = attackerId == FighterId.Ronin
                    ? Random.Range(-8f, 8f)
                    : Random.Range(-22f, 22f);
                float spin = (attackerId == FighterId.Chronos || attackerId == FighterId.Frost || attackerId == FighterId.Titan)
                    ? dir * 32f
                    : 0f;

                Spawn2DSpriteBurst(sigSpr, p + Vector3.back * 0.06f, new Vector3(dir * (heavy ? 0.6f : 0.9f), 0.15f, 0f),
                    new Vector3(sxSign * s0, s0, 1f),
                    new Vector3(sxSign * s1, s1, 1f),
                    Color.white, life, 0f, ang, spin, order: 42);
            }
            else if (heavy && sprInkSmoke)
            {
                // Generic heavy hit fallback (never hardcodes the Inquisition Cross for non-Inquisitor hits!)
                Spawn2DSpriteBurst(sprInkSmoke, p + Vector3.back * 0.05f, Vector3.zero,
                    Vector3.one * 0.65f, Vector3.one * 1.45f,
                    new Color(0.85f, 0.24f, 0.18f, 0.85f), 0.28f, 0f, Random.Range(-18f, 18f), 25f, order: 41);
            }

            // 3. Persistent dark blood splatter staining the gothic stone floor below!
            SpawnGroundBloodPool(pos, heavy);
        }

        public void SpawnDust(Vector2 pos, int count = 5, float spread = 1f)
        {
            Ensure2DVfxSprites();
            if (!sprInkSmoke) return;
            Vector3 p = new Vector3(pos.x, pos.y + 0.16f, -0.15f);
            int n = Mathf.Clamp(count, 1, 5);
            for (int i = 0; i < n; i++)
            {
                Vector3 vel = new Vector3(Random.Range(-2.4f, 2.4f) * spread, Random.Range(0.5f, 1.8f), 0f);
                float sc0 = Random.Range(0.28f, 0.45f);
                float sc1 = Random.Range(0.68f, 1.05f);
                Color ash = new Color(0.72f, 0.68f, 0.64f, 0.56f);
                Spawn2DSpriteBurst(sprInkSmoke, p + new Vector3(Random.Range(-0.2f, 0.2f), 0f, 0f), vel,
                    Vector3.one * sc0, Vector3.one * sc1, ash, Random.Range(0.24f, 0.38f), 0.8f,
                    Random.Range(-30f, 30f), Random.Range(-55f, 55f), order: 16);
            }
        }

        public void SpawnJumpRing(Vector2 pos, Color color)
        {
            Ensure2DVfxSprites();
            // Hand-drawn Darkest Dungeon stone ash & ink smoke puffs under boots (ZERO neon ring!)
            if (sprInkSmoke)
            {
                Vector3 p = new Vector3(pos.x, pos.y + 0.14f, -0.16f);
                Color dust = new Color(0.78f, 0.72f, 0.66f, 0.68f);
                Spawn2DSpriteBurst(sprInkSmoke, p, new Vector3(-1.8f, 0.55f, 0f), new Vector3(-0.35f, 0.26f, 1f), new Vector3(-0.95f, 0.68f, 1f), dust, 0.28f, 0.5f, 12f, 35f, order: 18);
                Spawn2DSpriteBurst(sprInkSmoke, p, new Vector3(+1.8f, 0.55f, 0f), new Vector3(+0.35f, 0.26f, 1f), new Vector3(+0.95f, 0.68f, 1f), dust, 0.28f, 0.5f, -12f, -35f, order: 18);
            }
        }

        /// <summary>
        /// High-visibility Dark Fantasy teleport windup telegraph (Phantom Up+L BackstabBlink & Chronos TimeBlink / TimeRewind).
        /// Spawns a contracting occult/clockwork seal + mist vortex at origin AND an arrival omen at the destination!
        /// </summary>
        public void SpawnTeleportTelegraph(Vector2 origin, Vector2 targetHint, bool hasTarget, Color color, float duration, FighterId fid = FighterId.Phantom)
        {
            Ensure2DVfxSprites();
            float life = Mathf.Clamp(duration, 0.14f, 0.75f);
            Vector3 p0 = new Vector3(origin.x, origin.y + 1.02f, -0.28f);
            bool isChronos = fid == FighterId.Chronos;
            Color sealCol = isChronos
                ? new Color(0.98f, 0.80f, 0.30f, 0.96f)
                : new Color(Mathf.Max(color.r, 0.88f), Mathf.Min(color.g, 0.20f), Mathf.Min(color.b, 0.22f), 0.94f);
            Color destSealCol = isChronos
                ? new Color(1.0f, 0.88f, 0.42f, 0.90f)
                : new Color(0.96f, 0.16f, 0.14f, 0.88f);
            Color mistCol = isChronos
                ? new Color(0.76f, 0.62f, 0.32f, 0.68f)
                : new Color(0.14f, 0.08f, 0.12f, 0.82f);

            // 1. Contracting occult / clockwork sigil around caster as they dissolve
            if (sprOccultSigil)
            {
                Spawn2DSpriteBurst(sprOccultSigil, p0, Vector3.zero,
                    Vector3.one * 1.72f, Vector3.one * 0.22f, sealCol, life, 0f, 0f, isChronos ? -360f : 320f, order: 38);
            }
            // 2. Swirling mist pulling inward & rising at origin
            if (sprInkSmoke)
            {
                for (int i = 0; i < 3; i++)
                {
                    float ang = (i / 3f) * Mathf.PI * 2f;
                    Vector3 off = new Vector3(Mathf.Cos(ang) * 0.65f, Mathf.Sin(ang) * 0.45f, 0f);
                    Vector3 vel = -off * (1.5f / life) + Vector3.up * 0.9f;
                    Spawn2DSpriteBurst(sprInkSmoke, p0 + off, vel,
                        Vector3.one * 0.52f, Vector3.one * 1.28f, mistCol, life * 1.05f, 0f, ang * Mathf.Rad2Deg, isChronos ? -110f : 95f, order: 37);
                }
            }
            // 3. Ominous arrival omen at destination so opponents can read & parry/dodge!
            if (hasTarget)
            {
                Vector3 p1 = new Vector3(targetHint.x, targetHint.y + 1.0f, -0.26f);
                if (sprOccultSigil)
                {
                    Spawn2DSpriteBurst(sprOccultSigil, p1, Vector3.zero,
                        Vector3.one * 0.24f, Vector3.one * 1.38f, destSealCol, life, 0f, 45f, isChronos ? 260f : -240f, order: 37);
                }
                if (sprInkSmoke)
                {
                    Spawn2DSpriteBurst(sprInkSmoke, p1, Vector3.up * 0.65f,
                        Vector3.one * 0.30f, Vector3.one * 1.22f, mistCol, life, 0f, 0f, isChronos ? 90f : -80f, order: 36);
                }
            }
        }

        public void SpawnGroundShockwave(Vector2 pos, Color color, float radius)
        {
            Ensure2DVfxSprites();
            Vector3 p = new Vector3(pos.x, pos.y + 0.12f, -0.18f);
            float sc = Mathf.Clamp(radius * 0.72f, 0.9f, 2.6f);
            if (sprOccultSigil)
            {
                Color sigCol = new Color(0.86f, 0.20f, 0.14f, 0.86f);
                Spawn2DSpriteBurst(sprOccultSigil, p, Vector3.zero, new Vector3(sc * 0.45f, sc * 0.18f, 1f),
                    new Vector3(sc * 1.45f, sc * 0.42f, 1f), sigCol, 0.36f, 0f, 0f, 0f, order: 17);
            }
            SpawnDust(pos, 5, 2.0f);
        }

        public void SpawnWallBounce(Vector2 pos, int wallSide, Color color)
        {
            Ensure2DVfxSprites();
            Vector3 p = new Vector3(pos.x, pos.y, -0.24f);
            if (sprBloodSplash)
                Spawn2DSpriteBurst(sprBloodSplash, p, new Vector3(-wallSide * 2.2f, 0.5f, 0f), Vector3.one * 0.6f, Vector3.one * 1.45f, Color.white, 0.32f, 2.0f, Random.Range(-25f, 25f), 0f, order: 38);
            if (sprInkSmoke)
                Spawn2DSpriteBurst(sprInkSmoke, p, new Vector3(-wallSide * 1.6f, 1.0f, 0f), Vector3.one * 0.55f, Vector3.one * 1.55f, new Color(0.68f, 0.62f, 0.58f, 0.75f), 0.34f, 1.0f, 0f, -wallSide * 45f, order: 37);
        }

        public void SpawnAfterimage(Vector2 pos, Color color, float height)
        {
            Ensure2DVfxSprites();
            // Dark smoky ink shadow trail (ZERO glowing 3D neon capsule!)
            if (sprInkSmoke)
            {
                Vector3 p = new Vector3(pos.x, pos.y + height * 0.72f, 0.05f);
                Color shadow = new Color(0.18f, 0.14f, 0.16f, 0.64f);
                Spawn2DSpriteBurst(sprInkSmoke, p, new Vector3(0f, 0.45f, 0f),
                    new Vector3(0.62f, 0.85f * height, 1f), new Vector3(0.95f, 1.05f * height, 1f),
                    shadow, 0.24f, 0f, Random.Range(-18f, 18f), Random.Range(-30f, 30f), order: 15);
            }
        }

        public void SpawnUltActivation(Vector2 pos, Color color, FighterId? attackerId = null)
        {
            Ensure2DVfxSprites();
            Vector3 p = new Vector3(pos.x, pos.y + 1.25f, -0.35f);
            Sprite sigSpr = GetFighterImpactSprite(attackerId) ?? sprOccultSigil;
            if (sigSpr)
            {
                Spawn2DSpriteBurst(sigSpr, p, Vector3.zero,
                    Vector3.one * 0.85f, Vector3.one * 2.65f, Color.white, 0.54f, 0f, 0f, 0f, order: 45);
            }
            if (sprOccultSigil)
            {
                Spawn2DSpriteBurst(sprOccultSigil, p + Vector3.forward * 0.04f, Vector3.zero,
                    Vector3.one * 0.7f, Vector3.one * 2.9f, new Color(color.r, color.g, color.b, 0.88f), 0.50f, 0f, 0f, 95f, order: 43);
            }
            if (sprBloodSplash)
            {
                Spawn2DSpriteBurst(sprBloodSplash, p, Vector3.up * 1.2f,
                    Vector3.one * 0.9f, Vector3.one * 2.3f, Color.white, 0.44f, 1.5f, 0f, 0f, order: 44);
            }
            SpawnDust(pos, 5, 2.2f);
        }

        /// <summary>Real 3D interlocking iron+emerald chain & barbed reaper hook (Phantom Side-Spec).</summary>
        public void SpawnSpectralChain(Vector2 start, Vector2 end, bool caught, Color accent, float life = 0.44f)
        {
            SpawnChainInternal(start, end, "ChainLink", "ReaperHook", 0.25f, 0.88f, accent, life, retract: true, grapple: false);
            SpawnHitBurst(start, accent, false, false);
            SpawnHitBurst(end, accent, caught, false);
        }

        /// <summary>Real 3D cyber grapple claw & cable (Vector Up-Spec GrappleZip).</summary>
        public void SpawnGrappleChain(Vector2 start, Vector2 end, Color accent, float life = 0.38f)
        {
            SpawnChainInternal(start, end, "ChainLink", "GrappleClaw", 0.34f, 0.78f, accent, life, retract: true, grapple: true);
            SpawnHitBurst(end, accent, false, false);
        }

        void SpawnChainInternal(Vector2 start, Vector2 end, string linkName, string hookName,
                                float spacing, float linkScale, Color accent, float life, bool retract, bool grapple)
        {
            var linkPrefab = LoadVfxPrefab(linkName);
            var hookPrefab = LoadVfxPrefab(hookName);
            if (!linkPrefab || !hookPrefab)
            {
                SpawnBeam(start, end, accent, 0.24f, life * 0.7f);
                return;
            }

            Vector3 p0 = new Vector3(start.x, start.y, -0.18f);
            Vector3 p1 = new Vector3(end.x, end.y, -0.18f);
            float dist = Mathf.Max(0.4f, Vector3.Distance(p0, p1));
            int count = Mathf.Clamp(Mathf.CeilToInt(dist / spacing), 2, 42);

            var root = new GameObject(grapple ? "FX_GrappleChain" : "FX_SpectralChain").transform;
            root.SetParent(transform, false);

            var links = new Transform[count];
            for (int k = 0; k < count; k++)
            {
                var lk = InstantiateVfx(linkName, root);
                lk.transform.localScale = Vector3.one * linkScale;
                links[k] = lk.transform;
            }

            var hk = InstantiateVfx(hookName, root);
            hk.transform.localScale = Vector3.one * (grapple ? 1.05f : 1.18f);

            var ch = new ChainFx
            {
                root = root,
                hook = hk.transform,
                links = links,
                start = p0,
                end = p1,
                age = 0f,
                life = life,
                linkSpacing = spacing,
                retract = retract,
                grapple = grapple,
            };
            UpdateChainPose(ch, 0.05f);
            chains.Add(ch);
        }

        /// <summary>Dark Fantasy 2D ground-splitting stone/blood shockwave eruptions (Executioner slams).</summary>
        public void SpawnEarthSpikes(Vector2 pos, float radius = 2.2f, int count = 3)
        {
            Ensure2DVfxSprites();
            for (int i = 0; i < count; i++)
            {
                float t = count == 1 ? 0f : (i / (float)(count - 1)) * 2f - 1f;
                float x = pos.x + t * radius * 0.72f;
                Vector3 p = new Vector3(x, pos.y + 0.35f, -0.22f);
                if (sprInkSmoke)
                    Spawn2DSpriteBurst(sprInkSmoke, p, new Vector3(t * 1.4f, 2.2f, 0f), Vector3.one * 0.45f, Vector3.one * 1.35f, new Color(0.55f, 0.48f, 0.44f, 0.78f), 0.44f, 4.5f, t * -25f, t * 40f, order: 28);
                if (sprBloodSplash && i == count / 2)
                    Spawn2DSpriteBurst(sprBloodSplash, p + Vector3.up * 0.25f, Vector3.up * 1.8f, Vector3.one * 0.55f, Vector3.one * 1.45f, Color.white, 0.36f, 3.0f, 0f, 0f, order: 30);
            }
            SpawnGroundShockwave(pos, new Color(0.88f, 0.28f, 0.10f), radius);
        }

        /// <summary>Dark Fantasy 2D feral claw-slash bursts (Werewolf flurries — zero neon lightning!).</summary>
        public void SpawnLightningArcs(Vector2 pos, int count = 4)
        {
            Ensure2DVfxSprites();
            Sprite claw = sprClawSwipe ? sprClawSwipe : (GetFighterImpactSprite(FighterId.Spark) ?? sprInkSlash);
            int n = Mathf.Clamp(count, 1, 4);
            for (int i = 0; i < n; i++)
            {
                float ang = (i / (float)n) * 360f + Random.Range(-24f, 24f);
                Vector3 p = new Vector3(pos.x, pos.y + 1.0f, -0.28f);
                if (claw)
                    Spawn2DSpriteBurst(claw, p, Vector3.zero, Vector3.one * 0.55f, Vector3.one * 1.20f, Color.white, 0.22f, 0f, ang, Random.Range(-70f, 70f), order: 36);
            }
        }

        /// <summary>Dark Fantasy 2D descending Seraphim judgment spear starburst & flame pillar (Valkyrie).</summary>
        public void SpawnHeavenSpear(float x, float groundY, float scale = 1.0f, float life = 0.52f)
        {
            Ensure2DVfxSprites();
            SpawnSkyPillar(x, 14f, new Color(0.96f, 0.72f, 0.24f), 1.4f * scale, life);
            Sprite burst = GetFighterImpactSprite(FighterId.Valkyrie) ?? sprOccultSigil;
            if (burst)
            {
                Spawn2DSpriteBurst(burst, new Vector3(x, groundY + 1.35f, -0.32f), Vector3.down * 1.2f,
                    Vector3.one * (0.9f * scale), Vector3.one * (2.2f * scale), new Color(1.0f, 0.92f, 0.65f, 1f), life, 0f, 0f, 0f, order: 42);
            }
        }

        /// <summary>Dark Fantasy 2D frost-bound occult crypt seal around a frozen target (Frost Knight).</summary>
        public void SpawnIcePrison(Vector2 pos, float duration = 1.15f)
        {
            Ensure2DVfxSprites();
            Vector3 p = new Vector3(pos.x, pos.y + 1.0f, -0.24f);
            Color frostTint = new Color(0.68f, 0.82f, 0.92f, 0.86f);
            if (sprOccultSigil)
                Spawn2DSpriteBurst(sprOccultSigil, p, Vector3.zero, Vector3.one * 0.75f, Vector3.one * 1.35f, frostTint, Mathf.Max(0.4f, duration), 0f, 0f, 24f, order: 34);
            if (sprInkSmoke)
                Spawn2DSpriteBurst(sprInkSmoke, p, Vector3.up * 0.5f, Vector3.one * 0.55f, Vector3.one * 1.45f, new Color(0.74f, 0.84f, 0.92f, 0.52f), 0.55f, 0f, 0f, -25f, order: 32);
        }

        /// <summary>Dark Fantasy 2D tarnished-gold clockwork occult sigil (Clockmaker TimeBubble & Ult).</summary>
        public void SpawnTimeGearBurst(Vector2 pos, float radius = 2.6f, float life = 0.65f)
        {
            Ensure2DVfxSprites();
            Vector3 p = new Vector3(pos.x, pos.y + 1.0f, -0.25f);
            float sc = Mathf.Clamp(radius * 0.65f, 1.0f, 2.8f);
            if (sprOccultSigil)
                Spawn2DSpriteBurst(sprOccultSigil, p, Vector3.zero, Vector3.one * (sc * 0.35f), Vector3.one * sc, new Color(0.92f, 0.72f, 0.28f, 0.86f), life, 0f, 0f, 140f, order: 36);
        }

        /// <summary>Dark Fantasy 2D crimson blood-fury eruption (Blood Berserk roar & Ult).</summary>
        public void SpawnRageBurst(Vector2 pos, float radius = 2.2f, float life = 0.48f)
        {
            Ensure2DVfxSprites();
            Vector3 p = new Vector3(pos.x, pos.y + 0.95f, -0.26f);
            float sc = Mathf.Clamp(radius * 0.62f, 0.9f, 2.2f);
            if (sprBloodSplash)
                Spawn2DSpriteBurst(sprBloodSplash, p, Vector3.up * 0.8f, Vector3.one * (sc * 0.45f), Vector3.one * sc, Color.white, life, 1.5f, 0f, 0f, order: 38);
            if (sprOccultSigil)
                Spawn2DSpriteBurst(sprOccultSigil, p, Vector3.zero, Vector3.one * (sc * 0.4f), Vector3.one * (sc * 1.25f), new Color(0.88f, 0.12f, 0.10f, 0.85f), life, 0f, 0f, -95f, order: 36);
        }

        /// <summary>Dark Fantasy hand-drawn cursed fire / occult stream (replaces old sci-fi laser beam!).</summary>
        public void SpawnBeam(Vector2 start, Vector2 end, Color color, float thickness = 0.42f, float life = 0.28f)
        {
            Ensure2DVfxSprites();
            Vector2 delta = end - start;
            float len = Mathf.Max(0.4f, delta.magnitude);
            Vector3 mid = new Vector3((start.x + end.x) * 0.5f, (start.y + end.y) * 0.5f, -0.28f);
            float ang = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;

            if (sprCursedBolt)
            {
                Color tint = Color.Lerp(Color.white, new Color(color.r, color.g, color.b, 1f), 0.35f);
                Spawn2DSpriteBurst(sprCursedBolt, mid, Vector3.zero,
                    new Vector3(len * 0.58f, thickness * 1.65f, 1f),
                    new Vector3(len * 0.62f, thickness * 0.45f, 1f),
                    tint, life, 0f, ang, 0f, order: 38);
            }
            if (sprInkSmoke)
                Spawn2DSpriteBurst(sprInkSmoke, new Vector3(start.x, start.y, -0.24f), Vector3.zero, Vector3.one * 0.45f, Vector3.one * 1.2f, new Color(0.35f, 0.25f, 0.26f, 0.75f), life, 0f, 0f, 40f, order: 36);
            SpawnHitBurst(end, color, true, false);
        }

        /// <summary>Dark Fantasy vertical judgment pillar of flame & dark ink (replaces old plasma laser pillar!).</summary>
        public void SpawnSkyPillar(float x, float height, Color color, float width = 1.6f, float life = 0.40f)
        {
            Ensure2DVfxSprites();
            Vector3 mid = new Vector3(x, height * 0.45f, -0.26f);
            if (sprCursedBolt)
            {
                Color tint = Color.Lerp(Color.white, new Color(color.r, color.g, color.b, 1f), 0.35f);
                Spawn2DSpriteBurst(sprCursedBolt, mid, Vector3.down * 2.5f,
                    new Vector3(height * 0.55f, width * 0.85f, 1f),
                    new Vector3(height * 0.58f, width * 0.22f, 1f),
                    tint, life, 0f, -90f, 0f, order: 39);
            }
            if (sprInquisitionCross)
            {
                Spawn2DSpriteBurst(sprInquisitionCross, new Vector3(x, 1.4f, -0.30f), Vector3.zero,
                    Vector3.one * 0.85f, Vector3.one * 2.15f, Color.white, life, 0f, 0f, 0f, order: 41);
            }
            SpawnGroundShockwave(new Vector2(x, 0.05f), color, width * 1.45f);
        }

        /// <summary>Dark Fantasy blood-chalice / sacred heal burst (replaces neon green starburst!).</summary>
        public void SpawnHealBurst(Vector2 pos)
        {
            Ensure2DVfxSprites();
            Vector3 p = new Vector3(pos.x, pos.y + 1.05f, -0.32f);
            if (sprInquisitionCross)
                Spawn2DSpriteBurst(sprInquisitionCross, p, Vector3.up * 1.2f, Vector3.one * 0.55f, Vector3.one * 1.35f, new Color(1.0f, 0.86f, 0.58f, 0.92f), 0.36f, 0f, 0f, 0f, order: 41);
            if (sprOccultSigil)
                Spawn2DSpriteBurst(sprOccultSigil, p + Vector3.forward * 0.03f, Vector3.up * 0.5f, Vector3.one * 0.5f, Vector3.one * 1.45f, new Color(0.86f, 0.16f, 0.14f, 0.78f), 0.34f, 0f, 0f, 80f, order: 40);
        }

        /// <summary>Dark Fantasy gothic relic pickup burst (antique gold sigil + ash cloud, ZERO neon rings!).</summary>
        public void SpawnPickupBurst(Vector2 pos, Color color)
        {
            Ensure2DVfxSprites();
            Vector3 p = new Vector3(pos.x, pos.y + 0.35f, -0.35f);
            if (sprOccultSigil)
                Spawn2DSpriteBurst(sprOccultSigil, p, Vector3.zero, Vector3.one * 0.5f, Vector3.one * 1.65f, color, 0.36f, 0f, 0f, 110f, order: 42);
            if (sprInkSmoke)
                Spawn2DSpriteBurst(sprInkSmoke, p, Vector3.up * 0.9f, Vector3.one * 0.45f, Vector3.one * 1.4f, new Color(0.75f, 0.68f, 0.58f, 0.68f), 0.34f, 0f, 0f, -45f, order: 40);
        }

        public void SpawnKOExplosion(Vector2 pos, Color color, FighterId? killerId = null)
        {
            Ensure2DVfxSprites();
            Vector3 p = new Vector3(pos.x, pos.y + 1.0f, -0.38f);
            if (sprBloodSplash)
                Spawn2DSpriteBurst(sprBloodSplash, p, Vector3.zero, Vector3.one * 1.2f, Vector3.one * 3.8f, Color.white, 0.58f, 1.5f, Random.Range(-25f, 25f), 0f, order: 45);
            Sprite sigSpr = GetFighterImpactSprite(killerId) ?? sprOccultSigil;
            if (sigSpr)
                Spawn2DSpriteBurst(sigSpr, p + Vector3.back * 0.04f, Vector3.zero, Vector3.one * 1.0f, Vector3.one * 3.1f, Color.white, 0.52f, 0f, 0f, 0f, order: 46);
            if (sprInkSmoke)
            {
                for (int i = 0; i < 6; i++)
                {
                    float ang = (i / 6f) * Mathf.PI * 2f;
                    Vector3 vel = new Vector3(Mathf.Cos(ang) * 6.5f, Mathf.Sin(ang) * 6.5f, 0f);
                    Spawn2DSpriteBurst(sprInkSmoke, p, vel, Vector3.one * 0.7f, Vector3.one * 2.2f, new Color(0.24f, 0.16f, 0.18f, 0.80f), 0.54f, 1.5f, ang * Mathf.Rad2Deg, 60f, order: 43);
                }
            }
            SpawnGroundBloodPool(pos, true);
        }

        /// <summary>Creates a hand-drawn 2D Dark Fantasy projectile sprite (ZERO glowing neon orbs or rings!).</summary>
        public GameObject CreateProjectileVisual(FighterId ownerId, Color accent, float radius, MoveFlags flags = MoveFlags.None)
        {
            Ensure2DVfxSprites();
            var go = new GameObject("SmashProj2D_" + ownerId);

            Sprite spr = sprCursedBolt;
            Color tint = Color.white;
            if (ownerId == FighterId.Ronin || ownerId == FighterId.Phantom || ownerId == FighterId.Berserk)
                spr = sprInkSlash ? sprInkSlash : sprCursedBolt;
            else if ((flags & MoveFlags.LobGrenade) != 0 && sprRelicBomb)
                spr = sprRelicBomb;
            else if (ownerId == FighterId.Frost)
                tint = new Color(0.74f, 0.86f, 0.96f, 1f);
            else if (ownerId == FighterId.Valkyrie || ownerId == FighterId.Chronos)
                tint = new Color(1.0f, 0.86f, 0.52f, 1f);
            else if (ownerId == FighterId.Arcanus)
                tint = new Color(0.92f, 0.55f, 0.62f, 1f);

            var body = new GameObject("ProjSprite2D");
            body.transform.SetParent(go.transform, false);
            body.transform.localPosition = new Vector3(0f, 0f, -0.22f);
            float sc = Mathf.Clamp(radius * 1.55f, 0.62f, 1.85f);
            body.transform.localScale = Vector3.one * sc;
            var sr = body.AddComponent<SpriteRenderer>();
            sr.sprite = spr ? spr : sprBloodSplash;
            sr.color = tint;
            sr.sortingOrder = 32;

            // Subtle dark-ink trailing smoke backing (zero bright neon ring!)
            if (sprInkSmoke)
            {
                var tr = new GameObject("ProjSmoke2D");
                tr.transform.SetParent(go.transform, false);
                tr.transform.localPosition = new Vector3(-0.18f, 0f, -0.18f);
                tr.transform.localScale = Vector3.one * (sc * 0.72f);
                var tsr = tr.AddComponent<SpriteRenderer>();
                tsr.sprite = sprInkSmoke;
                tsr.color = new Color(0.22f, 0.14f, 0.16f, 0.52f);
                tsr.sortingOrder = 30;
            }
            return go;
        }

        public static bool IsDirectionalProjectile(FighterId ownerId)
        {
            return ownerId == FighterId.Ronin
                || ownerId == FighterId.Valkyrie
                || ownerId == FighterId.Frost
                || ownerId == FighterId.Vector;
        }

        public static void OrientProjectileVisual(Transform tr, FighterId ownerId, Vector2 vel, float dt)
        {
            if (!tr) return;
            if (IsDirectionalProjectile(ownerId) && vel.sqrMagnitude > 0.01f)
            {
                float ang = Mathf.Atan2(vel.y, vel.x) * Mathf.Rad2Deg;
                tr.rotation = Quaternion.Euler(0f, 0f, ang);
            }
            else
            {
                tr.Rotate(0f, 0f, -Mathf.Sign(vel.x == 0f ? 1f : vel.x) * 620f * dt);
            }
        }
        public GameObject CreateRuneVisual(Color accent, float radius)
        {
            Ensure2DVfxSprites();
            var go = new GameObject("OccultRune2D");

            var srGo = new GameObject("RuneSigil2D");
            srGo.transform.SetParent(go.transform, false);
            srGo.transform.localPosition = new Vector3(0f, 0.16f, -0.05f);
            float sc = Mathf.Clamp(radius * 0.95f, 0.85f, 2.1f);
            srGo.transform.localScale = new Vector3(sc, sc * 0.42f, 1f);
            var sr = srGo.AddComponent<SpriteRenderer>();
            sr.sprite = sprOccultSigil ? sprOccultSigil : sprBloodPool;
            sr.color = new Color(0.92f, 0.20f, 0.14f, 0.90f);
            sr.sortingOrder = 9;
            return go;
        }

        /// <summary>Creates a hand-drawn 2D Gothic Relic arena pickup (ZERO glowing neon orbs or sci-fi beacons!).</summary>
        public GameObject CreatePickupVisual(PickupKind kind)
        {
            Ensure2DVfxSprites();
            Color col = SmashSettings.PickupColor(kind);
            var go = new GameObject("GothicRelic_" + kind);

            Sprite relicSpr = kind switch
            {
                PickupKind.Medkit     => sprRelicHeal,
                PickupKind.PowerCore  => sprRelicPower,
                PickupKind.SpeedBoost => sprRelicSpeed,
                PickupKind.UltBattery => sprRelicUlt,
                PickupKind.ShockMine  => sprRelicBomb,
                _                     => sprRelicUlt,
            };

            // 1. Subtle rotating dark-ink occult ward behind the gothic relic (soft candlelight tint, NO neon!)
            if (sprOccultSigil)
            {
                var sig = new GameObject("RelicWard2D");
                sig.transform.SetParent(go.transform, false);
                sig.transform.localPosition = new Vector3(0f, 0.05f, 0.04f);
                sig.transform.localScale = Vector3.one * 0.78f;
                var ssr = sig.AddComponent<SpriteRenderer>();
                ssr.sprite = sprOccultSigil;
                ssr.color = new Color(col.r, col.g, col.b, 0.42f);
                ssr.sortingOrder = 16;
            }

            // 2. Crisp hand-drawn Darkest Dungeon 2D Gothic Relic sprite!
            var icon = new GameObject("RelicSprite2D");
            icon.transform.SetParent(go.transform, false);
            icon.transform.localPosition = new Vector3(0f, 0.05f, -0.06f);
            icon.transform.localScale = Vector3.one * 0.68f;
            var isr = icon.AddComponent<SpriteRenderer>();
            isr.sprite = relicSpr ? relicSpr : sprInquisitionCross;
            isr.color = Color.white;
            isr.sortingOrder = 18;

            return go;
        }

        // ------------------------------------------------------------------ internals

        void SpawnRing(Vector3 pos, Color color, float startR, float endR, float life, bool horizontal)
        {
            var mat = MakeShockwaveMat(color, 0.15f, 14f, 2.9f);
            Quaternion rot = horizontal ? Quaternion.Euler(90f, 0f, 0f) : Quaternion.identity;
            SpawnQuad(pos, Vector3.zero, Vector3.one * startR, Vector3.one * endR, color, life,
                mat, FxMode.ShaderProgress, 1f, 0f, horizontal ? 0f : 90f, rot);
        }

        Transform SpawnQuad(Vector3 pos, Vector3 vel, Vector3 startScale, Vector3 endScale,
                            Color color, float life, Material mat, FxMode mode,
                            float drag, float gravity, float rotSpeed, Quaternion rot)
        {
            var tr = SpawnMeshPrim(PrimitiveType.Quad, pos, vel, startScale, endScale, color, life, mat, mode, drag, gravity, rotSpeed);
            if (tr) tr.rotation = rot;
            return tr;
        }

        Transform SpawnMeshPrim(PrimitiveType type, Vector3 pos, Vector3 vel, Vector3 startScale, Vector3 endScale,
                                Color color, float life, Material mat, FxMode mode,
                                float drag, float gravity, float rotSpeed)
        {
            if (items.Count >= 180)
            {
                if (items[0].tr) Destroy(items[0].tr.gameObject);
                if (items[0].mat) Destroy(items[0].mat);
                items.RemoveAt(0);
            }
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false);
            go.transform.position = pos;
            go.transform.localScale = startScale;
            var r = go.GetComponent<Renderer>();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sharedMaterial = mat;

            items.Add(new BurstItem
            {
                tr = go.transform,
                rend = r,
                mat = mat,
                mode = mode,
                vel = vel,
                startScale = startScale,
                endScale = endScale,
                color = color,
                age = 0f,
                life = Mathf.Max(0.04f, life),
                drag = drag,
                gravity = gravity,
                rotSpeed = rotSpeed,
            });
            return go.transform;
        }
    }
}
