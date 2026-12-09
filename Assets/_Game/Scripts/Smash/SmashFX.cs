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
        MaterialPropertyBlock mpb;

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

        public void SpawnHitBurst(Vector2 pos, Color accent, bool heavy, bool blocked)
        {
            Vector3 p = new Vector3(pos.x, pos.y, -0.40f);
            Color core = blocked ? new Color(0.45f, 0.88f, 1f, 1f) : Color.Lerp(accent, Color.white, 0.30f);

            // 1. Anime procedural starburst shader flash (zero spheres!)
            float burstSize = heavy ? 3.2f : 1.85f;
            var burstMat = MakeImpactMat(core, heavy ? 12f : 8f, heavy ? 3.8f : 3.0f);
            SpawnQuad(p, Vector3.zero, Vector3.one * (burstSize * 0.45f), Vector3.one * burstSize,
                core, heavy ? 0.24f : 0.16f, burstMat, FxMode.ShaderProgress, 1f, 0f, Random.Range(-180f, 180f), Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)));

            // 2. Expanding plasma shockwave ring shader facing camera
            SpawnRing(p + Vector3.back * 0.04f, accent, heavy ? 1.1f : 0.65f, heavy ? 4.2f : 2.3f, heavy ? 0.30f : 0.20f, false);

            // 3. High-velocity plasma spark needles (EnergyBeam shader quads!)
            int count = heavy ? 12 : 6;
            for (int i = 0; i < count; i++)
            {
                float ang = (i / (float)count) * Mathf.PI * 2f + Random.Range(-0.24f, 0.24f);
                float spd = Random.Range(heavy ? 8f : 5f, heavy ? 18f : 11f);
                Vector3 vel = new Vector3(Mathf.Cos(ang) * spd, Mathf.Sin(ang) * spd, Random.Range(-0.4f, 0.4f));
                Color sc = i % 2 == 0 ? Color.white : accent;
                var sm = MakeBeamMat(sc, 16f, 3.0f);
                Quaternion rot = Quaternion.Euler(0f, 0f, ang * Mathf.Rad2Deg);
                SpawnQuad(p, vel, new Vector3(heavy ? 0.95f : 0.60f, heavy ? 0.20f : 0.14f, 1f),
                    new Vector3(0.12f, 0.04f, 1f), sc, Random.Range(0.18f, 0.32f), sm, FxMode.StandardFade, 0.91f, 9f, 0f, rot);
            }
        }

        public void SpawnDust(Vector2 pos, int count = 5, float spread = 1f)
        {
            Vector3 p = new Vector3(pos.x, pos.y + 0.10f, -0.15f);
            Color c = new Color(0.86f, 0.92f, 1.0f, 0.55f);
            for (int i = 0; i < count; i++)
            {
                Vector3 vel = new Vector3(Random.Range(-3.5f, 3.5f) * spread, Random.Range(0.9f, 3.2f), Random.Range(-0.2f, 0.2f));
                var mat = MakeImpactMat(c, 5f, 1.1f);
                SpawnQuad(p, vel, Vector3.one * 0.35f, Vector3.one * 1.05f, c, Random.Range(0.20f, 0.34f),
                    mat, FxMode.ShaderProgress, 0.90f, 2.5f, Random.Range(-90f, 90f), Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)));
            }
        }

        public void SpawnJumpRing(Vector2 pos, Color color)
        {
            SpawnRing(new Vector3(pos.x, pos.y + 0.06f, 0f), color, 0.7f, 2.5f, 0.26f, true);
        }

        public void SpawnGroundShockwave(Vector2 pos, Color color, float radius)
        {
            Vector3 p = new Vector3(pos.x, pos.y + 0.08f, 0f);
            SpawnRing(p, color, 0.9f, radius * 2.4f, 0.38f, true);
            SpawnRing(p + Vector3.up * 0.10f, Color.white, 0.7f, radius * 1.7f, 0.28f, true);
            SpawnDust(pos, 8, 2.2f);
        }

        public void SpawnWallBounce(Vector2 pos, int wallSide, Color color)
        {
            Vector3 p = new Vector3(pos.x, pos.y, -0.20f);
            var mat = MakeShockwaveMat(color, 0.16f, 16f, 3.4f);
            SpawnQuad(p, Vector3.zero, Vector3.one * 0.8f, Vector3.one * 4.2f, color, 0.34f,
                mat, FxMode.ShaderProgress, 1f, 0f, 0f, Quaternion.Euler(0f, 90f, 0f));
            for (int i = 0; i < 8; i++)
            {
                Vector3 vel = new Vector3(-wallSide * Random.Range(5f, 14f), Random.Range(-7f, 9f), Random.Range(-0.4f, 0.4f));
                float ang = Mathf.Atan2(vel.y, vel.x) * Mathf.Rad2Deg;
                var sm = MakeBeamMat(color, 14f, 2.8f);
                SpawnQuad(p, vel, new Vector3(0.75f, 0.18f, 1f), new Vector3(0.10f, 0.04f, 1f),
                    color, 0.30f, sm, FxMode.StandardFade, 0.92f, 11f, 0f, Quaternion.Euler(0f, 0f, ang));
            }
        }

        public void SpawnAfterimage(Vector2 pos, Color color, float height)
        {
            Vector3 p = new Vector3(pos.x, pos.y + height * 0.95f, 0.05f);
            Color c = new Color(color.r, color.g, color.b, 0.62f);
            var mat = MakeOrbMat(c, Color.white, 2.2f, 6.0f);
            SpawnMeshPrim(PrimitiveType.Capsule, p, Vector3.zero,
                new Vector3(0.55f, 0.88f * height, 0.48f), new Vector3(0.30f, 0.85f * height, 0.30f),
                c, 0.22f, mat, FxMode.StandardFade, 1f, 0f, 0f);
        }

        public void SpawnUltActivation(Vector2 pos, Color color)
        {
            Vector3 p = new Vector3(pos.x, pos.y + 1.0f, -0.35f);
            SpawnRing(p, color, 0.9f, 7.6f, 0.48f, false);
            SpawnRing(p, Color.white, 0.7f, 5.2f, 0.36f, false);

            var burstMat = MakeImpactMat(color, 16f, 4.0f);
            SpawnQuad(p, Vector3.zero, Vector3.one * 1.4f, Vector3.one * 5.6f, color, 0.38f,
                burstMat, FxMode.ShaderProgress, 1f, 0f, 140f, Quaternion.identity);

            // Crackling vertical sky-beam using EnergyBeam shader!
            SpawnSkyPillar(pos.x, 16f, color, 2.2f, 0.46f);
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

        /// <summary>Erupting 3D jagged seismic magma-rock spikes (Titan ground slams & seismic rift).</summary>
        public void SpawnEarthSpikes(Vector2 pos, float radius = 2.2f, int count = 3)
        {
            for (int i = 0; i < count; i++)
            {
                float t = count == 1 ? 0f : (i / (float)(count - 1)) * 2f - 1f;
                float x = pos.x + t * radius * 0.72f;
                float sc = (1.15f - Mathf.Abs(t) * 0.35f) * Mathf.Clamp(radius * 0.45f, 0.75f, 1.45f);
                var go = InstantiateVfx("EarthSpike");
                if (!go) return;
                go.transform.rotation = Quaternion.Euler(0f, t * 28f, -t * 14f);
                Vector3 pEnd = new Vector3(x, pos.y, -0.10f);
                meshPops.Add(new MeshPopFx
                {
                    tr = go.transform,
                    startPos = pEnd + Vector3.down * 1.1f,
                    endPos = pEnd,
                    startScale = new Vector3(sc, 0.1f, sc),
                    peakScale = Vector3.one * sc,
                    endScale = new Vector3(sc * 0.6f, 0.02f, sc * 0.6f),
                    age = 0f, life = 0.56f, riseFrac = 0.16f, holdFrac = 0.62f,
                });
            }
        }

        /// <summary>Crackling 3D electric lightning bolts bursting around Spark.</summary>
        public void SpawnLightningArcs(Vector2 pos, int count = 4)
        {
            for (int i = 0; i < count; i++)
            {
                var go = InstantiateVfx("LightningBolt");
                if (!go) return;
                float ang = (i / (float)count) * 360f + Random.Range(-22f, 22f);
                go.transform.rotation = Quaternion.Euler(0f, Random.Range(-25f, 25f), ang);
                Vector3 p = new Vector3(pos.x, pos.y + 1.0f, -0.25f);
                float sc = Random.Range(0.75f, 1.20f);
                meshPops.Add(new MeshPopFx
                {
                    tr = go.transform,
                    startPos = p, endPos = p,
                    startScale = Vector3.one * (sc * 0.35f),
                    peakScale = Vector3.one * sc,
                    endScale = Vector3.one * 0.02f,
                    rotSpeed = new Vector3(0f, 0f, Random.Range(-180f, 180f)),
                    age = 0f, life = 0.26f, riseFrac = 0.22f, holdFrac = 0.55f,
                });
            }
        }

        /// <summary>Colossal 3D descending celestial spear monument (Valkyrie SkyLightning & HeavenSpearsUlt).</summary>
        public void SpawnHeavenSpear(float x, float groundY, float scale = 1.0f, float life = 0.52f)
        {
            var go = InstantiateVfx("HeavenSpear");
            if (!go) return;
            Vector3 pEnd = new Vector3(x, groundY + 0.05f, -0.18f);
            meshPops.Add(new MeshPopFx
            {
                tr = go.transform,
                startPos = pEnd + Vector3.up * 11.5f,
                endPos = pEnd,
                startScale = Vector3.one * (scale * 0.85f),
                peakScale = Vector3.one * scale,
                endScale = new Vector3(scale * 0.15f, scale * 1.1f, scale * 0.15f),
                rotSpeed = new Vector3(0f, 95f, 0f),
                age = 0f, life = life, riseFrac = 0.18f, holdFrac = 0.65f,
            });
        }

        /// <summary>Sculpted translucent 3D glacier crystal prison encasing a frozen fighter (Frost).</summary>
        public void SpawnIcePrison(Vector2 pos, float duration = 1.15f)
        {
            var go = InstantiateVfx("IcePrison");
            if (!go) return;
            Vector3 p = new Vector3(pos.x, pos.y, -0.04f);
            go.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            meshPops.Add(new MeshPopFx
            {
                tr = go.transform,
                startPos = p + Vector3.down * 0.6f,
                endPos = p,
                startScale = new Vector3(0.4f, 0.1f, 0.4f),
                peakScale = new Vector3(1.08f, 1.05f, 1.08f),
                endScale = new Vector3(1.35f, 0.05f, 1.35f),
                age = 0f, life = Mathf.Max(0.4f, duration), riseFrac = 0.10f, holdFrac = 0.86f,
            });
        }

        /// <summary>Giant spinning 3D golden clockwork gear ring (Chronos TimeBubble & TimeStopUlt).</summary>
        public void SpawnTimeGearBurst(Vector2 pos, float radius = 2.6f, float life = 0.65f)
        {
            var go = InstantiateVfx("ChronoGear");
            if (!go) return;
            Vector3 p = new Vector3(pos.x, pos.y + 1.0f, -0.22f);
            float sc = Mathf.Clamp(radius * 0.75f, 1.2f, 3.6f);
            meshPops.Add(new MeshPopFx
            {
                tr = go.transform,
                startPos = p, endPos = p,
                startScale = Vector3.one * 0.35f,
                peakScale = Vector3.one * sc,
                endScale = Vector3.one * (sc * 1.25f),
                rotSpeed = new Vector3(0f, 0f, 240f),
                age = 0f, life = life, riseFrac = 0.20f, holdFrac = 0.65f,
            });
        }

        /// <summary>Jagged 3D crimson-fire fury spikes erupting around Berserk (BloodlustRoar & Ult).</summary>
        public void SpawnRageBurst(Vector2 pos, float radius = 2.2f, float life = 0.48f)
        {
            var go = InstantiateVfx("RageSpikes");
            if (!go) return;
            Vector3 p = new Vector3(pos.x, pos.y + 0.05f, -0.10f);
            float sc = Mathf.Clamp(radius * 0.55f, 0.85f, 1.85f);
            meshPops.Add(new MeshPopFx
            {
                tr = go.transform,
                startPos = p + Vector3.down * 0.4f,
                endPos = p,
                startScale = new Vector3(sc * 0.3f, 0.05f, sc * 0.3f),
                peakScale = Vector3.one * sc,
                endScale = new Vector3(sc * 1.4f, 0.02f, sc * 1.4f),
                rotSpeed = new Vector3(0f, 120f, 0f),
                age = 0f, life = life, riseFrac = 0.16f, holdFrac = 0.58f,
            });
        }

        /// <summary>Crackling plasma laser beam (Arcanus Side-Spec / Vector Railgun).</summary>
        public void SpawnBeam(Vector2 start, Vector2 end, Color color, float thickness = 0.42f, float life = 0.28f)
        {
            Vector2 delta = end - start;
            float len = Mathf.Max(0.25f, delta.magnitude);
            Vector3 mid = new Vector3((start.x + end.x) * 0.5f, (start.y + end.y) * 0.5f, -0.28f);
            float ang = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;

            var bm = MakeBeamMat(color, 18f, 3.6f);
            SpawnQuad(mid, Vector3.zero, new Vector3(len, thickness * 2.4f, 1f), new Vector3(len, thickness * 0.25f, 1f),
                color, life, bm, FxMode.StandardFade, 1f, 0f, 0f, Quaternion.Euler(0f, 0f, ang));

            SpawnHitBurst(start, color, false, false);
            SpawnHitBurst(end, color, true, false);
        }

        /// <summary>Vertical sky-to-ground plasma lightning pillar (Valkyrie Down-Spec & Ultimate).</summary>
        public void SpawnSkyPillar(float x, float height, Color color, float width = 1.6f, float life = 0.40f)
        {
            Vector3 mid = new Vector3(x, height * 0.5f, -0.26f);
            var bm = MakeBeamMat(color, 20f, 3.8f);
            // EnergyBeam flows along UV.x, so rotate quad 90° around Z for vertical pillar!
            SpawnQuad(mid, Vector3.zero, new Vector3(height, width * 2.2f, 1f), new Vector3(height, width * 0.2f, 1f),
                color, life, bm, FxMode.StandardFade, 1f, 0f, 0f, Quaternion.Euler(0f, 0f, 90f));
            SpawnGroundShockwave(new Vector2(x, 0.05f), color, width * 1.55f);
        }

        /// <summary>Emerald soul-drain heal burst (Phantom lifesteal & Medkit pickup).</summary>
        public void SpawnHealBurst(Vector2 pos)
        {
            Color em = new Color(0.16f, 1f, 0.52f, 1f);
            SpawnRing(new Vector3(pos.x, pos.y + 0.95f, -0.25f), em, 0.6f, 2.8f, 0.34f, false);
            var bm = MakeImpactMat(em, 8f, 2.8f);
            SpawnQuad(new Vector3(pos.x, pos.y + 0.95f, -0.28f), Vector3.up * 0.8f, Vector3.one * 0.7f, Vector3.one * 2.2f,
                em, 0.30f, bm, FxMode.ShaderProgress, 0.96f, 0f, 90f, Quaternion.identity);
        }

        /// <summary>Radiant pickup collection celebration burst.</summary>
        public void SpawnPickupBurst(Vector2 pos, Color color)
        {
            Vector3 p = new Vector3(pos.x, pos.y + 0.35f, -0.35f);
            SpawnRing(p, color, 0.6f, 3.8f, 0.38f, false);
            SpawnRing(new Vector3(pos.x, Mathf.Max(0.06f, pos.y - 0.60f), 0f), color, 0.5f, 3.0f, 0.34f, true);
            var bm = MakeImpactMat(color, 12f, 3.4f);
            SpawnQuad(p, Vector3.zero, Vector3.one * 0.8f, Vector3.one * 3.0f, color, 0.30f,
                bm, FxMode.ShaderProgress, 1f, 0f, 160f, Quaternion.identity);
        }

        public void SpawnKOExplosion(Vector2 pos, Color color)
        {
            Vector3 p = new Vector3(pos.x, pos.y + 1.0f, -0.38f);
            SpawnRing(p, color, 1.0f, 10.5f, 0.58f, false);
            SpawnRing(p, Color.white, 0.8f, 7.0f, 0.42f, false);
            var bm = MakeImpactMat(color, 14f, 4.2f);
            SpawnQuad(p, Vector3.zero, Vector3.one * 1.6f, Vector3.one * 7.2f, color, 0.44f,
                bm, FxMode.ShaderProgress, 1f, 0f, 120f, Quaternion.identity);

            for (int i = 0; i < 18; i++)
            {
                float ang = (i / 18f) * Mathf.PI * 2f + Random.Range(-0.15f, 0.15f);
                float spd = Random.Range(8f, 24f);
                Vector3 vel = new Vector3(Mathf.Cos(ang) * spd, Mathf.Sin(ang) * spd, Random.Range(-0.5f, 0.5f));
                Color sc = i % 3 == 0 ? Color.white : color;
                var sm = MakeBeamMat(sc, 16f, 3.4f);
                SpawnQuad(p, vel, new Vector3(1.2f, 0.24f, 1f), new Vector3(0.12f, 0.04f, 1f),
                    sc, Random.Range(0.35f, 0.62f), sm, FxMode.StandardFade, 0.93f, 9f, 0f, Quaternion.Euler(0f, 0f, ang * Mathf.Rad2Deg));
            }
        }

        public GameObject CreateProjectileVisual(FighterId ownerId, Color accent, float radius, MoveFlags flags = MoveFlags.None)
        {
            var go = new GameObject("SmashProj_" + ownerId);

            string vfxName = ResolveProjectileMeshName(ownerId, flags);
            GameObject meshInst = !string.IsNullOrEmpty(vfxName) ? InstantiateVfx(vfxName, go.transform) : null;

            if (meshInst != null)
            {
                float meshScale = Mathf.Clamp(radius * 1.75f, 0.65f, 2.2f);
                if (ownerId == FighterId.Pyro && (flags & MoveFlags.MeteorRainUlt) != 0)
                    meshScale = radius * 1.85f;
                else if (ownerId == FighterId.Phantom || ownerId == FighterId.Berserk)
                    meshScale = radius * 1.90f;
                meshInst.transform.localScale = Vector3.one * meshScale;
            }
            else
            {
                // Fallback swirling volumetric plasma orb core (EnergyOrb shader!)
                var core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(core.GetComponent<Collider>());
                core.transform.SetParent(go.transform, false);
                core.transform.localScale = Vector3.one * (radius * 2.0f);
                var cr = core.GetComponent<Renderer>();
                cr.sharedMaterial = MakeOrbMat(accent, Color.white, 3.2f, 7.5f);
                cr.shadowCastingMode = ShadowCastingMode.Off;
            }

            // Camera-facing plasma halo ring (ShockwaveRing shader!) for crisp 2.5D combat readability
            var halo = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(halo.GetComponent<Collider>());
            halo.transform.SetParent(go.transform, false);
            halo.transform.localPosition = new Vector3(0f, 0f, 0.12f);
            halo.transform.localScale = Vector3.one * (radius * 2.8f);
            var hm = MakeShockwaveMat(accent, 0.18f, 10f, 2.0f);
            hm.SetFloat("_Progress", 0.38f);
            var hr = halo.GetComponent<Renderer>();
            hr.sharedMaterial = hm;
            hr.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        static string ResolveProjectileMeshName(FighterId ownerId, MoveFlags flags)
        {
            if ((flags & MoveFlags.MeteorRainUlt) != 0) return "FireMeteor";
            if ((flags & MoveFlags.LobGrenade) != 0) return "FlameGrenade";
            switch (ownerId)
            {
                case FighterId.Ronin:    return "EnergyCrescent";
                case FighterId.Arcanus:  return "ArcaneStar";
                case FighterId.Phantom:  return "BoomerangScythe";
                case FighterId.Valkyrie: return "LightSpear";
                case FighterId.Frost:    return "IceLance";
                case FighterId.Vector:   return "RailSlug";
                case FighterId.Chronos:  return "ChronoGear";
                case FighterId.Berserk:  return "ThrowingAxe";
                default:                 return null;
            }
        }

        public GameObject CreateRuneVisual(Color accent, float radius)
        {
            var go = new GameObject("GravityRune");

            // Glowing rotating arcane sigil ring on floor (ShockwaveRing shader!)
            var ring = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(ring.GetComponent<Collider>());
            ring.transform.SetParent(go.transform, false);
            ring.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            ring.transform.localPosition = new Vector3(0f, 0.06f, 0f);
            ring.transform.localScale = Vector3.one * (radius * 2.2f);
            var rm = MakeShockwaveMat(accent, 0.20f, 12f, 2.8f);
            rm.SetFloat("_Progress", 0.45f);
            var rr = ring.GetComponent<Renderer>();
            rr.sharedMaterial = rm;
            rr.shadowCastingMode = ShadowCastingMode.Off;

            // Real 3D Blender TrapMine / Rune Pedestal mesh!
            var mine = InstantiateVfx("TrapMine", go.transform);
            if (mine != null)
            {
                mine.transform.localPosition = Vector3.zero;
                mine.transform.localScale = Vector3.one * 1.15f;
            }
            else
            {
                var core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(core.GetComponent<Collider>());
                core.transform.SetParent(go.transform, false);
                core.transform.localPosition = new Vector3(0f, 0.45f, 0f);
                core.transform.localScale = Vector3.one * 0.44f;
                var cr = core.GetComponent<Renderer>();
                cr.sharedMaterial = MakeOrbMat(accent, Color.white, 3.2f, 6.0f);
                cr.shadowCastingMode = ShadowCastingMode.Off;
            }
            return go;
        }

        /// <summary>Creates a distinct glowing shader hologram collectible pickup with vertical beacon & floor sigil.</summary>
        public GameObject CreatePickupVisual(PickupKind kind)
        {
            Color col = SmashSettings.PickupColor(kind);
            var go = new GameObject("SmashPickup_" + kind);

            // 1. Swirling translucent EnergyOrb outer shell (subtle so inner pickup icon reads clearly!)
            var orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(orb.GetComponent<Collider>());
            orb.transform.SetParent(go.transform, false);
            orb.transform.localScale = Vector3.one * 0.92f;
            var orR = orb.GetComponent<Renderer>();
            orR.sharedMaterial = MakeOrbMat(new Color(col.r, col.g, col.b, 0.42f), col, 1.55f, 4.5f);
            orR.shadowCastingMode = ShadowCastingMode.Off;

            // 2. Crisp silhouette inner icon core (cross for Medkit, diamond for Power, bolt for Speed, star for Ult, mine for Shock)
            var iconMat = SmashRig.MakeMat(col, 0.15f, 0.85f, col * 2.2f);
            if (kind == PickupKind.Medkit)
            {
                MakeIconPart(go.transform, new Vector3(0.46f, 0.16f, 0.16f), Vector3.zero, iconMat);
                MakeIconPart(go.transform, new Vector3(0.16f, 0.46f, 0.16f), Vector3.zero, iconMat);
            }
            else if (kind == PickupKind.PowerCore)
            {
                MakeIconPart(go.transform, new Vector3(0.36f, 0.36f, 0.36f), new Vector3(45f, 45f, 0f), iconMat);
            }
            else if (kind == PickupKind.SpeedBoost)
            {
                MakeIconPart(go.transform, new Vector3(0.46f, 0.15f, 0.15f), new Vector3(0f, 0f, 32f), iconMat);
                MakeIconPart(go.transform, new Vector3(0.46f, 0.15f, 0.15f), new Vector3(0f, 0f, -32f), iconMat);
            }
            else if (kind == PickupKind.UltBattery)
            {
                MakeIconPart(go.transform, new Vector3(0.24f, 0.50f, 0.24f), Vector3.zero, iconMat);
                MakeIconPart(go.transform, new Vector3(0.50f, 0.24f, 0.24f), new Vector3(0f, 0f, 45f), iconMat);
            }
            else // ShockMine
            {
                MakeIconPart(go.transform, new Vector3(0.42f, 0.42f, 0.42f), new Vector3(35f, 35f, 35f), iconMat);
            }

            // 3. Rotating holographic shockwave halo around the pickup
            var halo = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(halo.GetComponent<Collider>());
            halo.transform.SetParent(go.transform, false);
            halo.transform.localScale = Vector3.one * 1.45f;
            var hm = MakeShockwaveMat(col, 0.18f, 8f, 2.2f);
            hm.SetFloat("_Progress", 0.42f);
            var hr = halo.GetComponent<Renderer>();
            hr.sharedMaterial = hm;
            hr.shadowCastingMode = ShadowCastingMode.Off;

            // 4. Subtle vertical EnergyBeam beacon so pickups read immediately across giant arenas!
            var beacon = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(beacon.GetComponent<Collider>());
            beacon.transform.SetParent(go.transform, false);
            beacon.transform.localPosition = new Vector3(0f, 1.35f, 0.08f);
            beacon.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            beacon.transform.localScale = new Vector3(3.4f, 0.72f, 1f);
            var bm = MakeBeamMat(new Color(col.r, col.g, col.b, 0.42f), 5.0f, 1.8f);
            var br = beacon.GetComponent<Renderer>();
            br.sharedMaterial = bm;
            br.shadowCastingMode = ShadowCastingMode.Off;

            return go;
        }

        static void MakeIconPart(Transform parent, Vector3 scale, Vector3 euler, Material mat)
        {
            var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(c.GetComponent<Collider>());
            c.transform.SetParent(parent, false);
            c.transform.localScale = scale;
            c.transform.localEulerAngles = euler;
            var r = c.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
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
