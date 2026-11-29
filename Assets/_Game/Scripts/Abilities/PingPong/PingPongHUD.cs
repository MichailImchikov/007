using UnityEngine;
using UnityEngine.UI;

namespace FPS
{
    /// <summary>
    /// Court of the local player's ping-pong game, drawn as a full-screen overlay: a neon square court with your
    /// paddle at the bottom and the opponent's at the top (the opponent's machine sees it turned around), the ball
    /// with a speed-colored trail, sparks on hits, a 3-2-1 countdown, the return count and a speed meter, and on the
    /// decisive miss a flash, a shake and the big result. Also maps the mouse onto the court for
    /// <see cref="PingPong"/>'s mouse control. Opened by <see cref="PingPong"/>.
    /// </summary>
    [DefaultExecutionOrder(130)]
    public class PingPongHUD : MonoBehaviour
    {
        public static PingPongHUD Instance { get; private set; }

        const float CourtPx = 600f, Half = CourtPx * 0.5f;
        const int TrailN = 14, SparkN = 32, HistN = 64;
        static readonly Color MeCol = new Color(0.3f, 1f, 0.55f);
        static readonly Color ThemCol = new Color(1f, 0.38f, 0.3f);
        static readonly Color Gold = new Color(1f, 0.85f, 0.35f);

        Font font;
        Sprite white, disc, glow;
        CanvasGroup group;
        RectTransform frame, inner, myPad, theirPad, ballRt, ballGlowRt, speedFill;
        Image myPadImg, theirPadImg, myGlow, theirGlow, ballImg, ballGlow, flash, speedImg;
        readonly RectTransform[] trail = new RectTransform[TrailN];
        readonly Image[] trailImg = new Image[TrailN];
        readonly RectTransform[] spark = new RectTransform[SparkN];
        readonly Image[] sparkImg = new Image[SparkN];
        readonly Vector2[] sparkVel = new Vector2[SparkN];
        readonly float[] sparkLife = new float[SparkN];
        readonly Vector2[] histPos = new Vector2[HistN];
        readonly float[] histT = new float[HistN];
        int histHead, histCount, sparkNext;
        Text title, themName, meName, big, sub, stats, hint;
        AudioSource pockSrc, uiSrc;

        PingPong game;
        int mySide;
        bool flip;
        float show, openT, shake, flashA, myPop, theirPop, bigPop, goT;
        int lastCount;
        Color flashCol = Color.white;

        public static PingPongHUD Ensure()
        {
            if (Instance) return Instance;
            Instance = new GameObject("PingPongHUD").AddComponent<PingPongHUD>();
            return Instance;
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        void Awake()
        {
            Instance = this;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 36;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            var tex = Texture2D.whiteTexture;
            white = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
            disc = MakeDisc(64, false);
            glow = MakeDisc(64, true);
            pockSrc = gameObject.AddComponent<AudioSource>();
            uiSrc = gameObject.AddComponent<AudioSource>();
            foreach (var s in new[] { pockSrc, uiSrc }) { s.playOnAwake = false; s.spatialBlend = 0f; }
            PingPongSound.Ensure();
            Build();
        }

        static Sprite MakeDisc(int n, bool soft)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = soft ? Mathf.Pow(Mathf.Clamp01(1f - r), 2f) : Mathf.Clamp01((1f - r) * n * 0.5f);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            t.SetPixels32(px);
            t.Apply();
            return Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
        }

        RectTransform Rect(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        Image Img(RectTransform rt, Color c, Sprite s = null)
        {
            var i = rt.gameObject.AddComponent<Image>();
            i.sprite = s ? s : white; i.color = c; i.raycastTarget = false;
            return i;
        }

        Text Txt(RectTransform rt, int size, Color c, FontStyle style = FontStyle.Bold, TextAnchor a = TextAnchor.MiddleCenter)
        {
            var t = rt.gameObject.AddComponent<Text>();
            t.font = font; t.fontSize = size; t.color = c; t.fontStyle = style; t.alignment = a;
            t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            var sh = rt.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0f, 0f, 0f, 0.75f);
            sh.effectDistance = new Vector2(2f, -2f);
            return t;
        }

