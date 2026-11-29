using UnityEngine;
using UnityEngine.Rendering;

namespace FPS
{
    /// <summary>
    /// The fighting stage, built at runtime far away from every map: a wooden courtyard floor on a rooftop at dusk,
    /// a painted backdrop (sunset, distant mountains, a city skyline with lit windows), stone pillars with braziers
    /// at both ends, a row of paper lanterns overhead, warm key and cool rim lights. The fight runs along the
    /// stage's X axis between the pillars; the camera looks at it from -Z.
    /// </summary>
    public static class BrawlStage
    {
        static Texture2D floorTex, backTex;
        static Material floorMat, backMat, stoneMat, woodMat, lanternMat, fireMat, ropeMat;

        public static GameObject Build(Vector3 center, int seed)
        {
            EnsureMaterials();
            var root = new GameObject("BrawlStage");
            root.transform.position = center;
            var t = root.transform;

            // floor: wide and deep enough to fill the bottom of every framing; the collider catches the KO'd body
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Floor";
            floor.transform.SetParent(t, false);
            floor.transform.localPosition = new Vector3(0f, -0.25f, -3f);
            floor.transform.localScale = new Vector3(44f, 0.5f, 22f);
            floor.GetComponent<Renderer>().sharedMaterial = floorMat;
            floor.AddComponent<SurfaceTag>().kind = SurfaceKind.Wood;

            // the painted backdrop
            var back = GameObject.CreatePrimitive(PrimitiveType.Quad);
            back.name = "Backdrop";
            Object.Destroy(back.GetComponent<Collider>());
            back.transform.SetParent(t, false);
            back.transform.localPosition = new Vector3(0f, 9f, 10f);
            back.transform.localScale = new Vector3(70f, 30f, 1f);
            var br = back.GetComponent<Renderer>();
            br.sharedMaterial = backMat;
            br.shadowCastingMode = ShadowCastingMode.Off;
            br.receiveShadows = false;

            // a low wall at the back of the courtyard
            AbilityProps.Part(PrimitiveType.Cube, t, new Vector3(0f, 0.45f, 4.2f), new Vector3(30f, 0.9f, 0.5f), stoneMat);
            AbilityProps.Part(PrimitiveType.Cube, t, new Vector3(0f, 0.95f, 4.2f), new Vector3(30.4f, 0.12f, 0.7f), woodMat);

            // pillars with braziers marking the walls of the fight
            for (int i = -1; i <= 1; i += 2)
            {
                float x = i * (Brawl.StageHalf + 0.45f);
                AbilityProps.Part(PrimitiveType.Cube, t, new Vector3(x, 1.4f, 0.9f), new Vector3(0.55f, 2.8f, 0.55f), stoneMat);
                AbilityProps.Part(PrimitiveType.Cube, t, new Vector3(x, 2.85f, 0.9f), new Vector3(0.75f, 0.15f, 0.75f), stoneMat);
                AbilityProps.Part(PrimitiveType.Cylinder, t, new Vector3(x, 3.05f, 0.9f), new Vector3(0.5f, 0.12f, 0.5f), woodMat);
                var fire = AbilityProps.Part(PrimitiveType.Sphere, t, new Vector3(x, 3.25f, 0.9f), new Vector3(0.38f, 0.3f, 0.38f), fireMat, null, false);
                var lgo = new GameObject("Brazier");
                lgo.transform.SetParent(t, false);
                lgo.transform.localPosition = new Vector3(x, 3.4f, 0.6f);
                var l = lgo.AddComponent<Light>();
                l.type = LightType.Point; l.range = 11f; l.intensity = 2.2f; l.color = new Color(1f, 0.62f, 0.3f);
                l.shadows = LightShadows.None;
                lgo.AddComponent<BrawlFlicker>().Init(l, fire, seed + i);
            }

            // lanterns on a rope over the back of the stage
            AbilityProps.Part(PrimitiveType.Cube, t, new Vector3(0f, 4.6f, 2.6f), new Vector3(2f * Brawl.StageHalf + 1f, 0.03f, 0.03f), ropeMat, null, false);
            var rnd = new System.Random(seed);
            for (int i = 0; i < 9; i++)
            {
                float x = -Brawl.StageHalf + 0.6f + i * (2f * Brawl.StageHalf - 1.2f) / 8f;
                float sag = 4.55f - 0.35f * Mathf.Sin(i / 8f * Mathf.PI);
                AbilityProps.Part(PrimitiveType.Sphere, t, new Vector3(x, sag - 0.3f, 2.6f), new Vector3(0.36f, 0.48f, 0.36f), lanternMat, null, false);
                AbilityProps.Part(PrimitiveType.Cylinder, t, new Vector3(x, sag - 0.03f, 2.6f), new Vector3(0.2f, 0.03f, 0.2f), woodMat, null, false);
            }
            // a few crates and barrels along the back wall
            for (int i = 0; i < 5; i++)
            {
                float x = (float)(rnd.NextDouble() * 2.0 - 1.0) * 9f;
                float sz = 0.5f + (float)rnd.NextDouble() * 0.35f;
                if (rnd.NextDouble() < 0.5)
                    AbilityProps.Part(PrimitiveType.Cube, t, new Vector3(x, sz * 0.5f, 3.4f), Vector3.one * sz, woodMat, new Vector3(0f, (float)rnd.NextDouble() * 30f, 0f));
                else
                    AbilityProps.Part(PrimitiveType.Cylinder, t, new Vector3(x, sz * 0.6f, 3.4f), new Vector3(sz * 0.8f, sz * 0.6f, sz * 0.8f), woodMat);
            }

            // key light from the front, rim from behind
            Lamp(t, new Vector3(-2f, 5.5f, -5f), 26f, 2.4f, new Color(1f, 0.86f, 0.7f));
            Lamp(t, new Vector3(3f, 5f, -4f), 22f, 1.4f, new Color(1f, 0.8f, 0.65f));
            Lamp(t, new Vector3(0f, 4f, 3.2f), 14f, 1.8f, new Color(0.55f, 0.6f, 1f));
            return root;
        }

