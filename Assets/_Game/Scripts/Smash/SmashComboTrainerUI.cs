using UnityEngine;
using UnityEngine.UI;

namespace FPS.Smash
{
    /// <summary>
    /// Interactive Gothic Mortal Kombat "Combo School" (Школа Комбо) panel for Smash Training Mode.
    /// Features up to 8-step combo timelines with phase tags, live MK Timing Window Bar,
    /// FIFO Dial-a-Combo queue preview, live Input Log strip, and one-click Auto-Demo [H]!
    /// </summary>
    public class SmashComboTrainerUI : MonoBehaviour
    {
        const int MaxStepRows = 8;

        static readonly Color GothicBg = new Color(0.065f, 0.048f, 0.052f, 0.95f);
        static readonly Color GothicDark = new Color(0.028f, 0.020f, 0.022f, 0.96f);
        static readonly Color GothicGold = new Color(0.76f, 0.58f, 0.26f, 0.95f);
        static readonly Color GothicGoldBright = new Color(1.00f, 0.82f, 0.34f, 1.00f);
        static readonly Color GothicBlood = new Color(0.72f, 0.08f, 0.08f, 1.00f);
        static readonly Color GothicParchment = new Color(0.92f, 0.85f, 0.72f, 1.00f);
        static readonly Color StepDoneBg = new Color(0.11f, 0.32f, 0.16f, 0.92f);
        static readonly Color StepActiveBg = new Color(0.42f, 0.12f, 0.09f, 0.94f);
        static readonly Color StepIdleBg = new Color(0.09f, 0.07f, 0.08f, 0.88f);
        static readonly Color SuccessGreen = new Color(0.45f, 0.96f, 0.52f, 1.00f);
        static readonly Color WarnCoral = new Color(1.00f, 0.50f, 0.36f, 1.00f);
        static readonly Color CyanInfo = new Color(0.55f, 0.86f, 0.98f, 1.00f);

        SmashMode mode;
        GameObject panelRoot;
        GameObject trialContentRoot;
        GameObject emptyContentRoot;

        Text headerTitleText;
        Text masteryText;

        Button[] tierBtns = new Button[3];
        Image[] tierBtnBgs = new Image[3];
        Text[] tierBtnLabels = new Text[3];

        Text comboTitleText;
        Text finisherDescText;

        struct StepRow
        {
            public GameObject go;
            public Image bg;
            public Text iconText;
            public Text inputText;
            public Text moveText;
            public Text phaseText;
        }
        readonly StepRow[] stepRows = new StepRow[MaxStepRows];

        Image windowFill;
        Text windowText;
        Text inputLogText;

        Image feedbackBg;
        Text feedbackText;

        Button demoBtn;
        Image demoBtnBg;
        Text demoBtnLabel;

        float pulseT;

        public static SmashComboTrainerUI Attach(RectTransform hudRoot, SmashMode owner)
        {
            var go = new GameObject("SmashComboTrainerUI", typeof(RectTransform));
            go.transform.SetParent(hudRoot, false);
            var ui = go.AddComponent<SmashComboTrainerUI>();
            ui.Build(owner);
            return ui;
        }

        void Build(SmashMode owner)
        {
            mode = owner;

            var rt = (RectTransform)transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 1f);
            rt.sizeDelta = new Vector2(490f, 650f);
            rt.anchoredPosition = new Vector2(-20f, -54f);

            var panelImg = UIKit.Panel(rt, "ComboSchoolPanel", GothicBg, 6);
            panelRoot = panelImg.gameObject;
            var prt = panelImg.rectTransform;
            UIKit.Fill(prt);
            UIKit.FrameBorder(prt, 6, GothicGold);

            // Header
            headerTitleText = UIKit.Label(prt, "ШКОЛА КОМБО", 15, TextAnchor.UpperLeft, GothicGold, true, FontStyle.Bold);
            headerTitleText.rectTransform.SetTop(10f, 22f, 14f);

            masteryText = UIKit.Label(prt, "Освоено: 0/3", 14, TextAnchor.UpperRight, GothicParchment, true, FontStyle.Bold);
            masteryText.rectTransform.SetTop(10f, 22f, 14f);