        static readonly Vector2 C = new Vector2(0.5f, 0.5f);

        void Build()
        {
            var root = Rect("Root", transform, C, Vector2.zero, Vector2.zero);
            root.anchorMin = Vector2.zero; root.anchorMax = Vector2.one;
            group = root.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;
            var dimRt = Rect("Dim", root, C, Vector2.zero, Vector2.zero);
            dimRt.anchorMin = Vector2.zero; dimRt.anchorMax = Vector2.one;
            Img(dimRt, new Color(0f, 0.02f, 0.04f, 0.55f));

            title = Txt(Rect("Title", root, C, new Vector2(0f, 400f), new Vector2(800f, 50f)), 44, MeCol);
            title.text = "ПИНГ-ПОНГ";
            themName = Txt(Rect("Them", root, C, new Vector2(0f, 345f), new Vector2(600f, 32f)), 26, ThemCol);
            meName = Txt(Rect("Me", root, C, new Vector2(0f, -345f), new Vector2(600f, 32f)), 26, MeCol);
            meName.text = "ВЫ";
            stats = Txt(Rect("Stats", root, C, new Vector2(0f, -385f), new Vector2(800f, 30f)), 22, new Color(1f, 1f, 1f, 0.85f), FontStyle.Normal);
            hint = Txt(Rect("Hint", root, C, new Vector2(0f, -420f), new Vector2(1200f, 26f)), 18, new Color(1f, 1f, 1f, 0.6f), FontStyle.Normal);
            hint.text = "A / D  или  ← / →  — ракетка   ·   мышь тоже работает   ·   пропустил мяч — взорвался";

            // speed meter to the right of the court
            Txt(Rect("SpeedLbl", root, C, new Vector2(Half + 60f, Half + 18f), new Vector2(160f, 24f)), 16, new Color(1f, 1f, 1f, 0.7f)).text = "СКОРОСТЬ";
            var sb = Rect("SpeedBar", root, C, new Vector2(Half + 60f, 0f), new Vector2(14f, CourtPx));
            Img(sb, new Color(1f, 1f, 1f, 0.1f));
            speedFill = Rect("Fill", sb, new Vector2(0.5f, 0f), Vector2.zero, new Vector2(14f, 0f));
            speedFill.pivot = new Vector2(0.5f, 0f);
            speedImg = Img(speedFill, MeCol);

            // the court: a fixed frame (mouse mapping) and the shaking, clipped inside
            frame = Rect("Court", root, C, Vector2.zero, new Vector2(CourtPx, CourtPx));
            Img(Rect("Glow", frame, C, Vector2.zero, new Vector2(CourtPx + 120f, CourtPx + 120f)), new Color(MeCol.r, MeCol.g, MeCol.b, 0.12f), glow);
            inner = Rect("Inner", frame, C, Vector2.zero, new Vector2(CourtPx, CourtPx));
            inner.gameObject.AddComponent<RectMask2D>();
            Img(inner, new Color(0.02f, 0.04f, 0.06f, 0.95f));
            for (int i = 1; i < 8; i++)
            {
                float p = -Half + i * CourtPx / 8f;
                Img(Rect("GV", inner, C, new Vector2(p, 0f), new Vector2(1f, CourtPx)), new Color(1f, 1f, 1f, 0.035f));
                Img(Rect("GH", inner, C, new Vector2(0f, p), new Vector2(CourtPx, 1f)), new Color(1f, 1f, 1f, 0.035f));
            }
            Img(Rect("MyZone", inner, C, new Vector2(0f, -Half + 40f), new Vector2(CourtPx, 80f)), new Color(MeCol.r, MeCol.g, MeCol.b, 0.06f));
            Img(Rect("TheirZone", inner, C, new Vector2(0f, Half - 40f), new Vector2(CourtPx, 80f)), new Color(ThemCol.r, ThemCol.g, ThemCol.b, 0.06f));
            for (int i = 0; i < 20; i++)
                Img(Rect("Net", inner, C, new Vector2(-Half + 15f + i * 30f, 0f), new Vector2(16f, 4f)), new Color(1f, 1f, 1f, 0.22f));

            for (int i = TrailN - 1; i >= 0; i--)
            {
                trail[i] = Rect("Trail", inner, C, Vector2.zero, Vector2.one * 20f);
                trailImg[i] = Img(trail[i], Color.clear, disc);
            }
            float pw = PingPong.PadHalfW * 2f * Half, pt = Mathf.Max(12f, PingPong.PadHalfT * 2f * Half);
            myGlow = Img(Rect("MyGlow", inner, C, Vector2.zero, new Vector2(pw + 90f, 70f)), new Color(MeCol.r, MeCol.g, MeCol.b, 0.35f), glow);
            theirGlow = Img(Rect("TheirGlow", inner, C, Vector2.zero, new Vector2(pw + 90f, 70f)), new Color(ThemCol.r, ThemCol.g, ThemCol.b, 0.35f), glow);
            myPad = Rect("MyPad", inner, C, Vector2.zero, new Vector2(pw, pt));
            myPadImg = Img(myPad, MeCol);
            theirPad = Rect("TheirPad", inner, C, Vector2.zero, new Vector2(pw, pt));
            theirPadImg = Img(theirPad, ThemCol);
            ballGlowRt = Rect("BallGlow", inner, C, Vector2.zero, Vector2.one * 80f);
            ballGlow = Img(ballGlowRt, new Color(1f, 1f, 1f, 0.35f), glow);
            ballRt = Rect("Ball", inner, C, Vector2.zero, Vector2.one * (PingPong.BallR * 2f * Half + 2f));
            ballImg = Img(ballRt, Color.white, disc);
            for (int i = 0; i < SparkN; i++)
            {
                spark[i] = Rect("Spark", inner, C, Vector2.zero, Vector2.one * 6f);
                sparkImg[i] = Img(spark[i], Color.clear);
            }
            // walls
            Img(Rect("WallL", frame, C, new Vector2(-Half, 0f), new Vector2(4f, CourtPx + 4f)), new Color(0.8f, 0.95f, 1f, 0.6f));
            Img(Rect("WallR", frame, C, new Vector2(Half, 0f), new Vector2(4f, CourtPx + 4f)), new Color(0.8f, 0.95f, 1f, 0.6f));
            Img(Rect("EndMe", frame, C, new Vector2(0f, -Half), new Vector2(CourtPx + 4f, 4f)), new Color(MeCol.r, MeCol.g, MeCol.b, 0.8f));
            Img(Rect("EndThem", frame, C, new Vector2(0f, Half), new Vector2(CourtPx + 4f, 4f)), new Color(ThemCol.r, ThemCol.g, ThemCol.b, 0.8f));

            big = Txt(Rect("Big", frame, C, new Vector2(0f, 30f), new Vector2(600f, 120f)), 96, Color.white);
            sub = Txt(Rect("Sub", frame, C, new Vector2(0f, -45f), new Vector2(700f, 34f)), 24, new Color(1f, 1f, 1f, 0.85f));

            var fl = Rect("Flash", root, C, Vector2.zero, Vector2.zero);
            fl.anchorMin = Vector2.zero; fl.anchorMax = Vector2.one;
            flash = Img(fl, Color.clear);
        }

