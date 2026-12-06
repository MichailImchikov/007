using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace FPS
{
    /// <summary>
    /// Main menu: navigation on the left (play, LAN game, character, loadout, settings), the player's soldier
    /// in a showroom on the right, and modal windows for map selection and the other screens.
    /// </summary>
    public partial class MainMenu : MonoBehaviour
    {
        /// <summary>
        /// A menu map. <c>alt</c>/<c>altTag</c>: the scene (and card line) played instead when <c>scene</c> is not in the build
        /// (its asset pack was removed from the project); <c>size</c>: the card's size label.
        /// </summary>
        public struct MapEntry { public string scene, title, tag, desc, alt, altTag, size; public Color accent; public GameMode mode; }

        public static readonly MapEntry[] Maps =
        {
            new MapEntry { scene = "Map_House", title = "РЕЗИДЕНЦИЯ", tag = "Трёхэтажный особняк · молот и полное разрушение", accent = new Color(0.96f, 0.56f, 0.16f), size = "БОЛЬШАЯ",
                           desc = "Тактический особняк с гаражом, бильярдной, библиотекой, серверной и пентхаусом. Разрушаются все стены и перекрытия между этажами. Вместо ножа — штурмовой молот (пролом с 1 удара, кд 4 с). Пролом стены высвечивает бойца на мини-карте." },
            new MapEntry { scene = "Map_Port", title = "ПОРТ", tag = "Контейнерный терминал · средняя дистанция", accent = new Color(0.25f, 0.6f, 0.95f), size = "СРЕДНЯЯ",
                           desc = "Лабиринт контейнеров, линия на крышах вдоль востока, кран и склад в центре. Фланги через западный лабиринт." },
            new MapEntry { scene = "Map_Town", title = "ГОРОДОК", tag = "Пустынный город · три линии", accent = new Color(0.95f, 0.65f, 0.25f), size = "СРЕДНЯЯ",
                           desc = "Главная улица, рынок на площади и переулки. Двухэтажные дома с окнами на улицу и выходы на крыши." },
            new MapEntry { scene = "Map_Warehouse", title = "СКЛАД", tag = "Промышленный склад · два уровня", accent = new Color(0.55f, 0.85f, 0.4f), size = "СРЕДНЯЯ",
                           desc = "Ряды стеллажей, антресоль по периметру, офис и погрузочная зона с фурами." },
            new MapEntry { scene = "Map_Plant", title = "ЗАВОД", tag = "Котельная на закате · два яруса", accent = new Color(0.9f, 0.35f, 0.3f), size = "СРЕДНЯЯ",
                           desc = "Цех с котлами и трубопроводами, мостки на двух ярусах, двор с цистернами и железнодорожной веткой." },
            new MapEntry { scene = "Map_Village", title = "ДЕРЕВНЯ", tag = "Лесная деревня · открытые линии", accent = new Color(0.45f, 0.75f, 0.55f), size = "БОЛЬШАЯ",
                           desc = "Избы, сараи и церковь на холме. Длинные линии через поле, заборы, стога и ближний бой в домах." },
            new MapEntry { scene = "Map_Flooded", title = "ЗАТОПЛЕННАЯ ДЕРЕВНЯ", tag = "Туманная низина · большая карта", accent = new Color(0.4f, 0.62f, 0.68f), size = "БОЛЬШАЯ",
                           desc = "Особняк с садом, церковь, теплицы и ангар вокруг затопленной дороги. Дальние линии в тумане и бой в домах." },
            new MapEntry { scene = "Map_Flooded", title = "ВОЙНА ДРОНОВ", tag = "Затопленная деревня · нож, пистолет и FPV-дрон", accent = new Color(0.95f, 0.45f, 0.2f), mode = GameMode.Drones,
                           alt = "Map_DesertBase", altTag = "Пустынная база · нож, пистолет и FPV-дрон",
                           desc = "Только нож и пистолет. [V] — запуск FPV-дрона (перезарядка 30 с после потери): полёт по взгляду, сброс гранат, подрыв при касании, тепловизор. Сбитый дрон выдаёт район оператора." },
            new MapEntry { scene = "Map_Disco", title = "ДИСКОТЕКА", tag = "Ночной клуб под открытым небом · толпа манекенов", accent = new Color(1f, 0.25f, 0.75f), size = "СРЕДНЯЯ",
                           desc = "Три танцпола со своей музыкой и светомузыкой, VIP-кабинки, бар и лобби. Ников над игроками нет — прячьтесь в толпе танцующих манекенов. Голова в небе каждые 30 с шлёт ракеты: красный круг — место удара, под крышей безопасно." },
            new MapEntry { scene = "Map_DesertBase", title = "ПУСТЫННАЯ БАЗА", tag = "Военная база · техника и палатки", accent = new Color(0.92f, 0.7f, 0.38f), size = "СРЕДНЯЯ",
                           desc = "Автопарк с рядами танков и грузовиков, длинный ангар, вертолётная площадка, палаточный городок и стены из габионов. Бой на средней дистанции между машинами." },
            new MapEntry { scene = "Map_Factory", title = "ФАБРИКА", tag = "Ночная смена · цех, антресоль и двор", accent = new Color(0.45f, 0.72f, 0.95f), size = "МАЛАЯ",
                           desc = "Цех с конвейерами, чанами и генераторами, антресоль с пультовой над полом, склад со стеллажами, раздевалка с офисом и двор с водонапорными баками, контейнерами и прожекторами." },
            new MapEntry { scene = "Map_Downtown", title = "ДАУНТАУН", tag = "Городские кварталы · улицы и подворотни", accent = new Color(0.88f, 0.5f, 0.32f), size = "СРЕДНЯЯ",
                           desc = "Кирпичные кварталы вокруг церкви со шпилем, сквер и парковка в центре, узкие улицы и переулки, высотки по краям. Низкое вечернее солнце: улицы в тени." },
            new MapEntry { scene = "Map_Bazaar", title = "БАЗАР", tag = "Глинобитный город за стеной · ближний бой", accent = new Color(0.96f, 0.78f, 0.32f), size = "СРЕДНЯЯ",
                           desc = "Саманные дома за крепостной стеной среди дюн: рынок, дворики с пальмами, лестницы на плоские крыши. Короткие линии и много углов." },
            new MapEntry { scene = "Map_Suburb", title = "ПРИГОРОД", tag = "Офисы, парк и коттеджи · смешанная дистанция", accent = new Color(0.48f, 0.82f, 0.42f), size = "СРЕДНЯЯ",
                           desc = "Офисный квартал с парковкой, большое здание в центре, парк с деревьями и коттеджи на окраине среди зелёных холмов." },
            new MapEntry { scene = "Map_Station", title = "ВОКЗАЛ", tag = "Сортировочная станция · линии вдоль путей", accent = new Color(0.55f, 0.66f, 0.88f), size = "СРЕДНЯЯ",
                           desc = "Пути с составами и цистернами, платформы под навесами, вокзал с часовой башней и водонапорные баки. Укрытия за вагонами, простреливаемые пролёты между ними. Пасмурно." },
            new MapEntry { scene = "Map_Depot", title = "СКЛАД БОЕПРИПАСОВ", tag = "Крытый склад · короткая дистанция", accent = new Color(0.82f, 0.6f, 0.3f), size = "МАЛАЯ",
                           desc = "Закрытый склад с контейнерами и ящиками под прожекторами. Быстрые стычки за углами, никаких дальних линий." },
            new MapEntry { scene = "Map_Construction", title = "СТРОЙКА", tag = "Крыша небоскрёба · краны и леса", accent = new Color(0.98f, 0.72f, 0.16f), size = "МАЛАЯ",
                           desc = "Недостроенный этаж на крыше высотки среди небоскрёбов: бетонные стены, строительные леса, штабеля кирпича и арматуры, два башенных крана." },
            new MapEntry { scene = "ShootingRange", title = "ПОЛИГОН", tag = "Тренировка", accent = new Color(0.8f, 0.8f, 0.85f),
                           desc = "Мишени, полоса препятствий, тренировочные боты для добиваний, стенд со всеми способностями." },
        };

        static readonly string[] DiffNames = { "Легко", "Нормально", "Сложно" };
        static readonly string[] RuleNames = { "Командный бой", "Каждый за себя", "Захват точек", "Закладка бомбы", "Штурм" };
        static int selectedMap;
        /// <summary>
        /// Rules of an ordinary map: 0 — team deathmatch (allies, medics revive), 1 — free-for-all, 2 — capture points,
        /// 3 — bomb (rounds, one life), 4 — assault (attack / defend points one after another).
        /// </summary>
        static int rules;

        static GameMode RuleMode(int r) => r switch
        {
            0 => GameMode.TeamDeathmatch, 1 => GameMode.Deathmatch, 2 => GameMode.Domination, 3 => GameMode.Bomb, _ => GameMode.Assault,
        };

        static string RuleHint(int r)
        {
            string key = GameSettings.KeyName(BindAction.Pickup);
            return r switch
            {
                0 => "Командный бой: две команды, медики поднимают раненых. Побеждает команда, первой набравшая лимит убийств.",
                1 => "Каждый за себя: побеждает первый, кто наберёт лимит убийств.",
                2 => "Захват точек: стойте в круге A, B или C, чтобы занять точку. Каждая удерживаемая точка приносит очки — до 150.",
                3 => $"Закладка бомбы: раунды, одна жизнь. Атака закладывает бомбу на A или B (удерживать [{key}]), защита мешает или обезвреживает. До 4 побед, смена сторон после 3 раундов.",
                _ => "Штурм: атака берёт 4 точки по очереди (по 2 минуты на каждую), защита удерживает. Две половины со сменой сторон: больше взятых точек — победа.",
            };
        }

        RectTransform canvasRoot;
        Text nickText, loadoutText, statusLine, controlsText;
        LookPreview preview;

        void Start()
        {
            Time.timeScale = 1f;
            GameInput.Blocked = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            ProcAudio.Init();
            GameSettings.EnsureLoaded();
            PauseMenu.EnsureEventSystem();
            Build();
        }

        // ------------------------------------------------------------------ layout

        void Build()
        {
            UIKit.MakeCanvas(gameObject, 0);
            canvasRoot = (RectTransform)transform;

            var bg = UIKit.Rect("BG", transform);
            UIKit.Fill(bg);
            bg.gameObject.AddComponent<RawImage>().texture = BackgroundTexture();

            // diagonal accent stripes behind the soldier
            for (int i = 0; i < 3; i++)
            {
                var s = UIKit.Solid(transform, "Stripe", new Color(1f, 0.74f, 0.26f, 0.035f + i * 0.012f));
                var rt = s.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.72f, 0.5f);
                rt.sizeDelta = new Vector2(70f - i * 18f, 2200f);
                rt.anchoredPosition = new Vector2(-120f + i * 110f, 0f);
                rt.localRotation = Quaternion.Euler(0f, 0f, -24f);
            }

            // ---- logo
            var logo = UIKit.Label(transform, "007", 170, TextAnchor.MiddleLeft, UIKit.Accent, true, FontStyle.Bold);
            Pin(logo.rectTransform, new Vector2(0f, 1f), new Vector2(130f, -60f), new Vector2(700f, 190f));
            var sub = UIKit.Label(transform, "ТАКТИЧЕСКИЙ ШУТЕР", 28, TextAnchor.MiddleLeft, UIKit.TextDim, true);
            Pin(sub.rectTransform, new Vector2(0f, 1f), new Vector2(138f, -238f), new Vector2(700f, 40f));
            var line = UIKit.Solid(transform, "LogoLine", UIKit.Accent);
            Pin(line.rectTransform, new Vector2(0f, 1f), new Vector2(138f, -288f), new Vector2(90f, 4f));

            // ---- navigation
            float y = -340f;
            NavButton("ИГРАТЬ", ref y, OpenPlay, UIKit.Style.Primary, 72f);
            y -= 14f;
            NavCaption("СЕТЕВАЯ ИГРА", ref y);
            NavButton("Создать игру по сети", ref y, OpenHostPanel);
            NavButton("Найти игру по сети", ref y, OpenJoinPanel);
            y -= 14f;
            NavCaption("ПРОФИЛЬ", ref y);
            NavButton("Персонаж", ref y, () => CharacterPanel.Open(canvasRoot, RefreshProfile));
            NavButton("Снаряжение", ref y, () => LoadoutPanel.Open(canvasRoot, false, RefreshProfile));
            NavButton("Настройки", ref y, () => SettingsPanel.Open(canvasRoot, RefreshProfile));
            y -= 14f;
            NavButton("Выход", ref y, Quit, UIKit.Style.Ghost);

            // ---- soldier showroom (right)
            preview = LookPreview.Ensure();
            var card = UIKit.Panel(transform, "Showroom", Color.white, 18);
            var crt = card.rectTransform;
            Pin(crt, new Vector2(1f, 0.5f), new Vector2(-150f, 40f), new Vector2(600f, 800f), new Vector2(1f, 0.5f));
            card.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            preview.Show(crt);
            var shade = UIKit.Rect("Shade", crt);
            shade.anchorMin = Vector2.zero; shade.anchorMax = new Vector2(1f, 0f); shade.pivot = new Vector2(0.5f, 0f);
            shade.sizeDelta = new Vector2(0f, 220f); shade.anchoredPosition = Vector2.zero;
            var sh = shade.gameObject.AddComponent<RawImage>(); sh.texture = UIKit.VGradient; sh.color = new Color(0.03f, 0.035f, 0.045f, 0.95f); sh.raycastTarget = false;
            nickText = UIKit.Label(crt, "", 40, TextAnchor.LowerLeft, UIKit.TextC, true);
            UIKit.Fill(nickText.rectTransform, 34f, 66f, 20f, 0f);
            loadoutText = UIKit.Label(crt, "", 21, TextAnchor.LowerLeft, UIKit.Accent, true);
            UIKit.Fill(loadoutText.rectTransform, 36f, 30f, 20f, 0f);
            var edit = UIKit.Button(crt, "Изменить", () => CharacterPanel.Open(canvasRoot, RefreshProfile), UIKit.Style.Normal, 20);
            var ert = (RectTransform)edit.transform;
            ert.anchorMin = ert.anchorMax = ert.pivot = new Vector2(1f, 1f);
            ert.sizeDelta = new Vector2(160f, 46f); ert.anchoredPosition = new Vector2(-20f, -20f);

            // ---- bottom lines
            statusLine = UIKit.Label(transform, "", 22, TextAnchor.MiddleLeft, new Color(1f, 0.6f, 0.4f));
            Pin(statusLine.rectTransform, new Vector2(0f, 0f), new Vector2(138f, 86f), new Vector2(1200f, 34f));
            if (!string.IsNullOrEmpty(NetGame.Status) && !Net.Active) statusLine.text = NetGame.Status;
            controlsText = UIKit.Label(transform, "", 18, TextAnchor.MiddleLeft, new Color(1f, 1f, 1f, 0.35f));
            Pin(controlsText.rectTransform, new Vector2(0f, 0f), new Vector2(138f, 40f), new Vector2(1700f, 30f));

            RefreshProfile();
            NetGame.StatusChanged += OnNetStatus;
        }

        static void Pin(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size, Vector2? pivot = null)
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = pivot ?? new Vector2(0f, 1f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        void NavButton(string label, ref float y, System.Action a, UIKit.Style style = UIKit.Style.Normal, float h = 58f)
        {
            var b = UIKit.Button(transform, label, a, style, style == UIKit.Style.Primary ? 32 : 25, true);
            Pin((RectTransform)b.transform, new Vector2(0f, 1f), new Vector2(130f, y), new Vector2(520f, h));
            y -= h + 8f;
        }

        void NavCaption(string label, ref float y)
        {
            var t = UIKit.Label(transform, label, 17, TextAnchor.LowerLeft, UIKit.TextDim, true);
            Pin(t.rectTransform, new Vector2(0f, 1f), new Vector2(134f, y), new Vector2(520f, 26f));
            y -= 32f;
        }

        void RefreshProfile()
        {
            if (nickText) nickText.text = CharacterLook.Local.nick;
            if (loadoutText) loadoutText.text = PlayerLoadout.Primary + "  ·  " + PlayerLoadout.Secondary + "  ·  " + PlayerLoadout.Melee.ToUpperInvariant() + "  ·  ГРАНАТЫ";
            if (controlsText)
            {
                string K(BindAction a) => GameSettings.KeyName(a);
                controlsText.text = $"{K(BindAction.MoveForward)}{K(BindAction.MoveLeft)}{K(BindAction.MoveBack)}{K(BindAction.MoveRight)} — движение   {K(BindAction.Sprint)} — бег ({(GameSettings.SprintToggle ? "нажатие" : "зажатие")})   " +
                                    $"{K(BindAction.Jump)} — прыжок   {K(BindAction.CrouchToggle)}/{K(BindAction.CrouchHold)} — присед   {K(BindAction.Prone)} — лечь   {K(BindAction.Grenade)} — граната   " +
                                    $"{K(BindAction.Melee)} — нож   {K(BindAction.Ability)} — способность   {K(BindAction.Scoreboard)} — счёт   Esc — пауза";
            }
        }

        static Texture2D BackgroundTexture()
        {
            const int W = 64, H = 36;
            var t = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float u = x / (W - 1f), v = y / (H - 1f);
                    Color c = Color.Lerp(new Color(0.025f, 0.028f, 0.035f), new Color(0.085f, 0.095f, 0.115f), v * 0.7f + u * 0.3f);
                    // warm glow behind the showroom, vignette at the edges
                    float glow = Mathf.Exp(-((u - 0.78f) * (u - 0.78f) * 9f + (v - 0.55f) * (v - 0.55f) * 6f));
                    c += new Color(0.09f, 0.06f, 0.02f) * glow;
                    float vig = Mathf.Clamp01(1.25f - Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * 1.3f);
                    c *= Mathf.Lerp(0.55f, 1f, vig);
                    c.a = 1f;
                    t.SetPixel(x, y, c);
                }
            t.Apply();
            return t;
        }

        /// <summary>Kept for <see cref="HoverInfo"/>.</summary>
        public void ShowDesc(string s) { }

        void OnNetStatus()
        {
            if (joinStatus) joinStatus.text = NetGame.Status;
            if (statusLine) statusLine.text = Net.Active ? "" : NetGame.Status;
        }

        void OnDestroy() => NetGame.StatusChanged -= OnNetStatus;

        // ------------------------------------------------------------------ play (map select)

        void OpenPlay()
        {
            // maps whose scene (or its fallback) is in the build: a map made from a removed asset pack is hidden
            var shown = new List<int>();
            for (int i = 0; i < Maps.Length; i++) if (Available(Maps[i])) shown.Add(i);
            if (!shown.Contains(selectedMap) && shown.Count > 0) selectedMap = shown[0];
            int rows = (shown.Count + 1) / 2;
            bool compact = rows > 6; // many maps: a taller window, shorter cards, one-line tags, the size label up top

            var panel = MenuPanel.Create(canvasRoot, "Одиночная игра", new Vector2(1600f, compact ? 950f : 860f), out var body);
            var cards = new List<UIButtonFx>();
            Text desc = null, title = null;
            Image accentBar = null;
            RawImage previewImg = null;
            System.Action refreshDestruct = null;

            var grid = UIKit.Rect("Maps", body);
            UIKit.Span(grid, 0f, 0f, 0.6f, 1f);
            grid.offsetMin = new Vector2(0f, 84f);
            for (int k = 0; k < shown.Count; k++)
            {
                int idx = shown[k];
                var m = Maps[idx];
                int col = k % 2, row = k / 2;
                var b = UIKit.Button(grid, "", () => { selectedMap = idx; Select(); }, UIKit.Style.Normal, compact ? 28 : 34, true);
                var rt = (RectTransform)b.transform;
                // rows share the grid height, so more maps shrink the cards instead of overflowing
                float top = 1f - row / (float)rows, bottom = 1f - (row + 1) / (float)rows;
                rt.anchorMin = new Vector2(col * 0.5f, bottom); rt.anchorMax = new Vector2(col * 0.5f + 0.5f, top); rt.pivot = new Vector2(0.5f, 1f);
                float gap = compact ? 5f : 7f;
                rt.offsetMin = new Vector2(col == 0 ? 0f : 8f, row == rows - 1 ? 0f : gap);
                rt.offsetMax = new Vector2(col == 0 ? -8f : 0f, row == 0 ? 0f : -gap);
                var lbl = UIKit.LabelOf(b);
                lbl.text = m.title;
                lbl.alignment = TextAnchor.UpperLeft;
                lbl.rectTransform.offsetMax = new Vector2(-8f, compact ? -8f : -22f);
                var tag = UIKit.Label(rt, TagOf(m), compact ? 16 : 18, TextAnchor.UpperLeft, UIKit.TextDim);
                UIKit.Fill(tag.rectTransform, 27f, 0f, 14f, compact ? 44f : 72f);
                var sw = UIKit.Solid(rt, "MapAccent", m.accent);
                sw.rectTransform.anchorMin = new Vector2(0f, 0f); sw.rectTransform.anchorMax = new Vector2(1f, 0f); sw.rectTransform.pivot = new Vector2(0.5f, 0f);
                sw.rectTransform.offsetMin = new Vector2(16f, compact ? 6f : 16f); sw.rectTransform.offsetMax = new Vector2(-16f, compact ? 9f : 22f);
                string kind = m.scene == "ShootingRange" ? "ТРЕНИРОВКА" : m.mode == GameMode.Drones ? "ДРОНЫ" : string.IsNullOrEmpty(m.size) ? "БОЙ" : m.size + " КАРТА";
                // compact: in the top-right corner, level with the title, so the tag line has the full width
                var mode = UIKit.Label(rt, kind, compact ? 14 : 16, compact ? TextAnchor.UpperRight : TextAnchor.LowerRight, m.accent, true);
                if (compact) UIKit.Fill(mode.rectTransform, 0f, 0f, 16f, 14f);
                else UIKit.Fill(mode.rectTransform, 0f, 30f, 18f, 0f);
                cards.Add(b.GetComponent<UIButtonFx>());
            }

            // ---- right: map preview image + description + match settings
            var right = UIKit.Panel(body, "Side", UIKit.Card, 12).rectTransform;
            UIKit.Span(right, 0.615f, 0f, 1f, 1f);
            right.offsetMin = new Vector2(0f, 84f);
            accentBar = UIKit.Solid(right, "Accent", Color.white);
            accentBar.rectTransform.SetTop(0f, 4f, 14f);

            var previewFrame = UIKit.Solid(right, "MapPreviewFrame", new Color(0.04f, 0.05f, 0.07f, 1f));
            previewFrame.rectTransform.SetTop(16f, 214f, 24f);
            previewFrame.gameObject.AddComponent<RectMask2D>();
            var previewRT = UIKit.Rect("MapPreview", previewFrame.transform);
            UIKit.Fill(previewRT);
            previewImg = previewRT.gameObject.AddComponent<RawImage>();
            previewImg.raycastTarget = false;
            var arf = previewRT.gameObject.AddComponent<AspectRatioFitter>();
            arf.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            arf.aspectRatio = 16f / 9f;

            title = UIKit.Label(right, "", 40, TextAnchor.UpperLeft, UIKit.TextC, true);
            title.rectTransform.SetTop(238f, 48f, 24f);
            desc = UIKit.Label(right, "", 18, TextAnchor.UpperLeft, UIKit.TextDim);
            desc.rectTransform.SetTop(284f, 82f, 24f);
            var listHolder = UIKit.Rect("Settings", right);
            UIKit.Fill(listHolder, 14f, 10f, 14f, 372f);
            var list = UIKit.ScrollList(listHolder, 6f);
            UIKit.Header(list, "Настройки матча");
            Text modeHint = null;
            UIKit.SelectorRow(list, "Режим", RuleNames.Length, () => rules, i => { rules = i; if (modeHint) modeHint.text = RuleHint(rules); }, i => RuleNames[i]);
            UIKit.SelectorRow(list, "Боты", 14, () => MatchSettings.botCount, i => MatchSettings.botCount = i, i => i.ToString());
            UIKit.SelectorRow(list, "Сложность", 3, () => MatchSettings.difficulty, i => MatchSettings.difficulty = i, i => DiffNames[i]);
            UIKit.SelectorRow(list, "Лимит убийств", 20, () => MatchSettings.killLimit / 5 - 1, i => MatchSettings.killLimit = (i + 1) * 5, i => ((i + 1) * 5).ToString());
            UIKit.SelectorRow(list, "Время", 6, () => Mathf.Clamp(Mathf.RoundToInt(MatchSettings.timeLimit / 300f) - 1, 0, 5), i => MatchSettings.timeLimit = (i + 1) * 300f, i => ((i + 1) * 5) + " мин");
            refreshDestruct = UIKit.SelectorRow(list, "Разрушаемость", 2,
                () => (Maps[selectedMap].scene == "ShootingRange" || Maps[selectedMap].scene == WorldDestruction.HouseSceneName || MatchSettings.destructibleWorld) ? 1 : 0,
                i => { if (Maps[selectedMap].scene != "ShootingRange" && Maps[selectedMap].scene != WorldDestruction.HouseSceneName) MatchSettings.destructibleWorld = i == 1; },
                i => Maps[selectedMap].scene == "ShootingRange" ? "Вкл (полигон)" : Maps[selectedMap].scene == WorldDestruction.HouseSceneName ? "Вкл (карта)" : (i == 1 ? "Вкл" : "Выкл"));
            var loadRow = UIKit.Row(list, 58f);
            UIKit.RowLabel(loadRow, "Оружие");
            Button lb = null;
            lb = UIKit.Button(loadRow, PlayerLoadout.Primary + "  ›", () => LoadoutPanel.Open(canvasRoot, false, () => { if (lb) UIKit.LabelOf(lb).text = PlayerLoadout.Primary + "  ›"; RefreshProfile(); }), UIKit.Style.Normal, 22);
            UIKit.Span((RectTransform)lb.transform, 0.42f, 0.12f, 1f, 0.88f);
            ((RectTransform)lb.transform).offsetMax = new Vector2(-12f, 0f);

            var go = UIKit.Button(body, "В БОЙ", () =>
            {
                var m = Maps[selectedMap];
                MatchSettings.mode = m.mode == GameMode.Deathmatch ? RuleMode(rules) : m.mode;
                Play(SceneOf(m));
            }, UIKit.Style.Primary, 30);
            var grt = (RectTransform)go.transform;
            grt.anchorMin = grt.anchorMax = grt.pivot = new Vector2(1f, 0f);
            grt.sizeDelta = new Vector2(340f, 64f); grt.anchoredPosition = Vector2.zero;
            // the chosen rules in a sentence (weapons and looks can still be changed in the match, Esc)
            var hint = UIKit.Label(body, RuleHint(rules), 19, TextAnchor.MiddleLeft, UIKit.TextDim);
            hint.rectTransform.anchorMin = Vector2.zero; hint.rectTransform.anchorMax = new Vector2(0.76f, 0f); hint.rectTransform.pivot = Vector2.zero;
            hint.rectTransform.sizeDelta = new Vector2(0f, 64f); hint.rectTransform.anchoredPosition = Vector2.zero;
            hint.horizontalOverflow = HorizontalWrapMode.Wrap;
            modeHint = hint;

            void Select()
            {
                selectedMap = Mathf.Clamp(selectedMap, 0, Maps.Length - 1);
                var m = Maps[selectedMap];
                for (int i = 0; i < cards.Count; i++) cards[i].Selected = shown[i] == selectedMap;
                title.text = m.title;
                title.fontSize = m.title.Length > 14 ? 30 : 38; // long names stay on one line above the description
                desc.text = m.desc;
                accentBar.color = m.accent;
                var thumb = LoadMapThumb(SceneOf(m));
                previewImg.texture = thumb;
                previewImg.enabled = thumb != null;
                refreshDestruct?.Invoke();
            }
            Select();
        }

        static readonly Dictionary<string, Texture2D> thumbCache = new Dictionary<string, Texture2D>();

        static Texture2D LoadMapThumb(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName)) return null;
            if (thumbCache.TryGetValue(sceneName, out var cached)) return cached;
            var tex = Resources.Load<Texture2D>("MapThumbs/" + sceneName);
            thumbCache[sceneName] = tex;
            return tex;
        }

        /// <summary>The scene an entry plays: its own, or its fallback when its own is not in the build (asset pack removed).</summary>
        static string SceneOf(MapEntry m) =>
            Application.CanStreamedLevelBeLoaded(m.scene) || string.IsNullOrEmpty(m.alt) || !Application.CanStreamedLevelBeLoaded(m.alt) ? m.scene : m.alt;

        static bool Available(MapEntry m) => Application.CanStreamedLevelBeLoaded(SceneOf(m));

        static string TagOf(MapEntry m) => SceneOf(m) != m.scene && !string.IsNullOrEmpty(m.altTag) ? m.altTag : m.tag;

        void Play(string scene)
        {
            if (!Application.CanStreamedLevelBeLoaded(scene))
            {
                if (statusLine) statusLine.text = "Карта «" + scene + "» не собрана: Tools > FPS > Build All Maps";
                return;
            }
            MenuPanel.CloseAll();
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            SceneManager.LoadScene(scene);
        }

        void Quit()
        {
            Application.Quit();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }
    }
}