            // ---- Active Trials Content (for heroes with unique MK combos)
            var tc = UIKit.Rect("TrialContent", prt);
            UIKit.Fill(tc, 0f, 0f, 0f, 36f);
            trialContentRoot = tc.gameObject;

            // 3 Tier selection tabs
            string[] defaultTabs = { "1. БАЗОВОЕ", "2. ПРОДВИН.", "3. МАСТЕР" };
            for (int i = 0; i < 3; i++)
            {
                int captured = i;
                var btn = UIKit.Button(tc, defaultTabs[i], () => mode.TrainingSelectCombo(captured), UIKit.Style.Normal, 13);
                var brt = (RectTransform)btn.transform;
                brt.anchorMin = brt.anchorMax = new Vector2(0f, 1f);
                brt.pivot = new Vector2(0f, 1f);
                brt.sizeDelta = new Vector2(149f, 30f);
                brt.anchoredPosition = new Vector2(14f + i * 156f, -4f);
                tierBtns[i] = btn;
                tierBtnBgs[i] = btn.GetComponent<Image>();
                tierBtnLabels[i] = UIKit.LabelOf(btn);
            }

            // Combo Title + Finisher Payoff card
            var infoBox = UIKit.Panel(tc, "FinisherBox", new Color(0.36f, 0.06f, 0.05f, 0.28f), 4).rectTransform;
            infoBox.SetTop(40f, 66f, 14f);
            UIKit.FrameBorder(infoBox, 4, GothicBlood);

            comboTitleText = UIKit.Label(infoBox, "", 15, TextAnchor.UpperLeft, GothicGoldBright, true, FontStyle.Bold);
            comboTitleText.rectTransform.SetTop(6f, 22f, 10f);

            finisherDescText = UIKit.Label(infoBox, "", 11, TextAnchor.UpperLeft, GothicParchment, true);
            finisherDescText.rectTransform.SetTop(28f, 34f, 10f);

            // Live 8-Step Sequence Rows (compact 31px height, 34px stride -> 8 rows = 272px!)
            for (int i = 0; i < MaxStepRows; i++)
            {
                var rowImg = UIKit.Panel(tc, "StepRow_" + i, StepIdleBg, 3);
                var rrt = rowImg.rectTransform;
                rrt.SetTop(112f + i * 34f, 30f, 14f);
                UIKit.FrameBorder(rrt, 3, new Color(0.42f, 0.30f, 0.18f, 0.65f));

                var iconLbl = UIKit.Label(rrt, "1", 14, TextAnchor.MiddleCenter, GothicParchment, true, FontStyle.Bold);
                iconLbl.rectTransform.anchorMin = new Vector2(0f, 0f);
                iconLbl.rectTransform.anchorMax = new Vector2(0f, 1f);
                iconLbl.rectTransform.pivot = new Vector2(0f, 0.5f);
                iconLbl.rectTransform.sizeDelta = new Vector2(28f, 0f);
                iconLbl.rectTransform.anchoredPosition = new Vector2(4f, 0f);

                var inpLbl = UIKit.Label(rrt, "[J]", 13, TextAnchor.MiddleLeft, GothicGoldBright, true, FontStyle.Bold);
                inpLbl.rectTransform.anchorMin = new Vector2(0f, 0f);
                inpLbl.rectTransform.anchorMax = new Vector2(0f, 1f);
                inpLbl.rectTransform.pivot = new Vector2(0f, 0.5f);
                inpLbl.rectTransform.sizeDelta = new Vector2(138f, 0f);
                inpLbl.rectTransform.anchoredPosition = new Vector2(34f, 0f);

                var mvLbl = UIKit.Label(rrt, "", 12, TextAnchor.MiddleLeft, GothicParchment, true);
                mvLbl.rectTransform.anchorMin = new Vector2(0f, 0f);
                mvLbl.rectTransform.anchorMax = new Vector2(1f, 1f);
                mvLbl.rectTransform.offsetMin = new Vector2(174f, 0f);
                mvLbl.rectTransform.offsetMax = new Vector2(-98f, 0f);

                var phLbl = UIKit.Label(rrt, "", 11, TextAnchor.MiddleRight, GothicGold, true, FontStyle.Bold);
                phLbl.rectTransform.anchorMin = new Vector2(1f, 0f);
                phLbl.rectTransform.anchorMax = new Vector2(1f, 1f);
                phLbl.rectTransform.pivot = new Vector2(1f, 0.5f);
                phLbl.rectTransform.sizeDelta = new Vector2(92f, 0f);
                phLbl.rectTransform.anchoredPosition = new Vector2(-8f, 0f);

                stepRows[i] = new StepRow
                {
                    go = rowImg.gameObject,
                    bg = rowImg,
                    iconText = iconLbl,
                    inputText = inpLbl,
                    moveText = mvLbl,
                    phaseText = phLbl,
                };
            }