        // ------------------------------------------------------------------ game binding

        public void Open(PingPong g)
        {
            if (game) Unbind();
            game = g;
            openT = 0f;
            lastCount = -1;
            goT = 0f;
            histCount = 0;
            flashA = 0f; shake = 0f;
            for (int i = 0; i < SparkN; i++) sparkLife[i] = 0f;
            var me = PlayerHealth.Local ? PlayerHealth.Local.GetComponent<Combatant>() : null;
            var s = g.SideOf(me);
            mySide = s != null ? s.index : 0;
            flip = mySide == 1;
            g.PaddleHit += OnHit;
            g.WallHit += OnWall;
            g.Missed += OnMiss;
            g.Served += OnServe;
            UI(PingPongSound.Go, 0.4f);
        }

        void Unbind()
        {
            if (!game) return;
            game.PaddleHit -= OnHit; game.WallHit -= OnWall; game.Missed -= OnMiss; game.Served -= OnServe;
        }

        public void Closed(PingPong g)
        {
            if (game != g) return;
            Unbind();
            game = null;
        }

        /// <summary>Screen point → court x (for the mouse), seen from the local player's end. False when no court is shown.</summary>
        public bool ScreenToCourtX(Vector2 screen, out float x)
        {
            x = 0f;
            if (!game || !frame) return false;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(frame, screen, null, out var local)) return false;
            x = Mathf.Clamp(local.x / Half, -1f, 1f) * (flip ? -1f : 1f);
            return true;
        }

