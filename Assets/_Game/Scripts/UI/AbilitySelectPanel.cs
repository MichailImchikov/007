using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace FPS
{
    /// <summary>
    /// Pre-match ability selection & presets modal:
    /// - Left column: curated built-in themed presets + user's saved custom presets + save-as-preset input.
    /// - Right column: 2-column toggleable grid of all spawnable abilities with live counter and Select All / Clear.
    /// Only the selected abilities will spawn on the map (0 selected = pure gunplay match).
    /// </summary>
    public static class AbilitySelectPanel
    {
        sealed class CardRef
        {
            public AbilityType type;
            public Image bg, border, glyphBg;
            public Text nameTxt, descTxt, checkTxt;
            public Color accent;
        }

        public static MenuPanel Open(Transform canvas, Action onStartMatch = null, Action onChanged = null)
        {
            AbilityPool.EnsureLoaded();
            bool preMatch = onStartMatch != null;
            string header = preMatch ? "Выбор способностей перед матчем" : "Способности и пресеты";
            var panel = MenuPanel.Create(canvas, header, new Vector2(1580f, 920f), out var body);
            panel.onClose = onChanged;

            var cards = new List<CardRef>();
            RectTransform presetListContent = null;
            Text countText = null, footerText = null;
            Action refreshAll = null;
            Action rebuildPresets = null;

            // ================================================================ LEFT: PRESETS
            var left = UIKit.Panel(body, "PresetsPane", new Color(0.08f, 0.1f, 0.13f, 0.65f), 14).rectTransform;
            UIKit.Span(left, 0f, 0f, 0.335f, 1f);
            left.offsetMin = new Vector2(0f, 78f);
            UIKit.FrameBorder(left, 14, UIKit.Border);

            var pHead = UIKit.Label(left, "ПРЕСЕТЫ НАБОРОВ", 20, TextAnchor.MiddleLeft, UIKit.Accent, true, FontStyle.Bold);
            pHead.rectTransform.SetTop(14f, 34f, 18f);

            var pScrollHolder = UIKit.Rect("PresetScroll", left);
            UIKit.Fill(pScrollHolder, 12f, 122f, 10f, 52f);
            presetListContent = UIKit.ScrollList(pScrollHolder, 6f, 2f);

            // Save custom preset box pinned at bottom of left column
            var saveBox = UIKit.Panel(left, "SavePresetBox", new Color(0.045f, 0.058f, 0.078f, 0.9f), 10).rectTransform;
            saveBox.anchorMin = new Vector2(0f, 0f); saveBox.anchorMax = new Vector2(1f, 0f); saveBox.pivot = new Vector2(0.5f, 0f);
            saveBox.sizeDelta = new Vector2(-24f, 102f); saveBox.anchoredPosition = new Vector2(0f, 12f);
            UIKit.FrameBorder(saveBox, 10, UIKit.Border);
            var saveLbl = UIKit.Label(saveBox, "СОХРАНИТЬ ТЕКУЩИЙ НАБОР", 15, TextAnchor.UpperLeft, UIKit.TextDim, true, FontStyle.Bold);
            saveLbl.rectTransform.SetTop(10f, 22f, 14f);
            var nameInput = UIKit.Input(saveBox, "", "Название пресета...", 19);
            var nrt = (RectTransform)nameInput.transform;
            nrt.anchorMin = new Vector2(0f, 0f); nrt.anchorMax = new Vector2(0.67f, 0f); nrt.pivot = new Vector2(0f, 0f);
            nrt.offsetMin = new Vector2(12f, 12f); nrt.offsetMax = new Vector2(-6f, 56f);
            var saveBtn = UIKit.Button(saveBox, "Сохранить", () =>
            {
                AbilityPool.SaveCustomPreset(nameInput.text);
                nameInput.text = "";
                rebuildPresets?.Invoke();
                refreshAll?.Invoke();
            }, UIKit.Style.Primary, 19);
            var srt = (RectTransform)saveBtn.transform;
            srt.anchorMin = new Vector2(0.67f, 0f); srt.anchorMax = new Vector2(1f, 0f); srt.pivot = new Vector2(1f, 0f);
            srt.offsetMin = new Vector2(4f, 12f); srt.offsetMax = new Vector2(-12f, 56f);

            // ================================================================ RIGHT: ABILITIES GRID
            var right = UIKit.Panel(body, "AbilitiesPane", new Color(0.08f, 0.1f, 0.13f, 0.65f), 14).rectTransform;
            UIKit.Span(right, 0.35f, 0f, 1f, 1f);
            right.offsetMin = new Vector2(0f, 78f);
            UIKit.FrameBorder(right, 14, UIKit.Border);

            var rTop = UIKit.Rect("RightTop", right);
            rTop.SetTop(12f, 44f, 18f);
            var rHead = UIKit.Label(rTop, "СПОСОБНОСТИ НА КАРТЕ", 20, TextAnchor.MiddleLeft, UIKit.Accent, true, FontStyle.Bold);
            UIKit.Span(rHead.rectTransform, 0f, 0f, 0.42f, 1f);
            countText = UIKit.Label(rTop, "", 20, TextAnchor.MiddleCenter, UIKit.TextC, true);
            UIKit.Span(countText.rectTransform, 0.42f, 0f, 0.68f, 1f);
            var allBtn = UIKit.Button(rTop, "Выбрать все", () => { AbilityPool.SelectAll(); rebuildPresets?.Invoke(); refreshAll?.Invoke(); }, UIKit.Style.Normal, 18);
            UIKit.Span((RectTransform)allBtn.transform, 0.69f, 0.06f, 0.84f, 0.94f);
            var clrBtn = UIKit.Button(rTop, "Сбросить", () => { AbilityPool.ClearAll(); rebuildPresets?.Invoke(); refreshAll?.Invoke(); }, UIKit.Style.Ghost, 18);
            UIKit.Span((RectTransform)clrBtn.transform, 0.85f, 0.06f, 1f, 0.94f);

            var aScrollHolder = UIKit.Rect("AbilityScroll", right);
            UIKit.Fill(aScrollHolder, 14f, 14f, 10f, 64f);
            var aList = UIKit.ScrollList(aScrollHolder, 8f, 2f);

            var allAbilities = AbilityPool.AllSpawnable;
            for (int i = 0; i < allAbilities.Length; i += 2)
            {
                var row = UIKit.Row(aList, 74f);
                for (int c = 0; c < 2 && i + c < allAbilities.Length; c++)
                {
                    var abType = allAbilities[i + c];
                    var info = AbilityDB.Get(abType);
                    var cardBg = UIKit.Panel(row, "Ab_" + abType, UIKit.Card, 10);
                    var crt = cardBg.rectTransform;
                    UIKit.Span(crt, c == 0 ? 0f : 0.506f, 0f, c == 0 ? 0.494f : 1f, 1f);
                    var border = UIKit.FrameBorder(crt, 10, UIKit.Border);

                    // Colored glyph badge on left
                    var gBg = UIKit.Panel(crt, "GlyphBg", info.color * new Color(1f, 1f, 1f, 0.24f), 8);
                    var grt = gBg.rectTransform;
                    grt.anchorMin = grt.anchorMax = new Vector2(0f, 0.5f); grt.pivot = new Vector2(0f, 0.5f);
                    grt.sizeDelta = new Vector2(46f, 46f); grt.anchoredPosition = new Vector2(12f, 0f);
                    var gTxt = UIKit.Label(grt, info.glyph ?? "?", 21, TextAnchor.MiddleCenter, info.color, true, FontStyle.Bold);
                    UIKit.Fill(gTxt.rectTransform);

                    var nTxt = UIKit.Label(crt, info.name, 20, TextAnchor.UpperLeft, UIKit.TextC, true, FontStyle.Bold);
                    UIKit.Fill(nTxt.rectTransform, 68f, 32f, 42f, 8f);
                    var dTxt = UIKit.Label(crt, info.desc, 14, TextAnchor.UpperLeft, UIKit.TextDim);
                    UIKit.Fill(dTxt.rectTransform, 68f, 6f, 42f, 34f);

                    var chk = UIKit.Label(crt, "✓", 26, TextAnchor.MiddleCenter, UIKit.Accent, true, FontStyle.Bold);
                    var chkRT = chk.rectTransform;
                    chkRT.anchorMin = chkRT.anchorMax = new Vector2(1f, 0.5f); chkRT.pivot = new Vector2(1f, 0.5f);
                    chkRT.sizeDelta = new Vector2(36f, 36f); chkRT.anchoredPosition = new Vector2(-10f, 0f);

                    var btn = cardBg.gameObject.AddComponent<Button>();
                    btn.transition = Selectable.Transition.None;
                    var nav = btn.navigation; nav.mode = Navigation.Mode.None; btn.navigation = nav;
                    var capturedType = abType;
                    btn.onClick.AddListener(() =>
                    {
                        ProcAudio.Play(Sfx.Switch, 0.35f);
                        AbilityPool.SetSelected(capturedType, !AbilityPool.IsSelected(capturedType));
                        rebuildPresets?.Invoke();
                        refreshAll?.Invoke();
                    });

                    cards.Add(new CardRef
                    {
                        type = abType, bg = cardBg, border = border, glyphBg = gBg,
                        nameTxt = nTxt, descTxt = dTxt, checkTxt = chk, accent = info.color
                    });
                }
            }

            // ================================================================ FOOTER
            footerText = UIKit.Label(body, "", 19, TextAnchor.MiddleLeft, UIKit.TextDim);
            footerText.rectTransform.anchorMin = Vector2.zero; footerText.rectTransform.anchorMax = new Vector2(0.72f, 0f);
            footerText.rectTransform.pivot = Vector2.zero;
            footerText.rectTransform.sizeDelta = new Vector2(0f, 64f); footerText.rectTransform.anchoredPosition = Vector2.zero;

            var confirm = UIKit.Button(body, preMatch ? "НАЧАТЬ БОЙ  ›" : "ГОТОВО", () =>
            {
                panel.Close();
                onStartMatch?.Invoke();
            }, UIKit.Style.Primary, 28);
            var cRT = (RectTransform)confirm.transform;
            cRT.anchorMin = cRT.anchorMax = cRT.pivot = new Vector2(1f, 0f);
            cRT.sizeDelta = new Vector2(340f, 64f); cRT.anchoredPosition = Vector2.zero;

            // ================================================================ REFRESH HELPERS
            rebuildPresets = () =>
            {
                for (int i = presetListContent.childCount - 1; i >= 0; i--)
                    UnityEngine.Object.Destroy(presetListContent.GetChild(i).gameObject);

                void AddPresetRow(AbilityPool.Preset p)
                {
                    bool active = string.Equals(AbilityPool.ActivePresetName, p.name, StringComparison.OrdinalIgnoreCase);
                    var row = UIKit.Row(presetListContent, 66f);
                    var b = UIKit.Button(row, "", () =>
                    {
                        AbilityPool.ApplyPreset(p);
                        rebuildPresets();
                        refreshAll();
                    }, UIKit.Style.Normal, 20, true);
                    var brt = (RectTransform)b.transform;
                    UIKit.Fill(brt, 0f, 0f, p.builtIn ? 0f : 48f, 0f);
                    var fx = b.GetComponent<UIButtonFx>();
                    if (fx) fx.Selected = active;

                    var bar = UIKit.Solid(brt, "ColorBar", p.accent);
                    bar.rectTransform.anchorMin = new Vector2(0f, 0.16f); bar.rectTransform.anchorMax = new Vector2(0f, 0.84f);
                    bar.rectTransform.pivot = new Vector2(0f, 0.5f);
                    bar.rectTransform.sizeDelta = new Vector2(4f, 0f); bar.rectTransform.anchoredPosition = new Vector2(6f, 0f);

                    var nm = UIKit.Label(brt, p.name, 20, TextAnchor.UpperLeft, active ? UIKit.Accent : UIKit.TextC, true, FontStyle.Bold);
                    UIKit.Fill(nm.rectTransform, 18f, 28f, 76f, 8f);
                    var ds = UIKit.Label(brt, p.desc, 14, TextAnchor.LowerLeft, UIKit.TextDim);
                    UIKit.Fill(ds.rectTransform, 18f, 8f, 14f, 30f);
                    var cnt = UIKit.Label(brt, $"{p.abilities.Count} шт.", 15, TextAnchor.UpperRight, p.accent, true, FontStyle.Bold);
                    UIKit.Fill(cnt.rectTransform, 0f, 28f, 12f, 10f);

                    if (!p.builtIn)
                    {
                        var del = UIKit.Button(row, "×", () =>
                        {
                            AbilityPool.DeleteCustomPreset(p);
                            rebuildPresets();
                            refreshAll();
                        }, UIKit.Style.Danger, 26);
                        var drt = (RectTransform)del.transform;
                        drt.anchorMin = new Vector2(1f, 0f); drt.anchorMax = Vector2.one; drt.pivot = new Vector2(1f, 0.5f);
                        drt.sizeDelta = new Vector2(42f, 0f); drt.anchoredPosition = Vector2.zero;
                    }
                }

                foreach (var p in AbilityPool.BuiltInPresets) AddPresetRow(p);
                if (AbilityPool.CustomPresets.Count > 0)
                {
                    UIKit.Header(presetListContent, "Мои пресеты");
                    foreach (var p in AbilityPool.CustomPresets) AddPresetRow(p);
                }
            };

            refreshAll = () =>
            {
                int sel = AbilityPool.SelectedCount;
                int total = allAbilities.Length;
                if (countText) countText.text = $"Выбрано: <color=#FFAE2E>{sel}</color> / {total}";
                if (footerText)
                {
                    footerText.text = sel == 0
                        ? $"Пресет: <b>{AbilityPool.ActivePresetName}</b>  ·  Способности отключены (чистый шутер)."
                        : $"Пресет: <b>{AbilityPool.ActivePresetName}</b>  ·  На карте будут появляться только выбранные способности ({sel} шт.).";
                }
                for (int i = 0; i < cards.Count; i++)
                {
                    var c = cards[i];
                    bool on = AbilityPool.IsSelected(c.type);
                    c.bg.color = on ? new Color(0.14f, 0.17f, 0.22f, 0.92f) : new Color(0.06f, 0.075f, 0.1f, 0.45f);
                    c.border.color = on ? new Color(c.accent.r, c.accent.g, c.accent.b, 0.65f) : new Color(1f, 1f, 1f, 0.06f);
                    c.glyphBg.color = on ? new Color(c.accent.r, c.accent.g, c.accent.b, 0.26f) : new Color(1f, 1f, 1f, 0.05f);
                    c.nameTxt.color = on ? UIKit.TextC : new Color(0.7f, 0.74f, 0.8f, 0.42f);
                    c.descTxt.color = on ? UIKit.TextDim : new Color(0.7f, 0.74f, 0.8f, 0.25f);
                    c.checkTxt.enabled = on;
                    c.checkTxt.color = c.accent;
                }
            };

            rebuildPresets();
            refreshAll();
            return panel;
        }
    }
}