            // Live MK Timing Window Bar + Dial-a-Combo Queue Strip
            var winTrack = UIKit.Panel(tc, "WindowBar", GothicDark, 3).rectTransform;
            winTrack.SetTop(390f, 28f, 14f);
            UIKit.FrameBorder(winTrack, 3, new Color(0.45f, 0.34f, 0.18f, 0.85f));
            windowFill = UIKit.Solid(winTrack, "WindowFill", new Color(0.20f, 0.62f, 0.30f, 0.75f));
            UIKit.Fill(windowFill.rectTransform, 1f, 1f, 1f, 1f);
            windowFill.rectTransform.anchorMax = new Vector2(0f, 1f);
            windowText = UIKit.Label(winTrack, "МК-ОЧЕРЕДЬ: набивай серию заранее ИЛИ в спокойном ритме", 11, TextAnchor.MiddleCenter, GothicParchment, true, FontStyle.Bold);
            UIKit.Fill(windowText.rectTransform, 6f, 0f, 6f, 0f);

            // Live MK Input Log Strip (last 7 pressed commands)
            var logBox = UIKit.Panel(tc, "InputLogBox", new Color(0.04f, 0.03f, 0.035f, 0.92f), 3).rectTransform;
            logBox.SetTop(424f, 26f, 14f);
            UIKit.FrameBorder(logBox, 3, new Color(0.32f, 0.24f, 0.16f, 0.70f));
            inputLogText = UIKit.Label(logBox, "ВВОД: —", 11, TextAnchor.MiddleLeft, CyanInfo, true, FontStyle.Bold);
            UIKit.Fill(inputLogText.rectTransform, 10f, 0f, 10f, 0f);

            // Live Coaching / Feedback Strip
            var fbImg = UIKit.Panel(tc, "FeedbackBox", GothicDark, 4);
            feedbackBg = fbImg;
            var fbrt = fbImg.rectTransform;
            fbrt.SetTop(456f, 58f, 14f);
            UIKit.FrameBorder(fbrt, 4, GothicGold);
            feedbackText = UIKit.Label(fbrt, "", 12, TextAnchor.MiddleLeft, GothicParchment, true);
            UIKit.Fill(feedbackText.rectTransform, 10f, 4f, 10f, 4f);

            // Bottom Quick Action Buttons: Reset [G] | Auto-Demo [H] | Prev [ | Next ]
            var btnReset = UIKit.Button(tc, "Сброс [G]", () => mode.TrainingResetForCombo(), UIKit.Style.Primary, 13);
            var rbrt = (RectTransform)btnReset.transform;
            rbrt.anchorMin = rbrt.anchorMax = rbrt.pivot = new Vector2(0f, 0f);
            rbrt.sizeDelta = new Vector2(142f, 38f);
            rbrt.anchoredPosition = new Vector2(14f, 12f);

            demoBtn = UIKit.Button(tc, "▶ Демо [H]", () => mode.TrainingToggleComboDemo(), UIKit.Style.Normal, 13);
            var dbrt = (RectTransform)demoBtn.transform;
            dbrt.anchorMin = dbrt.anchorMax = dbrt.pivot = new Vector2(0f, 0f);
            dbrt.sizeDelta = new Vector2(144f, 38f);
            dbrt.anchoredPosition = new Vector2(164f, 12f);
            demoBtnBg = demoBtn.GetComponent<Image>();
            demoBtnLabel = UIKit.LabelOf(demoBtn);