        Vector2 ToUI(Vector2 c) => (flip ? -c : c) * Half;

        void UI(AudioClip c, float vol) { if (c) uiSrc.PlayOneShot(c, vol * ProcAudio.MasterVolume); }

        void Sparks(Vector2 uiPos, Color c, int n, float spd, Vector2 dir)
        {
            for (int k = 0; k < n; k++)
            {
                int i = sparkNext = (sparkNext + 1) % SparkN;
                spark[i].anchoredPosition = uiPos;
                Vector2 v = (dir + Random.insideUnitCircle * 0.9f).normalized * spd * Random.Range(0.4f, 1f);
                sparkVel[i] = v;
                sparkLife[i] = Random.Range(0.25f, 0.45f);
                sparkImg[i].color = c;
            }
        }

        void OnHit(int side, Vector2 p)
        {
            bool mine = side == mySide;
            if (mine) myPop = 1f; else theirPop = 1f;
            Vector2 up = (mine ? Vector2.up : Vector2.down);
            Sparks(ToUI(p), mine ? MeCol : ThemCol, 10, 520f, up);
            pockSrc.pitch = Mathf.Min(1.7f, 0.85f + 0.12f * game.SpeedMul);
            pockSrc.PlayOneShot(PingPongSound.Pock, 0.9f * ProcAudio.MasterVolume);
            if (game.SpeedMul > 2.2f) shake = Mathf.Max(shake, 0.15f);
        }

        void OnWall(Vector2 p)
        {
            Vector2 ui = ToUI(p);
            Sparks(ui, new Color(0.85f, 0.95f, 1f), 4, 300f, new Vector2(-Mathf.Sign(ui.x), 0f));
            UI(PingPongSound.Wall, 0.55f);
        }

        void OnServe()
        {
            goT = 0.8f;
            bigPop = 1f;
            histCount = 0;
            UI(PingPongSound.Go, 0.6f);
        }

        void OnMiss(int loser)
        {
            bool iLost = loser == mySide;
            flashCol = iLost ? new Color(1f, 0.15f, 0.1f) : Gold;
            flashA = 0.6f;
            shake = 1f;
            bigPop = 1f;
            UI(PingPongSound.Miss, 0.8f);
            ProcAudio.Play(iLost ? Sfx.ErrorTone : Sfx.AbilityReady, 0.7f, 0f);
            if (PlayerHealth.Local && PlayerHealth.Local.playerCam) PlayerHealth.Local.playerCam.Shake(iLost ? 0.6f : 0.3f);
        }