        static void Lamp(Transform parent, Vector3 pos, float range, float intensity, Color c)
        {
            var go = new GameObject("Lamp");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point; l.range = range; l.intensity = intensity; l.color = c;
            l.shadows = LightShadows.None;
        }

        // ------------------------------------------------------------------ materials / textures

        static void EnsureMaterials()
        {
            if (floorMat && backMat) return;
            stoneMat = AbilityProps.Mat(new Color(0.42f, 0.4f, 0.38f), 0f, 0.15f);
            woodMat = AbilityProps.Mat(new Color(0.36f, 0.22f, 0.12f), 0f, 0.3f);
            ropeMat = AbilityProps.Mat(new Color(0.15f, 0.1f, 0.06f), 0f, 0.1f);
            lanternMat = AbilityProps.Mat(new Color(1f, 0.35f, 0.18f), 2.4f, 0.3f);
            fireMat = AbilityProps.Mat(new Color(1f, 0.55f, 0.15f), 4f, 0.2f);

            if (!floorTex) floorTex = FloorTexture();
            floorMat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "BrawlFloor" };
            floorMat.SetTexture("_BaseMap", floorTex);
            floorMat.SetColor("_BaseColor", Color.white);
            floorMat.SetTextureScale("_BaseMap", new Vector2(11f, 5.5f));
            floorMat.SetFloat("_Smoothness", 0.35f);
            floorMat.SetFloat("_Metallic", 0f);

            if (!backTex) backTex = BackdropTexture();
            var unlit = Shader.Find("Universal Render Pipeline/Unlit");
            backMat = new Material(unlit ? unlit : Shader.Find("Universal Render Pipeline/Lit")) { name = "BrawlBackdrop" };
            backMat.SetTexture("_BaseMap", backTex);
            backMat.SetColor("_BaseColor", Color.white);
            backMat.mainTexture = backTex;
        }

