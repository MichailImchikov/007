using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace FPS.Smash
{
    /// <summary>
    /// Complete Smash Arena UI:
    /// - Bottom 2–6 fighter HP/Stock/Ultimate cards with smooth trailing damage drain
    /// - World-projected overhead player arrows & mini HP bars
    /// - Top match timer + online join code badge
    /// - Dramatic center callout banner (3-2-1-БОЙ / НОКАУТ / ПОБЕДА) & active Combo Counter
    /// - Pause Menu (Esc) and End-of-Match Podium/Results screen with Rematch
    /// </summary>
    public class SmashHUD : MonoBehaviour
    {
        SmashMode mode;
        Canvas canvas;
        RectTransform root;

        Text timerText, arenaText, netInfoText, bannerText, comboText, controlsText;
        GameObject bannerBox, comboBox, pausePanel, endPanel, trainingPanel;
        Text trainingMoveText, trainingGuideText, trainingDummyBtnLbl;
        bool trainingGuideVisible = true;
        SmashComboTrainerUI comboTrainer;
        FighterId lastGuideFighter = (FighterId)255;
        RectTransform cardsBar, overheadLayer, endRowsRoot;
        Text endTitleText;

        static readonly Color GothicBg = new Color(0.065f, 0.048f, 0.052f, 0.94f);
        static readonly Color GothicDark = new Color(0.028f, 0.020f, 0.022f, 0.96f);
        static readonly Color GothicGold = new Color(0.76f, 0.58f, 0.26f, 0.95f);
        static readonly Color GothicBlood = new Color(0.72f, 0.08f, 0.08f, 1.00f);
        static readonly Color GothicBloodBright = new Color(0.92f, 0.14f, 0.10f, 1.00f);
        static readonly Color GothicParchment = new Color(0.92f, 0.85f, 0.72f, 1.00f);

        static readonly Dictionary<string, Sprite> portraitCache = new Dictionary<string, Sprite>();

        static Sprite LoadPortrait(FighterId id)
        {
            string key = id.ToString();
            if (portraitCache.TryGetValue(key, out var cached)) return cached;
            var tex = Resources.Load<Texture2D>($"Smash/DarkFantasy2D/Fighters/{key}_Portrait");
            Sprite spr = tex ? Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f) : null;
            portraitCache[key] = spr;
            return spr;
        }

        class FighterCard
        {
            public RectTransform root;
            public Image accentBar, hpFill, hpDrain, ultFill, cardBg, portraitImg;
            public Text nameText, charText, hpNumText, ultLabel;
            public Image[] stockPips;
        }

        class OverheadMarker
        {
            public RectTransform root;
            public Text tagText;
            public Image hpFill;
        }

        readonly List<FighterCard> cards = new List<FighterCard>();
        readonly List<OverheadMarker> markers = new List<OverheadMarker>();

        float comboDisplayT;
        int comboDisplayCount;
        string comboDisplayOwner;
        Color comboDisplayColor;
        bool endShown;

        public bool PauseOpen => pausePanel && pausePanel.activeSelf;

        public static SmashHUD Build(SmashMode owner)
        {
            var go = new GameObject("SmashHUD");
            var hud = go.AddComponent<SmashHUD>();
            hud.Construct(owner);
            return hud;
        }

        void Construct(SmashMode owner)
        {
            mode = owner;
            PauseMenu.EnsureEventSystem();
            canvas = UIKit.MakeCanvas(gameObject, 20);
            root = (RectTransform)transform;

            // World-projected overhead markers layer (behind HUD bars)
            overheadLayer = UIKit.Rect("OverheadLayer", root);
            UIKit.Fill(overheadLayer);

            // ---- Top Match Header Pill (Gothic Iron & Tarnished Gold Plaque)
            var topPill = UIKit.Panel(root, "TopHeader", GothicBg, 6).rectTransform;
            topPill.anchorMin = topPill.anchorMax = topPill.pivot = new Vector2(0.5f, 1f);
            topPill.sizeDelta = new Vector2(390f, 70f);
            topPill.anchoredPosition = new Vector2(0f, -14f);
            UIKit.FrameBorder(topPill, 6, GothicGold);

            timerText = UIKit.Label(topPill, "04:00", 32, TextAnchor.UpperCenter, GothicParchment, true, FontStyle.Bold);
            UIKit.Fill(timerText.rectTransform, 0f, 22f, 0f, 4f);
            arenaText = UIKit.Label(topPill, SmashSettings.ArenaName(SmashSettings.SelectedArena), 13, TextAnchor.LowerCenter, GothicBloodBright, true, FontStyle.Bold);
            UIKit.Fill(arenaText.rectTransform, 0f, 6f, 0f, 0f);

            // Net status / Join code badge (top-right)
            netInfoText = UIKit.Label(root, "", 15, TextAnchor.UpperRight, GothicGold, true);
            netInfoText.rectTransform.anchorMin = netInfoText.rectTransform.anchorMax = netInfoText.rectTransform.pivot = new Vector2(1f, 1f);
            netInfoText.rectTransform.sizeDelta = new Vector2(560f, 44f);
            netInfoText.rectTransform.anchoredPosition = new Vector2(-24f, -18f);

            // ---- Center Dramatic Banner (Darkest Dungeon Judgement Callout!)
            bannerBox = UIKit.Panel(root, "BannerBox", GothicBg, 6).gameObject;
            var brt = (RectTransform)bannerBox.transform;
            brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0.5f, 0.78f);
            brt.sizeDelta = new Vector2(780f, 96f);
            UIKit.FrameBorder(brt, 6, GothicBloodBright);
            bannerText = UIKit.Label(brt, "", 38, TextAnchor.MiddleCenter, GothicParchment, true, FontStyle.Bold);
            UIKit.Fill(bannerText.rectTransform, 14f, 6f, 14f, 6f);
            bannerBox.SetActive(false);

            // ---- Dynamic Combo Callout (Bloodshed Counter)
            comboBox = UIKit.Panel(root, "ComboBox", GothicBg, 6).gameObject;
            var crt = (RectTransform)comboBox.transform;
            crt.anchorMin = crt.anchorMax = new Vector2(1f, 0.57f);
            crt.pivot = new Vector2(1f, 0.5f);
            crt.sizeDelta = new Vector2(320f, 88f);
            crt.anchoredPosition = new Vector2(-28f, 0f);
            UIKit.FrameBorder(crt, 6, GothicBloodBright);
            comboText = UIKit.Label(crt, "", 28, TextAnchor.MiddleCenter, GothicBloodBright, true, FontStyle.Bold);
            UIKit.Fill(comboText.rectTransform, 10f, 6f, 10f, 6f);
            comboBox.SetActive(false);

            // ---- Bottom Fighter Cards Container (2..6 fighters)
            cardsBar = UIKit.Rect("FighterCardsBar", root);
            cardsBar.anchorMin = new Vector2(0f, 0f);
            cardsBar.anchorMax = new Vector2(1f, 0f);
            cardsBar.pivot = new Vector2(0.5f, 0f);
            cardsBar.sizeDelta = new Vector2(-48f, 130f);
            cardsBar.anchoredPosition = new Vector2(0f, 36f);

            // ---- Bottom Compact Controls Strip
            controlsText = UIKit.Label(root,
                "A/D — бег   ·   A+A / D+D — кувырок   ·   W/Space — прыжок   ·   S+Space — сквозь платформу   ·   J / ЛКМ — лёгкий   ·   K / ПКМ — тяжёлый   ·   L / Q — спец   ·   Shift / E — блок и парирование!   ·   R / F — УЛЬТА",
                14, TextAnchor.MiddleCenter, new Color(0.82f, 0.90f, 0.98f, 0.72f));
            controlsText.rectTransform.anchorMin = new Vector2(0f, 0f);
            controlsText.rectTransform.anchorMax = new Vector2(1f, 0f);
            controlsText.rectTransform.pivot = new Vector2(0.5f, 0f);
            controlsText.rectTransform.sizeDelta = new Vector2(0f, 28f);
            controlsText.rectTransform.anchoredPosition = new Vector2(0f, 4f);

            BuildTrainingPanel();
            comboTrainer = SmashComboTrainerUI.Attach(root, mode);
            BuildPausePanel();
            BuildEndPanel();
        }

        public void ToggleTrainingGuide()
        {
            trainingGuideVisible = !trainingGuideVisible;
            if (trainingPanel) trainingPanel.SetActive(trainingGuideVisible && mode && mode.Sim != null && mode.Sim.IsTraining);
        }

        void BuildTrainingPanel()
        {
            trainingPanel = UIKit.Panel(root, "TrainingPanel", GothicBg, 6).gameObject;
            var rt = (RectTransform)trainingPanel.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(490f, 526f);
            rt.anchoredPosition = new Vector2(20f, -16f);
            UIKit.FrameBorder(rt, 6, GothicGold);

            UIKit.Label(rt, "РЕЖИМ ТРЕНИРОВКИ  ·  [Tab] скрыть", 15, TextAnchor.UpperLeft, GothicGold, true, FontStyle.Bold).rectTransform.SetTop(12f, 22f, 16f);

            // Live readout box: last move + combo dmg
            var liveBox = UIKit.Panel(rt, "LiveMoveBox", new Color(0.45f, 0.06f, 0.05f, 0.26f), 4).rectTransform;
            liveBox.SetTop(38f, 64f, 14f);
            UIKit.FrameBorder(liveBox, 4, GothicBlood);
            trainingMoveText = UIKit.Label(liveBox, "Нажми J, K, L или Space!", 15, TextAnchor.MiddleLeft, GothicParchment, true);
            UIKit.Fill(trainingMoveText.rectTransform, 12f, 4f, 12f, 4f);

            // Fighter moves & beginner combo tips
            trainingGuideText = UIKit.Label(rt, "", 13, TextAnchor.UpperLeft, new Color(0.88f, 0.82f, 0.72f, 0.94f));
            trainingGuideText.rectTransform.SetTop(110f, 282f, 16f);

            // Quick clickable action buttons inside training panel
            var btnDummy = UIKit.Button(rt, "Манекен: Стоит [Y]", () => mode.TrainingCycleDummy(), UIKit.Style.Normal, 14);
            var bdrt = (RectTransform)btnDummy.transform;
            bdrt.anchorMin = bdrt.anchorMax = bdrt.pivot = new Vector2(0f, 0f);
            bdrt.sizeDelta = new Vector2(246f, 36f);
            bdrt.anchoredPosition = new Vector2(14f, 82f);
            trainingDummyBtnLbl = UIKit.LabelOf(btnDummy);

            var btnUlt = UIKit.Button(rt, "Кара 100% + Сброс [T]", () => mode.TrainingFillUltAndReset(), UIKit.Style.Primary, 14);
            var burt = (RectTransform)btnUlt.transform;
            burt.anchorMin = burt.anchorMax = burt.pivot = new Vector2(1f, 0f);
            burt.sizeDelta = new Vector2(206f, 36f);
            burt.anchoredPosition = new Vector2(-14f, 82f);

            // Quick hero swap strip
            string[] shortNames =
            {
                "1 Инквиз.", "2 Палач", "3 Искра", "4 Арканус", "5 Фантом", "6 Валькир.",
                "7 Пиро", "8 Фрост", "9 Вектор", "0 Хронос", "- Берсерк"
            };
            for (int i = 0; i < shortNames.Length; i++)
            {
                var fid = (FighterId)i;
                int row = i < 6 ? 0 : 1;
                int col = row == 0 ? i : (i - 6);
                float btnW = row == 0 ? 74f : 89f;
                float step = row == 0 ? 77f : 93f;
                var hb = UIKit.Button(rt, shortNames[i], () => mode.TrainingSwitchFighter(fid), UIKit.Style.Ghost, 12);
                var hrt = (RectTransform)hb.transform;
                hrt.anchorMin = hrt.anchorMax = hrt.pivot = new Vector2(0f, 0f);
                hrt.sizeDelta = new Vector2(btnW, 30f);
                hrt.anchoredPosition = new Vector2(14f + col * step, row == 0 ? 44f : 10f);
            }

            trainingPanel.SetActive(false);
        }

        public void RebuildFighters(List<SmashFighter> fighters)
        {
            for (int i = 0; i < cards.Count; i++) if (cards[i].root) Destroy(cards[i].root.gameObject);
            for (int i = 0; i < markers.Count; i++) if (markers[i].root) Destroy(markers[i].root.gameObject);
            cards.Clear();
            markers.Clear();
            endShown = false;
            if (endPanel) endPanel.SetActive(false);

            int n = Mathf.Max(1, fighters.Count);
            float cardW = Mathf.Min(395f, (1820f - (n - 1) * 16f) / n);
            float totalW = n * cardW + (n - 1) * 16f;
            float startX = -totalW * 0.5f + cardW * 0.5f;

            for (int i = 0; i < fighters.Count; i++)
            {
                var f = fighters[i];
                var card = UIKit.Panel(cardsBar, "Card_" + i, GothicBg, 6).rectTransform;
                card.anchorMin = card.anchorMax = new Vector2(0.5f, 0.5f);
                card.pivot = new Vector2(0.5f, 0.5f);
                card.sizeDelta = new Vector2(cardW, 132f);
                card.anchoredPosition = new Vector2(startX + i * (cardW + 16f), 0f);
                UIKit.FrameBorder(card, 6, f.isLocalHuman ? GothicGold : new Color(0.42f, 0.30f, 0.22f, 0.85f));

                var accent = UIKit.Solid(card, "Accent", f.isLocalHuman ? GothicGold : GothicBlood);
                accent.rectTransform.anchorMin = new Vector2(0f, 1f);
                accent.rectTransform.anchorMax = new Vector2(1f, 1f);
                accent.rectTransform.pivot = new Vector2(0.5f, 1f);
                accent.rectTransform.sizeDelta = new Vector2(0f, 3f);

                // Darkest Dungeon Square Gothic Fighter Portrait on left of card!
                float textLeft = 14f;
                Image portImg = null;
                var portSpr = LoadPortrait(f.fighterId);
                if (portSpr != null)
                {
                    var pFrame = UIKit.Panel(card, "PortraitFrame", GothicDark, 4).rectTransform;
                    pFrame.anchorMin = pFrame.anchorMax = pFrame.pivot = new Vector2(0f, 0.5f);
                    pFrame.sizeDelta = new Vector2(106f, 106f);
                    pFrame.anchoredPosition = new Vector2(12f, -1f);
                    UIKit.FrameBorder(pFrame, 4, GothicGold);

                    var pGo = new GameObject("PortraitImg", typeof(RectTransform), typeof(Image));
                    pGo.transform.SetParent(pFrame, false);
                    portImg = pGo.GetComponent<Image>();
                    portImg.sprite = portSpr;
                    portImg.preserveAspect = true;
                    UIKit.Fill(portImg.rectTransform, 3f, 3f, 3f, 3f);
                    textLeft = 128f;
                }

                string tag = f.isLocalHuman ? "ВЫ · " : f.isBot ? "БОТ · " : $"P{i + 1} · ";
                var nLbl = UIKit.Label(card, tag + f.displayName, 16, TextAnchor.UpperLeft, GothicParchment, true, FontStyle.Bold);
                UIKit.Fill(nLbl.rectTransform, textLeft, 0f, 12f, 12f);

                var cLbl = UIKit.Label(card, f.Arch.name, 14, TextAnchor.UpperRight, GothicGold, true, FontStyle.Bold);
                UIKit.Fill(cLbl.rectTransform, textLeft, 0f, 12f, 12f);

                // Crimson Blood HP Bar track + gold delayed damage drain + blood fill!
                var hpTrack = UIKit.Panel(card, "HpTrack", GothicDark, 4).rectTransform;
                hpTrack.anchorMin = new Vector2(0f, 1f); hpTrack.anchorMax = new Vector2(1f, 1f);
                hpTrack.pivot = new Vector2(0.5f, 1f);
                hpTrack.offsetMin = new Vector2(textLeft, -66f);
                hpTrack.offsetMax = new Vector2(-12f, -40f);
                UIKit.FrameBorder(hpTrack, 4, new Color(0.38f, 0.24f, 0.16f, 0.8f));

                var drain = UIKit.Solid(hpTrack, "Drain", new Color(0.96f, 0.72f, 0.24f, 0.90f));
                UIKit.Fill(drain.rectTransform, 2f, 2f, 2f, 2f);
                drain.rectTransform.pivot = new Vector2(0f, 0.5f);
                var fill = UIKit.Solid(hpTrack, "Fill", GothicBlood);
                UIKit.Fill(fill.rectTransform, 2f, 2f, 2f, 2f);
                fill.rectTransform.pivot = new Vector2(0f, 0.5f);

                var hpTxt = UIKit.Label(hpTrack, "", 14, TextAnchor.MiddleCenter, GothicParchment, true, FontStyle.Bold);
                UIKit.Fill(hpTxt.rectTransform);

                // Stock pips row (crimson wax seals)
                int maxPips = Mathf.Clamp(SmashSettings.Stocks, 1, 5);
                var pips = new Image[maxPips];
                for (int p = 0; p < maxPips; p++)
                {
                    var pip = UIKit.Panel(card, "Pip_" + p, GothicBloodBright, 3);
                    var prt = pip.rectTransform;
                    prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(0f, 0f);
                    prt.sizeDelta = new Vector2(18f, 12f);
                    prt.anchoredPosition = new Vector2(textLeft + p * 23f, 42f);
                    pips[p] = pip;
                }

                // Burning Gold "КАРА / ФАНАТИЗМ" Ultimate bar at bottom of card
                var ultTrack = UIKit.Panel(card, "UltTrack", GothicDark, 4).rectTransform;
                ultTrack.anchorMin = new Vector2(0f, 0f); ultTrack.anchorMax = new Vector2(1f, 0f);
                ultTrack.pivot = new Vector2(0.5f, 0f);
                ultTrack.offsetMin = new Vector2(textLeft, 12f);
                ultTrack.offsetMax = new Vector2(-12f, 34f);
                UIKit.FrameBorder(ultTrack, 4, new Color(0.45f, 0.32f, 0.16f, 0.85f));
                var uFill = UIKit.Solid(ultTrack, "UltFill", GothicGold);
                UIKit.Fill(uFill.rectTransform, 1f, 1f, 1f, 1f);
                var uLbl = UIKit.Label(ultTrack, "КАРА 0%", 12, TextAnchor.MiddleCenter, GothicParchment, true, FontStyle.Bold);
                uLbl.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, 0.90f);
                UIKit.Fill(uLbl.rectTransform);

                cards.Add(new FighterCard
                {
                    root = card,
                    cardBg = card.GetComponent<Image>(),
                    accentBar = accent,
                    portraitImg = portImg,
                    hpFill = fill,
                    hpDrain = drain,
                    ultFill = uFill,
                    nameText = nLbl,
                    charText = cLbl,
                    hpNumText = hpTxt,
                    ultLabel = uLbl,
                    stockPips = pips,
                });

                // Overhead compact indicator
                var oh = UIKit.Rect("Overhead_" + i, overheadLayer);
                oh.sizeDelta = new Vector2(116f, 32f);
                var ohLbl = UIKit.Label(oh, f.isLocalHuman ? "▼ ВЫ" : $"▼ {f.Arch.name}", 12, TextAnchor.UpperCenter, f.isLocalHuman ? GothicGold : GothicBloodBright, true, FontStyle.Bold);
                UIKit.Fill(ohLbl.rectTransform, 0f, 10f, 0f, 0f);
                var ohTrack = UIKit.Panel(oh, "OHBar", new Color(0f, 0f, 0f, 0.78f), 2).rectTransform;
                ohTrack.anchorMin = new Vector2(0.10f, 0f); ohTrack.anchorMax = new Vector2(0.90f, 0f);
                ohTrack.pivot = new Vector2(0.5f, 0f); ohTrack.sizeDelta = new Vector2(0f, 7f); ohTrack.anchoredPosition = new Vector2(0f, 2f);
                var ohFill = UIKit.Solid(ohTrack, "OHFill", GothicBloodBright);
                UIKit.Fill(ohFill.rectTransform, 1f, 1f, 1f, 1f);
                markers.Add(new OverheadMarker { root = oh, tagText = ohLbl, hpFill = ohFill });
            }
        }

        public void ShowCombo(string attackerName, int count, Color color)
        {
            comboDisplayOwner = attackerName;
            comboDisplayCount = count;
            comboDisplayColor = color;
            comboDisplayT = 1.6f;
        }

        public void SetPaused(bool paused)
        {
            if (pausePanel) pausePanel.SetActive(paused);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        public void TickHUD(SmashSim sim, Camera cam, float dt)
        {
            if (sim == null) return;

            // Timer
            int secs = Mathf.CeilToInt(sim.TimeLeft);
            if (timerText) timerText.text = sim.IsTraining ? "ТРЕНИРОВКА" : $"{secs / 60:00}:{secs % 60:00}";
            if (arenaText) arenaText.text = SmashSettings.ArenaName(sim.Arena ? sim.Arena.Id : SmashSettings.SelectedArena);

            // Training panel live readout + interactive Combo School panel
            bool showTr = sim.IsTraining && trainingGuideVisible;
            comboTrainer?.Tick(sim, dt, showTr);
            if (trainingPanel)
            {
                if (trainingPanel.activeSelf != showTr) trainingPanel.SetActive(showTr);
                if (showTr && sim.Fighters.Count > 0)
                {
                    var me = sim.Fighters[0];
                    if (trainingMoveText)
                    {
                        string comboLine = sim.CurrentComboHits >= 2
                            ? $"<color=#FFBD42>КОМБО: {sim.CurrentComboHits} уд. · {Mathf.RoundToInt(sim.CurrentComboDmg)} урона</color>"
                            : $"<color=#9BB8D0>Урон удара: {Mathf.RoundToInt(sim.LastMoveDamage)} · Манекен сам лечится</color>";
                        trainingMoveText.text = $"<b>{sim.LastMoveLabel}</b>\n{comboLine}";
                    }
                    if (trainingDummyBtnLbl)
                        trainingDummyBtnLbl.text = "Манекен: " + SmashSettings.DummyModeName(sim.DummyMode) + " [Y]";
                    if (lastGuideFighter != me.fighterId && trainingGuideText)
                    {
                        lastGuideFighter = me.fighterId;
                        string comboTip = me.fighterId switch
                        {
                            FighterId.Ronin => "MK-серия: J → J → S+J → A/D+K  |  Казнь: J → S+J → A/D+L → W+J → Space → J → S+J → K!",
                            FighterId.Titan => "MK-серия: J → J → S+J → A/D+L  |  Казнь: J → J → S+K → L → W+J → Space → A/D+J → S+L!",
                            FighterId.Spark => "MK-серия: J → J → S+J → K → L  |  8 шагов: J → J → S+J → W+J → Space → J → W+J → W+L → S+L!",
                            FighterId.Phantom => "Крюк Скорпиона: A/D+L → J → J → S+J → K  |  8 шагов через Крюк + Блинк + Отскок!",
                            FighterId.Arcanus => "MK-серия: J → J → S+J → A/D+L  |  Казнь: J → J → S+K → W+J → Space → J → S+J → K!",
                            FighterId.Valkyrie => "MK-серия: J → J → S+J → A/D+L  |  8 шагов: J → J → S+J → S+L → W+L → J → S+J → K!",
                            FighterId.Pyro => "MK-серия: J → J → S+J → A/D+K → L  |  Казнь: J → J → S+K → W+J → Space → J → S+J → K!",
                            FighterId.Frost => "Саб-Зиро: J → J → S+J → S+L (Лёд!) → K (Раскол!)  |  8 шагов через Таран-заморозку!",
                            FighterId.Vector => "Ган-фу: J → J → S+J → A/D+K → L  |  Казнь: J → J → S+J → W+J → Space → J → S+J → K!",
                            FighterId.Chronos => "Телепорт: A/D+L → J → J → S+J → K  |  8 шагов через Телепорт + Стазис + Отскок!",
                            FighterId.Berserk => "MK-серия: J → J → S+J → K → A/D+L  |  8 шагов через Клич Ярости [S+L] + Натиск + Отскок!",
                            _ => "Жми [H] для Авто-Демо или [G] для сброса позиции!",
                        };
                        trainingGuideText.text =
                            $"<b><color=#D8A650>ОСНОВЫ БОЯ:</color></b>\n" +
                            $"• <b>J</b> (ЛКМ) — быстрые удары (жми 3 раза = комбо!) · <b>A+A/D+D</b> — уклон\n" +
                            $"• <b>W+J</b> — подброс · <b>K</b> (ПКМ) — казнь/тяжёлый · <b>L</b> (Q) + <b>W/A/S/D</b> — спецы\n" +
                            $"• <b>Shift / E</b> в момент удара — <b>СВЯЩЕННОЕ ПАРИРОВАНИЕ!</b>\n\n" +
                            $"<b><color=#E03628>ПОПРОБУЙ КОМБО ({me.Arch.name}):</color></b>\n" +
                            $"<i>{comboTip}</i>\n\n" +
                            $"<b><color=#D8A650>ПРИЁМЫ ({me.Arch.name}):</color></b>\n" +
                            string.Join("\n", me.Arch.moveHints);
                    }
                }
            }

            // Net status / Relay join code
            if (netInfoText)
            {
                if (sim.IsTraining)
                {
                    netInfoText.text = "ТРЕНИРОВКА · МАНЕКЕН НЕ АТАКУЕТ";
                }
                else if (Net.Active)
                {
                    string code = NetOnline.Code;
                    netInfoText.text = !string.IsNullOrEmpty(code)
                        ? $"ОНЛАЙН · КОД: <color=#FFBD42><b>{code}</b></color>   ·   ИГРОКОВ: {NetGame.I.PlayerCount}"
                        : (Net.IsHost ? $"LAN ХОСТ · ПОРТ {NetGame.GamePort}   ·   ИГРОКОВ: {NetGame.I.PlayerCount}" : "LAN КЛИЕНТ · В БОЮ");
                }
                else
                {
                    netInfoText.text = $"ОДИНОЧНАЯ · {sim.Fighters.Count} БОЙЦОВ";
                }
            }

            // Center Banner (Countdown or Callout)
            if (bannerBox && bannerText)
            {
                if (sim.CountdownT > 0.01f)
                {
                    int c = Mathf.CeilToInt(sim.CountdownT);
                    bannerBox.SetActive(true);
                    bannerText.text = c.ToString();
                    bannerText.color = UIKit.Accent;
                }
                else if (sim.BannerT > 0.01f && !string.IsNullOrEmpty(sim.BannerText))
                {
                    bannerBox.SetActive(true);
                    bannerText.text = sim.BannerText;
                    bannerText.color = Color.white;
                }
                else
                {
                    bannerBox.SetActive(false);
                }
            }

            // Combo Callout (MK-style Hits + Damage readout; shifts left of Combo School panel during Training!)
            if (comboBox && comboText)
            {
                var crt = (RectTransform)comboBox.transform;
                crt.anchoredPosition = new Vector2(showTr ? -526f : -28f, 0f);
                if (comboDisplayT > 0f)
                {
                    comboDisplayT -= dt;
                    comboBox.SetActive(true);
                    string rank = comboDisplayCount >= 10 ? "БРУТАЛЬНАЯ КАЗНЬ!"
                                : comboDisplayCount >= 7 ? "КАЗНЬ!"
                                : comboDisplayCount >= 5 ? "КРОВАВАЯ РАСПРАВА!"
                                : "КОМБО!";
                    string dmgPart = sim.IsTraining && sim.CurrentComboDmg > 1f
                        ? $"  ·  {Mathf.RoundToInt(sim.CurrentComboDmg)} УРОНА"
                        : "";
                    comboText.text = $"<b>{comboDisplayCount}x</b> {rank}\n<size=15>{comboDisplayOwner}{dmgPart}</size>";
                    comboText.color = GothicBloodBright;
                }
                else
                {
                    comboBox.SetActive(false);
                }
            }

            // Update Fighter Cards & Overhead Markers
            for (int i = 0; i < sim.Fighters.Count && i < cards.Count; i++)
            {
                var f = sim.Fighters[i];
                var c = cards[i];
                float hp01 = Mathf.Clamp01(f.hp / Mathf.Max(1f, f.maxHp));
                float dr01 = Mathf.Clamp01(f.displayHp / Mathf.Max(1f, f.maxHp));
                float u01 = Mathf.Clamp01(f.ultCharge / 100f);

                c.hpFill.rectTransform.anchorMax = new Vector2(hp01, 1f);
                c.hpDrain.rectTransform.anchorMax = new Vector2(dr01, 1f);
                c.hpFill.color = hp01 < 0.28f ? GothicBloodBright : GothicBlood;
                string buffTag = "";
                if (f.powerBuffT > 0.1f) buffTag += $"  <color=#FF6238><b>УРОН {Mathf.CeilToInt(f.powerBuffT)}с</b></color>";
                if (f.speedBuffT > 0.1f) buffTag += $"  <color=#E2B860><b>СКОР {Mathf.CeilToInt(f.speedBuffT)}с</b></color>";
                if (f.freezeT > 0.1f) buffTag += "  <color=#8CAEC8><b>ОЦЕП.</b></color>";
                else if (f.chillT > 0.1f) buffTag += "  <color=#96B8CE><b>ХОЛОД</b></color>";
                if (f.burnT > 0.1f) buffTag += "  <color=#FF7822><b>КОСТЁР</b></color>";
                if (f.fighterId == FighterId.Berserk && hp01 < 0.78f && !f.Eliminated)
                {
                    int ragePct = Mathf.RoundToInt((1f - hp01) * 45f);
                    if (ragePct >= 10) buffTag += $"  <color=#FF3846><b>ЯРОСТЬ +{ragePct}%</b></color>";
                }
                c.hpNumText.text = f.Eliminated ? "ПАЛ" : $"{Mathf.CeilToInt(f.hp)} / {Mathf.CeilToInt(f.maxHp)}{buffTag}";
                c.cardBg.color = f.Eliminated ? new Color(0.03f, 0.02f, 0.02f, 0.55f) : GothicBg;

                for (int p = 0; p < c.stockPips.Length; p++)
                    c.stockPips[p].color = p < f.stocks ? GothicBloodBright : new Color(1f, 1f, 1f, 0.10f);

                c.ultFill.rectTransform.anchorMax = new Vector2(u01, 1f);
                bool ultReady = u01 >= 0.995f && !f.Eliminated;
                if (ultReady)
                {
                    float pulse = 0.72f + Mathf.Sin(Time.unscaledTime * 10f) * 0.28f;
                    c.ultFill.color = Color.Lerp(GothicGold, GothicBloodBright, pulse * 0.45f);
                    c.ultLabel.text = f.isLocalHuman ? "✠ КАРА ГОТОВА [R/F] ✠" : "✠ КАРА ГОТОВА ✠";
                }
                else
                {
                    c.ultFill.color = new Color(0.68f, 0.48f, 0.20f, 0.92f);
                    c.ultLabel.text = $"КАРА {Mathf.FloorToInt(f.ultCharge)}%";
                }

                // Overhead screen projection (drops height when fighter is lying flat on the floor!)
                var oh = markers[i];
                if (f.Alive && cam)
                {
                    bool lying = f.state == FighterState.Knockdown || (f.state == FighterState.Launch && f.grounded);
                    float yOff = lying ? 1.15f : 2.25f;
                    Vector3 wp = new Vector3(f.pos.x, f.pos.y + yOff * f.Arch.heightScale, 0f);
                    Vector3 sp = cam.WorldToScreenPoint(wp);
                    bool vis = sp.z > 0.1f;
                    oh.root.gameObject.SetActive(vis);
                    if (vis)
                    {
                        RectTransformUtility.ScreenPointToLocalPointInRectangle(overheadLayer, sp, null, out var lp);
                        oh.root.anchoredPosition = lp;
                        oh.hpFill.rectTransform.anchorMax = new Vector2(hp01, 1f);
                        if (f.isLocalHuman && oh.tagText)
                        {
                            if (f.state == FighterState.Knockdown)
                            {
                                bool canWake = f.stateT >= 0.38f;
                                oh.tagText.text = canWake ? "▼ ВСТАТЬ!" : "▼ ЛЕЖИТ";
                                oh.tagText.color = canWake ? new Color(1.0f, 0.90f, 0.36f) : new Color(0.86f, 0.34f, 0.30f);
                            }
                            else if (f.state == FighterState.Getup)
                            {
                                oh.tagText.text = "▼ ВСТАЁТ";
                                oh.tagText.color = GothicParchment;
                            }
                            else if (f.state == FighterState.Launch || f.state == FighterState.Hitstun)
                            {
                                oh.tagText.text = "▼ ОГЛУШЁН";
                                oh.tagText.color = GothicBloodBright;
                            }
                            else
                            {
                                oh.tagText.text = "▼ ВЫ";
                                oh.tagText.color = GothicGold;
                            }
                        }
                    }
                }
                else
                {
                    oh.root.gameObject.SetActive(false);
                }
            }

            // End-of-match results panel
            if (sim.MatchEnded && !endShown)
            {
                endShown = true;
                ShowEndResults(sim);
            }
        }

        // ================================================================== Pause & End Panels

        void BuildPausePanel()
        {
            pausePanel = UIKit.Panel(root, "SmashPause", new Color(0.01f, 0.016f, 0.028f, 0.84f), 0).gameObject;
            UIKit.Fill((RectTransform)pausePanel.transform);

            var card = UIKit.Panel(pausePanel.transform, "PauseCard", UIKit.PanelC, 18).rectTransform;
            card.anchorMin = card.anchorMax = card.pivot = new Vector2(0.5f, 0.5f);
            card.sizeDelta = new Vector2(540f, 410f);
            UIKit.FrameBorder(card, 18, UIKit.AccentDim);

            UIKit.Label(card, "ПАУЗА · ФАЙТИНГ", 34, TextAnchor.UpperCenter, UIKit.TextC, true, FontStyle.Bold).rectTransform.SetTop(24f, 48f);

            var b1 = UIKit.Button(card, "ПРОДОЛЖИТЬ  ▶", () => mode.TogglePause(false), UIKit.Style.Primary, 24);
            ((RectTransform)b1.transform).SetTop(98f, 60f, 36f);

            var b2 = UIKit.Button(card, "РЕСТАРТ МАТЧА", () => { mode.TogglePause(false); mode.RequestRestart(); }, UIKit.Style.Normal, 22);
            ((RectTransform)b2.transform).SetTop(172f, 56f, 36f);

            var b3 = UIKit.Button(card, "СКРЫТЬ / ПОКАЗАТЬ ПОДСКАЗКИ", () =>
            {
                SmashSettings.ShowControls = !SmashSettings.ShowControls;
                if (controlsText) controlsText.gameObject.SetActive(SmashSettings.ShowControls);
            }, UIKit.Style.Normal, 19);
            ((RectTransform)b3.transform).SetTop(240f, 52f, 36f);

            var b4 = UIKit.Button(card, "В ГЛАВНОЕ МЕНЮ", () => mode.ReturnToMenu(), UIKit.Style.Danger, 22);
            ((RectTransform)b4.transform).SetTop(314f, 56f, 36f);

            pausePanel.SetActive(false);
        }

        void BuildEndPanel()
        {
            endPanel = UIKit.Panel(root, "SmashEnd", new Color(0.01f, 0.015f, 0.025f, 0.82f), 0).gameObject;
            UIKit.Fill((RectTransform)endPanel.transform);

            var card = UIKit.Panel(endPanel.transform, "EndCard", UIKit.PanelC, 18).rectTransform;
            card.anchorMin = card.anchorMax = card.pivot = new Vector2(0.5f, 0.5f);
            card.sizeDelta = new Vector2(860f, 590f);
            UIKit.FrameBorder(card, 18, UIKit.Accent);

            endTitleText = UIKit.Label(card, "ИТОГИ МАТЧА", 38, TextAnchor.UpperCenter, UIKit.Accent, true, FontStyle.Bold);
            endTitleText.rectTransform.SetTop(22f, 52f, 24f);

            endRowsRoot = UIKit.Rect("Rows", card);
            UIKit.Fill(endRowsRoot, 28f, 96f, 28f, 88f);

            var rematchBtn = UIKit.Button(card, "РЕВАНШ  ▶", () => mode.RequestRestart(), UIKit.Style.Primary, 24);
            var rrt = (RectTransform)rematchBtn.transform;
            rrt.anchorMin = rrt.anchorMax = rrt.pivot = new Vector2(1f, 0f);
            rrt.sizeDelta = new Vector2(280f, 58f);
            rrt.anchoredPosition = new Vector2(-28f, 22f);

            var menuBtn = UIKit.Button(card, "В ГЛАВНОЕ МЕНЮ", () => mode.ReturnToMenu(), UIKit.Style.Normal, 22);
            var mrt = (RectTransform)menuBtn.transform;
            mrt.anchorMin = mrt.anchorMax = mrt.pivot = new Vector2(0f, 0f);
            mrt.sizeDelta = new Vector2(260f, 58f);
            mrt.anchoredPosition = new Vector2(28f, 22f);

            endPanel.SetActive(false);
        }

        void ShowEndResults(SmashSim sim)
        {
            if (!endPanel) return;
            endPanel.SetActive(true);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            string winner = sim.WinnerSlot >= 0 && sim.WinnerSlot < sim.Fighters.Count
                ? sim.Fighters[sim.WinnerSlot].displayName + " (" + sim.Fighters[sim.WinnerSlot].Arch.name + ")"
                : "НИЧЬЯ";
            endTitleText.text = "ПОБЕДИТЕЛЬ: " + winner;

            for (int i = endRowsRoot.childCount - 1; i >= 0; i--)
                Destroy(endRowsRoot.GetChild(i).gameObject);

            var sorted = new List<SmashFighter>(sim.Fighters);
            sorted.Sort((a, b) =>
            {
                if (a.slot == sim.WinnerSlot) return -1;
                if (b.slot == sim.WinnerSlot) return 1;
                int c = b.stocks.CompareTo(a.stocks);
                if (c != 0) return c;
                c = b.kills.CompareTo(a.kills);
                if (c != 0) return c;
                return b.damageDealt.CompareTo(a.damageDealt);
            });

            for (int i = 0; i < sorted.Count; i++)
            {
                var f = sorted[i];
                var row = UIKit.Panel(endRowsRoot, "Row_" + i, i == 0 ? new Color(0.06f, 0.84f, 1f, 0.14f) : UIKit.Card, 10).rectTransform;
                row.SetTop(i * 62f, 54f);
                UIKit.FrameBorder(row, 10, i == 0 ? UIKit.Accent : UIKit.Border);

                string line = $"<b>#{i + 1}</b>   {f.displayName}  <color=#0FD6FF>[{f.Arch.name}]</color>";
                UIKit.Label(row, line, 20, TextAnchor.MiddleLeft, UIKit.TextC, true).rectTransform.SetTop(0f, 54f, 18f);

                string stats = $"НОКАУТЫ: <b>{f.kills}</b>   ·   УРОН: <b>{Mathf.RoundToInt(f.damageDealt)}</b>   ·   МАКС. КОМБО: <b>{f.maxCombo}x</b>   ·   ЖИЗНИ: <b>{f.stocks}</b>";
                UIKit.Label(row, stats, 17, TextAnchor.MiddleRight, UIKit.TextDim).rectTransform.SetTop(0f, 54f, 18f);
            }
        }
    }
}