        // ------------------------------------------------------------------ draw

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            show = Mathf.MoveTowards(show, game ? 1f : 0f, dt * (game ? 5f : 3f));
            group.alpha = show;
            flashA = Mathf.MoveTowards(flashA, 0f, dt * 1.2f);
            flash.color = new Color(flashCol.r, flashCol.g, flashCol.b, flashA);
            UpdateSparks(dt);
            if (!game) return;
            if (!PauseMenu.IsOpen) Cursor.visible = false;

            openT += dt;
            frame.localScale = Vector3.one * Mathf.Lerp(0.85f, 1f, Anim.Smooth(openT / 0.25f));
            shake = Mathf.MoveTowards(shake, 0f, dt * 1.8f);
            float sh = shake * shake * 22f;
            inner.anchoredPosition = new Vector2(Mathf.PerlinNoise(Time.unscaledTime * 30f, 0.3f) - 0.5f, Mathf.PerlinNoise(0.7f, Time.unscaledTime * 30f) - 0.5f) * 2f * sh;

            var mine = game.SideAt(mySide);
            var them = game.Other(mine);
            themName.text = them.c ? them.c.displayName : "Соперник";

            // paddles
            myPop = Mathf.MoveTowards(myPop, 0f, dt * 5f);
            theirPop = Mathf.MoveTowards(theirPop, 0f, dt * 5f);
            myPad.anchoredPosition = ToUI(new Vector2(game.PadView(mine.index), mine.index == 0 ? -PingPong.PadY : PingPong.PadY));
            theirPad.anchoredPosition = ToUI(new Vector2(game.PadView(them.index), them.index == 0 ? -PingPong.PadY : PingPong.PadY));
            myPad.localScale = new Vector3(1f + 0.12f * myPop, 1f + 0.8f * myPop, 1f);
            theirPad.localScale = new Vector3(1f + 0.12f * theirPop, 1f + 0.8f * theirPop, 1f);
            myGlow.rectTransform.anchoredPosition = myPad.anchoredPosition;
            theirGlow.rectTransform.anchoredPosition = theirPad.anchoredPosition;
            myGlow.color = new Color(MeCol.r, MeCol.g, MeCol.b, 0.3f + 0.5f * myPop);
            theirGlow.color = new Color(ThemCol.r, ThemCol.g, ThemCol.b, 0.3f + 0.5f * theirPop);
            myPadImg.color = Color.Lerp(MeCol, Color.white, myPop * 0.7f);
            theirPadImg.color = Color.Lerp(ThemCol, Color.white, theirPop * 0.7f);

            // ball + trail
            float sp = Mathf.InverseLerp(1f, PingPong.MaxSpeedMul, game.SpeedMul);
            Color bc = sp < 0.5f ? Color.Lerp(Color.white, new Color(1f, 0.92f, 0.35f), sp * 2f) : Color.Lerp(new Color(1f, 0.92f, 0.35f), new Color(1f, 0.35f, 0.18f), sp * 2f - 1f);
            Vector2 bp = ToUI(game.BallView);
            ballRt.anchoredPosition = bp;
            ballImg.color = bc;
            ballGlowRt.anchoredPosition = bp;
            ballGlowRt.sizeDelta = Vector2.one * (70f + 50f * sp);
            ballGlow.color = new Color(bc.r, bc.g, bc.b, 0.3f + 0.25f * sp);
            UpdateTrail(bp, bc);

            // speed meter & stats
            float sk = Mathf.Clamp01((game.SpeedMul - 1f) / (PingPong.MaxSpeedMul - 1f));
            speedFill.sizeDelta = new Vector2(14f, CourtPx * sk);
            speedImg.color = bc;
            stats.text = $"Отбито: {game.Hits}        Скорость ×{game.SpeedMul:0.00}";

