using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace FPS.Smash
{
    /// <summary>
    /// Smash Arena Character & Match Select Lobby Panel inside MainMenu:
    /// - 4 starter fighters with live animated 3D RenderTexture preview (idle + attack showcase!)
    /// - Stat bars, archetype tags, and full directional special & ultimate descriptions
    /// - Arena selector (3 arenas), Solo / LAN / Internet (Unity Relay), Bots (1–5, up to 6 fighters), Lives, Difficulty
    /// </summary>
    public static class SmashLobbyUI
    {
        static int netLaunchMode; // 0 Solo, 1 LAN, 2 Internet Relay
        static readonly string[] NetLaunchNames = { "Одиночная (с ботами)", "Создать LAN", "Создать Интернет" };
        static readonly string[] DiffNames = { "Легко", "Нормально", "Сложно" };

        public static void Open(RectTransform canvasRoot, Action<int> onLaunch)
        {
            var panel = MenuPanel.Create(canvasRoot, "2.5D ПЛАТФОРМ-ФАЙТИНГ  ·  ВЫБОР БОЙЦА", new Vector2(1660f, 920f), out var body);

            // Live 3D Fighter Preview Studio (far off-world, rendered to RenderTexture)
            var previewStudio = new GameObject("SmashLobbyPreviewStudio");
            var studioComp = previewStudio.AddComponent<SmashLobbyPreview>();
            panel.onClose = () =>
            {
                if (previewStudio) UnityEngine.Object.Destroy(previewStudio);
            };

            // ============================================================ LEFT: ROSTER CARDS (11 fighters, scrollable 2-col grid)
            var leftCol = UIKit.Rect("RosterCol", body);
            UIKit.Span(leftCol, 0f, 0f, 0.35f, 1f);
            leftCol.offsetMax = new Vector2(-12f, 0f);

            var roster = SmashRoster.All;
            UIKit.Label(leftCol, $"ВЫБЕРИТЕ БОЙЦА ({roster.Length})", 17, TextAnchor.UpperLeft, UIKit.Accent, true, FontStyle.Bold).rectTransform.SetTop(0f, 28f);

            var rosterHolder = UIKit.Rect("RosterScrollHolder", leftCol);
            UIKit.Fill(rosterHolder, 0f, 0f, 0f, 34f);
            var rosterList = UIKit.ScrollList(rosterHolder, 10f, 4f);

            var cardBorders = new List<(FighterId id, Image border)>();
            Text nameLbl = null, titleLbl = null, descLbl = null, movesLbl = null, arenaDescLbl = null;
            Image[] statBars = new Image[4];

            // Scrollable 2-column grid of fighter cards
            for (int r = 0; r < roster.Length; r += 2)
            {
                var rowGo = UIKit.Rect("Row_" + (r / 2), rosterList);
                var rowLe = rowGo.gameObject.AddComponent<LayoutElement>();
                rowLe.preferredHeight = 166f;
                rowLe.minHeight = 166f;

                for (int col = 0; col < 2 && r + col < roster.Length; col++)
                {
                    var arch = roster[r + col];
                    var card = UIKit.Panel(rowGo, "Fighter_" + arch.id, new Color(0.04f, 0.058f, 0.09f, 0.96f), 11).rectTransform;
                    card.anchorMin = new Vector2(col == 0 ? 0f : 0.51f, 0f);
                    card.anchorMax = new Vector2(col == 0 ? 0.49f : 1f, 1f);
                    card.offsetMin = Vector2.zero;
                    card.offsetMax = Vector2.zero;

                    var stripe = UIKit.Solid(card, "Stripe", arch.accentColor);
                    stripe.rectTransform.anchorMin = new Vector2(0f, 0f);
                    stripe.rectTransform.anchorMax = new Vector2(0f, 1f);
                    stripe.rectTransform.pivot = new Vector2(0f, 0.5f);
                    stripe.rectTransform.sizeDelta = new Vector2(5f, 0f);

                    UIKit.Label(card, arch.name, 19, TextAnchor.UpperLeft, UIKit.TextC, true, FontStyle.Bold).rectTransform.SetTop(9f, 24f, 14f);
                    UIKit.Label(card, arch.archetypeTag, 11, TextAnchor.UpperLeft, arch.accentColor, true, FontStyle.Bold).rectTransform.SetTop(34f, 16f, 14f);
                    UIKit.Label(card, arch.title + $" · {Mathf.RoundToInt(arch.maxHp)} HP", 12, TextAnchor.UpperLeft, UIKit.TextDim).rectTransform.SetTop(51f, 18f, 14f);
                    UIKit.Label(card, arch.description, 12, TextAnchor.UpperLeft, new Color(0.82f, 0.88f, 0.95f, 0.84f)).rectTransform.SetTop(72f, 88f, 14f);

                    var bd = UIKit.FrameBorder(card, 11, UIKit.Border);
                    cardBorders.Add((arch.id, bd));

                    var btn = card.gameObject.AddComponent<Button>();
                    btn.transition = Selectable.Transition.None;
                    var captured = arch.id;
                    btn.onClick.AddListener(() =>
                    {
                        ProcAudio.Play(Sfx.Switch, 0.5f);
                        SmashSettings.LocalFighter = captured;
                        RefreshSelected();
                    });
                }
            }

            // ============================================================ MIDDLE: LIVE 3D STAGE + MOVESET
            var midCol = UIKit.Panel(body, "PreviewCol", new Color(0.025f, 0.036f, 0.056f, 0.96f), 14).rectTransform;
            UIKit.Span(midCol, 0.35f, 0f, 0.67f, 1f);
            midCol.offsetMin = new Vector2(8f, 0f);
            midCol.offsetMax = new Vector2(-8f, 0f);
            UIKit.FrameBorder(midCol, 14, UIKit.Border);

            var rtRaw = UIKit.Rect("Preview3D", midCol);
            rtRaw.SetTop(10f, 370f, 10f);
            var rawImg = rtRaw.gameObject.AddComponent<RawImage>();
            rawImg.texture = studioComp.Init();
            rawImg.raycastTarget = false;

            var animBtn = UIKit.Button(midCol, "ПОКАЗАТЬ ПРИЁМ", () => studioComp.PlayShowcaseAttack(), UIKit.Style.Normal, 15);
            var abrt = (RectTransform)animBtn.transform;
            abrt.anchorMin = abrt.anchorMax = abrt.pivot = new Vector2(1f, 1f);
            abrt.sizeDelta = new Vector2(168f, 34f);
            abrt.anchoredPosition = new Vector2(-16f, -16f);

            nameLbl = UIKit.Label(midCol, "", 32, TextAnchor.UpperLeft, UIKit.TextC, true, FontStyle.Bold);
            nameLbl.rectTransform.SetTop(386f, 40f, 18f);
            titleLbl = UIKit.Label(midCol, "", 15, TextAnchor.UpperRight, UIKit.Accent, true);
            titleLbl.rectTransform.SetTop(396f, 26f, 18f);

            // 4 stat bars
            string[] statNames = { "СКОРОСТЬ", "СИЛА", "КОМБО", "ЗАЩИТА" };
            for (int s = 0; s < 4; s++)
            {
                float y = 434f + s * 28f;
                UIKit.Label(midCol, statNames[s], 13, TextAnchor.MiddleLeft, UIKit.TextDim, true).rectTransform.SetTop(y, 22f, 18f);
                var trk = UIKit.Panel(midCol, "StatTrk_" + s, new Color(0.08f, 0.11f, 0.16f, 1f), 4).rectTransform;
                trk.anchorMin = new Vector2(0f, 1f); trk.anchorMax = new Vector2(1f, 1f); trk.pivot = new Vector2(0.5f, 1f);
                trk.offsetMin = new Vector2(120f, -(y + 18f)); trk.offsetMax = new Vector2(-18f, -(y + 4f));
                var fill = UIKit.Solid(trk, "Fill", UIKit.Accent);
                UIKit.Fill(fill.rectTransform, 1f, 1f, 1f, 1f);
                statBars[s] = fill;
            }

            UIKit.Label(midCol, "ПРИЁМЫ И УЛЬТА", 14, TextAnchor.UpperLeft, UIKit.Accent, true, FontStyle.Bold).rectTransform.SetTop(554f, 22f, 18f);
            movesLbl = UIKit.Label(midCol, "", 14, TextAnchor.UpperLeft, new Color(0.86f, 0.92f, 0.98f, 0.9f));
            movesLbl.rectTransform.SetTop(578f, 195f, 18f);

            // ============================================================ RIGHT: ARENA, PLAYERS & LAUNCH
            var rightCol = UIKit.Panel(body, "SettingsCol", new Color(0.035f, 0.048f, 0.075f, 0.94f), 14).rectTransform;
            UIKit.Span(rightCol, 0.67f, 0f, 1f, 1f);
            rightCol.offsetMin = new Vector2(12f, 0f);
            UIKit.FrameBorder(rightCol, 14, UIKit.Border);

            var listHolder = UIKit.Rect("SettingsList", rightCol);
            UIKit.Fill(listHolder, 18f, 174f, 18f, 18f);
            var list = UIKit.ScrollList(listHolder, 8f, 4f);

            UIKit.Header(list, "Арена и правила");
            UIKit.SelectorRow(list, "Арена", 6, () => (int)SmashSettings.SelectedArena, i =>
            {
                SmashSettings.SelectedArena = (ArenaId)i;
                if (arenaDescLbl) arenaDescLbl.text = SmashSettings.ArenaDesc(SmashSettings.SelectedArena);
            }, i => SmashSettings.ArenaName((ArenaId)i));

            arenaDescLbl = UIKit.Label(list, SmashSettings.ArenaDesc(SmashSettings.SelectedArena), 15, TextAnchor.MiddleLeft, UIKit.TextDim);
            arenaDescLbl.gameObject.AddComponent<LayoutElement>().preferredHeight = 46f;

            UIKit.Header(list, "Игроки (до 6 бойцов)");
            UIKit.SelectorRow(list, "Формат", NetLaunchNames.Length, () => netLaunchMode, i => netLaunchMode = i, i => NetLaunchNames[i]);
            UIKit.SelectorRow(list, "Боты", 6, () => SmashSettings.BotCount, i => SmashSettings.BotCount = i, i => i == 0 ? "0 (только игроки)" : $"{i} (всего {i + 1}+)");
            UIKit.SelectorRow(list, "Сложность ботов", 3, () => SmashSettings.Difficulty, i => SmashSettings.Difficulty = i, i => DiffNames[i]);
            UIKit.SelectorRow(list, "Жизни (Stock)", 5, () => SmashSettings.Stocks - 1, i => SmashSettings.Stocks = i + 1, i => (i + 1).ToString());
            UIKit.SelectorRow(list, "Время матча", 5, () => Mathf.Clamp(Mathf.RoundToInt(SmashSettings.MatchTime / 60f) - 2, 0, 4),
                i => SmashSettings.MatchTime = (i + 2) * 60f, i => (i + 2) + " мин");

            descLbl = UIKit.Label(list,
                "Управление: WASD — движение/направление, A+A / D+D — кувырок, Space — прыжок (x2/x3), S+Space — вниз сквозь платформу, J/ЛКМ — лёгкий, K/ПКМ — тяжёлый, L/Q — спец, Shift/E — блок и парирование (контратака!), R/F — Ульта.",
                14, TextAnchor.UpperLeft, new Color(0.72f, 0.84f, 0.96f, 0.78f));
            descLbl.gameObject.AddComponent<LayoutElement>().preferredHeight = 76f;

            var trainBtn = UIKit.Button(rightCol, "ТРЕНИРОВКА (МАНЕКЕН НЕ БЬЁТ)", () =>
            {
                SmashSettings.TrainingMode = true;
                panel.Close();
                onLaunch?.Invoke(0);
            }, UIKit.Style.Normal, 20);
            var trt = (RectTransform)trainBtn.transform;
            trt.anchorMin = new Vector2(0f, 0f); trt.anchorMax = new Vector2(1f, 0f);
            trt.pivot = new Vector2(0.5f, 0f);
            trt.sizeDelta = new Vector2(-36f, 54f);
            trt.anchoredPosition = new Vector2(0f, 102f);

            var launchBtn = UIKit.Button(rightCol, "В БОЙ  ▶", () =>
            {
                SmashSettings.TrainingMode = false;
                if (netLaunchMode == 0 && SmashSettings.BotCount < 1) SmashSettings.BotCount = 1;
                panel.Close();
                onLaunch?.Invoke(netLaunchMode);
            }, UIKit.Style.Primary, 28);
            var lrt = (RectTransform)launchBtn.transform;
            lrt.anchorMin = new Vector2(0f, 0f); lrt.anchorMax = new Vector2(1f, 0f);
            lrt.pivot = new Vector2(0.5f, 0f);
            lrt.sizeDelta = new Vector2(-36f, 68f);
            lrt.anchoredPosition = new Vector2(0f, 22f);

            void RefreshSelected()
            {
                var arch = SmashRoster.Get(SmashSettings.LocalFighter);
                nameLbl.text = arch.name;
                titleLbl.text = arch.title;
                statBars[0].rectTransform.anchorMax = new Vector2(arch.statSpeed / 10f, 1f);
                statBars[1].rectTransform.anchorMax = new Vector2(arch.statPower / 10f, 1f);
                statBars[2].rectTransform.anchorMax = new Vector2(arch.statCombo / 10f, 1f);
                statBars[3].rectTransform.anchorMax = new Vector2(arch.statDefense / 10f, 1f);
                for (int k = 0; k < 4; k++) statBars[k].color = arch.accentColor;
                movesLbl.text = string.Join("\n", arch.moveHints);

                foreach (var (fid, bd) in cardBorders)
                    bd.color = fid == SmashSettings.LocalFighter ? arch.accentColor : UIKit.Border;

                studioComp.ShowFighter(SmashSettings.LocalFighter);
            }

            RefreshSelected();
        }
    }

    /// <summary>Live 3D rotating & animated fighter preview rendered to a RenderTexture for the Smash Lobby.</summary>
    public class SmashLobbyPreview : MonoBehaviour
    {
        RenderTexture rt;
        Camera cam;
        SmashRig rig;
        FighterArchetype arch;
        SmashPose curPose;
        bool poseInit;
        float previewT;
        float attackT = -1f;
        MoveSpec showcaseMove;
        int showcaseIdx;

        public RenderTexture Init()
        {
            transform.position = new Vector3(0f, -240f, 0f);
            rt = new RenderTexture(512, 512, 24);
            rt.Create();

            var camGo = new GameObject("PreviewCam");
            camGo.transform.SetParent(transform, false);
            camGo.transform.localPosition = new Vector3(0f, 1.32f, -3.7f);
            camGo.transform.LookAt(transform.position + new Vector3(0f, 1.05f, 0f));
            cam = camGo.AddComponent<Camera>();
            cam.targetTexture = rt;
            cam.fieldOfView = 34f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.025f, 0.038f, 0.064f, 1f);

            // Studio 3-point lighting (URP point light lumen scale) + pedestal
            var key = new GameObject("Key").AddComponent<Light>();
            key.transform.SetParent(transform, false);
            key.transform.localPosition = new Vector3(-2.0f, 3.2f, -3.2f);
            key.type = LightType.Point; key.range = 18f; key.intensity = 42f; key.color = Color.white;

            var fill = new GameObject("Fill").AddComponent<Light>();
            fill.transform.SetParent(transform, false);
            fill.transform.localPosition = new Vector3(1.8f, 1.8f, -3.4f);
            fill.type = LightType.Point; fill.range = 16f; fill.intensity = 22f; fill.color = new Color(0.85f, 0.92f, 1f);

            var rim = new GameObject("Rim").AddComponent<Light>();
            rim.transform.SetParent(transform, false);
            rim.transform.localPosition = new Vector3(2.4f, 2.4f, 2.2f);
            rim.type = LightType.Point; rim.range = 16f; rim.intensity = 36f; rim.color = UIKit.Accent;

            var ped = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(ped.GetComponent<Collider>());
            ped.transform.SetParent(transform, false);
            ped.transform.localPosition = new Vector3(0f, -0.06f, 0f);
            ped.transform.localScale = new Vector3(2.1f, 0.06f, 2.1f);
            ped.GetComponent<Renderer>().sharedMaterial = SmashRig.MakeMat(new Color(0.10f, 0.14f, 0.22f), 0.5f, 0.6f);

            return rt;
        }

        public void ShowFighter(FighterId id)
        {
            if (rig) Destroy(rig.gameObject);
            arch = SmashRoster.Get(id);
            rig = SmashRig.Build(arch, SmashFighter.SlotColors[0], transform);
            rig.transform.localPosition = Vector3.zero;
            poseInit = false;
            attackT = -1f;
            showcaseIdx = 0;
        }

        public void PlayShowcaseAttack()
        {
            if (arch == null) return;
            MoveId[] picks = { MoveId.Jab3, MoveId.NeutralHeavy, MoveId.UpHeavy, MoveId.SpecSide, MoveId.Ultimate };
            showcaseMove = arch.GetMove(picks[showcaseIdx % picks.Length]);
            showcaseIdx++;
            attackT = 0f;
        }

        void Update()
        {
            if (!rig || arch == null) return;
            float dt = Time.unscaledDeltaTime;
            previewT += dt;

            FighterState st = FighterState.Idle;
            float stT = previewT;
            if (attackT >= 0f)
            {
                attackT += dt;
                st = FighterState.Attack;
                stT = attackT;
                if (attackT >= showcaseMove.TotalDuration) attackT = -1f;
            }

            var target = SmashAnim.Evaluate(arch, st, showcaseMove, stT, previewT, Vector2.zero, 1, 0f, 0f);
            if (!poseInit) { curPose = target; poseInit = true; }
            else curPose = SmashPose.Lerp(curPose, target, 1f - Mathf.Exp(-20f * dt));

            rig.ApplySkinnedAnimation(st, showcaseMove, stT, dt, Vector2.zero, false);
            rig.ApplyPose(curPose, 1, dt, Vector2.zero, false, 1f, false, false, false, transform.position.y, previewT, st == FighterState.Attack);
            // Gentle 3/4 front showcase rotation facing the preview camera
            rig.transform.localRotation = Quaternion.Euler(0f, 118f + Mathf.Sin(previewT * 0.7f) * 24f, 0f);
        }

        void OnDestroy()
        {
            if (rt) { rt.Release(); Destroy(rt); }
        }
    }
}
