using UnityEngine;
using UnityEngine.UI;

namespace FPS
{
    /// <summary>
    /// Fighting HUD of the local participant: health bars with a draining damage trail, names and round-win pips,
    /// the round clock, super meters, the announcer ("РАУНД 1", "БОЙ!", "НОКАУТ!", "ВРЕМЯ!", "ПОБЕДА!"), combo
    /// counters and the controls hint. Reads everything from its <see cref="Brawl"/> (authority or mirror alike).
    /// </summary>
    [DefaultExecutionOrder(960)]
    public class BrawlHUD : MonoBehaviour
    {
        Brawl b;

        struct Bar { public RectTransform fill, trail; public Image fillImg; public bool fromRight; }

        readonly Bar[] hp = new Bar[2], meter = new Bar[2];
        readonly Text[] names = new Text[2], combos = new Text[2], superLbl = new Text[2];
        readonly Image[,] pips = new Image[2, 2];
        readonly float[] shownHp = { 1f, 1f }, trailHp = { 1f, 1f }, trailWait = new float[2];
        readonly int[] lastCombo = new int[2];
        readonly float[] comboPop = new float[2];
        Text timer, roundLbl, big, sub, hint;
        string lastBig;
        float bigT;

        static readonly Color Gold = new Color(1f, 0.78f, 0.2f);

        public static BrawlHUD Create(Brawl owner)
        {
            var go = new GameObject("BrawlHUD");
            UIKit.MakeCanvas(go, 65);
            go.GetComponent<GraphicRaycaster>().enabled = false;
            var h = go.AddComponent<BrawlHUD>();
            h.b = owner;
            h.Build();
            return h;
        }

        static Text Lbl(Transform p, string s, int size, TextAnchor a, Color c, Vector2 anchor, Vector2 pos, Vector2 sizeD, Vector2? pivot = null)
        {
            var t = UIKit.Label(p, s, size, a, c, true, FontStyle.Bold);
            var rt = t.rectTransform;
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = pivot ?? anchor;
            rt.anchoredPosition = pos;
            rt.sizeDelta = sizeD;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            var o = t.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(0f, 0f, 0f, 0.85f);
            o.effectDistance = new Vector2(2f, -2f);
            return t;
        }

        static Bar MakeBar(Transform p, Vector2 anchor, Vector2 pos, Vector2 size, bool fromRight, Color fill)
        {
            var frame = UIKit.Solid(p, "BarFrame", new Color(0f, 0f, 0f, 0.75f));
            var fr = frame.rectTransform;
            fr.anchorMin = fr.anchorMax = anchor; fr.pivot = anchor;
            fr.anchoredPosition = pos; fr.sizeDelta = size + new Vector2(6f, 6f);
            var back = UIKit.Solid(frame.transform, "Back", new Color(0.25f, 0.05f, 0.05f, 0.9f));
            Stretch(back.rectTransform, 3f);
            var trail = UIKit.Solid(frame.transform, "Trail", new Color(1f, 0.95f, 0.85f, 0.9f));
            Stretch(trail.rectTransform, 3f);
            var f = UIKit.Solid(frame.transform, "Fill", fill);
            Stretch(f.rectTransform, 3f);
            return new Bar { fill = f.rectTransform, trail = trail.rectTransform, fillImg = f, fromRight = fromRight };
        }

        static void Stretch(RectTransform rt, float inset)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(inset, inset); rt.offsetMax = new Vector2(-inset, -inset);
            rt.pivot = new Vector2(0.5f, 0.5f);
        }

        static void SetFrac(RectTransform rt, float f, bool fromRight)
        {
            f = Mathf.Clamp01(f);
            if (fromRight) { rt.anchorMin = new Vector2(1f - f, 0f); rt.anchorMax = Vector2.one; }
            else { rt.anchorMin = Vector2.zero; rt.anchorMax = new Vector2(f, 1f); }
        }

