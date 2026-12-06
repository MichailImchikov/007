using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace FPS
{
    /// <summary>
    /// Player health bar, damage vignette and direction indicators, death screen;
    /// in Deathmatch also timer / score, kill feed, Tab scoreboard and end-of-match results.
    /// </summary>
    [DefaultExecutionOrder(110)]
    public class MatchHUD : MonoBehaviour
    {
        public static MatchHUD Instance { get; private set; }

        Canvas canvas;
        Font font;
        Image healthFill, healthBack, vignette, deathOverlay, protectImg;
        Text healthText, timerText, scoreText, deathTitle, deathSub, endTitle, endSub, boardText, boardTitle, boardKills, boardDeaths;
        RectTransform feedRoot, board, endPanel;
        CanvasGroup deathGroup, boardGroup, endGroup;
        float vignetteAlpha, healthShown = 1f, deathAlpha;

        class Indicator { public RectTransform rt; public Image img; public Vector3 src; public float life; }
        readonly List<Indicator> indicators = new List<Indicator>();
        class FeedLine { public Text text; public float born; }
        readonly List<FeedLine> feed = new List<FeedLine>();
        PlayerHealth hooked;
        MatchManager hookedMatch;

        public static MatchHUD Ensure()
        {
            if (Instance) return Instance;
            Instance = new GameObject("MatchHUD").AddComponent<MatchHUD>();
            return Instance;
        }

        void Awake()
        {
            Instance = this;
            font = UIKit.Head;
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 15;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            Build();
        }

        RectTransform Rect(string name, Transform parent, Vector2 aMin, Vector2 aMax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = aMin; rt.anchorMax = aMax; rt.pivot = pivot;
            rt.anchoredPosition = pos; rt.sizeDelta = size;
            return rt;
        }

        Image Img(RectTransform rt, Color c, Texture2D tex = null)
        {
            var i = rt.gameObject.AddComponent<Image>();
            i.color = c; i.raycastTarget = false;
            if (tex) i.sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
            return i;
        }

        Text Txt(RectTransform rt, int size, TextAnchor a, Color c, bool bold = false)
        {
            var t = rt.gameObject.AddComponent<Text>();
            t.font = font; t.fontSize = size; t.alignment = a; t.color = c; t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
            t.supportRichText = true;
            if (bold) t.fontStyle = FontStyle.Bold;
            var sh = rt.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0, 0, 0, 0.7f); sh.effectDistance = new Vector2(2, -2);
            return t;
        }

        static Texture2D VignetteTex()
        {
            const int N = 128;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = (x + 0.5f) / N * 2f - 1f, dy = (y + 0.5f) / N * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx * 0.8f + dy * dy * 0.8f);
                    float a = Mathf.Clamp01((r - 0.45f) / 0.6f);
                    px[y * N + x] = new Color32(255, 255, 255, (byte)(a * a * 255));
                }
            t.SetPixels32(px); t.Apply();
            return t;
        }

        static Texture2D ArrowTex()
        {
            const int W = 64, H = 32;
            var t = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float u = (x + 0.5f) / W * 2f - 1f, v = (y + 0.5f) / H;
                    float edge = 1f - Mathf.Abs(u);            // arc-like wedge
                    float a = Mathf.Clamp01((edge * 0.9f - (1f - v)) * 4f) * Mathf.Clamp01(v * 3f);
                    px[y * W + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            t.SetPixels32(px); t.Apply();
            return t;
        }

        void Build()
        {
            var full = Vector2.zero; var one = Vector2.one; var c = new Vector2(0.5f, 0.5f);
            vignette = Img(Rect("DamageVignette", transform, full, one, c, Vector2.zero, Vector2.zero), new Color(0.8f, 0.05f, 0.02f, 0f), VignetteTex());

            // bottom-left horizontal vitals strip (paired symmetrically with bottom-right weapon dock)
            var hpCard = Rect("HealthCard", transform, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(28f, 24f), new Vector2(360f, 76f));
            var hpCardImg = Img(hpCard, new Color(0.032f, 0.046f, 0.068f, 0.84f));
            hpCardImg.sprite = UIKit.Rounded(12); hpCardImg.type = Image.Type.Sliced;
            UIKit.FrameBorder(hpCard, 12, new Color(0.06f, 0.84f, 1f, 0.24f));
            var hpAccent = UIKit.Solid(hpCard, "LeftBar", UIKit.Accent).rectTransform;
            hpAccent.anchorMin = new Vector2(0f, 0.18f); hpAccent.anchorMax = new Vector2(0f, 0.82f); hpAccent.pivot = new Vector2(0f, 0.5f);
            hpAccent.sizeDelta = new Vector2(4f, 0f); hpAccent.anchoredPosition = new Vector2(2f, 0f);

            healthText = Txt(Rect("HP", hpCard, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(18f, 2f), new Vector2(96f, 52f)), 42, TextAnchor.MiddleLeft, Color.white, true);
            var hpLbl = Txt(Rect("HPLbl", hpCard, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(118f, -12f), new Vector2(120f, 22f)), 14, TextAnchor.UpperLeft, UIKit.Accent, true);
            hpLbl.text = "ЗДОРОВЬЕ";
            var hp = Rect("Health", hpCard, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(52f, 18f), new Vector2(-136f, 16f));
            healthBack = Img(hp, new Color(1f, 1f, 1f, 0.12f));
            healthBack.sprite = UIKit.Rounded(5); healthBack.type = Image.Type.Sliced;
            var fill = Rect("Fill", hp, Vector2.zero, new Vector2(1f, 1f), new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);
            fill.offsetMin = new Vector2(2f, 2f); fill.offsetMax = new Vector2(-2f, -2f);
            healthFill = Img(fill, new Color(0.18f, 0.92f, 0.72f, 0.96f));
            healthFill.sprite = UIKit.Rounded(4); healthFill.type = Image.Type.Sliced;
            protectImg = Img(Rect("Protect", hpCard, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f), new Vector2(0f, 6f), new Vector2(110f, 18f)), new Color(0.3f, 0.85f, 1f, 0f));

            // match info pill (top-center)
            var topBar = Rect("TopMatchBar", transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -10f), new Vector2(540f, 78f));
            var topImg = Img(topBar, new Color(0.045f, 0.058f, 0.078f, 0.74f));
            topImg.sprite = UIKit.Rounded(12); topImg.type = Image.Type.Sliced;
            UIKit.FrameBorder(topBar, 12, new Color(0.88f, 0.94f, 1f, 0.13f));
            var topAcc = UIKit.Solid(topBar, "TopAccent", UIKit.Accent).rectTransform;
            topAcc.anchorMin = new Vector2(0.25f, 1f); topAcc.anchorMax = new Vector2(0.75f, 1f); topAcc.pivot = new Vector2(0.5f, 1f);
            topAcc.sizeDelta = new Vector2(0f, 2f); topAcc.anchoredPosition = Vector2.zero;
            timerText = Txt(Rect("Timer", topBar, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -6f), new Vector2(300f, 44f)), 36, TextAnchor.UpperCenter, Color.white, true);
            scoreText = Txt(Rect("Score", topBar, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 8f), new Vector2(510f, 26f)), 18, TextAnchor.LowerCenter, new Color(0.9f, 0.94f, 0.98f, 0.85f));
            feedRoot = Rect("KillFeed", transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-36f, -80f), new Vector2(600f, 300f));

            // death screen
            var death = Rect("Death", transform, full, one, c, Vector2.zero, Vector2.zero);
            deathGroup = death.gameObject.AddComponent<CanvasGroup>(); deathGroup.alpha = 0f; deathGroup.blocksRaycasts = false;
            deathOverlay = Img(death, new Color(0.12f, 0.01f, 0.015f, 0.52f));
            deathTitle = Txt(Rect("Title", death, c, c, c, new Vector2(0f, 80f), new Vector2(900f, 90f)), 72, TextAnchor.MiddleCenter, new Color(1f, 0.34f, 0.28f), true);
            deathTitle.text = "ВЫ УБИТЫ";
            deathSub = Txt(Rect("Sub", death, c, c, c, new Vector2(0f, 10f), new Vector2(900f, 60f)), 28, TextAnchor.MiddleCenter, Color.white);

            // scoreboard (rounded obsidian glass)
            board = Rect("Scoreboard", transform, c, c, c, Vector2.zero, new Vector2(780f, 620f));
            boardGroup = board.gameObject.AddComponent<CanvasGroup>(); boardGroup.alpha = 0f; boardGroup.blocksRaycasts = false;
            var boardImg = Img(board, UIKit.PanelC);
            boardImg.sprite = UIKit.Rounded(16); boardImg.type = Image.Type.Sliced;
            UIKit.FrameBorder(board, 16, new Color(0.88f, 0.94f, 1f, 0.16f));
            var bTop = UIKit.Solid(board, "TopLine", UIKit.Accent).rectTransform;
            bTop.anchorMin = new Vector2(0f, 1f); bTop.anchorMax = new Vector2(1f, 1f); bTop.pivot = new Vector2(0.5f, 1f);
            bTop.sizeDelta = new Vector2(-36f, 3f); bTop.anchoredPosition = Vector2.zero;
            boardTitle = Txt(Rect("Title", board, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -22f), new Vector2(720f, 50f)), 32, TextAnchor.UpperCenter, Color.white, true);
            boardText = Txt(Rect("Names", board, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(50f, -92f), new Vector2(400f, 510f)), 24, TextAnchor.UpperLeft, Color.white);
            boardKills = Txt(Rect("Kills", board, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0.5f, 1f), new Vector2(530f, -92f), new Vector2(140f, 510f)), 24, TextAnchor.UpperCenter, Color.white);
            boardDeaths = Txt(Rect("Deaths", board, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0.5f, 1f), new Vector2(665f, -92f), new Vector2(140f, 510f)), 24, TextAnchor.UpperCenter, Color.white);
            boardText.lineSpacing = boardKills.lineSpacing = boardDeaths.lineSpacing = 1.25f;

            // end of match
            endPanel = Rect("End", transform, full, one, c, Vector2.zero, Vector2.zero);
            endGroup = endPanel.gameObject.AddComponent<CanvasGroup>(); endGroup.alpha = 0f; endGroup.blocksRaycasts = false;
            Img(endPanel, new Color(0f, 0f, 0f, 0.55f));
            endTitle = Txt(Rect("Title", endPanel, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -70f), new Vector2(1000f, 90f)), 70, TextAnchor.UpperCenter, new Color(1f, 0.85f, 0.3f), true);
            endSub = Txt(Rect("Sub", endPanel, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 60f), new Vector2(1000f, 40f)), 26, TextAnchor.LowerCenter, new Color(1f, 1f, 1f, 0.8f));

            for (int i = 0; i < 6; i++)
            {
                var rt = Rect("DamageArrow", transform, c, c, new Vector2(0.5f, 0f), Vector2.zero, new Vector2(150f, 60f));
                var img = Img(rt, new Color(1f, 0.15f, 0.1f, 0f), ArrowTex());
                indicators.Add(new Indicator { rt = rt, img = img, life = 0f });
            }
        }

        void Hook()
        {
            var ph = PlayerHealth.Local;
            if (ph && ph != hooked) { hooked = ph; ph.Damaged += OnDamaged; }
            var mm = MatchManager.Instance;
            if (mm && mm != hookedMatch) { hookedMatch = mm; mm.Killed += OnKill; }
        }

        void OnDestroy()
        {
            if (hooked) hooked.Damaged -= OnDamaged;
            if (hookedMatch) hookedMatch.Killed -= OnKill;
        }

        void OnDamaged(Vector3 src, float amount)
        {
            vignetteAlpha = Mathf.Min(0.85f, vignetteAlpha + 0.25f + amount / 100f);
            Indicator free = indicators.OrderBy(i => i.life).First();
            free.src = src;
            free.life = 1.4f;
        }

        /// <summary>A plain line in the kill feed (players joining / leaving a network match).</summary>
        public void Notice(string text)
        {
            if (!feedRoot) return;
            AddFeedLine("<color=#9fd3ff>" + text + "</color>", false);
        }

        void OnKill(KillEvent e)
        {
            string Col(Combatant c)
            {
                if (!c) return "?";
                if (c.isPlayer) return "<color=#ffd84a>" + c.displayName + "</color>";
                // team game: allies blue, enemies red
                var rel = Teams.RelationColor(c);
                if (rel.HasValue) return "<color=#" + ColorUtility.ToHtmlStringRGB(rel.Value) + ">" + c.displayName + "</color>";
                return c.human ? "<color=#9fd3ff>" + c.displayName + "</color>" : c.displayName;
            }
            string line;
            if (!e.killer && e.weapon == DiscoClub.RocketWeapon) line = "<color=#ff4a3a>ГОЛОВА</color>  <color=#aaaaaa>[ракета]</color>  " + Col(e.victim);
            else if (e.weapon == "Падение") line = Col(e.victim) + "  <color=#aaaaaa>[Падение]</color>  упал в пропасть";
            else if (e.weapon == "Сброс") line = Col(e.victim) + "  <color=#aaaaaa>[Сброс]</color>  сбросился";
            else if (!e.killer || e.killer == e.victim) line = Col(e.victim) + "  <color=#aaaaaa>[" + e.weapon + "]</color>  самоубийство";
            else line = Col(e.killer) + "  <color=#aaaaaa>[" + e.weapon + "]</color>" + (e.headshot ? " <color=#ff5040>◎</color>" : "") + "  " + Col(e.victim);
            bool mine = (e.killer && e.killer.isPlayer) || (e.victim && e.victim.isPlayer);
            AddFeedLine(line, mine);
            if (e.killer && e.killer.isPlayer && e.killer != e.victim) ProcAudio.Play(Sfx.Kill, 0.35f, 0f);
        }

        void AddFeedLine(string line, bool mine)
        {
            var rt = Rect("Feed", feedRoot, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), Vector2.zero, new Vector2(600f, 32f));
            var bg = rt.gameObject.AddComponent<Image>();
            bg.color = mine ? new Color(0.35f, 0.25f, 0.05f, 0.55f) : new Color(0f, 0f, 0f, 0.4f);
            bg.raycastTarget = false;
            var trt = Rect("T", rt, Vector2.zero, Vector2.one, new Vector2(1f, 0.5f), new Vector2(-10f, 0f), Vector2.zero);
            var t = Txt(trt, 22, TextAnchor.MiddleRight, Color.white);
            t.text = line;
            feed.Insert(0, new FeedLine { text = t, born = Time.unscaledTime });
        }

        string FormatTime(float s) { int m = Mathf.FloorToInt(s / 60f); int sec = Mathf.FloorToInt(s % 60f); return $"{m:00}:{sec:00}"; }

        static string TeamHex(int team) => ColorUtility.ToHtmlStringRGB(Teams.ColorOf(team));

        int shownHealth = -1;
        int shownTimeSec = -1;
        float nextScoreCheck;
        string shownScoreText;
        Combatant cachedMe;
        PlayerHealth cachedPh;

        void Update()
        {
            Hook();
            float dt = Time.unscaledDeltaTime;
            var ph = PlayerHealth.Local;
            var mm = MatchManager.Instance;

            // health
            if (ph)
            {
                float h01 = ph.Health / ph.maxHealth;
                healthShown = Mathf.MoveTowards(healthShown, h01, dt * 1.5f);
                healthFill.rectTransform.anchorMax = new Vector2(Mathf.Max(0.001f, h01), 1f);
                healthFill.color = Color.Lerp(new Color(1f, 0.25f, 0.2f), new Color(0.9f, 0.95f, 0.9f), Mathf.InverseLerp(0.25f, 0.6f, h01));
                int hpInt = Mathf.CeilToInt(ph.Health);
                if (hpInt != shownHealth)
                {
                    shownHealth = hpInt;
                    healthText.text = hpInt.ToString();
                }
                protectImg.color = new Color(0.3f, 0.7f, 1f, ph.Protected ? 0.6f : 0f);
                float low = h01 < 0.35f && !ph.IsDead ? 0.25f + Mathf.Sin(Time.unscaledTime * 5f) * 0.08f : 0f;
                if (!ph.IsDead && ph.FreeFallTime > 2.5f)
                    low = Mathf.Max(low, Mathf.InverseLerp(2.5f, PlayerHealth.FreeFallDeathSeconds, ph.FreeFallTime) * (0.45f + 0.1f * Mathf.Sin(Time.unscaledTime * 10f)));
                vignetteAlpha = Mathf.MoveTowards(vignetteAlpha, low, dt * 0.9f);
                vignette.color = new Color(0.8f, 0.05f, 0.02f, vignetteAlpha);

                deathAlpha = Mathf.MoveTowards(deathAlpha, ph.IsDead ? 1f : 0f, dt * 3f);
                deathGroup.alpha = deathAlpha;
                if (ph.IsDead)
                {
                    var k = ph.LastKiller;
                    string by = ph.LastKillerWeapon == "Падение" ? "Вы разбились после долгого падения"
                              : ph.LastKillerWeapon == "Сброс" ? "Мгновенный сброс"
                              : !k ? (ph.LastKillerWeapon == DiscoClub.RocketWeapon ? "Вас накрыла ракета Головы" : "")
                              : k.isPlayer ? "Вы подорвались сами"
                              : $"Убийца: <b>{k.displayName}</b>  [{ph.LastKillerWeapon}]";
                    // (a team game's wait for a medic is shown by ClassHUD)
                    string resp = mm && mm.Ended || ph.AwaitingRevive ? "" : $"\nВозрождение через {Mathf.CeilToInt(ph.RespawnIn)}";
                    // one life per round: no countdown, the next round brings everybody back
                    string dead = ObjectiveMode.Current && !(mm && mm.Ended) && !ph.AwaitingRevive ? ObjectiveMode.Current.DeadLine(ph.GetComponent<Combatant>()) : null;
                    if (dead != null) resp = "\n" + dead;
                    string kit = mm && mm.Ended ? "" : ph.loadout && ph.loadout.ChoicePending
                        ? $"\n<size=20><color=#FFBD42>Следующая жизнь: {PlayerLoadout.Primary} · {PlayerLoadout.Secondary} · {PlayerLoadout.Melee}</color></size>"
                        : "\n<size=20><color=#FFFFFF90>Esc → Снаряжение — сменить оружие</color></size>";
                    deathSub.text = by + resp + kit;
                }
            }

            // damage direction arrows
            if (ph)
            {
                Transform cam = ph.playerCam.cam.transform;
                foreach (var ind in indicators)
                {
                    if (ind.life <= 0f) { ind.img.color = new Color(1f, 0.15f, 0.1f, 0f); continue; }
                    ind.life -= dt;
                    Vector3 to = ind.src - cam.position; to.y = 0f;
                    Vector3 f = cam.forward; f.y = 0f;
                    float ang = Vector3.SignedAngle(f, to, Vector3.up);
                    ind.rt.localRotation = Quaternion.Euler(0f, 0f, -ang);
                    ind.rt.anchoredPosition = Quaternion.Euler(0f, 0f, -ang) * new Vector3(0f, 170f, 0f);
                    ind.img.color = new Color(1f, 0.15f, 0.1f, Mathf.Clamp01(ind.life) * 0.85f);
                }
            }

            // kill feed
            for (int i = feed.Count - 1; i >= 0; i--)
            {
                var f = feed[i];
                float age = Time.unscaledTime - f.born;
                var rt = (RectTransform)f.text.transform.parent;
                rt.anchoredPosition = Vector2.Lerp(rt.anchoredPosition, new Vector2(0f, -i * 36f), dt * 12f);
                float a = Mathf.Clamp01((7f - age) / 1f);
                f.text.color = new Color(1f, 1f, 1f, a);
                rt.GetComponent<Image>().color = new Color(rt.GetComponent<Image>().color.r, rt.GetComponent<Image>().color.g, rt.GetComponent<Image>().color.b, 0.5f * a);
                if (age > 8f || i > 5) { Destroy(rt.gameObject); feed.RemoveAt(i); }
            }

            // match info
            bool dm = mm;
            if (timerText.enabled != dm) timerText.enabled = dm;
            if (scoreText.enabled != dm) scoreText.enabled = dm;
            if (dm)
            {
                int timeSec = Mathf.Max(0, Mathf.FloorToInt(mm.TimeLeft));
                if (timeSec != shownTimeSec)
                {
                    shownTimeSec = timeSec;
                    timerText.text = FormatTime(timeSec);
                    timerText.color = timeSec < 30 ? new Color(1f, 0.4f, 0.3f) : Color.white;
                }
                if (ph != cachedPh)
                {
                    cachedPh = ph;
                    cachedMe = ph ? ph.GetComponent<Combatant>() : null;
                }
                nextScoreCheck -= dt;
                if (nextScoreCheck <= 0f)
                {
                    nextScoreCheck = 0.25f;
                    var me = cachedMe;
                    var lead = mm.Leader;
                    string nextScore;
                    if (ObjectiveMode.Current)
                        nextScore = $"{mm.mapName}  ·  " + ObjectiveMode.Current.ScoreLine(me ? me.team : 0);
                    else if (Teams.Active)
                        nextScore = $"{mm.mapName}  ·  <color=#{TeamHex(0)}><b>{Teams.Names[0].ToUpperInvariant()} {Teams.Score(0)}</b></color> : <color=#{TeamHex(1)}><b>{Teams.Score(1)} {Teams.Names[1].ToUpperInvariant()}</b></color>  ·  до {Teams.KillLimit}  ·  Вы: <b>{(me ? me.kills : 0)}</b>";
                    else
                        nextScore = $"{mm.mapName}  ·  Вы: <b>{(me ? me.kills : 0)}</b>  ·  Лидер: {(lead ? lead.displayName : "-")} ({(lead ? lead.kills : 0)})  ·  до {MatchSettings.killLimit}";
                    if (nextScore != shownScoreText)
                    {
                        shownScoreText = nextScore;
                        scoreText.text = nextScore;
                    }
                }
            }

            // scoreboard (Tab) and end screen
            bool tab = GameInput.ScoreboardHeld;
            bool ended = dm && mm.Ended;
            boardGroup.alpha = Mathf.MoveTowards(boardGroup.alpha, (tab || ended) && dm ? 1f : 0f, dt * 10f);
            endGroup.alpha = Mathf.MoveTowards(endGroup.alpha, ended ? 1f : 0f, dt * 2f);
            if (dm && (boardGroup.alpha > 0f))
            {
                bool teams = Teams.Active;
                boardTitle.text = (teams ? $"{(ObjectiveMode.Current ? ObjectiveMode.Current.Title : "КОМАНДНЫЙ БОЙ")} — {mm.mapName}   <color=#{TeamHex(0)}>{Teams.Score(0)}</color> : <color=#{TeamHex(1)}>{Teams.Score(1)}</color>" : "DEATHMATCH — " + mm.mapName);
                // internet game: the join code for friends
                if (NetOnline.Code != null) boardTitle.text += $"\n<size=22><color=#FFBD42>код игры: {NetOnline.Code}</color></size>";
                // team game: the teams one after the other (own team first), each by kills
                var me = ph ? ph.GetComponent<Combatant>() : null;
                int myTeam = me ? me.team : 0;
                var rows = Combatant.All.Where(x => x && !x.IsClone).OrderBy(x => teams ? (x.team == myTeam ? 0 : 1) : 0).ThenByDescending(x => x.kills).ThenBy(x => x.deaths).ToList();
                var sn = new System.Text.StringBuilder("<color=#999999>Игрок</color>\n");
                var sk = new System.Text.StringBuilder("<color=#999999>Убийства</color>\n");
                var sd = new System.Text.StringBuilder("<color=#999999>Смерти</color>\n");
                int n = 1;
                foreach (var r in rows)
                {
                    string pre = r.isPlayer ? "<color=#ffd84a><b>" : !r.alive ? "<color=#888888>" : teams && r.team >= 0 ? "<color=#" + TeamHex(r.team) + ">" : "";
                    string post = r.isPlayer ? "</b></color>" : !r.alive || (teams && r.team >= 0) ? "</color>" : "";
                    string cls = "  <size=16><color=#AAAAAA>" + ClassDB.Get(r.playerClass).name + "</color></size>";
                    sn.Append(pre).Append(n).Append(".  ").Append(r.displayName).Append(post).Append(cls).Append('\n');
                    sk.Append(pre).Append(r.kills).Append(post).Append('\n');
                    sd.Append(pre).Append(r.deaths).Append(post).Append('\n');
                    n++;
                }
                boardText.text = sn.ToString();
                boardKills.text = sk.ToString();
                boardDeaths.text = sd.ToString();
            }
            if (ended)
            {
                var w = mm.Winner;
                string again = $"Enter — сыграть снова · Esc — меню · авто-рестарт через {Mathf.CeilToInt(25f - (Time.unscaledTime - mm.EndTime))}";
                if (Teams.Active)
                {
                    var me = ph ? ph.GetComponent<Combatant>() : null;
                    int wt = mm.WinnerTeam;
                    endTitle.text = wt < 0 ? "НИЧЬЯ" : me && me.team == wt ? "ПОБЕДА!" : "ПОРАЖЕНИЕ";
                    endSub.text = (ObjectiveMode.Current ? ObjectiveMode.Current.EndReason(wt) : $"{Teams.Names[0]} {Teams.Score(0)} : {Teams.Score(1)} {Teams.Names[1]}") + ".   " + again;
                }
                else
                {
                    endTitle.text = w && w.isPlayer ? "ПОБЕДА!" : "МАТЧ ОКОНЧЕН";
                    endSub.text = (w ? "Победитель: " + w.displayName + " — " + w.kills + " убийств.   " : "") + again;
                }
            }
        }
    }
}
