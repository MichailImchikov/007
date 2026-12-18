using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FPS.Smash
{
    public class SmashPlatform
    {
        public float baseX;
        public float y;
        public float halfW;
        public float moveAmp;
        public float moveSpeed;
        public float movePhase;
        public Transform visual;

        public float CurrentX(float time) => moveAmp > 0.01f ? baseX + Mathf.Sin(time * moveSpeed + movePhase) * moveAmp : baseX;
        public float VelocityX(float time) => moveAmp > 0.01f ? Mathf.Cos(time * moveSpeed + movePhase) * moveAmp * moveSpeed : 0f;
    }

    /// <summary>
    /// Procedural large-scale 2.5D fighting arenas (6 distinct maps) with solid floors,
    /// shader-driven hexagonal energy boundary walls (for wall-bounce combos), multi-tier
    /// one-way pass-through & moving platforms, collectible pickup spawn spots, atmospheric
    /// painted backdrops, and 3-point stage lighting.
    /// </summary>
    public class SmashArena : MonoBehaviour
    {
        public ArenaId Id { get; private set; }
        public float HalfWidth { get; private set; } = 17.5f;
        public float CeilingY { get; private set; } = 16.5f;
        public readonly List<SmashPlatform> Platforms = new List<SmashPlatform>();
        public readonly List<Vector2> SpawnPoints = new List<Vector2>();
        public readonly List<Vector2> PickupSpots = new List<Vector2>();

        readonly List<(Transform t, Vector3 basePos, float speed, float amp, float phase)> floaters =
            new List<(Transform, Vector3, float, float, float)>();
        Transform parallaxBg;
        Vector3 parallaxBgBase;
        readonly List<SpriteRenderer> torchGlows = new List<SpriteRenderer>();

        public static SmashArena Build(ArenaId id)
        {
            var go = new GameObject("SmashArena_" + id);
            var arena = go.AddComponent<SmashArena>();
            arena.Construct(id);
            return arena;
        }

        void Construct(ArenaId id)
        {
            Id = id;
            Platforms.Clear();
            SpawnPoints.Clear();
            PickupSpots.Clear();
            floaters.Clear();

            switch (id)
            {
                case ArenaId.SkyTemple:
                    BuildSkyTemple();
                    break;
                case ArenaId.TechnoFoundry:
                    BuildTechnoFoundry();
                    break;
                case ArenaId.CyberColosseum:
                    BuildCyberColosseum();
                    break;
                case ArenaId.CryoCitadel:
                    BuildCryoCitadel();
                    break;
                case ArenaId.OrbitalStation:
                    BuildOrbitalStation();
                    break;
                default:
                    BuildNeonRoof();
                    break;
            }

            PopulateDefaultPickupSpots();
        }

        void PopulateDefaultPickupSpots()
        {
            // Floor pickup spots spread across arena width
            PickupSpots.Add(new Vector2(0f, 0.72f));
            PickupSpots.Add(new Vector2(-HalfWidth * 0.45f, 0.72f));
            PickupSpots.Add(new Vector2(HalfWidth * 0.45f, 0.72f));
            PickupSpots.Add(new Vector2(-HalfWidth * 0.76f, 0.72f));
            PickupSpots.Add(new Vector2(HalfWidth * 0.76f, 0.72f));

            // Static platforms also serve as elevated tactical pickup spawns
            for (int i = 0; i < Platforms.Count; i++)
            {
                var p = Platforms[i];
                if (p.moveAmp < 0.05f)
                    PickupSpots.Add(new Vector2(p.baseX, p.y + 0.72f));
            }
        }

        public void TickVisuals(float simTime)
        {
            for (int i = 0; i < Platforms.Count; i++)
            {
                var p = Platforms[i];
                if (p.visual && p.moveAmp > 0.01f)
                {
                    var pos = p.visual.localPosition;
                    pos.x = p.CurrentX(simTime);
                    p.visual.localPosition = pos;
                }
            }
            for (int i = 0; i < floaters.Count; i++)
            {
                var f = floaters[i];
                if (!f.t) continue;
                f.t.localPosition = f.basePos + new Vector3(0f, Mathf.Sin(simTime * f.speed + f.phase) * f.amp, 0f);
            }
            if (parallaxBg && Camera.main)
            {
                Vector3 cp = Camera.main.transform.position;
                parallaxBg.localPosition = parallaxBgBase + new Vector3(cp.x * 0.42f, (cp.y - 3.2f) * 0.25f, 0f);
            }
            for (int i = 0; i < torchGlows.Count; i++)
            {
                var sr = torchGlows[i];
                if (!sr) continue;
                float flick = 0.84f + 0.16f * Mathf.Sin(simTime * (9.5f + i * 2.3f) + i * 1.7f)
                              + 0.08f * Mathf.Sin(simTime * (21f + i * 3.1f));
                Color c = sr.color;
                c.a = 0.34f * flick;
                sr.color = c;
                sr.transform.localScale = Vector3.one * (3.6f * (0.94f + 0.08f * flick));
            }
        }

        /// <summary>Returns the highest floor or platform surface directly under (x, y) for ground shadow projection.</summary>
        public float SampleSurfaceBelow(float x, float y, float simTime)
        {
            float best = 0f;
            for (int i = 0; i < Platforms.Count; i++)
            {
                var p = Platforms[i];
                float px = p.CurrentX(simTime);
                if (Mathf.Abs(x - px) <= p.halfW + 0.15f && p.y <= y + 0.08f && p.y > best)
                    best = p.y;
            }
            return best;
        }

        // ================================================================== ARENA 1: GOTHIC CATHEDRAL OF THE INQUISITION (Darkest Dungeon 2D)

        void BuildNeonRoof()
        {
            HalfWidth = 17.5f;
            CeilingY = 16.5f;
            torchGlows.Clear();
            parallaxBg = null;

            var bgTex = Resources.Load<Texture2D>("Smash/DarkFantasy2D/Arena/Cathedral_BG");
            var platTex = Resources.Load<Texture2D>("Smash/DarkFantasy2D/Arena/Stone_Platform");

            // 1. Full-Bleed Gothic Cathedral 2D Parallax Backdrop
            if (bgTex)
            {
                bgTex.filterMode = FilterMode.Bilinear;
                bgTex.wrapMode = TextureWrapMode.Clamp;
                var bgSpr = Sprite.Create(bgTex, new Rect(0, 0, bgTex.width, bgTex.height), new Vector2(0.5f, 0.5f), 100f);
                var bgGo = new GameObject("CathedralBackdrop2D");
                bgGo.transform.SetParent(transform, false);
                var bgSr = bgGo.AddComponent<SpriteRenderer>();
                bgSr.sprite = bgSpr;
                bgSr.sortingOrder = -100;
                // Slightly dim backdrop so foreground Darkest Dungeon fighters pop with crisp contrast!
                bgSr.color = new Color(0.76f, 0.72f, 0.74f, 1f);
                // Scale generously so 16:9 parallax never reveals screen borders even at max zoom-out
                float worldW = 46f;
                float scale = worldW / (bgTex.width / 100f);
                bgGo.transform.localScale = new Vector3(scale, scale, 1f);
                parallaxBgBase = new Vector3(0f, 5.4f, 6.0f);
                bgGo.transform.localPosition = parallaxBgBase;
                parallaxBg = bgGo.transform;
            }
            else
            {
                BuildBackdrop(new Color(0.04f, 0.02f, 0.03f), new Color(0.14f, 0.04f, 0.05f), new Color(0.22f, 0.08f, 0.05f));
            }

            // 2. Gothic Stone Floor & 5 Elevated Gargoyle Stone Bridge Platforms (pure 2D sprites!)
            Sprite stoneSpr = null;
            if (platTex)
            {
                platTex.filterMode = FilterMode.Bilinear;
                platTex.wrapMode = TextureWrapMode.Clamp;
                // Pivot at top-center (y = 0.94) so physics surface y=0.0 matches top stone flags cleanly!
                stoneSpr = Sprite.Create(platTex, new Rect(0, 0, platTex.width, platTex.height), new Vector2(0.5f, 0.92f), 100f);
            }

            // Dark subterranean foundation under the floor flagstones
            var foundationMat = SmashRig.MakeTransparentMat(new Color(0.05f, 0.04f, 0.045f, 1f), Color.black);
            var fGo = GameObject.CreatePrimitive(PrimitiveType.Quad);
            fGo.name = "CathedralFoundation2D";
            Destroy(fGo.GetComponent<Collider>());
            fGo.transform.SetParent(transform, false);
            fGo.transform.localPosition = new Vector3(0f, -6.4f, 0.45f);
            fGo.transform.localScale = new Vector3(HalfWidth * 2f + 16f, 12.2f, 1f);
            var fr = fGo.GetComponent<Renderer>();
            fr.sharedMaterial = foundationMat;
            fr.shadowCastingMode = ShadowCastingMode.Off;

            if (stoneSpr)
            {
                // Tile floor across [-HalfWidth - 2 .. +HalfWidth + 2] using 4 overlapping stone bridge spans
                float tileW = (HalfWidth * 2f + 4f) / 4f;
                float nativeW = platTex.width / 100f;
                float sx = tileW / nativeW;
                for (int i = 0; i < 4; i++)
                {
                    float cx = -(HalfWidth + 2f) + tileW * (i + 0.5f);
                    var go = new GameObject("StoneFloor_" + i);
                    go.transform.SetParent(transform, false);
                    go.transform.localPosition = new Vector3(cx, 0.08f, 0.20f);
                    go.transform.localScale = new Vector3(sx * 1.02f, sx * 0.92f, 1f);
                    var sr = go.AddComponent<SpriteRenderer>();
                    sr.sprite = stoneSpr;
                    sr.sortingOrder = 2;
                    sr.color = new Color(0.88f, 0.84f, 0.82f, 1f);
                }

                // 5 Multi-Tier Gothic Stone Bridge Platforms!
                AddGothicPlatform2D(-10.5f, 2.85f, 3.3f, stoneSpr);
                AddGothicPlatform2D(10.5f, 2.85f, 3.3f, stoneSpr);
                AddGothicPlatform2D(-4.6f, 5.55f, 2.9f, stoneSpr);
                AddGothicPlatform2D(4.6f, 5.55f, 2.9f, stoneSpr);
                AddGothicPlatform2D(0.0f, 8.45f, 3.4f, stoneSpr);
            }
            else
            {
                var mStone = SmashRig.MakeMat(new Color(0.18f, 0.16f, 0.17f), 0.1f, 0.25f);
                var mBlood = SmashRig.MakeMat(new Color(0.45f, 0.06f, 0.06f), 0.1f, 0.4f);
                Box("Floor", new Vector3(0f, -0.45f, 0f), new Vector3(HalfWidth * 2f + 2f, 0.9f, 2f), mStone);
                AddPlatform(-10.5f, 2.85f, 3.3f, 0f, 0f, 0f, mStone, mBlood);
                AddPlatform(10.5f, 2.85f, 3.3f, 0f, 0f, 0f, mStone, mBlood);
                AddPlatform(-4.6f, 5.55f, 2.9f, 0f, 0f, 0f, mStone, mBlood);
                AddPlatform(4.6f, 5.55f, 2.9f, 0f, 0f, 0f, mStone, mBlood);
                AddPlatform(0.0f, 8.45f, 3.4f, 0f, 0f, 0f, mStone, mBlood);
            }

            // 3. Wrought-Iron Spiked Gothic Boundary Columns at +/-HalfWidth (replacing sci-fi hex walls!)
            var mIron = SmashRig.MakeMat(new Color(0.10f, 0.09f, 0.10f), 0.65f, 0.35f);
            var mCrimsonGlow = SmashRig.MakeMat(new Color(0.68f, 0.08f, 0.06f), 0.1f, 0.3f, new Color(0.75f, 0.10f, 0.05f) * 1.4f);
            for (int side = -1; side <= 1; side += 2)
            {
                float wx = side * (HalfWidth + 0.55f);
                Box("IronPillar_" + side, new Vector3(wx, CeilingY * 0.5f, 0.15f), new Vector3(0.95f, CeilingY + 2f, 0.6f), mIron);
                Box("BloodTrim_" + side, new Vector3(wx - side * 0.48f, CeilingY * 0.5f, 0.10f), new Vector3(0.12f, CeilingY, 0.25f), mCrimsonGlow);
            }

            // 4. Flickering Cathedral Brazier Firelight Halos + Drifting Ash / Embers
            SpawnGothicTorchGlow(new Vector3(-11.8f, 3.6f, 2.0f), new Color(1.0f, 0.45f, 0.12f, 0.34f));
            SpawnGothicTorchGlow(new Vector3(11.8f, 3.6f, 2.0f), new Color(1.0f, 0.45f, 0.12f, 0.34f));
            SpawnGothicTorchGlow(new Vector3(-5.8f, 2.5f, 2.5f), new Color(0.95f, 0.35f, 0.10f, 0.28f));
            SpawnGothicTorchGlow(new Vector3(5.8f, 2.5f, 2.5f), new Color(0.95f, 0.35f, 0.10f, 0.28f));
            SpawnCathedralAshParticles();

            AddSpawns(11.5f, 4.5f, 2.95f);
            SetupLighting(new Color(0.95f, 0.86f, 0.78f), 1.35f, new Color(0.88f, 0.24f, 0.12f), new Color(0.55f, 0.32f, 0.26f));
        }

        void AddGothicPlatform2D(float x, float y, float halfW, Sprite stoneSpr)
        {
            var go = new GameObject($"GothicPlatform_{x:F1}_{y:F1}");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(x, y + 0.04f, 0.18f);
            float nativeW = stoneSpr.bounds.size.x;
            float sx = (halfW * 2.08f) / Mathf.Max(0.1f, nativeW);
            go.transform.localScale = new Vector3(sx, Mathf.Clamp(sx * 1.05f, 0.42f, 0.65f), 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = stoneSpr;
            sr.sortingOrder = 3;
            sr.color = new Color(0.92f, 0.88f, 0.86f, 1f);

            Platforms.Add(new SmashPlatform
            {
                baseX = x,
                y = y,
                halfW = halfW,
                visual = go.transform,
            });
        }

        void SpawnGothicTorchGlow(Vector3 pos, Color col)
        {
            int s = 64;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            var px = new Color[s * s];
            for (int y = 0; y < s; y++)
            {
                float ny = (y / (float)(s - 1)) * 2f - 1f;
                for (int x = 0; x < s; x++)
                {
                    float nx = (x / (float)(s - 1)) * 2f - 1f;
                    float d = Mathf.Clamp01(1f - Mathf.Sqrt(nx * nx + ny * ny));
                    px[y * s + x] = new Color(1f, 0.82f, 0.55f, d * d * d);
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            var spr = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);

            var go = new GameObject("TorchGlow2D");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = pos;
            go.transform.localScale = Vector3.one * 3.6f;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = spr;
            sr.color = col;
            sr.sortingOrder = -20;
            torchGlows.Add(sr);
        }

        void SpawnCathedralAshParticles()
        {
            var go = new GameObject("CathedralAshEmbers");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 5.5f, -0.5f);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(4.5f, 8.0f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.16f);
            main.maxParticles = 90;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.95f, 0.38f, 0.12f, 0.78f),
                new Color(0.55f, 0.48f, 0.45f, 0.52f));
            main.gravityModifier = -0.04f;

            var em = ps.emission;
            em.rateOverTime = 14f;

            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = new Vector3(HalfWidth * 2f, 11f, 1f);

            var rend = go.GetComponent<ParticleSystemRenderer>();
            var pMat = new Material(Shader.Find("Sprites/Default"));
            int psSize = 32;
            var pTex = new Texture2D(psSize, psSize, TextureFormat.RGBA32, false);
            var pPx = new Color[psSize * psSize];
            for (int py = 0; py < psSize; py++)
            {
                float ny = (py / (float)(psSize - 1)) * 2f - 1f;
                for (int px = 0; px < psSize; px++)
                {
                    float nx = (px / (float)(psSize - 1)) * 2f - 1f;
                    float a = Mathf.Clamp01(1f - Mathf.Sqrt(nx * nx + ny * ny));
                    pPx[py * psSize + px] = new Color(1f, 1f, 1f, a * a);
                }
            }
            pTex.SetPixels(pPx);
            pTex.Apply();
            pMat.mainTexture = pTex;
            rend.material = pMat;
            rend.sortingOrder = 30;
        }

        // ================================================================== ARENA 2: SKY TEMPLE (Expanded Vertical Pagoda)

        void BuildSkyTemple()
        {
            HalfWidth = 18.5f;
            CeilingY = 18.0f;

            var mFloor = MakeSurfaceMat(new Color(0.32f, 0.25f, 0.19f), new Color(1f, 0.78f, 0.25f), 0.55f, 0.24f);
            var mStone = MakeSurfaceMat(new Color(0.48f, 0.42f, 0.34f), new Color(1f, 0.80f, 0.30f), 0.8f, 0.22f);
            var mRedWood = SmashRig.MakeMat(new Color(0.56f, 0.13f, 0.12f), 0.15f, 0.42f);
            var mGold = SmashRig.MakeMat(new Color(1f, 0.78f, 0.24f), 0.65f, 0.75f, new Color(1f, 0.68f, 0.16f) * 1.8f);
            var mWall = MakeHexWallMat(new Color(1f, 0.76f, 0.28f, 0.22f), 5.5f);

            Box("Floor", new Vector3(0f, -0.45f, 0f), new Vector3(HalfWidth * 2f + 2.0f, 0.9f, 6.8f), mFloor);
            Box("FloorEdge", new Vector3(0f, -0.02f, -3.25f), new Vector3(HalfWidth * 2f + 1.6f, 0.16f, 0.22f), mGold);

            BuildBoundaryWalls(HalfWidth, CeilingY, mRedWood, mGold, mWall);

            // 6-Platform Grand Sky Sanctuary
            AddPlatform(-12.2f, 2.8f, 3.1f, 0f, 0f, 0f, mRedWood, mGold);
            AddPlatform(12.2f, 2.8f, 3.1f, 0f, 0f, 0f, mRedWood, mGold);
            AddPlatform(-6.2f, 5.6f, 3.0f, 0f, 0f, 0f, mStone, mGold);
            AddPlatform(6.2f, 5.6f, 3.0f, 0f, 0f, 0f, mStone, mGold);
            AddPlatform(0.0f, 8.4f, 3.6f, 0f, 0f, 0f, mRedWood, mGold);
            AddPlatform(0.0f, 11.4f, 2.6f, 4.4f, 0.65f, 0f, mStone, mGold);

            BuildBackdrop(new Color(0.14f, 0.10f, 0.24f), new Color(0.66f, 0.30f, 0.20f), new Color(0.98f, 0.68f, 0.34f));
            for (int i = -4; i <= 4; i++)
            {
                if (i == 0) continue;
                float px = i * 5.2f;
                Box("Pillar_" + i, new Vector3(px, 7.2f, 6.2f), new Vector3(0.75f, 15.2f, 0.75f), mRedWood);
                Box("Cap_" + i, new Vector3(px, 14.9f, 6.2f), new Vector3(1.3f, 0.42f, 1.3f), mGold);
            }
            Box("RoofBeam", new Vector3(0f, 15.5f, 6.2f), new Vector3(HalfWidth * 2.3f, 0.72f, 1.6f), mRedWood);
            Box("RoofGold", new Vector3(0f, 16.0f, 5.9f), new Vector3(HalfWidth * 2.4f, 0.26f, 1.8f), mGold);

            var orbMat = SmashFX.MakeOrbMat(new Color(1f, 0.74f, 0.22f, 0.9f), new Color(1f, 0.96f, 0.75f), 2.4f);
            for (int i = 0; i < 8; i++)
            {
                float lx = -14f + i * 4.0f;
                float ly = 3.8f + (i % 3) * 3.1f;
                var lan = Sphere("Lantern_" + i, new Vector3(lx, ly, 4.4f), new Vector3(0.72f, 0.92f, 0.72f), orbMat);
                floaters.Add((lan, lan.localPosition, 1.3f + i * 0.16f, 0.42f, i * 1.1f));
            }

            AddSpawns(12.2f, 4.8f, 2.95f);
            SetupLighting(new Color(1f, 0.92f, 0.80f), 1.55f, new Color(1f, 0.68f, 0.25f), new Color(0.58f, 0.42f, 0.95f));
        }

        // ================================================================== ARENA 3: TECHNO FOUNDRY (Giant Industrial Hall)

        void BuildTechnoFoundry()
        {
            HalfWidth = 19.5f;
            CeilingY = 16.8f;

            var mFloor = MakeSurfaceMat(new Color(0.16f, 0.17f, 0.20f), new Color(1f, 0.48f, 0.12f), 0.65f, 0.28f);
            var mSteel = MakeSurfaceMat(new Color(0.22f, 0.24f, 0.29f), new Color(1f, 0.82f, 0.18f), 0.9f, 0.22f);
            var mOrange = SmashRig.MakeMat(new Color(1f, 0.44f, 0.08f), 0.2f, 0.8f, new Color(1f, 0.44f, 0.08f) * 2.7f);
            var mYellow = SmashRig.MakeMat(new Color(1f, 0.84f, 0.16f), 0.2f, 0.75f, new Color(1f, 0.80f, 0.14f) * 1.9f);
            var mWall = MakeHexWallMat(new Color(1f, 0.48f, 0.10f, 0.24f), 6.0f);

            Box("Floor", new Vector3(0f, -0.45f, 0f), new Vector3(HalfWidth * 2f + 2.0f, 0.9f, 6.8f), mFloor);
            Box("HazardStrip", new Vector3(0f, -0.02f, -3.25f), new Vector3(HalfWidth * 2f + 1.6f, 0.16f, 0.22f), mYellow);

            BuildBoundaryWalls(HalfWidth, CeilingY, mSteel, mOrange, mWall);

            // Multi-catwalk foundry with 2 opposing moving hover-conveyors!
            AddPlatform(-13.2f, 3.1f, 3.5f, 0f, 0f, 0f, mSteel, mYellow);
            AddPlatform(13.2f, 3.1f, 3.5f, 0f, 0f, 0f, mSteel, mYellow);
            AddPlatform(-4.8f, 4.8f, 3.0f, 3.6f, 0.78f, 0f, mSteel, mOrange);
            AddPlatform(4.8f, 4.8f, 3.0f, 3.6f, 0.78f, Mathf.PI, mSteel, mOrange);
            AddPlatform(0.0f, 8.2f, 4.2f, 0f, 0f, 0f, mSteel, mYellow);

            BuildBackdrop(new Color(0.06f, 0.05f, 0.07f), new Color(0.26f, 0.10f, 0.05f), new Color(0.48f, 0.18f, 0.05f));
            for (int i = -5; i <= 5; i++)
            {
                float x = i * 6.0f;
                Box("Gantry_" + i, new Vector3(x, 7.2f, 7.6f), new Vector3(0.85f, 16.5f, 0.85f), mSteel);
                Box("FurnaceGlow_" + i, new Vector3(x, 2.6f, 9.2f), new Vector3(2.6f, 4.8f, 0.25f), mOrange);
            }

            AddSpawns(13.2f, 5.2f, 3.25f);
            SetupLighting(new Color(1f, 0.90f, 0.82f), 1.50f, new Color(1f, 0.48f, 0.14f), new Color(0.32f, 0.68f, 1f));
        }

        // ================================================================== ARENA 4: CYBER COLOSSEUM (Grand 6-Player Arena)

        void BuildCyberColosseum()
        {
            HalfWidth = 21.0f;
            CeilingY = 17.5f;

            var mFloor = MakeSurfaceMat(new Color(0.14f, 0.13f, 0.20f), new Color(0.75f, 0.24f, 1.0f), 0.6f, 0.32f);
            var mPlat = MakeSurfaceMat(new Color(0.19f, 0.17f, 0.28f), new Color(1.0f, 0.78f, 0.20f), 0.85f, 0.26f);
            var mViolet = SmashRig.MakeMat(new Color(0.72f, 0.22f, 1f), 0.2f, 0.85f, new Color(0.76f, 0.26f, 1f) * 2.5f);
            var mGold = SmashRig.MakeMat(new Color(1f, 0.80f, 0.20f), 0.5f, 0.85f, new Color(1f, 0.80f, 0.20f) * 2.1f);
            var mDark = SmashRig.MakeMat(new Color(0.10f, 0.10f, 0.15f), 0.6f, 0.4f);
            var mWall = MakeHexWallMat(new Color(0.76f, 0.26f, 1f, 0.24f), 6.2f);

            Box("Floor", new Vector3(0f, -0.45f, 0f), new Vector3(HalfWidth * 2f + 2.2f, 0.9f, 7.2f), mFloor);
            Box("ArenaStrip", new Vector3(0f, -0.02f, -3.45f), new Vector3(HalfWidth * 2f + 1.8f, 0.16f, 0.22f), mGold);
            Box("ArenaStripBack", new Vector3(0f, -0.02f, 3.45f), new Vector3(HalfWidth * 2f + 1.8f, 0.14f, 0.22f), mViolet);

            BuildBoundaryWalls(HalfWidth, CeilingY, mDark, mViolet, mWall);

            // Amphitheater stepped flanks + wide moving center bridge + crown balcony
            AddPlatform(-14.5f, 2.7f, 3.6f, 0f, 0f, 0f, mPlat, mGold);
            AddPlatform(14.5f, 2.7f, 3.6f, 0f, 0f, 0f, mPlat, mGold);
            AddPlatform(-9.2f, 5.6f, 3.1f, 0f, 0f, 0f, mPlat, mViolet);
            AddPlatform(9.2f, 5.6f, 3.1f, 0f, 0f, 0f, mPlat, mViolet);
            AddPlatform(0.0f, 4.0f, 3.8f, 4.6f, 0.65f, 0f, mPlat, mGold);
            AddPlatform(0.0f, 8.9f, 4.0f, 0f, 0f, 0f, mPlat, mViolet);

            BuildBackdrop(new Color(0.05f, 0.03f, 0.12f), new Color(0.22f, 0.08f, 0.34f), new Color(0.36f, 0.14f, 0.24f));
            // Stadium stepped arches & floodlight pylons
            for (int i = -6; i <= 6; i++)
            {
                float x = i * 5.6f;
                Box("ColPylon_" + i, new Vector3(x, 6.8f, 8.8f), new Vector3(0.9f, 15.5f, 0.9f), mDark);
                Box("ColBanner_" + i, new Vector3(x, 11.2f, 8.2f), new Vector3(1.6f, 4.2f, 0.15f), i % 2 == 0 ? mViolet : mGold);
            }
            Box("ColRing", new Vector3(0f, 15.2f, 8.8f), new Vector3(HalfWidth * 2.5f, 0.8f, 1.5f), mDark);
            Box("ColRingGlow", new Vector3(0f, 14.7f, 8.2f), new Vector3(HalfWidth * 2.5f, 0.22f, 0.25f), mGold);

            AddSpawns(14.5f, 5.8f, 2.85f);
            SetupLighting(new Color(0.98f, 0.94f, 1f), 1.55f, new Color(0.75f, 0.30f, 1f), new Color(1f, 0.78f, 0.24f));
        }

        // ================================================================== ARENA 5: CRYO CITADEL (Vertical Ice Spires)

        void BuildCryoCitadel()
        {
            HalfWidth = 19.0f;
            CeilingY = 18.5f;

            var mFloor = MakeSurfaceMat(new Color(0.14f, 0.22f, 0.30f), new Color(0.35f, 0.92f, 1.0f), 0.75f, 0.34f);
            var mIce = MakeSurfaceMat(new Color(0.22f, 0.36f, 0.48f), new Color(0.65f, 0.98f, 1.0f), 1.1f, 0.35f);
            var mFrost = SmashRig.MakeMat(new Color(0.45f, 0.94f, 1.0f), 0.2f, 0.95f, new Color(0.35f, 0.90f, 1.0f) * 2.2f);
            var mDeep = SmashRig.MakeMat(new Color(0.08f, 0.14f, 0.22f), 0.55f, 0.65f);
            var mWall = MakeHexWallMat(new Color(0.35f, 0.92f, 1.0f, 0.25f), 7.0f);

            Box("Floor", new Vector3(0f, -0.45f, 0f), new Vector3(HalfWidth * 2f + 2.0f, 0.9f, 6.8f), mFloor);
            Box("IceTrim", new Vector3(0f, -0.02f, -3.25f), new Vector3(HalfWidth * 2f + 1.6f, 0.15f, 0.22f), mFrost);

            BuildBoundaryWalls(HalfWidth, CeilingY, mDeep, mFrost, mWall);

            // Asymmetric vertical spire jump-towers + 2 patrolling frost-skiff platforms!
            AddPlatform(-13.0f, 2.7f, 3.0f, 0f, 0f, 0f, mIce, mFrost);
            AddPlatform(13.0f, 2.7f, 3.0f, 0f, 0f, 0f, mIce, mFrost);
            AddPlatform(-12.5f, 6.2f, 2.6f, 0f, 0f, 0f, mIce, mFrost);
            AddPlatform(12.5f, 6.2f, 2.6f, 0f, 0f, 0f, mIce, mFrost);
            AddPlatform(-4.2f, 4.4f, 2.7f, 2.8f, 0.85f, 0f, mIce, mFrost);
            AddPlatform(4.2f, 7.8f, 2.7f, 2.8f, 0.85f, Mathf.PI, mIce, mFrost);
            AddPlatform(0.0f, 11.2f, 3.6f, 0f, 0f, 0f, mIce, mFrost);

            BuildBackdrop(new Color(0.02f, 0.08f, 0.18f), new Color(0.06f, 0.24f, 0.36f), new Color(0.18f, 0.46f, 0.54f));
            var orbMat = SmashFX.MakeOrbMat(new Color(0.30f, 0.90f, 1f, 0.85f), Color.white, 2.2f);
            for (int i = -6; i <= 6; i++)
            {
                float x = i * 5.2f;
                float h = 8.5f + Mathf.Abs(i % 3) * 4.2f;
                var spire = Box("IceSpire_" + i, new Vector3(x, h * 0.45f - 1.5f, 9.5f + (i % 2) * 2.5f), new Vector3(1.5f, h, 1.5f), mIce);
                spire.localRotation = Quaternion.Euler(0f, 45f, (i % 2 == 0 ? 1 : -1) * 4f);
                if (i % 2 == 0)
                {
                    var crystal = Sphere("CryoShard_" + i, new Vector3(x, h * 0.7f, 6.2f), new Vector3(0.65f, 1.45f, 0.65f), orbMat);
                    floaters.Add((crystal, crystal.localPosition, 1.1f + Mathf.Abs(i) * 0.18f, 0.5f, i));
                }
            }

            AddSpawns(13.0f, 4.5f, 2.85f);
            SetupLighting(new Color(0.86f, 0.96f, 1f), 1.55f, new Color(0.25f, 0.88f, 1f), new Color(0.55f, 0.65f, 1f));
        }

        // ================================================================== ARENA 6: ORBITAL STATION (Largest Space Dock!)

        void BuildOrbitalStation()
        {
            HalfWidth = 22.0f;
            CeilingY = 19.0f;

            var mFloor = MakeSurfaceMat(new Color(0.16f, 0.19f, 0.25f), new Color(0.18f, 0.72f, 1.0f), 0.65f, 0.32f);
            var mDeck = MakeSurfaceMat(new Color(0.22f, 0.26f, 0.34f), new Color(0.20f, 0.85f, 1.0f), 0.9f, 0.28f);
            var mCobalt = SmashRig.MakeMat(new Color(0.16f, 0.76f, 1.0f), 0.15f, 0.9f, new Color(0.16f, 0.78f, 1.0f) * 2.6f);
            var mAmber = SmashRig.MakeMat(new Color(1.0f, 0.62f, 0.14f), 0.2f, 0.85f, new Color(1.0f, 0.62f, 0.14f) * 2.2f);
            var mHull = SmashRig.MakeMat(new Color(0.12f, 0.14f, 0.19f), 0.7f, 0.45f);
            var mWall = MakeHexWallMat(new Color(0.16f, 0.78f, 1.0f, 0.22f), 6.5f);

            Box("Floor", new Vector3(0f, -0.45f, 0f), new Vector3(HalfWidth * 2f + 2.2f, 0.9f, 7.4f), mFloor);
            Box("DockTrimFront", new Vector3(0f, -0.02f, -3.55f), new Vector3(HalfWidth * 2f + 1.8f, 0.16f, 0.24f), mCobalt);
            Box("DockTrimBack", new Vector3(0f, -0.02f, 3.55f), new Vector3(HalfWidth * 2f + 1.8f, 0.14f, 0.22f), mAmber);

            BuildBoundaryWalls(HalfWidth, CeilingY, mHull, mCobalt, mWall);

            // 7-Platform Multi-Deck Space Dock with 3 moving zero-G transit shuttles!
            AddPlatform(-15.5f, 2.9f, 3.6f, 0f, 0f, 0f, mDeck, mCobalt);
            AddPlatform(15.5f, 2.9f, 3.6f, 0f, 0f, 0f, mDeck, mCobalt);
            AddPlatform(-7.0f, 5.4f, 3.1f, 3.5f, 0.72f, 0f, mDeck, mAmber);
            AddPlatform(7.0f, 5.4f, 3.1f, 3.5f, 0.72f, Mathf.PI, mDeck, mAmber);
            AddPlatform(-13.5f, 8.6f, 3.0f, 0f, 0f, 0f, mDeck, mCobalt);
            AddPlatform(13.5f, 8.6f, 3.0f, 0f, 0f, 0f, mDeck, mCobalt);
            AddPlatform(0.0f, 10.6f, 3.8f, 5.2f, 0.58f, 1.2f, mDeck, mAmber);

            BuildBackdrop(new Color(0.01f, 0.02f, 0.06f), new Color(0.04f, 0.08f, 0.20f), new Color(0.08f, 0.18f, 0.34f));

            // Giant glowing horizon planet + orbital station ring ribs
            var planetMat = SmashFX.MakeOrbMat(new Color(0.14f, 0.52f, 0.95f, 0.92f), new Color(0.55f, 0.92f, 1f), 1.6f);
            Sphere("HorizonPlanet", new Vector3(6.5f, 10.5f, 15.5f), Vector3.one * 13.5f, planetMat);
            for (int i = -5; i <= 5; i++)
            {
                float x = i * 7.8f;
                Box("StationRib_" + i, new Vector3(x, 8.5f, 9.8f), new Vector3(0.95f, 20f, 1.1f), mHull);
                Box("RibLight_" + i, new Vector3(x, 8.5f, 9.2f), new Vector3(0.18f, 18f, 0.18f), i % 2 == 0 ? mCobalt : mAmber);
            }

            AddSpawns(15.5f, 6.2f, 3.05f);
            SetupLighting(new Color(0.94f, 0.97f, 1f), 1.55f, new Color(0.18f, 0.76f, 1f), new Color(1f, 0.62f, 0.20f));
        }

        // ================================================================== shared builders

        void AddSpawns(float outerX, float innerX, float platY)
        {
            SpawnPoints.Add(new Vector2(-outerX * 0.68f, 0.05f));
            SpawnPoints.Add(new Vector2(outerX * 0.68f, 0.05f));
            SpawnPoints.Add(new Vector2(-innerX, 0.05f));
            SpawnPoints.Add(new Vector2(innerX, 0.05f));
            SpawnPoints.Add(new Vector2(-outerX * 0.90f, platY));
            SpawnPoints.Add(new Vector2(outerX * 0.90f, platY));
        }

        void AddPlatform(float x, float y, float halfW, float moveAmp, float moveSpeed, float movePhase, Material bodyMat, Material trimMat)
        {
            var holder = new GameObject($"Platform_{Platforms.Count}");
            holder.transform.SetParent(transform, false);
            holder.transform.localPosition = new Vector3(x, y, 0f);

            var top = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(top.GetComponent<Collider>());
            top.transform.SetParent(holder.transform, false);
            top.transform.localPosition = new Vector3(0f, -0.14f, 0f);
            top.transform.localScale = new Vector3(halfW * 2f, 0.28f, 2.3f);
            top.GetComponent<Renderer>().sharedMaterial = bodyMat;

            var trim = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(trim.GetComponent<Collider>());
            trim.transform.SetParent(holder.transform, false);
            trim.transform.localPosition = new Vector3(0f, -0.02f, -1.12f);
            trim.transform.localScale = new Vector3(halfW * 2f + 0.08f, 0.10f, 0.12f);
            trim.GetComponent<Renderer>().sharedMaterial = trimMat;

            if (moveAmp > 0.01f)
            {
                var thr = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(thr.GetComponent<Collider>());
                thr.transform.SetParent(holder.transform, false);
                thr.transform.localPosition = new Vector3(0f, -0.32f, 0f);
                thr.transform.localScale = new Vector3(halfW * 1.4f, 0.10f, 0.72f);
                thr.GetComponent<Renderer>().sharedMaterial = trimMat;
            }

            Platforms.Add(new SmashPlatform
            {
                baseX = x,
                y = y,
                halfW = halfW,
                moveAmp = moveAmp,
                moveSpeed = moveSpeed,
                movePhase = movePhase,
                visual = holder.transform,
            });
        }

        void BuildBoundaryWalls(float hw, float ceilY, Material postMat, Material glowMat, Material wallMat)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * (hw + 0.30f);
                Box("WallPost_" + side, new Vector3(x, ceilY * 0.5f, 1.5f), new Vector3(0.60f, ceilY + 1.2f, 0.75f), postMat);
                Box("WallEdge_" + side, new Vector3(side * (hw + 0.02f), ceilY * 0.5f, -0.95f), new Vector3(0.12f, ceilY, 0.14f), glowMat);
                var barrier = Box("WallBarrier_" + side, new Vector3(side * (hw + 0.05f), ceilY * 0.5f, 0f), new Vector3(0.08f, ceilY, 4.0f), wallMat);
                barrier.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        void BuildBackdrop(Color topC, Color midC, Color botC)
        {
            const int W = 64, H = 64;
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            for (int y = 0; y < H; y++)
            {
                float v = y / (float)(H - 1);
                Color c = v < 0.45f ? Color.Lerp(botC, midC, v / 0.45f) : Color.Lerp(midC, topC, (v - 0.45f) / 0.55f);
                for (int x = 0; x < W; x++)
                {
                    float u = x / (float)(W - 1);
                    float glow = Mathf.Exp(-((u - 0.5f) * (u - 0.5f) * 6f + (v - 0.28f) * (v - 0.28f) * 8f)) * 0.18f;
                    Color px = c + new Color(glow, glow * 0.8f, glow * 0.9f, 0f);
                    px.a = 1f;
                    tex.SetPixel(x, y, px);
                }
            }
            tex.Apply();

            var sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            var mat = new Material(sh);
            mat.SetTexture("_BaseMap", tex);
            mat.mainTexture = tex;
            mat.SetColor("_BaseColor", Color.white);

            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "Backdrop";
            Destroy(quad.GetComponent<Collider>());
            quad.transform.SetParent(transform, false);
            quad.transform.localPosition = new Vector3(0f, 11f, 22f);
            quad.transform.localScale = new Vector3(130f, 66f, 1f);
            var r = quad.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        void SetupLighting(Color keyColor, float keyInt, Color rimL, Color rimR)
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = keyColor * 0.44f;
            RenderSettings.ambientEquatorColor = Color.Lerp(rimL, rimR, 0.5f) * 0.32f;
            RenderSettings.ambientGroundColor = new Color(0.08f, 0.09f, 0.14f);

            var dirGo = new GameObject("KeyLight");
            dirGo.transform.SetParent(transform, false);
            dirGo.transform.rotation = Quaternion.Euler(34f, -24f, 0f);
            var dir = dirGo.AddComponent<Light>();
            dir.type = LightType.Directional;
            dir.color = keyColor;
            dir.intensity = keyInt;
            dir.shadows = LightShadows.Soft;

            PointLight("RimLeft", new Vector3(-HalfWidth * 0.65f, 7.5f, -5.0f), 36f, 3.2f, rimL);
            PointLight("RimRight", new Vector3(HalfWidth * 0.65f, 7.5f, -5.0f), 36f, 3.2f, rimR);
            PointLight("BackRim", new Vector3(0f, 8.5f, 5.5f), 38f, 2.6f, Color.Lerp(rimL, rimR, 0.5f));
        }

        void PointLight(string name, Vector3 pos, float range, float intensity, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.range = range;
            l.intensity = intensity;
            l.color = color;
            l.shadows = LightShadows.None;
        }

        Transform Box(string name, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go.transform;
        }

        Transform Sphere(string name, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go.transform;
        }

        static Material MakeSurfaceMat(Color baseCol, Color gridCol, float gridScale, float gridStrength)
        {
            var sh = Shader.Find("FPS/Smash/ArenaSurface");
            if (sh != null)
            {
                var m = new Material(sh);
                m.SetColor("_BaseColor", baseCol);
                m.SetColor("_GridColor", gridCol);
                m.SetFloat("_GridScale", gridScale);
                m.SetFloat("_GridStrength", gridStrength);
                return m;
            }
            return SmashRig.MakeMat(baseCol, 0.35f, 0.52f);
        }

        static Material MakeHexWallMat(Color col, float hexScale)
        {
            var sh = Shader.Find("FPS/Smash/HexShield");
            if (sh != null)
            {
                var m = new Material(sh);
                m.SetColor("_BaseColor", col);
                m.SetFloat("_HexScale", 1.35f);
                m.SetFloat("_FresnelPower", 1.4f);
                m.SetFloat("_PulseSpeed", 1.6f);
                m.SetFloat("_Overdrive", 0f);
                m.SetFloat("_UseWorldPos", 1f);
                return m;
            }
            return SmashRig.MakeTransparentMat(col, col * 1.4f, true);
        }
    }
}