        void Build()
        {
            var t = transform;
            for (int i = 0; i < 2; i++)
            {
                bool right = i == 1;
                Vector2 anc = right ? new Vector2(1f, 1f) : new Vector2(0f, 1f);
                float sx = right ? -1f : 1f;
                hp[i] = MakeBar(t, anc, new Vector2(60f * sx, -46f), new Vector2(700f, 34f), !right, Gold);
                var f = b.F[i];
                string nm = f.Name + (f.IsLocalHuman ? "  (вы)" : "");
                names[i] = Lbl(t, nm, 30, right ? TextAnchor.UpperRight : TextAnchor.UpperLeft, Color.white, anc, new Vector2(64f * sx, -92f), new Vector2(560f, 40f));
                for (int k = 0; k < 2; k++)
                {
                    var pip = UIKit.Solid(t, "Pip", new Color(0f, 0f, 0f, 0.6f));
                    var rt = pip.rectTransform;
                    rt.anchorMin = rt.anchorMax = anc; rt.pivot = new Vector2(0.5f, 0.5f);
                    rt.anchoredPosition = new Vector2((730f - k * 34f) * sx, -106f);
                    rt.sizeDelta = new Vector2(22f, 22f);
                    rt.localRotation = Quaternion.Euler(0f, 0f, 45f);
                    pip.gameObject.AddComponent<Outline>().effectColor = new Color(1f, 0.85f, 0.4f, 0.9f);
                    pips[i, k] = pip;
                }
                Vector2 banc = right ? new Vector2(1f, 0f) : new Vector2(0f, 0f);
                meter[i] = MakeBar(t, banc, new Vector2(60f * sx, 56f), new Vector2(380f, 16f), right, new Color(0.3f, 0.75f, 1f));
                superLbl[i] = Lbl(t, "СУПЕР", 24, right ? TextAnchor.LowerRight : TextAnchor.LowerLeft, new Color(0.5f, 0.85f, 1f), banc, new Vector2(62f * sx, 80f), new Vector2(380f, 32f));
                combos[i] = Lbl(t, "", 54, right ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft, Gold, right ? new Vector2(1f, 0.62f) : new Vector2(0f, 0.62f), new Vector2(90f * sx, 0f), new Vector2(520f, 120f));
            }
            timer = Lbl(t, "60", 72, TextAnchor.MiddleCenter, Color.white, new Vector2(0.5f, 1f), new Vector2(0f, -62f), new Vector2(200f, 90f));
            roundLbl = Lbl(t, "", 24, TextAnchor.MiddleCenter, new Color(1f, 1f, 1f, 0.75f), new Vector2(0.5f, 1f), new Vector2(0f, -122f), new Vector2(300f, 30f));
            big = Lbl(t, "", 130, TextAnchor.MiddleCenter, Gold, new Vector2(0.5f, 0.5f), new Vector2(0f, 90f), new Vector2(1600f, 180f));
            big.GetComponent<Outline>().effectDistance = new Vector2(4f, -4f);
            sub = Lbl(t, "", 40, TextAnchor.MiddleCenter, Color.white, new Vector2(0.5f, 0.5f), new Vector2(0f, -20f), new Vector2(1400f, 60f));
            hint = Lbl(t, "A/D — ходить (дважды — рывок)  ·  W — прыжок  ·  S — присесть  ·  ЛКМ — удар (серия)  ·  Q/E — пинок  ·  ПКМ — блок (присев — от подсечек)  ·  Пробел — супер-удар",
                       22, TextAnchor.MiddleCenter, new Color(1f, 1f, 1f, 0.8f), new Vector2(0.5f, 0f), new Vector2(0f, 120f), new Vector2(1700f, 30f));
        }

        static string Hits(int n)
        {
            int m10 = n % 10, m100 = n % 100;
            string w = m10 >= 2 && m10 <= 4 && (m100 < 12 || m100 > 14) ? "УДАРА" : m10 == 1 && m100 != 11 ? "УДАР" : "УДАРОВ";
            return $"{n} {w}!";
        }