            UpdateCaptions(dt, mine, them);
        }

        void UpdateTrail(Vector2 bp, Color bc)
        {
            float now = Time.unscaledTime;
            bool on = game.Stage != PingPong.Phase.Countdown;
            if (!on) histCount = 0;
            else
            {
                histHead = (histHead + 1) % HistN;
                histPos[histHead] = bp;
                histT[histHead] = now;
                histCount = Mathf.Min(histCount + 1, HistN);
            }
            float size = PingPong.BallR * 2f * Half + 2f;
            for (int i = 0; i < TrailN; i++)
            {
                float age = (i + 1) * 0.016f;
                if (!Sample(now - age, out Vector2 p)) { trailImg[i].color = Color.clear; continue; }
                float k = 1f - (i + 1f) / (TrailN + 1f);
                trail[i].anchoredPosition = p;
                trail[i].sizeDelta = Vector2.one * size * (0.35f + 0.65f * k);
                trailImg[i].color = new Color(bc.r, bc.g, bc.b, 0.55f * k);
            }
        }

        /// <summary>Ball position (UI space) at a past moment, from the recorded history.</summary>
        bool Sample(float t, out Vector2 p)
        {
            p = Vector2.zero;
            if (histCount < 2) return false;
            int idx = histHead;
            for (int n = 0; n < histCount - 1; n++)
            {
                int prev = (idx - 1 + HistN) % HistN;
                if (histT[prev] <= t)
                {
                    float span = histT[idx] - histT[prev];
                    p = Vector2.Lerp(histPos[prev], histPos[idx], span > 1e-5f ? (t - histT[prev]) / span : 1f);
                    return true;
                }
                idx = prev;
            }
            return false;
        }

        void UpdateSparks(float dt)
        {
            for (int i = 0; i < SparkN; i++)
            {
                if (sparkLife[i] <= 0f) continue;
                sparkLife[i] -= dt;
                sparkVel[i] *= Mathf.Exp(-4f * dt);
                spark[i].anchoredPosition += sparkVel[i] * dt;
                var c = sparkImg[i].color;
                c.a = Mathf.Clamp01(sparkLife[i] / 0.3f);
                sparkImg[i].color = sparkLife[i] > 0f ? c : Color.clear;
            }
        }

        void UpdateCaptions(float dt, PingPong.Side mine, PingPong.Side them)
        {
            bigPop = Mathf.MoveTowards(bigPop, 0f, dt * 4f);
            switch (game.Stage)
            {
                case PingPong.Phase.Countdown:
                {
                    int n = Mathf.Clamp(Mathf.CeilToInt(game.CountdownLeft / (PingPong.CountdownTime / 3f)), 1, 3);
                    if (n != lastCount) { lastCount = n; bigPop = 1f; UI(PingPongSound.Beep, 0.55f); }
                    big.text = n.ToString();
                    big.color = Color.white;
                    sub.text = game.Server == mine ? "Вы подаёте" : "Подаёт " + (them.c ? them.c.displayName : "соперник");
                    sub.color = new Color(1f, 1f, 1f, 0.85f);
                    break;
                }
                case PingPong.Phase.Play:
                    goT = Mathf.MoveTowards(goT, 0f, dt);
                    big.text = goT > 0f ? "ПОДАЧА!" : "";
                    big.color = new Color(MeCol.r, MeCol.g, MeCol.b, Mathf.Clamp01(goT / 0.4f));
                    sub.text = "";
                    break;
                default:
                {
                    bool won = game.Winner == mine.index + 1;
                    big.text = won ? "ПОБЕДА!" : "ПОРАЖЕНИЕ";
                    big.color = won ? Gold : new Color(1f, 0.3f, 0.25f);
                    sub.text = won ? "Соперник пропустил мяч — и взлетает на воздух" : "Вы пропустили мяч…";
                    sub.color = big.color;
                    break;
                }
            }
            big.rectTransform.localScale = Vector3.one * (1f + 0.35f * bigPop);
        }
    }
}