        static Texture2D FloorTexture()
        {
            const int N = 256;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8, name = "BrawlFloor" };
            var px = new Color32[N * N];
            const int Plank = 32;
            for (int y = 0; y < N; y++)
            {
                int row = y / Plank;
                int shift = (row * 97) % N;
                for (int x = 0; x < N; x++)
                {
                    int xx = (x + shift) % N;
                    bool seamY = y % Plank < 2, seamX = xx % 128 < 2;
                    float grain = Mathf.PerlinNoise(xx * 0.02f + row * 7.3f, y * 0.35f) * 0.25f + Mathf.PerlinNoise(xx * 0.15f, y * 0.9f + row) * 0.08f;
                    float tone = 0.55f + 0.12f * Mathf.Sin(row * 2.1f) + grain;
                    Color c = new Color(0.62f * tone, 0.42f * tone, 0.25f * tone);
                    if (seamY || seamX) c *= 0.35f;
                    px[y * N + x] = c;
                }
            }
            tex.SetPixels32(px);
            tex.Apply(true);
            return tex;
        }

        /// <summary>Dusk sky, sun, two mountain ranges, a skyline with lit windows, a dark parapet at the bottom.</summary>
        static Texture2D BackdropTexture()
        {
            const int W = 1024, H = 448;
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "BrawlBackdrop" };
            var px = new Color32[W * H];
            Color top = new Color(0.16f, 0.1f, 0.32f), mid = new Color(0.85f, 0.35f, 0.32f), low = new Color(1f, 0.72f, 0.38f);
            Vector2 sun = new Vector2(W * 0.62f, H * 0.42f);
            var rnd = new System.Random(77);
            // skyline buildings
            int[] bh = new int[W];
            int bx = 0;
            while (bx < W)
            {
                int w = 18 + rnd.Next(40);
                int h = 40 + rnd.Next(110);
                for (int i = bx; i < Mathf.Min(W, bx + w); i++) bh[i] = h;
                bx += w + rnd.Next(4);
            }
            for (int y = 0; y < H; y++)
            {
                float v = y / (float)(H - 1);
                Color sky = v > 0.45f ? Color.Lerp(mid, top, (v - 0.45f) / 0.55f) : Color.Lerp(low, mid, v / 0.45f);
                for (int x = 0; x < W; x++)
                {
                    Color c = sky;
                    float d = Vector2.Distance(new Vector2(x, y), sun);
                    if (d < 48f) c = Color.Lerp(new Color(1f, 0.92f, 0.65f), c, Mathf.Clamp01((d - 44f) / 4f));
                    else c += new Color(1f, 0.6f, 0.3f) * (0.25f * Mathf.Exp(-(d - 48f) / 90f));
                    // far mountains
                    float m1 = H * (0.36f + 0.1f * Mathf.PerlinNoise(x * 0.004f, 1.3f) + 0.04f * Mathf.PerlinNoise(x * 0.02f, 4.1f));
                    if (y < m1) c = Color.Lerp(c, new Color(0.45f, 0.24f, 0.36f), 0.85f);
                    float m2 = H * (0.26f + 0.08f * Mathf.PerlinNoise(x * 0.006f, 8.7f) + 0.03f * Mathf.PerlinNoise(x * 0.03f, 2.2f));
                    if (y < m2) c = new Color(0.28f, 0.15f, 0.25f);
                    // skyline
                    if (y < bh[x])
                    {
                        c = new Color(0.12f, 0.07f, 0.13f);
                        bool window = (x % 7 < 3) && (y % 9 < 4) && y < bh[x] - 4 && ((x * 31 + y * 17) % 5 == 0);
                        if (window) c = new Color(1f, 0.8f, 0.45f);
                    }
                    // parapet / roof edge
                    if (y < 22) c = new Color(0.07f, 0.05f, 0.06f);
                    px[y * W + x] = c;
                }
            }
            tex.SetPixels32(px);
            tex.Apply(true);
            return tex;
        }
    }

    /// <summary>Brazier fire: the light and the flame flicker.</summary>
    public class BrawlFlicker : MonoBehaviour
    {
        Light l;
        Transform flame;
        float seed, baseI;

        public void Init(Light light, Transform fire, int s)
        {
            // the fight id can be ~10^9: PerlinNoise at such coordinates returns garbage (it once lit the stage at
            // 8·10^9 and the frame went white) — keep the seed small, and the noise in 0..1 whatever happens
            l = light; flame = fire; seed = Mathf.Repeat(s, 97f) * 3.7f; baseI = light.intensity;
        }

        void Update()
        {
            float t = Mathf.Repeat(Time.time * 7f, 1000f) + seed;
            float n = Mathf.Clamp01(Mathf.PerlinNoise(t, seed)) * 0.6f + 0.7f;
            if (l) l.intensity = baseI * n;
            if (flame) flame.localScale = new Vector3(0.38f, 0.26f + 0.12f * n, 0.38f);
        }
    }
}