        void LateUpdate()
        {
            if (!b) { Destroy(gameObject); return; }
            float dt = Time.unscaledDeltaTime;
            for (int i = 0; i < 2; i++)
            {
                var f = b.F[i];
                float frac = f.hp / Brawl.MaxHp;
                shownHp[i] = Mathf.MoveTowards(shownHp[i], frac, dt * 3f);
                if (trailHp[i] > shownHp[i]) { trailWait[i] -= dt; if (trailWait[i] <= 0f) trailHp[i] = Mathf.MoveTowards(trailHp[i], shownHp[i], dt * 0.8f); }
                else { trailHp[i] = shownHp[i]; trailWait[i] = 0.5f; }
                SetFrac(hp[i].fill, shownHp[i], hp[i].fromRight);
                SetFrac(hp[i].trail, trailHp[i], hp[i].fromRight);
                hp[i].fillImg.color = Color.Lerp(new Color(1f, 0.25f, 0.15f), Gold, Mathf.Clamp01(frac * 2f));
                float mf = f.meter / Brawl.MaxMeter;
                SetFrac(meter[i].fill, mf, meter[i].fromRight);
                bool full = mf >= 0.999f;
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 8f);
                meter[i].fillImg.color = full ? Color.Lerp(new Color(0.4f, 0.9f, 1f), Color.white, pulse) : new Color(0.3f, 0.65f, 1f);
                superLbl[i].text = full ? (f.IsLocalHuman ? "СУПЕР ГОТОВ — ПРОБЕЛ" : "СУПЕР ГОТОВ") : "СУПЕР";
                superLbl[i].color = full ? Color.Lerp(new Color(0.5f, 0.9f, 1f), Color.white, pulse) : new Color(0.5f, 0.75f, 1f, 0.6f);
                for (int k = 0; k < 2; k++) pips[i, k].color = f.wins > k ? Gold : new Color(0f, 0f, 0f, 0.6f);

                // combo counter on the side of the one landing it
                var d = b.F[1 - i];
                bool show = d.combo >= 2 && d.comboShow > 0f;
                if (show && d.combo != lastCombo[i]) comboPop[i] = 1f;
                lastCombo[i] = show ? d.combo : 0;
                comboPop[i] = Mathf.MoveTowards(comboPop[i], 0f, dt * 5f);
                combos[i].text = show ? Hits(d.combo) : "";
                combos[i].transform.localScale = Vector3.one * (1f + 0.35f * comboPop[i]);
                var cc = combos[i].color; cc.a = show ? Mathf.Clamp01(d.comboShow * 2f) : 0f; combos[i].color = cc;
            }

            int t = Mathf.CeilToInt(b.Timer);
            timer.text = t.ToString();
            timer.color = b.Phase == 1 && b.Timer < 10f ? Color.Lerp(new Color(1f, 0.3f, 0.25f), Color.white, Mathf.Repeat(b.Timer, 1f)) : Color.white;
            roundLbl.text = "РАУНД " + b.Round;

            string bt = "", st = "";
            float pt = b.PhaseT;
            int me = b.LocalIndex;
            switch (b.Phase)
            {
                case 0:
                {
                    bool final = b.Round >= 5 || (b.F[0].wins == 1 && b.F[1].wins == 1);
                    bt = pt < 1.25f ? (final ? "ФИНАЛЬНЫЙ РАУНД" : "РАУНД " + b.Round) : "БОЙ!";
                    if (pt < 1.25f && b.Round == 1) st = $"{b.F[0].Name}  против  {b.F[1].Name}";
                    break;
                }
                case 1:
                    if (pt < 0.5f) bt = "БОЙ!";
                    break;
                case 2:
                {
                    bt = b.EndKind == 1 ? "НОКАУТ!" : b.EndKind == 2 ? "ВРЕМЯ!" : "НИЧЬЯ";
                    if (pt > 0.9f && b.RoundWinner >= 0)
                    {
                        var w = b.F[b.RoundWinner];
                        st = w.hp >= Brawl.MaxHp ? $"{w.Name}: ИДЕАЛЬНО!" : $"Раунд за: {w.Name}";
                    }
                    break;
                }
                case 3:
                    if (b.MatchWinner >= 0)
                    {
                        bt = me < 0 ? "ПОБЕДА" : me == b.MatchWinner ? "ПОБЕДА!" : "ПОРАЖЕНИЕ";
                        st = me == b.MatchWinner ? "Соперник повержен" : $"Победитель: {b.F[b.MatchWinner].Name}";
                    }
                    break;
            }
            if (bt != lastBig) { lastBig = bt; bigT = 0f; if (!string.IsNullOrEmpty(bt)) ProcAudio.Play(bt == "БОЙ!" ? Sfx.Parry : Sfx.AbilityReady, 0.7f, 0f); }
            bigT += dt;
            big.text = bt;
            float pop = 1f + 0.6f * Mathf.Exp(-bigT * 9f);
            big.transform.localScale = Vector3.one * pop;
            big.color = b.Phase == 3 && me >= 0 && me != b.MatchWinner ? new Color(1f, 0.35f, 0.3f) : Gold;
            sub.text = st;
            hint.gameObject.SetActive(b.Round == 1 && b.Phase <= 1);
        }
    }
}
