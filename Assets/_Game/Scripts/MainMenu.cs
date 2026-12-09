using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace FPS
{
    /// <summary>
    /// Modern Top-Nav Tactical Command Lobby:
    /// - Full-width top navigation bar (Lobby, Map Gallery, Host/Join Network, Loadout, Operator, Settings, Exit).
    /// - Left hero stage: live 3D operator showroom with loadout strip and quick-edit actions.
    /// - Right Command Dock: live selected map hero card with 16:9 preview, inline match settings, ability preset button,
    ///   and direct PLAY CTA (opens pre-match ability selector).
    /// - Visual 4-column thumbnail Map Gallery for browsing all maps at a glance.
    /// </summary>
    public partial class MainMenu : MonoBehaviour
    {
        public struct MapEntry { public string scene, title, tag, desc, alt, altTag, size; public Color accent; public GameMode mode; }

        public static readonly MapEntry[] Maps =
        {
            new MapEntry { scene = "Map_House", title = "РЕЗИДЕНЦИЯ", tag = "Трёхэтажный особняк · молот и полное разрушение", accent = new Color(1f, 0.44f, 0.18f), size = "БОЛЬШАЯ",
                           desc = "Тактический особняк с гаражом, бильярдной, библиотекой, серверной и пентхаусом. Разрушаются все стены и перекрытия. Вместо ножа — штурмовой молот (1 удар, кд 4 с). Пролом высвечивает на мини-карте." },
            new MapEntry { scene = "Map_Port", title = "ПОРТ", tag = "Контейнерный терминал · средняя дистанция", accent = new Color(0.18f, 0.72f, 1f), size = "СРЕДНЯЯ",
                           desc = "Лабиринт контейнеров, линия на крышах вдоль востока, кран и склад в центре. Фланги через западный лабиринт." },
            new MapEntry { scene = "Map_Town", title = "ГОРОДОК", tag = "Пустынный город · три линии", accent = new Color(0.95f, 0.65f, 0.25f), size = "СРЕДНЯЯ",
                           desc = "Главная улица, рынок на площади и переулки. Двухэтажные дома с окнами на улицу и выходы на крыши." },
            new MapEntry { scene = "Map_Warehouse", title = "СКЛАД", tag = "Промышленный склад · два уровня", accent = new Color(0.35f, 0.88f, 0.52f), size = "СРЕДНЯЯ",
                           desc = "Ряды стеллажей, антресоль по периметру, офис и погрузочная зона с фурами." },
            new MapEntry { scene = "Map_Plant", title = "ЗАВОД", tag = "Котельная на закате · два яруса", accent = new Color(0.95f, 0.36f, 0.32f), size = "СРЕДНЯЯ",
                           desc = "Цех с котлами и трубопроводами, мостки на двух ярусах, двор с цистернами и железнодорожной веткой." },
            new MapEntry { scene = "Map_Village", title = "ДЕРЕВНЯ", tag = "Лесная деревня · открытые линии", accent = new Color(0.4f, 0.8f, 0.56f), size = "БОЛЬШАЯ",
                           desc = "Избы, сараи и церковь на холме. Длинные линии через поле, заборы, стога и ближний бой в домах." },
            new MapEntry { scene = "Map_Flooded", title = "ЗАТОПЛЕННАЯ ДЕРЕВНЯ", tag = "Туманная низина · большая карта", accent = new Color(0.38f, 0.68f, 0.78f), size = "БОЛЬШАЯ",
                           desc = "Особняк с садом, церковь, теплицы и ангар вокруг затопленной дороги. Дальние линии в тумане и бой в домах." },
            new MapEntry { scene = "Map_Flooded", title = "ВОЙНА ДРОНОВ", tag = "Затопленная деревня · нож, пистолет и FPV-дрон", accent = new Color(1f, 0.45f, 0.2f), mode = GameMode.Drones,
                           alt = "Map_DesertBase", altTag = "Пустынная база · нож, пистолет и FPV-дрон",
                           desc = "Только нож и пистолет. [V] — запуск FPV-дрона (кд 30 с после потери): полёт по взгляду, сброс гранат, подрыв при касании, тепловизор." },
            new MapEntry { scene = "Map_Disco", title = "ДИСКОТЕКА", tag = "Ночной клуб · толпа манекенов", accent = new Color(1f, 0.25f, 0.78f), size = "СРЕДНЯЯ",
                           desc = "Три танцпола, VIP-кабинки, бар и лобби. Прячьтесь в толпе танцующих манекенов; каждые 30 с с неба летят ракеты — под крышей безопасно." },
            new MapEntry { scene = "Map_DesertBase", title = "ПУСТЫННАЯ БАЗА", tag = "Военная база · техника и палатки", accent = new Color(0.92f, 0.7f, 0.38f), size = "СРЕДНЯЯ",
                           desc = "Автопарк с танками и грузовиками, ангар, вертолётная площадка и палаточный городок. Бой на средней дистанции." },
            new MapEntry { scene = "Map_Factory", title = "ФАБРИКА", tag = "Ночная смена · цех, антресоль и двор", accent = new Color(0.35f, 0.76f, 1f), size = "МАЛАЯ",
                           desc = "Цех с конвейерами и генераторами, антресоль с пультовой, склад, офис и двор с прожекторами." },
            new MapEntry { scene = "Map_Downtown", title = "ДАУНТАУН", tag = "Городские кварталы · улицы и подворотни", accent = new Color(0.92f, 0.52f, 0.32f), size = "СРЕДНЯЯ",
                           desc = "Кирпичные кварталы вокруг церкви со шпилем, сквер и парковка в центре, узкие улицы и высотки по краям." },
            new MapEntry { scene = "Map_Bazaar", title = "БАЗАР", tag = "Глинобитный город · ближний бой", accent = new Color(0.96f, 0.78f, 0.32f), size = "СРЕДНЯЯ",
                           desc = "Саманные дома за крепостной стеной среди дюн: рынок, дворики с пальмами и лестницы на плоские крыши." },
            new MapEntry { scene = "Map_Suburb", title = "ПРИГОРОД", tag = "Офисы, парк и коттеджи", accent = new Color(0.45f, 0.86f, 0.46f), size = "СРЕДНЯЯ",
                           desc = "Офисный квартал с парковкой, большое здание в центре, парк с деревьями и коттеджи среди зелёных холмов." },
            new MapEntry { scene = "Map_Station", title = "ВОКЗАЛ", tag = "Сортировочная станция · пути и вагоны", accent = new Color(0.55f, 0.7f, 0.94f), size = "СРЕДНЯЯ",
                           desc = "Пути с составами и цистернами, платформы под навесами, вокзал с часовой башней. Укрытия за вагонами." },
            new MapEntry { scene = "Map_Depot", title = "СКЛАД БОЕПРИПАСОВ", tag = "Крытый склад · короткая дистанция", accent = new Color(0.86f, 0.62f, 0.3f), size = "МАЛАЯ",
                           desc = "Закрытый склад с контейнерами и ящиками под прожекторами. Быстрые стычки за углами." },
            new MapEntry { scene = "Map_Construction", title = "СТРОЙКА", tag = "Крыша небоскрёба · краны и леса", accent = new Color(0.98f, 0.74f, 0.18f), size = "МАЛАЯ",
                           desc = "Недостроенный этаж на крыше высотки: бетонные стены, строительные леса, кирпич и два башенных крана." },
            new MapEntry { scene = "ShootingRange", title = "ПОЛИГОН", tag = "Тренировка и тест способностей", accent = new Color(0.75f, 0.85f, 0.95f),
                           desc = "Мишени, полоса препятствий, тренировочные боты для добиваний, стенд со всеми способностями." },
        };

        static readonly string[] DiffNames = { "Легко", "Нормально", "Сложно" };
        static readonly string[] RuleNames = { "Командный бой", "Каждый за себя", "Захват точек", "Закладка бомбы", "Штурм" };
        static readonly Dictionary<string, Texture2D> thumbCache = new Dictionary<string, Texture2D>();

        static int selectedMap;
        static int rules;
        /// <summary>0 — Одиночная, 1 — Локальная сеть (LAN), 2 — Интернет (Unity Relay).</summary>
        static int lobbyNetMode;
        static readonly string[] LobbyNetNames = { "Одиночная", "По LAN", "Интернет" };

        static GameMode RuleMode(int r) => r switch
        {
            0 => GameMode.TeamDeathmatch, 1 => GameMode.Deathmatch, 2 => GameMode.Domination, 3 => GameMode.Bomb, _ => GameMode.Assault,
        };

        static string RuleHint(int r)
        {
            string key = GameSettings.KeyName(BindAction.Pickup);
            return r switch
            {
                0 => "Командный бой: две команды, медики поднимают раненых.",
                1 => "Каждый за себя: побеждает первый, кто наберёт лимит убийств.",
                2 => "Захват точек: удерживайте A, B и C — до 150 очков.",
                3 => $"Закладка бомбы: раунды, 1 жизнь. Закладка/обезвреживание [{key}].",
                _ => "Штурм: атака берёт 4 точки по очереди со сменой сторон.",
            };
        }

        RectTransform canvasRoot;
        Text nickText, loadoutText, statusLine, controlsText;
        Text lobbyMapTitle, lobbyMapTag, lobbyMapDesc, lobbyMapBadge, lobbyModeHint;
        RawImage lobbyMapPreview;
        Image lobbyMapAccent;
        Button lobbyAbilityBtn, lobbyLaunchBtn;
        System.Action refreshLobbyDestruct;

        void Start()
        {
            Time.timeScale = 1f;
            GameInput.Blocked = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            ProcAudio.Init();
            GameSettings.EnsureLoaded();
            AbilityPool.EnsureLoaded();
            PauseMenu.EnsureEventSystem();
            EnsureValidSelectedMap();
            Build();
        }

        static void EnsureValidSelectedMap()
        {
            if (selectedMap >= 0 && selectedMap < Maps.Length && Available(Maps[selectedMap])) return;
            for (int i = 0; i < Maps.Length; i++)
                if (Available(Maps[i])) { selectedMap = i; return; }
            selectedMap = 0;
        }

        // ================================================================== BRAND-NEW TOP-NAV COMMAND LOBBY

        void Build()
        {
            UIKit.MakeCanvas(gameObject, 0);
            canvasRoot = (RectTransform)transform;

            // ---- Atmospheric carbon grid background
            var bg = UIKit.Rect("BG", transform);
            UIKit.Fill(bg);
            bg.gameObject.AddComponent<RawImage>().texture = BackgroundTexture();

            // ================================================================ TOP NAVIGATION BAR
            var topBar = UIKit.Panel(transform, "TopNav", new Color(0.035f, 0.048f, 0.072f, 0.94f), 0).rectTransform;
            topBar.anchorMin = new Vector2(0f, 1f); topBar.anchorMax = Vector2.one; topBar.pivot = new Vector2(0.5f, 1f);
            topBar.sizeDelta = new Vector2(0f, 78f); topBar.anchoredPosition = Vector2.zero;
            var topLine = UIKit.Solid(topBar, "TopBorder", UIKit.Line).rectTransform;
            topLine.anchorMin = Vector2.zero; topLine.anchorMax = new Vector2(1f, 0f); topLine.pivot = new Vector2(0.5f, 0f);
            topLine.sizeDelta = new Vector2(0f, 1f);

            // Brand emblem on left
            var brandBadge = UIKit.Panel(topBar, "BrandBadge", new Color(0.06f, 0.84f, 1f, 0.14f), 8).rectTransform;
            brandBadge.anchorMin = brandBadge.anchorMax = new Vector2(0f, 0.5f); brandBadge.pivot = new Vector2(0f, 0.5f);
            brandBadge.sizeDelta = new Vector2(116f, 48f); brandBadge.anchoredPosition = new Vector2(36f, 0f);
            UIKit.FrameBorder(brandBadge, 8, UIKit.AccentDim);
            var brandTxt = UIKit.Label(brandBadge, "007", 34, TextAnchor.MiddleCenter, UIKit.Accent, true, FontStyle.Bold);
            UIKit.Fill(brandTxt.rectTransform);

            // Horizontal navigation tabs
            float tx = 182f;
            void TopTab(string label, System.Action onClick, bool active = false, float width = 166f)
            {
                var b = UIKit.Button(topBar, label, onClick, UIKit.Style.Ghost, 20);
                var rt = (RectTransform)b.transform;
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f); rt.pivot = new Vector2(0f, 0.5f);
                rt.sizeDelta = new Vector2(width, 48f); rt.anchoredPosition = new Vector2(tx, 0f);
                var fx = b.GetComponent<UIButtonFx>();
                if (fx) fx.Selected = active;
                tx += width + 8f;
            }
            TopTab("ЛОББИ", () => MenuPanel.CloseAll(), true, 114f);
            TopTab("2D ФАЙТИНГ", OpenSmashLobby, false, 162f);
            TopTab("КАРТЫ", OpenMapGallery, false, 114f);
            TopTab("СОЗДАТЬ СЕТЬ", OpenHostPanel, false, 174f);
            TopTab("НАЙТИ СЕТЬ", OpenJoinPanel, false, 152f);
            TopTab("СНАРЯЖЕНИЕ", () => LoadoutPanel.Open(canvasRoot, false, RefreshProfile), false, 166f);
            TopTab("ОПЕРАТИВНИК", () => CharacterPanel.Open(canvasRoot, RefreshProfile), false, 166f);
            TopTab("НАСТРОЙКИ", () => SettingsPanel.Open(canvasRoot, RefreshProfile), false, 148f);

            // Exit button pinned top-right
            var quitBtn = UIKit.Button(topBar, "ВЫХОД", Quit, UIKit.Style.Danger, 19);
            var qrt = (RectTransform)quitBtn.transform;
            qrt.anchorMin = qrt.anchorMax = new Vector2(1f, 0.5f); qrt.pivot = new Vector2(1f, 0.5f);
            qrt.sizeDelta = new Vector2(132f, 46f); qrt.anchoredPosition = new Vector2(-36f, 0f);

            // ================================================================ LEFT STAGE: FRAMELESS ANIMATED 007 LOGOS
            var stage = UIKit.Rect("LogoStage", transform);
            stage.anchorMin = new Vector2(0f, 0f); stage.anchorMax = new Vector2(0.49f, 1f);
            stage.offsetMin = new Vector2(36f, 66f); stage.offsetMax = new Vector2(-14f, -98f);

            var logoList = new List<Texture2D>();
            foreach (var n in new[] { "GameLogo", "GameLogo_1", "GameLogo_2", "GameLogo_3" })
            {
                var lt = Resources.Load<Texture2D>(n);
                if (lt) logoList.Add(lt);
            }
            AnimatedGameLogo.Build(stage, logoList.ToArray());

            // Quick customize pills floating cleanly at top-right of left area
            var btnLook = UIKit.Button(stage, "Внешность", () => CharacterPanel.Open(canvasRoot, RefreshProfile), UIKit.Style.Normal, 18);
            var lrt = (RectTransform)btnLook.transform;
            lrt.anchorMin = lrt.anchorMax = lrt.pivot = new Vector2(1f, 1f);
            lrt.sizeDelta = new Vector2(140f, 40f); lrt.anchoredPosition = new Vector2(-12f, -12f);

            var btnGear = UIKit.Button(stage, "Снаряжение", () => LoadoutPanel.Open(canvasRoot, false, RefreshProfile), UIKit.Style.Normal, 18);
            var grt = (RectTransform)btnGear.transform;
            grt.anchorMin = grt.anchorMax = grt.pivot = new Vector2(1f, 1f);
            grt.sizeDelta = new Vector2(148f, 40f); grt.anchoredPosition = new Vector2(-160f, -12f);

            nickText = UIKit.Label(stage, "", 38, TextAnchor.LowerLeft, UIKit.TextC, true, FontStyle.Bold);
            UIKit.Fill(nickText.rectTransform, 16f, 42f, 24f, 0f);
            loadoutText = UIKit.Label(stage, "", 18, TextAnchor.LowerLeft, UIKit.Accent, true);
            UIKit.Fill(loadoutText.rectTransform, 18f, 10f, 24f, 0f);

            // ================================================================ RIGHT DOCK: LIVE MATCH COMMAND CENTER
            var dock = UIKit.Panel(transform, "CommandDock", new Color(0.052f, 0.068f, 0.098f, 0.92f), 18).rectTransform;
            dock.anchorMin = new Vector2(0.49f, 0f); dock.anchorMax = new Vector2(1f, 1f);
            dock.offsetMin = new Vector2(14f, 66f); dock.offsetMax = new Vector2(-36f, -98f);
            UIKit.FrameBorder(dock, 18, UIKit.Border);

            // ---- Hero Map Card (top of dock)
            var heroCard = UIKit.Panel(dock, "HeroMapCard", new Color(0.025f, 0.035f, 0.052f, 1f), 14).rectTransform;
            heroCard.SetTop(22f, 290f, 24f);
            heroCard.gameObject.AddComponent<RectMask2D>();
            var pRT = UIKit.Rect("Preview", heroCard);
            UIKit.Fill(pRT);
            lobbyMapPreview = pRT.gameObject.AddComponent<RawImage>();
            lobbyMapPreview.raycastTarget = false;
            var arf = pRT.gameObject.AddComponent<AspectRatioFitter>();
            arf.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            arf.aspectRatio = 16f / 9f;

            var hShade = UIKit.Rect("HeroShade", heroCard);
            hShade.anchorMin = Vector2.zero; hShade.anchorMax = new Vector2(1f, 0f); hShade.pivot = new Vector2(0.5f, 0f);
            hShade.sizeDelta = new Vector2(0f, 170f); hShade.anchoredPosition = Vector2.zero;
            var hShImg = hShade.gameObject.AddComponent<RawImage>();
            hShImg.texture = UIKit.VGradient; hShImg.color = new Color(0.02f, 0.03f, 0.048f, 0.96f); hShImg.raycastTarget = false;

            lobbyMapAccent = UIKit.Solid(heroCard, "Accent", UIKit.Accent);
            lobbyMapAccent.rectTransform.anchorMin = new Vector2(0f, 1f); lobbyMapAccent.rectTransform.anchorMax = new Vector2(1f, 1f);
            lobbyMapAccent.rectTransform.pivot = new Vector2(0.5f, 1f);
            lobbyMapAccent.rectTransform.sizeDelta = new Vector2(0f, 4f); lobbyMapAccent.rectTransform.anchoredPosition = Vector2.zero;

            var badgePanel = UIKit.Panel(heroCard, "SizeBadge", new Color(0.03f, 0.045f, 0.07f, 0.85f), 8).rectTransform;
            badgePanel.anchorMin = badgePanel.anchorMax = badgePanel.pivot = new Vector2(0f, 1f);
            badgePanel.sizeDelta = new Vector2(168f, 32f); badgePanel.anchoredPosition = new Vector2(18f, -18f);
            UIKit.FrameBorder(badgePanel, 8, UIKit.AccentDim);
            lobbyMapBadge = UIKit.Label(badgePanel, "", 14, TextAnchor.MiddleCenter, UIKit.Accent, true, FontStyle.Bold);
            UIKit.Fill(lobbyMapBadge.rectTransform);

            var pickMapBackdrop = UIKit.Panel(heroCard, "PickMapBg", new Color(0.025f, 0.038f, 0.06f, 0.86f), 10).rectTransform;
            pickMapBackdrop.anchorMin = pickMapBackdrop.anchorMax = pickMapBackdrop.pivot = new Vector2(1f, 1f);
            pickMapBackdrop.sizeDelta = new Vector2(214f, 42f); pickMapBackdrop.anchoredPosition = new Vector2(-16f, -16f);
            var pickMapBtn = UIKit.Button(pickMapBackdrop, "СМЕНИТЬ КАРТУ  ›", OpenMapGallery, UIKit.Style.Normal, 18);
            UIKit.Fill((RectTransform)pickMapBtn.transform);

            lobbyMapTitle = UIKit.Label(heroCard, "", 40, TextAnchor.LowerLeft, UIKit.TextC, true, FontStyle.Bold);
            UIKit.Fill(lobbyMapTitle.rectTransform, 22f, 74f, 22f, 0f);
            lobbyMapTag = UIKit.Label(heroCard, "", 16, TextAnchor.LowerLeft, UIKit.Accent, true);
            UIKit.Fill(lobbyMapTag.rectTransform, 22f, 50f, 22f, 0f);
            lobbyMapDesc = UIKit.Label(heroCard, "", 14, TextAnchor.LowerLeft, UIKit.TextDim);
            UIKit.Fill(lobbyMapDesc.rectTransform, 22f, 10f, 22f, 240f);
            UIKit.FrameBorder(heroCard, 14, UIKit.Border);

            // ---- Inline Match Settings List (middle of dock)
            var listHolder = UIKit.Rect("LobbySettings", dock);
            UIKit.Fill(listHolder, 22f, 122f, 22f, 322f);
            var list = UIKit.ScrollList(listHolder, 5f, 2f);

            UIKit.ChoiceRow(list, "Запуск", LobbyNetNames, lobbyNetMode, i => { lobbyNetMode = i; RefreshLobbyLaunchState(); });
            UIKit.SelectorRow(list, "Режим", RuleNames.Length, () => rules, i => { rules = i; RefreshLobbyLaunchState(); }, i => RuleNames[i]);
            UIKit.SelectorRow(list, "Боты", 14, () => MatchSettings.botCount, i => MatchSettings.botCount = i, i => i.ToString());
            UIKit.SelectorRow(list, "Сложность", 3, () => MatchSettings.difficulty, i => MatchSettings.difficulty = i, i => DiffNames[i]);
            UIKit.SelectorRow(list, "Лимит убийств", 20, () => MatchSettings.killLimit / 5 - 1, i => MatchSettings.killLimit = (i + 1) * 5, i => ((i + 1) * 5).ToString());
            UIKit.SelectorRow(list, "Время", 6, () => Mathf.Clamp(Mathf.RoundToInt(MatchSettings.timeLimit / 300f) - 1, 0, 5), i => MatchSettings.timeLimit = (i + 1) * 300f, i => ((i + 1) * 5) + " мин");
            refreshLobbyDestruct = UIKit.SelectorRow(list, "Разрушаемость", 2,
                () => (Maps[selectedMap].scene == "ShootingRange" || Maps[selectedMap].scene == WorldDestruction.HouseSceneName || MatchSettings.destructibleWorld) ? 1 : 0,
                i => { if (Maps[selectedMap].scene != "ShootingRange" && Maps[selectedMap].scene != WorldDestruction.HouseSceneName) MatchSettings.destructibleWorld = i == 1; },
                i => Maps[selectedMap].scene == "ShootingRange" ? "Вкл (полигон)" : Maps[selectedMap].scene == WorldDestruction.HouseSceneName ? "Вкл (карта)" : (i == 1 ? "Вкл" : "Выкл"));

            var abRow = UIKit.Row(list, 58f);
            UIKit.RowLabel(abRow, "Способности");
            lobbyAbilityBtn = UIKit.Button(abRow, AbilityPool.SummaryText() + "  ›", () => AbilitySelectPanel.Open(canvasRoot, null, RefreshLobbyMap), UIKit.Style.Normal, 19);
            UIKit.Span((RectTransform)lobbyAbilityBtn.transform, 0.42f, 0.12f, 1f, 0.88f);
            ((RectTransform)lobbyAbilityBtn.transform).offsetMax = new Vector2(-12f, 0f);

            // ---- Bottom Launch Bar inside Dock
            lobbyModeHint = UIKit.Label(dock, "", 15, TextAnchor.MiddleLeft, UIKit.TextDim);
            lobbyModeHint.rectTransform.anchorMin = Vector2.zero; lobbyModeHint.rectTransform.anchorMax = new Vector2(0.56f, 0f);
            lobbyModeHint.rectTransform.pivot = Vector2.zero;
            lobbyModeHint.rectTransform.offsetMin = new Vector2(24f, 20f); lobbyModeHint.rectTransform.offsetMax = new Vector2(0f, 108f);

            lobbyLaunchBtn = UIKit.Button(dock, "В БОЙ  ▶", LaunchSelectedMatch, UIKit.Style.Primary, 28);
            var lbrt = (RectTransform)lobbyLaunchBtn.transform;
            lbrt.anchorMin = new Vector2(0.58f, 0f); lbrt.anchorMax = new Vector2(1f, 0f);
            lbrt.pivot = new Vector2(1f, 0f);
            lbrt.offsetMin = new Vector2(0f, 22f); lbrt.offsetMax = new Vector2(-24f, 100f);

            // ================================================================ FOOTER BAR (controls + net status)
            var footer = UIKit.Panel(transform, "FooterBar", new Color(0.028f, 0.038f, 0.056f, 0.88f), 0).rectTransform;
            footer.anchorMin = Vector2.zero; footer.anchorMax = new Vector2(1f, 0f); footer.pivot = new Vector2(0.5f, 0f);
            footer.sizeDelta = new Vector2(0f, 44f); footer.anchoredPosition = Vector2.zero;
            var fSep = UIKit.Solid(footer, "FooterSep", UIKit.Line).rectTransform;
            fSep.anchorMin = new Vector2(0f, 1f); fSep.anchorMax = Vector2.one; fSep.pivot = new Vector2(0.5f, 1f);
            fSep.sizeDelta = new Vector2(0f, 1f);

            controlsText = UIKit.Label(footer, "", 16, TextAnchor.MiddleLeft, new Color(0.76f, 0.84f, 0.92f, 0.58f));
            UIKit.Fill(controlsText.rectTransform, 36f, 0f, 380f, 0f);

            statusLine = UIKit.Label(footer, "", 17, TextAnchor.MiddleRight, UIKit.AccentCool, true);
            UIKit.Fill(statusLine.rectTransform, 900f, 0f, 36f, 0f);
            if (!string.IsNullOrEmpty(NetGame.Status) && !Net.Active) statusLine.text = NetGame.Status;

            RefreshProfile();
            RefreshLobbyMap();
            NetGame.StatusChanged += OnNetStatus;
        }

        void RefreshLobbyMap()
        {
            EnsureValidSelectedMap();
            var m = Maps[selectedMap];
            if (lobbyMapTitle) lobbyMapTitle.text = m.title;
            if (lobbyMapTag) lobbyMapTag.text = TagOf(m);
            if (lobbyMapDesc) lobbyMapDesc.text = m.desc;
            if (lobbyMapAccent) lobbyMapAccent.color = m.accent;
            if (lobbyMapBadge)
            {
                string kind = m.scene == "ShootingRange" ? "ТРЕНИРОВКА" : m.mode == GameMode.Drones ? "РЕЖИМ ДРОНОВ" : string.IsNullOrEmpty(m.size) ? "БОЙ" : m.size + " КАРТА";
                lobbyMapBadge.text = kind;
                lobbyMapBadge.color = m.accent;
            }
            if (lobbyMapPreview)
            {
                var tex = LoadMapThumb(SceneOf(m));
                lobbyMapPreview.texture = tex;
                lobbyMapPreview.enabled = tex != null;
            }
            if (lobbyAbilityBtn) UIKit.LabelOf(lobbyAbilityBtn).text = AbilityPool.SummaryText() + "  ›";
            refreshLobbyDestruct?.Invoke();
            RefreshLobbyLaunchState();
        }

        void RefreshLobbyLaunchState()
        {
            var m = Maps[selectedMap];
            bool soloOnly = SceneOf(m) == "ShootingRange";
            int mode = soloOnly ? 0 : lobbyNetMode;
            if (lobbyLaunchBtn)
            {
                UIKit.LabelOf(lobbyLaunchBtn).text = mode switch
                {
                    1 => "СОЗДАТЬ LAN  ▶",
                    2 => "СОЗДАТЬ ОНЛАЙН  ▶",
                    _ => "В БОЙ  ▶"
                };
            }
            if (lobbyModeHint)
            {
                if (mode == 1)
                {
                    var ips = LanDiscovery.LocalAddresses();
                    string ipStr = ips.Count > 0 ? string.Join(", ", ips) : "нет сети";
                    lobbyModeHint.text = $"Локальная сеть (IP: <b><color=#0FD6FF>{ipStr}</color></b> · порт {NetGame.GamePort})\n" + RuleHint(rules);
                }
                else if (mode == 2)
                {
                    lobbyModeHint.text = "Интернет (Unity Relay): код комнаты появится при запуске и скопируется в буфер.\n" + RuleHint(rules);
                }
                else
                {
                    lobbyModeHint.text = RuleHint(rules);
                }
            }
        }

        void OpenSmashLobby()
        {
            FPS.Smash.SmashLobbyUI.Open(canvasRoot, netMode =>
            {
                MatchSettings.mode = GameMode.Smash;
                string scene = FPS.Smash.SmashSettings.SceneName;
                if (netMode == 0) Play(scene);
                else StartLobbyHost(scene, "ПЛАТФОРМ-ФАЙТИНГ", netMode == 2);
            });
        }

        void LaunchSelectedMatch()
        {
            var m = Maps[selectedMap];
            MatchSettings.mode = m.mode == GameMode.Deathmatch ? RuleMode(rules) : m.mode;
            string targetScene = SceneOf(m);

            void StartNow()
            {
                if (targetScene == "ShootingRange" || lobbyNetMode == 0)
                    Play(targetScene);
                else
                    StartLobbyHost(targetScene, m.title, lobbyNetMode == 2);
            }

            if (targetScene == "ShootingRange" || MatchSettings.mode == GameMode.Drones)
                StartNow();
            else
                AbilitySelectPanel.Open(canvasRoot, StartNow, RefreshLobbyMap);
        }

        // ================================================================== BRAND-NEW 4-COLUMN VISUAL MAP GALLERY

        void OpenMapGallery()
        {
            var shown = new List<int>();
            for (int i = 0; i < Maps.Length; i++) if (Available(Maps[i])) shown.Add(i);
            EnsureValidSelectedMap();

            var panel = MenuPanel.Create(canvasRoot, "Выбор карты", new Vector2(1680f, 940f), out var body);

            var scrollHolder = UIKit.Rect("GalleryScroll", body);
            UIKit.Fill(scrollHolder, 0f, 76f, 0f, 0f);
            var list = UIKit.ScrollList(scrollHolder, 14f, 4f);

            const int Cols = 4;
            var borders = new List<(int mapIdx, Image border)>();
            Text selInfo = null;

            for (int r = 0; r < shown.Count; r += Cols)
            {
                var row = UIKit.Row(list, 214f);
                for (int c = 0; c < Cols && r + c < shown.Count; c++)
                {
                    int idx = shown[r + c];
                    var m = Maps[idx];
                    float x0 = c / (float)Cols, x1 = (c + 1) / (float)Cols;

                    var card = UIKit.Panel(row, "MapCard_" + m.scene, new Color(0.04f, 0.055f, 0.08f, 1f), 12).rectTransform;
                    UIKit.Span(card, x0, 0f, x1, 1f);
                    card.offsetMin = new Vector2(c == 0 ? 0f : 7f, 0f);
                    card.offsetMax = new Vector2(c == Cols - 1 ? 0f : -7f, 0f);
                    card.gameObject.AddComponent<RectMask2D>();

                    // 16:9 Thumbnail filling the card
                    var imgRT = UIKit.Rect("Thumb", card);
                    UIKit.Fill(imgRT);
                    var raw = imgRT.gameObject.AddComponent<RawImage>();
                    raw.texture = LoadMapThumb(SceneOf(m));
                    raw.enabled = raw.texture != null;
                    raw.raycastTarget = false;
                    var arf = imgRT.gameObject.AddComponent<AspectRatioFitter>();
                    arf.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                    arf.aspectRatio = 16f / 9f;

                    // Dark bottom gradient for legible typography
                    var sh = UIKit.Rect("Shade", card);
                    sh.anchorMin = Vector2.zero; sh.anchorMax = new Vector2(1f, 0f); sh.pivot = new Vector2(0.5f, 0f);
                    sh.sizeDelta = new Vector2(0f, 128f); sh.anchoredPosition = Vector2.zero;
                    var shImg = sh.gameObject.AddComponent<RawImage>();
                    shImg.texture = UIKit.VGradient; shImg.color = new Color(0.015f, 0.022f, 0.036f, 0.95f); shImg.raycastTarget = false;

                    // Accent stripe at bottom
                    var bar = UIKit.Solid(card, "Accent", m.accent);
                    bar.rectTransform.anchorMin = Vector2.zero; bar.rectTransform.anchorMax = new Vector2(1f, 0f);
                    bar.rectTransform.pivot = new Vector2(0.5f, 0f); bar.rectTransform.sizeDelta = new Vector2(0f, 4f);

                    // Size / mode pill top-right
                    string kind = m.scene == "ShootingRange" ? "ТРЕНИРОВКА" : m.mode == GameMode.Drones ? "ДРОНЫ" : string.IsNullOrEmpty(m.size) ? "БОЙ" : m.size;
                    var pill = UIKit.Panel(card, "Pill", new Color(0.02f, 0.03f, 0.05f, 0.84f), 6).rectTransform;
                    pill.anchorMin = pill.anchorMax = pill.pivot = new Vector2(1f, 1f);
                    pill.sizeDelta = new Vector2(114f, 26f); pill.anchoredPosition = new Vector2(-10f, -10f);
                    var pLbl = UIKit.Label(pill, kind, 13, TextAnchor.MiddleCenter, m.accent, true, FontStyle.Bold);
                    UIKit.Fill(pLbl.rectTransform);

                    var tLbl = UIKit.Label(card, m.title, m.title.Length > 15 ? 20 : 24, TextAnchor.LowerLeft, UIKit.TextC, true, FontStyle.Bold);
                    UIKit.Fill(tLbl.rectTransform, 14f, 34f, 14f, 0f);
                    var tagLbl = UIKit.Label(card, TagOf(m), 13, TextAnchor.LowerLeft, UIKit.TextDim);
                    UIKit.Fill(tagLbl.rectTransform, 14f, 12f, 14f, 0f);

                    var border = UIKit.FrameBorder(card, 12, UIKit.Border);
                    borders.Add((idx, border));

                    var btn = card.gameObject.AddComponent<Button>();
                    btn.transition = Selectable.Transition.None;
                    var nav = btn.navigation; nav.mode = Navigation.Mode.None; btn.navigation = nav;
                    int captured = idx;
                    btn.onClick.AddListener(() =>
                    {
                        ProcAudio.Play(Sfx.Switch, 0.45f);
                        selectedMap = captured;
                        RefreshLobbyMap();
                        UpdateGallerySelection();
                    });
                }
            }

            // Bottom bar of gallery
            selInfo = UIKit.Label(body, "", 19, TextAnchor.MiddleLeft, UIKit.TextDim);
            selInfo.rectTransform.anchorMin = Vector2.zero; selInfo.rectTransform.anchorMax = new Vector2(0.66f, 0f);
            selInfo.rectTransform.pivot = Vector2.zero; selInfo.rectTransform.sizeDelta = new Vector2(0f, 62f);

            var doneBtn = UIKit.Button(body, "ВЫБРАТЬ", () => panel.Close(), UIKit.Style.Normal, 24);
            var drt = (RectTransform)doneBtn.transform;
            drt.anchorMin = drt.anchorMax = drt.pivot = new Vector2(1f, 0f);
            drt.sizeDelta = new Vector2(210f, 60f); drt.anchoredPosition = new Vector2(-280f, 0f);

            var goBtn = UIKit.Button(body, "В БОЙ  ▶", () => { panel.Close(); LaunchSelectedMatch(); }, UIKit.Style.Primary, 26);
            var grt = (RectTransform)goBtn.transform;
            grt.anchorMin = grt.anchorMax = grt.pivot = new Vector2(1f, 0f);
            grt.sizeDelta = new Vector2(260f, 60f); grt.anchoredPosition = Vector2.zero;

            void UpdateGallerySelection()
            {
                var cur = Maps[selectedMap];
                if (selInfo) selInfo.text = $"Выбрано: <b><color=#0FD6FF>{cur.title}</color></b>  ·  {cur.desc}";
                foreach (var (mi, bd) in borders)
                {
                    bool sel = mi == selectedMap;
                    bd.color = sel ? UIKit.Accent : new Color(0.8f, 0.92f, 1f, 0.12f);
                }
            }
            UpdateGallerySelection();
        }

        // ================================================================== HELPERS

        void RefreshProfile()
        {
            if (nickText) nickText.text = CharacterLook.Local.nick;
            if (loadoutText) loadoutText.text = PlayerLoadout.Primary + "  ·  " + PlayerLoadout.Secondary + "  ·  " + PlayerLoadout.Melee.ToUpperInvariant() + "  ·  ГРАНАТЫ";
            if (controlsText)
            {
                string K(BindAction a) => GameSettings.KeyName(a);
                controlsText.text = $"{K(BindAction.MoveForward)}{K(BindAction.MoveLeft)}{K(BindAction.MoveBack)}{K(BindAction.MoveRight)} — движение   {K(BindAction.Sprint)} — бег   " +
                                    $"{K(BindAction.Jump)} — прыжок   {K(BindAction.Grenade)} — граната   {K(BindAction.Melee)} — ближний бой   {K(BindAction.Ability)} — способность   {K(BindAction.Scoreboard)} — счёт   Esc — пауза";
            }
        }

        static Texture2D BackgroundTexture()
        {
            const int W = 96, H = 54;
            var t = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float u = x / (W - 1f), v = y / (H - 1f);
                    Color c = Color.Lerp(new Color(0.018f, 0.025f, 0.038f), new Color(0.05f, 0.075f, 0.11f), v * 0.65f + (1f - u) * 0.35f);
                    // Cool cyan aura behind operator stage (left), warm combat accent behind command dock (right)
                    float cyanGlow = Mathf.Exp(-((u - 0.25f) * (u - 0.25f) * 7f + (v - 0.55f) * (v - 0.55f) * 5f));
                    float warmGlow = Mathf.Exp(-((u - 0.84f) * (u - 0.84f) * 10f + (v - 0.22f) * (v - 0.22f) * 8f));
                    c += new Color(0.02f, 0.12f, 0.18f) * cyanGlow;
                    c += new Color(0.11f, 0.035f, 0.015f) * warmGlow;
                    float vig = Mathf.Clamp01(1.3f - Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * 1.15f);
                    c *= Mathf.Lerp(0.55f, 1f, vig);
                    c.a = 1f;
                    t.SetPixel(x, y, c);
                }
            t.Apply();
            return t;
        }

        static Texture2D LoadMapThumb(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName)) return null;
            if (thumbCache.TryGetValue(sceneName, out var cached)) return cached;
            var tex = Resources.Load<Texture2D>("MapThumbs/" + sceneName);
            thumbCache[sceneName] = tex;
            return tex;
        }

        /// <summary>Kept for <see cref="HoverInfo"/>.</summary>
        public void ShowDesc(string s) { }

        void OnNetStatus()
        {
            if (joinStatus) joinStatus.text = NetGame.Status;
            if (statusLine) statusLine.text = Net.Active ? "" : NetGame.Status;
        }

        void OnDestroy() => NetGame.StatusChanged -= OnNetStatus;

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