            var btnPrev = UIKit.Button(tc, "◀ [", () => mode.TrainingCycleCombo(-1), UIKit.Style.Normal, 13);
            var pbrt = (RectTransform)btnPrev.transform;
            pbrt.anchorMin = pbrt.anchorMax = pbrt.pivot = new Vector2(1f, 0f);
            pbrt.sizeDelta = new Vector2(78f, 38f);
            pbrt.anchoredPosition = new Vector2(-100f, 12f);

            var btnNext = UIKit.Button(tc, "] ▶", () => mode.TrainingCycleCombo(1), UIKit.Style.Normal, 13);
            var nbrt = (RectTransform)btnNext.transform;
            nbrt.anchorMin = nbrt.anchorMax = nbrt.pivot = new Vector2(1f, 0f);
            nbrt.sizeDelta = new Vector2(78f, 38f);
            nbrt.anchoredPosition = new Vector2(-14f, 12f);

            // ---- Fallback Content (for the 7 heroes whose MK combo trials come next)
            var ec = UIKit.Rect("EmptyContent", prt);
            UIKit.Fill(ec, 14f, 14f, 14f, 44f);
            emptyContentRoot = ec.gameObject;

            var emptyLbl = UIKit.Label(ec,
                "Длинные MK-комбо для этого бойца будут добавлены после твоего теста первых 4!\n\n" +
                "<color=#E6B85C><b>Сейчас готовы 12 длинных MK-комбо (4–8 шагов) с очередью ввода и Авто-Демо у 4 бойцов:</b></color>\n" +
                "• <b>Инквизитор</b> — Крест (4), Восходящая казнь (6), Иай: 7 печатей (7)\n" +
                "• <b>Палач</b> — Пролом костей (4), Молот и наковальня (6), Казнь (7)\n" +
                "• <b>Оборотень</b> — Кровавый шквал (5), Хищник (6), Спираль луны (8)\n" +
                "• <b>Жнец Костей</b> — Приговор цепи (5), Удар из мглы (6), Коса мира (8)\n\n" +
                "Переключись на одного из них кнопкой ниже или цифрами <b>[1] [2] [3] [5]</b>:",
                13, TextAnchor.UpperLeft, GothicParchment, true);
            emptyLbl.rectTransform.SetTop(8f, 290f, 4f);

            (FighterId fid, string label)[] protoHeroes =
            {
                (FighterId.Ronin, "1 · Инквизитор"),
                (FighterId.Titan, "2 · Палач"),
                (FighterId.Spark, "3 · Оборотень"),
                (FighterId.Phantom, "5 · Жнец Костей"),
            };
            for (int i = 0; i < protoHeroes.Length; i++)
            {
                var capturedId = protoHeroes[i].fid;
                int row = i / 2;
                int col = i % 2;
                var hb = UIKit.Button(ec, protoHeroes[i].label, () => mode.TrainingSwitchFighter(capturedId), UIKit.Style.Primary, 14);
                var hrt = (RectTransform)hb.transform;
                hrt.anchorMin = hrt.anchorMax = hrt.pivot = new Vector2(0f, 0f);
                hrt.sizeDelta = new Vector2(222f, 42f);
                hrt.anchoredPosition = new Vector2(col * 236f, row == 0 ? 72f : 20f);
            }

            panelRoot.SetActive(false);
        }

