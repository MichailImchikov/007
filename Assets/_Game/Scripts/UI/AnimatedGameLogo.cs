using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FPS
{
    /// <summary>
    /// Frameless, multi-logo animated showcase for the MainMenu left stage:
    /// - Zero frames/borders: converts dark emblem backgrounds + outer edges to smooth soft alpha so logos float in open space.
    /// - Smooth liquid crossfade/morph between multiple 007 logos every ~5.2s (or immediately on click!).
    /// - Breathing float, gentle pendulum sway, interactive mouse parallax, pulsing dual cyan/coral aura, and rising sparks.
    /// </summary>
    public class AnimatedGameLogo : MonoBehaviour, IPointerClickHandler
    {
        sealed class Spark
        {
            public RectTransform rt;
            public Image img;
            public float x, y, speed, drift, phase;
            public Color col;
        }

        RectTransform stageRT, slotART, slotBRT, glowCyanRT, glowCoralRT;
        RawImage slotAImg, slotBImg;
        Image glowCyanImg, glowCoralImg;
        readonly List<Spark> sparks = new List<Spark>();
        readonly List<Texture2D> logos = new List<Texture2D>();
        readonly List<Texture2D> runtimeTextures = new List<Texture2D>();

        int currentIdx;
        int nextIdx = -1;
        bool slotAIsCurrent = true;
        float holdTimer = 5.2f;
        float morphT = -1f; // >= 0 while morphing (0..1)
        const float HoldDuration = 5.2f;
        const float MorphDuration = 1.45f;

        Vector2 parallaxOffset;
        float bounceVel, bounceScale;

        static Texture2D radialGlowTex;

        public static AnimatedGameLogo Build(RectTransform parent, Texture2D[] rawLogos)
        {
            var host = UIKit.Rect("AnimatedLogoHost", parent);
            UIKit.Fill(host);
            var hit = host.gameObject.AddComponent<Image>();
            hit.color = new Color(0f, 0f, 0f, 0f); // invisible click target for instant morph + bounce
            var anim = host.gameObject.AddComponent<AnimatedGameLogo>();
            anim.Setup(host, rawLogos);
            return anim;
        }

        void Setup(RectTransform host, Texture2D[] rawLogos)
        {
            EnsureTextures();

            if (rawLogos != null)
            {
                foreach (var src in rawLogos)
                {
                    if (!src) continue;
                    var clean = MakeFramelessTexture(src);
                    logos.Add(clean);
                    if (clean != src) runtimeTextures.Add(clean);
                }
            }

            // 1. Dual pulsing radial glows behind the floating emblem (no box, pure atmosphere)
            glowCyanRT = UIKit.Rect("GlowCyan", host);
            glowCyanRT.anchorMin = glowCyanRT.anchorMax = new Vector2(0.45f, 0.56f);
            glowCyanRT.sizeDelta = new Vector2(720f, 720f);
            glowCyanImg = glowCyanRT.gameObject.AddComponent<Image>();
            glowCyanImg.sprite = Sprite.Create(radialGlowTex, new Rect(0, 0, radialGlowTex.width, radialGlowTex.height), new Vector2(0.5f, 0.5f));
            glowCyanImg.color = new Color(0.06f, 0.84f, 1f, 0.28f);
            glowCyanImg.raycastTarget = false;

            glowCoralRT = UIKit.Rect("GlowCoral", host);
            glowCoralRT.anchorMin = glowCoralRT.anchorMax = new Vector2(0.56f, 0.48f);
            glowCoralRT.sizeDelta = new Vector2(660f, 660f);
            glowCoralImg = glowCoralRT.gameObject.AddComponent<Image>();
            glowCoralImg.sprite = glowCyanImg.sprite;
            glowCoralImg.color = new Color(1f, 0.36f, 0.16f, 0.24f);
            glowCoralImg.raycastTarget = false;

            // 2. Floating rising spark particles
            var sparkLayer = UIKit.Rect("Sparks", host);
            UIKit.Fill(sparkLayer);
            var rnd = new System.Random(707);
            for (int i = 0; i < 24; i++)
            {
                var rt = UIKit.Rect("Spark_" + i, sparkLayer);
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.55f);
                float sz = Mathf.Lerp(4f, 11f, (float)rnd.NextDouble());
                rt.sizeDelta = new Vector2(sz, sz);
                var img = rt.gameObject.AddComponent<Image>();
                img.sprite = UIKit.Rounded(6);
                img.raycastTarget = false;
                Color col = (i % 3 == 0) ? UIKit.Accent : (i % 3 == 1) ? UIKit.AccentCool : new Color(1f, 0.86f, 0.3f);
                sparks.Add(new Spark
                {
                    rt = rt,
                    img = img,
                    x = Mathf.Lerp(-370f, 370f, (float)rnd.NextDouble()),
                    y = Mathf.Lerp(-360f, 360f, (float)rnd.NextDouble()),
                    speed = Mathf.Lerp(20f, 52f, (float)rnd.NextDouble()),
                    drift = Mathf.Lerp(10f, 26f, (float)rnd.NextDouble()),
                    phase = (float)(rnd.NextDouble() * Mathf.PI * 2.0),
                    col = col
                });
            }

            // 3. Frameless floating logo stage with two overlapping slots (A & B) for silky-smooth morph crossfades
            stageRT = UIKit.Rect("LogoStageFloat", host);
            stageRT.anchorMin = stageRT.anchorMax = new Vector2(0.5f, 0.56f);
            stageRT.sizeDelta = new Vector2(740f, 740f);

            slotART = UIKit.Rect("LogoSlotA", stageRT);
            UIKit.Fill(slotART);
            slotAImg = slotART.gameObject.AddComponent<RawImage>();
            slotAImg.raycastTarget = false;

            slotBRT = UIKit.Rect("LogoSlotB", stageRT);
            UIKit.Fill(slotBRT);
            slotBImg = slotBRT.gameObject.AddComponent<RawImage>();
            slotBImg.raycastTarget = false;

            if (logos.Count > 0)
            {
                slotAImg.texture = logos[0];
                slotAImg.color = Color.white;
                slotBImg.texture = logos.Count > 1 ? logos[1] : logos[0];
                slotBImg.color = new Color(1f, 1f, 1f, 0f);
            }
            else
            {
                slotAImg.enabled = slotBImg.enabled = false;
            }
        }

        void OnDestroy()
        {
            foreach (var t in runtimeTextures) if (t) Destroy(t);
            runtimeTextures.Clear();
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            bounceVel = 2.4f;
            ProcAudio.Play(Sfx.Boing, 0.36f, 0.12f);
            if (logos.Count > 1 && morphT < 0f)
                BeginMorph();
        }

        void BeginMorph()
        {
            if (logos.Count < 2) return;
            nextIdx = (currentIdx + 1) % logos.Count;
            morphT = 0f;
            var incoming = slotAIsCurrent ? slotBImg : slotAImg;
            incoming.texture = logos[nextIdx];
            incoming.color = new Color(1f, 1f, 1f, 0f);
            var inRT = slotAIsCurrent ? slotBRT : slotART;
            inRT.SetAsLastSibling();
        }

        void Update()
        {
            float t = Time.unscaledTime;
            float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);

            // Mouse parallax
            Vector2 targetPar = Vector2.zero;
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (mouse != null && Screen.width > 0 && Screen.height > 0)
            {
                Vector2 mp = mouse.position.ReadValue();
                float nx = Mathf.Clamp((mp.x / Screen.width) * 2f - 1f, -1f, 1f);
                float ny = Mathf.Clamp((mp.y / Screen.height) * 2f - 1f, -1f, 1f);
                targetPar = new Vector2(nx * 20f, ny * 14f);
            }
            parallaxOffset = Vector2.Lerp(parallaxOffset, targetPar, dt * 5f);

            // Elastic spring bounce
            float springForce = -110f * bounceScale - 11f * bounceVel;
            bounceVel += springForce * dt;
            bounceScale += bounceVel * dt;

            // Smooth morph timer between logos
            float morphGlowBoost = 0f;
            if (logos.Count > 1)
            {
                if (morphT < 0f)
                {
                    holdTimer -= dt;
                    if (holdTimer <= 0f) BeginMorph();
                }
                else
                {
                    morphT += dt / MorphDuration;
                    float p = Mathf.Clamp01(morphT);
                    // Smoothstep ease for liquid dissolve
                    float e = p * p * (3f - 2f * p);
                    morphGlowBoost = Mathf.Sin(p * Mathf.PI);

                    var outImg = slotAIsCurrent ? slotAImg : slotBImg;
                    var inImg = slotAIsCurrent ? slotBImg : slotAImg;
                    var outRT = slotAIsCurrent ? slotART : slotBRT;
                    var inRT = slotAIsCurrent ? slotBRT : slotART;

                    outImg.color = new Color(1f, 1f, 1f, 1f - e);
                    inImg.color = new Color(1f, 1f, 1f, e);
                    outRT.localScale = Vector3.one * Mathf.Lerp(1f, 1.075f, e);
                    inRT.localScale = Vector3.one * Mathf.Lerp(0.925f, 1f, e);
                    outRT.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(0f, -3.5f, e));
                    inRT.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(3.5f, 0f, e));

                    if (p >= 1f)
                    {
                        currentIdx = nextIdx;
                        nextIdx = -1;
                        slotAIsCurrent = !slotAIsCurrent;
                        morphT = -1f;
                        holdTimer = HoldDuration;
                        outRT.localScale = inRT.localScale = Vector3.one;
                        outRT.localRotation = inRT.localRotation = Quaternion.identity;
                        outImg.color = new Color(1f, 1f, 1f, 0f);
                        inImg.color = Color.white;
                    }
                }
            }

            // Overall floating & breathing of the logo stage
            if (stageRT)
            {
                float bob = Mathf.Sin(t * 1.85f) * 10f;
                float sway = Mathf.Sin(t * 1.1f) * 1.8f;
                float breath = 1f + Mathf.Sin(t * 2.2f) * 0.018f + bounceScale * 0.08f;
                stageRT.anchoredPosition = new Vector2(parallaxOffset.x, bob + parallaxOffset.y);
                stageRT.localRotation = Quaternion.Euler(0f, 0f, sway - parallaxOffset.x * 0.09f);
                stageRT.localScale = Vector3.one * breath;
            }

            // Dual pulsing aura glows (flares subtly during logo morph!)
            if (glowCyanRT && glowCyanImg)
            {
                float p = 0.24f + 0.12f * Mathf.Sin(t * 1.8f) + morphGlowBoost * 0.22f;
                glowCyanImg.color = new Color(0.06f, 0.84f, 1f, p);
                glowCyanRT.anchoredPosition = new Vector2(-parallaxOffset.x * 0.7f + Mathf.Cos(t * 0.9f) * 26f, -parallaxOffset.y * 0.7f + Mathf.Sin(t * 0.7f) * 18f);
                glowCyanRT.localScale = Vector3.one * (1f + 0.08f * Mathf.Sin(t * 1.5f) + morphGlowBoost * 0.16f);
            }
            if (glowCoralRT && glowCoralImg)
            {
                float p = 0.21f + 0.12f * Mathf.Cos(t * 2.1f) + morphGlowBoost * 0.2f;
                glowCoralImg.color = new Color(1f, 0.36f, 0.16f, p);
                glowCoralRT.anchoredPosition = new Vector2(-parallaxOffset.x * 0.55f - Mathf.Cos(t * 0.8f) * 24f, -parallaxOffset.y * 0.55f + Mathf.Cos(t * 0.95f) * 20f);
                glowCoralRT.localScale = Vector3.one * (1f + 0.08f * Mathf.Cos(t * 1.7f) + morphGlowBoost * 0.14f);
            }

            // Floating rising sparks
            for (int i = 0; i < sparks.Count; i++)
            {
                var s = sparks[i];
                s.y += (s.speed + morphGlowBoost * 45f) * dt;
                if (s.y > 400f) s.y = -400f;
                float sx = s.x + Mathf.Sin(t * 1.6f + s.phase) * s.drift - parallaxOffset.x * 0.45f;
                float sy = s.y - parallaxOffset.y * 0.45f;
                s.rt.anchoredPosition = new Vector2(sx, sy);
                float edgeFade = Mathf.Clamp01(1f - Mathf.Abs(s.y) / 400f);
                float twinkle = 0.45f + 0.55f * Mathf.Sin(t * 3.4f + s.phase);
                var c = s.col;
                c.a = edgeFade * twinkle * (0.72f + morphGlowBoost * 0.28f);
                s.img.color = c;
                s.rt.localScale = Vector3.one * (0.7f + 0.4f * twinkle + morphGlowBoost * 0.25f);
            }
        }

        /// <summary>
        /// Converts the uniform dark navy backdrop around the emblem into smooth transparent alpha
        /// (radial feather + corner background chroma-fade) so the logo floats completely frameless with zero box edges.
        /// </summary>
        static Texture2D MakeFramelessTexture(Texture2D src)
        {
            if (!src || !src.isReadable) return src;
            int w = src.width, h = src.height;
            var pixels = src.GetPixels32();

            // Sample the background color from the four corners
            Color c0 = pixels[0], c1 = pixels[w - 1], c2 = pixels[(h - 1) * w], c3 = pixels[h * w - 1];
            Color bg = (c0 + c1 + c2 + c3) * 0.25f;

            var outPx = new Color32[pixels.Length];
            for (int y = 0; y < h; y++)
            {
                float ny = (y + 0.5f) / h * 2f - 1f;
                for (int x = 0; x < w; x++)
                {
                    float nx = (x + 0.5f) / w * 2f - 1f;
                    int idx = y * w + x;
                    Color32 p = pixels[idx];

                    // Color distance from corner dark navy background
                    float dr = p.r / 255f - bg.r;
                    float dg = p.g / 255f - bg.g;
                    float db = p.b / 255f - bg.b;
                    float dist = Mathf.Sqrt(dr * dr + dg * dg + db * db);

                    // Soft chroma-fade for the uniform background (keeps dark ink outlines inside the emblem!)
                    float rad = Mathf.Sqrt(nx * nx + ny * ny);
                    float chromaA = Smooth01(0.035f, 0.145f, dist);
                    // Preserve interior dark ink lines inside the central core while fading outer dark navy cleanly
                    float coreKeep = 1f - Smooth01(0.42f, 0.68f, rad);
                    float radialEdge = 1f - Smooth01(0.76f, 0.98f, rad);
                    float alpha = Mathf.Max(chromaA, coreKeep) * radialEdge;

                    outPx[idx] = new Color32(p.r, p.g, p.b, (byte)(Mathf.Clamp01(alpha) * 255f));
                }
            }

            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            tex.SetPixels32(outPx);
            tex.Apply();
            return tex;
        }

        static float Smooth01(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / Mathf.Max(0.0001f, edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        static void EnsureTextures()
        {
            if (radialGlowTex) return;
            const int N = 128;
            radialGlowTex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = (x + 0.5f) / N * 2f - 1f, dy = (y + 0.5f) / N * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - d);
                    a = a * a * a;
                    px[y * N + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            radialGlowTex.SetPixels32(px);
            radialGlowTex.Apply();
        }
    }
}
