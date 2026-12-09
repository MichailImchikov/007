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
        FighterId lastGuideFighter = (FighterId)255;
        RectTransform cardsBar, overheadLayer, endRowsRoot;
        Text endTitleText;

        class FighterCard
        {
            public RectTransform root;
            public Image accentBar, hpFill, hpDrain, ultFill, cardBg;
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

            // ---- Top Match Header Pill
            var topPill = UIKit.Panel(root, "TopHeader", new Color(0.03f, 0.045f, 0.07f, 0.86f), 12).rectTransform;
            topPill.anchorMin = topPill.anchorMax = topPill.pivot = new Vector2(0.5f, 1f);
            topPill.sizeDelta = new Vector2(360f, 68f);
            topPill.anchoredPosition = new Vector2(0f, -14f);
            UIKit.FrameBorder(topPill, 12, UIKit.Border);

            timerText = UIKit.Label(topPill, "04:00", 34, TextAnchor.UpperCenter, UIKit.TextC, true, FontStyle.Bold);
            UIKit.Fill(timerText.rectTransform, 0f, 22f, 0f, 4f);
            arenaText = UIKit.Label(topPill, SmashSettings.ArenaName(SmashSettings.SelectedArena), 13, TextAnchor.LowerCenter, UIKit.Accent, true);
            UIKit.Fill(arenaText.rectTransform, 0f, 6f, 0f, 0f);

            // Net status / Join code badge (top-right)
            netInfoText = UIKit.Label(root, "", 16, TextAnchor.UpperRight, UIKit.Accent, true);
            netInfoText.rectTransform.anchorMin = netInfoText.rectTransform.anchorMax = netInfoText.rectTransform.pivot = new Vector2(1f, 1f);
            netInfoText.rectTransform.sizeDelta = new Vector2(560f, 44f);
            netInfoText.rectTransform.anchoredPosition = new Vector2(-24f, -18f);

            // ---- Center Dramatic Banner (positioned upper-mid so central combat stays clear)
            bannerBox = UIKit.Panel(root, "BannerBox", new Color(0.02f, 0.03f, 0.055f, 0.84f), 16).gameObject;
            var brt = (RectTransform)bannerBox.transform;
            brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0.5f, 0.76f);
            brt.sizeDelta = new Vector2(720f, 94f);
            UIKit.FrameBorder(brt, 16, UIKit.Accent);
            bannerText = UIKit.Label(brt, "", 46, TextAnchor.MiddleCenter, UIKit.TextC, true, FontStyle.Bold);
            UIKit.Fill(bannerText.rectTransform);
            bannerBox.SetActive(false);

            // ---- Dynamic Combo Callout (right-mid so it never overlaps Training Panel)
            comboBox = UIKit.Panel(root, "ComboBox", new Color(0.04f, 0.055f, 0.09f, 0.82f), 12).gameObject;
            var crt = (RectTransform)comboBox.transform;
            crt.anchorMin = crt.anchorMax = new Vector2(1f, 0.66f);
            crt.pivot = new Vector2(1f, 0.5f);
            crt.sizeDelta = new Vector2(310f, 86f);
            crt.anchoredPosition = new Vector2(-28f, 0f);
            UIKit.FrameBorder(crt, 12, UIKit.AccentCool);
            comboText = UIKit.Label(crt, "", 28, TextAnchor.MiddleCenter, UIKit.AccentCool, true, FontStyle.Bold);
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
            trainingPanel = UIKit.Panel(root, "TrainingPanel", new Color(0.028f, 0.042f, 0.068f, 0.88f), 14).gameObject;
            var rt = (RectTransform)trainingPanel.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(490f, 526f);
            rt.anchoredPosition = new Vector2(20f, -16f);
            UIKit.FrameBorder(rt, 14, UIKit.AccentDim);

            UIKit.Label(rt, "РЕЖИМ ТРЕНИРОВКИ  ·  [Tab] скрыть", 15, TextAnchor.UpperLeft, UIKit.Accent, true, FontStyle.Bold).rectTransform.SetTop(12f, 22f, 16f);

            // Live readout box: last move + combo dmg
            var liveBox = UIKit.Panel(rt, "LiveMoveBox", new Color(0.06f, 0.84f, 1f, 0.10f), 8).rectTransform;
            liveBox.SetTop(38f, 64f, 14f);
            UIKit.FrameBorder(liveBox, 8, UIKit.AccentDim);
            trainingMoveText = UIKit.Label(liveBox, "Нажми J, K, L или Space!", 15, TextAnchor.MiddleLeft, UIKit.TextC, true);
            UIKit.Fill(trainingMoveText.rectTransform, 12f, 4f, 12f, 4f);

            // Fighter moves & beginner combo tips
            trainingGuideText = UIKit.Label(rt, "", 13, TextAnchor.UpperLeft, new Color(0.86f, 0.92f, 0.98f, 0.92f));
            trainingGuideText.rectTransform.SetTop(110f, 282f, 16f);

            // Quick clickable action buttons inside training panel
            var btnDummy = UIKit.Button(rt, "Манекен: Стоит [Y]", () => mode.TrainingCycleDummy(), UIKit.Style.Normal, 14);
            var bdrt = (RectTransform)btnDummy.transform;
            bdrt.anchorMin = bdrt.anchorMax = bdrt.pivot = new Vector2(0f, 0f);
            bdrt.sizeDelta = new Vector2(246f, 36f);
            bdrt.anchoredPosition = new Vector2(14f, 82f);
            trainingDummyBtnLbl = UIKit.LabelOf(btnDummy);

            var btnUlt = UIKit.Button(rt, "Ульта 100% + Сброс [T]", () => mode.TrainingFillUltAndReset(), UIKit.Style.Primary, 14);
            var burt = (RectTransform)btnUlt.transform;
            burt.anchorMin = burt.anchorMax = burt.pivot = new Vector2(1f, 0f);
            burt.sizeDelta = new Vector2(206f, 36f);
            burt.anchoredPosition = new Vector2(-14f, 82f);

            // Quick hero swap strip: Row 1 [1..6], Row 2 [7..0, -] (all 11 fighters)
            string[] shortNames =
            {
                "1 Ронин", "2 Титан", "3 Искра", "4 Арканус", "5 Фантом", "6 Валькир.",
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
            float cardW = Mathf.Min(315f, (1820f - (n - 1) * 14f) / n);
            float totalW = n * cardW + (n - 1) * 14f;
            float startX = -totalW * 0.5f + cardW * 0.5f;

            for (int i = 0; i < fighters.Count; i++)
            {
                var f = fighters[i];
                var card = UIKit.Panel(cardsBar, "Card_" + i, new Color(0.035f, 0.05f, 0.08f, 0.90f), 12).rectTransform;
                card.anchorMin = card.anchorMax = new Vector2(0.5f, 0.5f);
                card.pivot = new Vector2(0.5f, 0.5f);
                card.sizeDelta = new Vector2(cardW, 126f);
                card.anchoredPosition = new Vector2(startX + i * (cardW + 14f), 0f);
                UIKit.FrameBorder(card, 12, f.isLocalHuman ? f.slotColor : UIKit.Border);

                var accent = UIKit.Solid(card, "Accent", f.slotColor);
                accent.rectTransform.anchorMin = new Vector2(0f, 1f);
                accent.rectTransform.anchorMax = new Vector2(1f, 1f);
                accent.rectTransform.pivot = new Vector2(0.5f, 1f);
                accent.rectTransform.sizeDelta = new Vector2(0f, 4f);

                string tag = f.isLocalHuman ? "ВЫ · " : f.isBot ? "БОТ · " : $"P{i + 1} · ";
                var nLbl = UIKit.Label(card, tag + f.displayName, 17, TextAnchor.UpperLeft, UIKit.TextC, true, FontStyle.Bold);
                UIKit.Fill(nLbl.rectTransform, 12f, 0f, 12f, 10f);

                var cLbl = UIKit.Label(card, f.Arch.name, 13, TextAnchor.UpperRight, f.Arch.accentColor, true);
                UIKit.Fill(cLbl.rectTransform, 12f, 0f, 12f, 12f);

                // HP bar track + delayed drain + live fill
                var hpTrack = UIKit.Panel(card, "HpTrack", new Color(0.015f, 0.02f, 0.035f, 0.96f), 6).rectTransform;
                hpTrack.SetTop(38f, 24f, 12f);
                var drain = UIKit.Solid(hpTrack, "Drain", new Color(1f, 0.85f, 0.3f, 0.85f));
                UIKit.Fill(drain.rectTransform, 2f, 2f, 2f, 2f);
                drain.rectTransform.pivot = new Vector2(0f, 0.5f);
                var fill = UIKit.Solid(hpTrack, "Fill", f.slotColor);
                UIKit.Fill(fill.rectTransform, 2f, 2f, 2f, 2f);
                fill.rectTransform.pivot = new Vector2(0f, 0.5f);

                var hpTxt = UIKit.Label(hpTrack, "", 14, TextAnchor.MiddleCenter, Color.white, true, FontStyle.Bold);
                UIKit.Fill(hpTxt.rectTransform);

                // Stock pips row
                int maxPips = Mathf.Clamp(SmashSettings.Stocks, 1, 5);
                var pips = new Image[maxPips];
                for (int p = 0; p < maxPips; p++)
                {
                    var pip = UIKit.Panel(card, "Pip_" + p, f.slotColor, 4);
                    var prt = pip.rectTransform;
                    prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(0f, 0f);
                    prt.sizeDelta = new Vector2(18f, 12f);
                    prt.anchoredPosition = new Vector2(12f + p * 23f, 38f);
                    pips[p] = pip;
                }

                // Ultimate bar at bottom of card
                var ultTrack = UIKit.Panel(card, "UltTrack", new Color(0.015f, 0.02f, 0.035f, 0.96f), 5).rectTransform;
                ultTrack.anchorMin = new Vector2(0f, 0f); ultTrack.anchorMax = new Vector2(1f, 0f);
                ultTrack.pivot = new Vector2(0.5f, 0f);
                ultTrack.sizeDelta = new Vector2(-24f, 22f);
                ultTrack.anchoredPosition = new Vector2(0f, 9f);
                var uFill = UIKit.Solid(ultTrack, "UltFill", f.Arch.accentColor);
                UIKit.Fill(uFill.rectTransform, 1f, 1f, 1f, 1f);
                var uLbl = UIKit.Label(ultTrack, "УЛЬТА 0%", 12, TextAnchor.MiddleCenter, UIKit.TextC, true, FontStyle.Bold);
                uLbl.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, 0.85f);
                UIKit.Fill(uLbl.rectTransform);

                cards.Add(new FighterCard
                {
                    root = card,
                    cardBg = card.GetComponent<Image>(),
                    accentBar = accent,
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
                oh.sizeDelta = new Vector2(110f, 32f);
                var ohLbl = UIKit.Label(oh, f.isLocalHuman ? "▼ ВЫ" : $"▼ P{i + 1}", 13, TextAnchor.UpperCenter, f.slotColor, true, FontStyle.Bold);
                UIKit.Fill(ohLbl.rectTransform, 0f, 10f, 0f, 0f);
                var ohTrack = UIKit.Panel(oh, "OHBar", new Color(0f, 0f, 0f, 0.65f), 3).rectTransform;
                ohTrack.anchorMin = new Vector2(0.12f, 0f); ohTrack.anchorMax = new Vector2(0.88f, 0f);
                ohTrack.pivot = new Vector2(0.5f, 0f); ohTrack.sizeDelta = new Vector2(0f, 7f); ohTrack.anchoredPosition = new Vector2(0f, 2f);
                var ohFill = UIKit.Solid(ohTrack, "OHFill", f.slotColor);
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

            // Training panel live readout
            if (trainingPanel)
            {
                bool showTr = sim.IsTraining && trainingGuideVisible;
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
                            FighterId.Ronin => "J → J → W+J (подброс) → Space → W+L (вихрь)!",
                            FighterId.Titan => "A/D+K (удар в стену!) → A/D+L (таран) → S+L (волна)!",
                            FighterId.Spark => "J → J → W+J → Space → J → W+L (воздушное комбо)!",
                            FighterId.Phantom => "A/D+L (Крюк тянет!) → W+J → Space → W+L (Шаг за спину)!",
                            FighterId.Valkyrie => "S+L (Молния!) → W+L (Полёт WASD) → L (Град копий в воздухе)!",
                            FighterId.Pyro => "A/D+L (Граната!) → L (Огнемёт) → W+L (Рокет-джамп + поджог)!",
                            FighterId.Frost => "S+L (Заморозка!) → A/D+K (Раскол +35% урона!) → W+L (Гейзер)!",
                            FighterId.Vector => "L (Рейлган с отдачей) → A/D+L (Сальто-залп) → W+L (Гарпун)!",
                            FighterId.Chronos => "S+L (Купол замедления) → A/D+L (Блинк) → W+L (Откат +110 HP)!",
                            FighterId.Berserk => "S+L (Рёв Ярости!) → A/D+L (Прорыв) → J → J → W+L (Штопор)!",
                            _ => "S+L (Грави-мина) → L (3 наводящихся орба) → A/D+L (Лазер)!",
                        };
                        trainingGuideText.text =
                            $"<b><color=#0FD6FF>ОСНОВЫ:</color></b>\n" +
                            $"• <b>J</b> (ЛКМ) — быстрые удары (жми 3 раза = комбо!) · <b>A+A/D+D</b> — кувырок\n" +
                            $"• <b>W+J</b> — подброс · <b>K</b> (ПКМ) — тяжёлый · <b>L</b> (Q) + <b>W/A/S/D</b> — спецы\n" +
                            $"• <b>Shift / E</b> в момент удара — <b>ПАРИРОВАНИЕ + КОНТРАТАКА!</b>\n\n" +
                            $"<b><color=#FFBD42>ПОПРОБУЙ КОМБО ({me.Arch.name}):</color></b>\n" +
                            $"<i>{comboTip}</i>\n\n" +
                            $"<b><color=#0FD6FF>СПЕЦПРИЁМЫ ({me.Arch.name}):</color></b>\n" +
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

            // Combo Callout
            if (comboBox && comboText)
            {
                if (comboDisplayT > 0f)
                {
                    comboDisplayT -= dt;
                    comboBox.SetActive(true);
                    string rank = comboDisplayCount >= 8 ? "ЛЕГЕНДАРНО!" : comboDisplayCount >= 5 ? "ОГОНЬ!" : "КОМБО!";
                    comboText.text = $"<b>{comboDisplayCount}x</b> {rank}\n<size=15>{comboDisplayOwner}</size>";
                    comboText.color = comboDisplayColor;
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
                c.hpFill.color = hp01 < 0.25f ? UIKit.Bad : f.slotColor;
                string buffTag = "";
                if (f.powerBuffT > 0.1f) buffTag += $"  <color=#FF6238><b>УРОН {Mathf.CeilToInt(f.powerBuffT)}с</b></color>";
                if (f.speedBuffT > 0.1f) buffTag += $"  <color=#1EE8FF><b>СКОР {Mathf.CeilToInt(f.speedBuffT)}с</b></color>";
                if (f.freezeT > 0.1f) buffTag += "  <color=#76ECFF><b>ЛЁД</b></color>";
                else if (f.chillT > 0.1f) buffTag += "  <color=#96E0FF><b>ХОЛОД</b></color>";
                if (f.burnT > 0.1f) buffTag += "  <color=#FF7822><b>ОГОНЬ</b></color>";
                if (f.fighterId == FighterId.Berserk && hp01 < 0.78f && !f.Eliminated)
                {
                    int ragePct = Mathf.RoundToInt((1f - hp01) * 45f);
                    if (ragePct >= 10) buffTag += $"  <color=#FF3846><b>ЯРОСТЬ +{ragePct}%</b></color>";
                }
                c.hpNumText.text = f.Eliminated ? "ВЫБЫЛ" : $"{Mathf.CeilToInt(f.hp)} / {Mathf.CeilToInt(f.maxHp)}{buffTag}";
                c.cardBg.color = f.Eliminated ? new Color(0.03f, 0.03f, 0.04f, 0.55f) : new Color(0.035f, 0.05f, 0.08f, 0.90f);

                for (int p = 0; p < c.stockPips.Length; p++)
                    c.stockPips[p].color = p < f.stocks ? f.slotColor : new Color(1f, 1f, 1f, 0.12f);

                c.ultFill.rectTransform.anchorMax = new Vector2(u01, 1f);
                bool ultReady = u01 >= 0.995f && !f.Eliminated;
                if (ultReady)
                {
                    float pulse = 0.72f + Mathf.Sin(Time.unscaledTime * 10f) * 0.28f;
                    c.ultFill.color = Color.Lerp(f.Arch.accentColor, Color.white, pulse * 0.45f);
                    c.ultLabel.text = f.isLocalHuman ? "★ УЛЬТА ГОТОВА [R/F] ★" : "★ УЛЬТА ГОТОВА ★";
                }
                else
                {
                    c.ultFill.color = f.Arch.accentColor * 0.78f;
                    c.ultLabel.text = $"УЛЬТА {Mathf.FloorToInt(f.ultCharge)}%";
                }

                // Overhead screen projection
                var oh = markers[i];
                if (f.Alive && cam)
                {
                    Vector3 wp = new Vector3(f.pos.x, f.pos.y + 2.25f * f.Arch.heightScale, 0f);
                    Vector3 sp = cam.WorldToScreenPoint(wp);
                    bool vis = sp.z > 0.1f;
                    oh.root.gameObject.SetActive(vis);
                    if (vis)
                    {
                        RectTransformUtility.ScreenPointToLocalPointInRectangle(overheadLayer, sp, null, out var lp);
                        oh.root.anchoredPosition = lp;
                        oh.hpFill.rectTransform.anchorMax = new Vector2(hp01, 1f);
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