        public void Tick(SmashSim sim, float dt, bool visible)
        {
            if (!panelRoot) return;
            bool show = visible && sim != null && sim.IsTraining && sim.Fighters.Count > 0;
            if (panelRoot.activeSelf != show) panelRoot.SetActive(show);
            if (!show) return;

            pulseT += dt;
            var me = sim.Fighters[0];
            var cs = me.comboState;
            var combos = SmashComboDB.GetCombos(me.fighterId);

            headerTitleText.text = $"ШКОЛА КОМБО  ·  {me.Arch.name}";

            bool hasTrials = combos.Length > 0;
            if (trialContentRoot.activeSelf != hasTrials) trialContentRoot.SetActive(hasTrials);
            if (emptyContentRoot.activeSelf == hasTrials) emptyContentRoot.SetActive(!hasTrials);

            if (!hasTrials)
            {
                masteryText.text = "Скоро";
                masteryText.color = new Color(0.75f, 0.70f, 0.62f, 0.85f);
                return;
            }

            int learnedCount = SmashComboDB.CountLearned(me.fighterId);
            masteryText.text = $"Освоено: {learnedCount} / {combos.Length}";
            masteryText.color = learnedCount >= combos.Length ? SuccessGreen : GothicGoldBright;

            cs.selectedTrialIdx = Mathf.Clamp(cs.selectedTrialIdx, 0, combos.Length - 1);
            var active = combos[cs.selectedTrialIdx];

            // Refresh tabs
            string[] shortTiers = { "1. БАЗОВОЕ", "2. ПРОДВИН.", "3. МАСТЕР" };
            for (int i = 0; i < 3; i++)
            {
                bool exists = i < combos.Length;
                tierBtns[i].gameObject.SetActive(exists);
                if (!exists) continue;
                bool isSel = i == cs.selectedTrialIdx;
                bool learned = SmashComboDB.IsLearned(combos[i].id);
                tierBtnLabels[i].text = (learned ? "✓ " : "") + shortTiers[i];
                tierBtnLabels[i].color = isSel ? GothicGoldBright : (learned ? SuccessGreen : GothicParchment);
                if (tierBtnBgs[i])
                    tierBtnBgs[i].color = isSel ? new Color(0.46f, 0.12f, 0.09f, 0.96f) : new Color(0.11f, 0.09f, 0.10f, 0.90f);
            }

            // Refresh Combo Title + Step Count + Finisher Payoff
            bool activeLearned = SmashComboDB.IsLearned(active.id);
            string learnedBadge = activeLearned ? "  <color=#72F584>✓ ОСВОЕНО</color>" : $"  <color=#D8A650>({active.steps.Length} ш.)</color>";
            comboTitleText.text = $"{active.name}{learnedBadge}";
            finisherDescText.text = $"<color=#E6B85C><b>ФИНИШЕР:</b></color> {active.finisherDesc}";

            // Live 8-Step Sequence Highlighting
            int matched = cs.celebrateT > 0f ? active.steps.Length : Mathf.Clamp(cs.trialMatchedSteps, 0, active.steps.Length);
            float pulse = 0.5f + 0.5f * Mathf.Sin(pulseT * 7.5f);

            for (int i = 0; i < MaxStepRows; i++)
            {
                bool showRow = i < active.steps.Length;
                if (stepRows[i].go.activeSelf != showRow) stepRows[i].go.SetActive(showRow);
                if (!showRow) continue;

                var step = active.steps[i];
                bool isDone = i < matched;
                bool isNext = i == matched && cs.celebrateT <= 0f;

                stepRows[i].inputText.text = $"[{step.inputHint}]";
                stepRows[i].moveText.text = step.moveLabel;
                stepRows[i].phaseText.text = step.phaseTag;

                if (isDone)
                {
                    stepRows[i].bg.color = StepDoneBg;
                    stepRows[i].iconText.text = "✓";
                    stepRows[i].iconText.color = SuccessGreen;
                    stepRows[i].inputText.color = SuccessGreen;
                    stepRows[i].moveText.color = Color.white;
                    stepRows[i].phaseText.color = SuccessGreen;
                }
                else if (isNext)
                {
                    stepRows[i].bg.color = Color.Lerp(StepActiveBg, new Color(0.62f, 0.20f, 0.11f, 0.96f), pulse * 0.65f);
                    stepRows[i].iconText.text = "▶";
                    stepRows[i].iconText.color = GothicGoldBright;
                    stepRows[i].inputText.color = GothicGoldBright;
                    stepRows[i].moveText.color = Color.white;
                    stepRows[i].phaseText.color = step.role == ComboStepRole.Finisher ? WarnCoral : GothicGoldBright;
                }
                else
                {
                    stepRows[i].bg.color = StepIdleBg;
                    stepRows[i].iconText.text = (i + 1).ToString();
                    stepRows[i].iconText.color = new Color(0.68f, 0.62f, 0.54f, 0.8f);
                    stepRows[i].inputText.color = new Color(0.84f, 0.72f, 0.44f, 0.85f);
                    stepRows[i].moveText.color = new Color(0.78f, 0.72f, 0.64f, 0.82f);
                    stepRows[i].phaseText.color = step.role == ComboStepRole.Finisher
                        ? new Color(0.95f, 0.42f, 0.28f, 0.90f)
                        : new Color(0.76f, 0.64f, 0.42f, 0.72f);
                }
            }

            // Live MK Timing Window Bar + FIFO Dial-a-Combo Queue Preview
            float winFrac = cs.comboWindowMaxT > 0.01f ? Mathf.Clamp01(cs.comboWindowRemT / cs.comboWindowMaxT) : 0f;
            windowFill.rectTransform.anchorMax = new Vector2(winFrac, 1f);
            windowFill.color = winFrac > 0.45f
                ? new Color(0.20f, 0.64f, 0.28f, 0.82f)
                : winFrac > 0.20f
                    ? new Color(0.82f, 0.58f, 0.16f, 0.86f)
                    : new Color(0.84f, 0.22f, 0.16f, 0.88f);

            string queuePreview = SmashComboSystem.FormatDialQueuePreview(cs);
            if (!string.IsNullOrEmpty(queuePreview))
            {
                windowText.text = $"ОЧЕРЕДЬ (MK):  {queuePreview}";
                windowText.color = GothicGoldBright;
            }
            else if (cs.comboWindowRemT > 0.02f)
            {
                windowText.text = $"ОКНО ПРОДОЛЖЕНИЯ:  {cs.comboWindowRemT:F2}с  (жми следующий шаг!)";
                windowText.color = Color.white;
            }
            else
            {
                windowText.text = "MK-БУФЕР: жми по ударам или на 1 шаг вперёд (без задержек!)";
                windowText.color = new Color(0.82f, 0.76f, 0.66f, 0.85f);
            }

            // Live MK Input Log Strip
            if (cs.inputLogCount > 0)
            {
                string log = "ВВОД:  ";
                for (int i = 0; i < cs.inputLogCount; i++)
                {
                    if (i > 0) log += "  →  ";
                    bool newest = i == cs.inputLogCount - 1;
                    log += newest ? $"<color=#FFD156>[{cs.inputLog[i]}]</color>" : $"[{cs.inputLog[i]}]";
                }
                inputLogText.text = log;
            }
            else
            {
                inputLogText.text = "ВВОД:  <color=#8C8274>нажми клавишу удара или [H] для Авто-Демо</color>";
            }

            // Update Auto-Demo button state
            if (demoBtnLabel)
            {
                demoBtnLabel.text = cs.demoActive ? "■ Стоп [H]" : "▶ Демо [H]";
                demoBtnLabel.color = cs.demoActive ? GothicGoldBright : GothicParchment;
            }
            if (demoBtnBg)
                demoBtnBg.color = cs.demoActive
                    ? Color.Lerp(new Color(0.54f, 0.16f, 0.08f, 0.96f), new Color(0.74f, 0.28f, 0.10f, 0.96f), pulse)
                    : new Color(0.14f, 0.12f, 0.13f, 0.94f);

            // Live Coaching / Feedback Strip
            if (cs.celebrateT > 0f)
            {
                feedbackBg.color = Color.Lerp(new Color(0.12f, 0.36f, 0.16f, 0.96f), new Color(0.28f, 0.46f, 0.14f, 0.96f), pulse);
                feedbackText.color = SuccessGreen;
                feedbackText.text = $"<b>★ КОМБО «{active.name}» ОСВОЕНО! ★</b>\nНажми <b>[ ] ]</b> для следующего или <b>[G]</b> чтобы повторить";
            }
            else if (cs.trialFeedbackT > 0f && !string.IsNullOrEmpty(cs.trialFeedback))
            {
                feedbackBg.color = cs.trialFeedbackSuccess
                    ? new Color(0.12f, 0.34f, 0.16f, 0.95f)
                    : cs.trialFeedbackError
                        ? new Color(0.36f, 0.10f, 0.08f, 0.95f)
                        : new Color(0.26f, 0.16f, 0.06f, 0.95f);
                feedbackText.color = cs.trialFeedbackSuccess ? SuccessGreen : cs.trialFeedbackError ? WarnCoral : GothicGoldBright;
                feedbackText.text = $"<b>{cs.trialFeedback}</b>";
            }
            else
            {
                feedbackBg.color = GothicDark;
                feedbackText.color = GothicParchment;
                feedbackText.text = $"<color=#D8A650><b>ПОДСКАЗКА:</b></color> {active.startTip}";
            }
        }
    }
}
