using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace FPS
{
    /// <summary>
    /// Screen of the local racer: place x/N, lap, checkpoints, race clock, live standings, speedometer with boost and
    /// drift-charge bars, the buff slot (with a roulette when a box is hit), a minimap of the circuit, the 3-2-1
    /// countdown, big call-outs (last lap, mini-turbo, hits, wrong way, rocket incoming), speed lines and the
    /// results table. A separate black overlay fades the teleports in and out.
    /// </summary>
    public class RaceHUD : MonoBehaviour
    {
        Canvas canvas, fadeCanvas;
        CanvasGroup group;
        Image fadeImg;
        Text posText, posOf, lapText, cpText, timerText, speedText, bigText, bigSub, flashTitle, flashSub, warnText, hintText;
        Text itemGlyph, itemName, itemKey;
        Image itemBg, boostFill, driftFill;
        RectTransform standRoot, mapRT, resultsRT;
        Text resultsText, resultsTitle, resultsFoot;
        readonly List<(Image chip, Text name, Text right, RectTransform rt)> rows = new List<(Image, Text, Text, RectTransform)>();
        readonly List<Image> dots = new List<Image>();
        readonly List<(RectTransform rt, Image img, float ang)> lines = new List<(RectTransform, Image, float)>();
        RawImage mapImg;
        Texture2D mapTex;
        Rect mapWorld;
        float flashT, bigPop, rollAnim;
        int lastLap = 1, lastTurbo;
        static Sprite dotSprite;

        public static RaceHUD Create(Transform parent)
        {
            var go = new GameObject("RaceHUD");
            go.transform.SetParent(parent, false);
            var h = go.AddComponent<RaceHUD>();
            h.BuildStatic();
            return h;
        }

        public static string FormatTime(float t)
        {
            if (t < 0f) t = 0f;
            int m = (int)(t / 60f);
            float s = t - m * 60f;
            return $"{m}:{s:00.00}";
        }

        static Text L(Transform p, string s, int size, TextAnchor a, Color c, Vector2 anchor, Vector2 pos, Vector2 sizeDelta, bool head = true, FontStyle st = FontStyle.Bold)
        {
            var t = UIKit.Label(p, s, size, a, c, head, st);
            var rt = t.rectTransform;
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = anchor;
            rt.anchoredPosition = pos;
            rt.sizeDelta = sizeDelta;
            var o = t.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(0f, 0f, 0f, 0.75f);
            o.effectDistance = new Vector2(2f, -2f);
            return t;
        }

        static Image Bar(Transform p, Vector2 anchor, Vector2 pos, Vector2 size, Color c, out Image fill)
        {
            var bg = UIKit.Solid(p, "Bar", new Color(0f, 0f, 0f, 0.5f));
            var rt = bg.rectTransform;
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = anchor;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            fill = UIKit.Solid(bg.transform, "Fill", c);
            var fr = fill.rectTransform;
            fr.anchorMin = Vector2.zero;
            fr.anchorMax = new Vector2(0f, 1f);
            fr.offsetMin = new Vector2(2f, 2f);
            fr.offsetMax = new Vector2(-2f, -2f);
            return bg;
        }

        static void SetFill(Image fill, float v)
        {
            var rt = fill.rectTransform;
            rt.anchorMax = new Vector2(Mathf.Clamp01(v), 1f);
        }

        void BuildStatic()
        {
            canvas = UIKit.MakeCanvas(gameObject, 62);
            GetComponent<GraphicRaycaster>().enabled = false;
            group = gameObject.AddComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;
            var root = transform;

            // speed lines (under everything else)
            for (int i = 0; i < 30; i++)
            {
                var img = UIKit.Solid(root, "SpeedLine", new Color(1f, 1f, 1f, 0f));
                var rt = img.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                float ang = i / 30f * 360f + Random.Range(-5f, 5f);
                lines.Add((rt, img, ang));
            }

            var white = Color.white;
            var accent = new Color(1f, 0.6f, 0.15f);
            // place / lap / checkpoint (top left)
            posText = L(root, "1", 120, TextAnchor.UpperLeft, white, new Vector2(0f, 1f), new Vector2(40f, -20f), new Vector2(160f, 140f));
            posOf = L(root, "/6", 46, TextAnchor.UpperLeft, new Color(1f, 1f, 1f, 0.8f), new Vector2(0f, 1f), new Vector2(150f, -42f), new Vector2(160f, 60f));
            L(root, "МЕСТО", 22, TextAnchor.UpperLeft, new Color(1f, 1f, 1f, 0.6f), new Vector2(0f, 1f), new Vector2(152f, -100f), new Vector2(160f, 30f));
            lapText = L(root, "КРУГ 1/2", 34, TextAnchor.UpperLeft, accent, new Vector2(0f, 1f), new Vector2(44f, -160f), new Vector2(300f, 44f));
            cpText = L(root, "КП 0/8", 24, TextAnchor.UpperLeft, new Color(1f, 1f, 1f, 0.75f), new Vector2(0f, 1f), new Vector2(46f, -202f), new Vector2(300f, 34f));
            timerText = L(root, "0:00.00", 42, TextAnchor.UpperCenter, white, new Vector2(0.5f, 1f), new Vector2(0f, -24f), new Vector2(400f, 56f));

            // standings (top right)
            standRoot = UIKit.Rect("Standings", root, new Vector2(1f, 1f), new Vector2(-30f, -30f), new Vector2(330f, 12 * 34f));

            // speedometer (bottom right)
            speedText = L(root, "0", 96, TextAnchor.LowerRight, white, new Vector2(1f, 0f), new Vector2(-150f, 70f), new Vector2(300f, 110f));
            L(root, "КМ/Ч", 26, TextAnchor.LowerLeft, new Color(1f, 1f, 1f, 0.7f), new Vector2(1f, 0f), new Vector2(-142f, 84f), new Vector2(110f, 34f)).rectTransform.pivot = new Vector2(0f, 0f);
            Bar(root, new Vector2(1f, 0f), new Vector2(-40f, 52f), new Vector2(380f, 14f), new Color(0.3f, 0.75f, 1f), out boostFill);
            Bar(root, new Vector2(1f, 0f), new Vector2(-40f, 32f), new Vector2(380f, 10f), new Color(1f, 0.55f, 0.1f), out driftFill);

            // buff slot (bottom left)
            itemBg = UIKit.Panel(root, "ItemSlot", new Color(0f, 0f, 0f, 0.55f), 16);
            var ir = itemBg.rectTransform;
            ir.anchorMin = ir.anchorMax = new Vector2(0f, 0f);
            ir.pivot = new Vector2(0f, 0f);
            ir.anchoredPosition = new Vector2(40f, 40f);
            ir.sizeDelta = new Vector2(170f, 170f);
            itemGlyph = L(itemBg.transform, "", 72, TextAnchor.MiddleCenter, white, new Vector2(0.5f, 0.5f), new Vector2(0f, 16f), new Vector2(170f, 100f));
            itemName = L(itemBg.transform, "", 22, TextAnchor.MiddleCenter, white, new Vector2(0.5f, 0f), new Vector2(0f, 14f), new Vector2(170f, 30f));
            itemKey = L(root, "[E]", 26, TextAnchor.LowerLeft, new Color(1f, 1f, 1f, 0.75f), new Vector2(0f, 0f), new Vector2(222f, 44f), new Vector2(300f, 70f), false);

            // minimap (left)
            mapImg = new GameObject("Minimap", typeof(RectTransform)).AddComponent<RawImage>();
            mapImg.transform.SetParent(root, false);
            mapRT = mapImg.rectTransform;
            mapRT.anchorMin = mapRT.anchorMax = new Vector2(0f, 0.5f);
            mapRT.pivot = new Vector2(0f, 0.5f);
            mapRT.anchoredPosition = new Vector2(30f, -20f);
            mapRT.sizeDelta = new Vector2(240f, 240f);
            mapImg.raycastTarget = false;

            // centre
            bigText = L(root, "", 190, TextAnchor.MiddleCenter, white, new Vector2(0.5f, 0.5f), new Vector2(0f, 80f), new Vector2(1200f, 240f));
            bigSub = L(root, "", 34, TextAnchor.MiddleCenter, new Color(1f, 1f, 1f, 0.85f), new Vector2(0.5f, 0.5f), new Vector2(0f, -40f), new Vector2(1400f, 50f));
            flashTitle = L(root, "", 60, TextAnchor.MiddleCenter, white, new Vector2(0.5f, 1f), new Vector2(0f, -170f), new Vector2(1400f, 80f));
            flashSub = L(root, "", 30, TextAnchor.MiddleCenter, new Color(1f, 1f, 1f, 0.85f), new Vector2(0.5f, 1f), new Vector2(0f, -232f), new Vector2(1400f, 44f));
            warnText = L(root, "", 44, TextAnchor.MiddleCenter, new Color(1f, 0.25f, 0.2f), new Vector2(0.5f, 0f), new Vector2(0f, 250f), new Vector2(900f, 60f));
            hintText = L(root, "W/S — газ / тормоз    A/D — руль    ПРОБЕЛ — занос (мини-турбо)    E — бонус    R — на трассу    C — назад",
                         24, TextAnchor.MiddleCenter, new Color(1f, 1f, 1f, 0.8f), new Vector2(0.5f, 0f), new Vector2(0f, 150f), new Vector2(1600f, 40f), false, FontStyle.Normal);

            // results
            var rp = UIKit.Panel(root, "Results", new Color(0.03f, 0.035f, 0.05f, 0.88f), 18);
            resultsRT = rp.rectTransform;
            resultsRT.anchorMin = resultsRT.anchorMax = new Vector2(0.5f, 0.5f);
            resultsRT.pivot = new Vector2(0.5f, 0.5f);
            resultsRT.sizeDelta = new Vector2(760f, 640f);
            resultsTitle = L(rp.transform, "РЕЗУЛЬТАТЫ", 54, TextAnchor.UpperCenter, accent, new Vector2(0.5f, 1f), new Vector2(0f, -24f), new Vector2(700f, 70f));
            resultsText = L(rp.transform, "", 30, TextAnchor.UpperLeft, white, new Vector2(0.5f, 1f), new Vector2(0f, -110f), new Vector2(640f, 440f), false, FontStyle.Normal);
            resultsText.supportRichText = true;
            resultsFoot = L(rp.transform, "", 24, TextAnchor.LowerCenter, new Color(1f, 1f, 1f, 0.8f), new Vector2(0.5f, 0f), new Vector2(0f, 24f), new Vector2(700f, 70f), false, FontStyle.Normal);
            resultsRT.gameObject.SetActive(false);

            // fade overlay: its own canvas, alive even while the race HUD is hidden
            var fg = new GameObject("RaceFade");
            fg.transform.SetParent(transform.parent, false);
            fadeCanvas = UIKit.MakeCanvas(fg, 90);
            fg.GetComponent<GraphicRaycaster>().enabled = false;
            fadeImg = UIKit.Solid(fg.transform, "Black", Color.black);
            UIKit.Fill(fadeImg.rectTransform);
            fadeImg.color = new Color(0f, 0f, 0f, 0f);
            fg.SetActive(false);
            canvas.enabled = false;
        }

        /// <summary>Per race: minimap of this track, standings rows.</summary>
        public void Build(CarRace race)
        {
            var track = race.Track;
            // square window around the plan
            Rect p = track.Plan;
            float size = Mathf.Max(p.width, p.height) * 1.1f;
            mapWorld = new Rect(p.center.x - size * 0.5f, p.center.y - size * 0.5f, size, size);
            if (!mapTex) mapTex = new Texture2D(256, 256, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[256 * 256];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(0, 0, 0, 0);
            void Stamp(Vector2 uv, int rad, Color32 c)
            {
                int cx = (int)(uv.x * 255f), cy = (int)(uv.y * 255f);
                for (int y = -rad; y <= rad; y++)
                    for (int x = -rad; x <= rad; x++)
                    {
                        if (x * x + y * y > rad * rad) continue;
                        int X = cx + x, Y = cy + y;
                        if (X < 0 || Y < 0 || X > 255 || Y > 255) continue;
                        px[Y * 256 + X] = c;
                    }
            }
            for (float s = 0f; s < track.Length; s += 1.5f) Stamp(MapUV(track.CenterAt(s)), 4, new Color32(10, 10, 12, 200));
            for (float s = 0f; s < track.Length; s += 1.5f) Stamp(MapUV(track.CenterAt(s)), 2, new Color32(230, 232, 236, 255));
            Stamp(MapUV(track.CenterAt(0f)), 4, new Color32(255, 200, 40, 255));
            mapTex.SetPixels32(px);
            mapTex.Apply();
            mapImg.texture = mapTex;

            if (!dotSprite) dotSprite = UIKit.Rounded(12);
            foreach (var d in dots) if (d) Destroy(d.gameObject);
            dots.Clear();
            foreach (var r in rows) if (r.rt) Destroy(r.rt.gameObject);
            rows.Clear();
            for (int i = 0; i < race.racers.Count; i++)
            {
                var d = new GameObject("Dot", typeof(RectTransform)).AddComponent<Image>();
                d.transform.SetParent(mapRT, false);
                d.sprite = dotSprite;
                d.raycastTarget = false;
                d.rectTransform.sizeDelta = Vector2.one * 12f;
                dots.Add(d);

                var row = UIKit.Rect("Row" + i, standRoot, new Vector2(1f, 1f), new Vector2(0f, -i * 34f), new Vector2(330f, 32f));
                var bg = UIKit.Solid(row, "Bg", new Color(0f, 0f, 0f, 0.4f));
                UIKit.Fill(bg.rectTransform);
                var chip = UIKit.Solid(row, "Chip", Color.white);
                chip.rectTransform.anchorMin = new Vector2(0f, 0f);
                chip.rectTransform.anchorMax = new Vector2(0f, 1f);
                chip.rectTransform.pivot = new Vector2(0f, 0.5f);
                chip.rectTransform.offsetMin = new Vector2(0f, 0f);
                chip.rectTransform.offsetMax = new Vector2(8f, 0f);
                var nm = UIKit.Label(row, "", 22, TextAnchor.MiddleLeft, Color.white, false, FontStyle.Bold);
                UIKit.Fill(nm.rectTransform, 16f, 0f, 90f, 0f);
                var rt = UIKit.Label(row, "", 20, TextAnchor.MiddleRight, new Color(1f, 1f, 1f, 0.75f));
                UIKit.Fill(rt.rectTransform, 0f, 0f, 10f, 0f);
                rows.Add((chip, nm, rt, row));
            }
            lastLap = 1;
            lastTurbo = 0;
            flashT = 0f;
            resultsRT.gameObject.SetActive(false);
        }

        Vector2 MapUV(Vector3 w) => new Vector2((w.x - mapWorld.x) / mapWorld.width, (w.z - mapWorld.y) / mapWorld.height);

        public void Show(bool on)
        {
            canvas.enabled = on;
            if (!on) resultsRT.gameObject.SetActive(false);
        }

        public void SetFade(float a)
        {
            if (!fadeCanvas) return;
            bool want = a > 0.001f;
            if (fadeCanvas.gameObject.activeSelf != want) fadeCanvas.gameObject.SetActive(want);
            if (want) fadeImg.color = new Color(0f, 0f, 0f, Mathf.SmoothStep(0f, 1f, a));
        }

        public void Flash(string title, string sub, Color c)
        {
            flashTitle.text = title;
            flashTitle.color = c;
            flashSub.text = sub ?? "";
            flashT = 2f;
        }

        public void ShowResults(CarRace race)
        {
            if (race.results == null) return;
            var sb = new System.Text.StringBuilder();
            int n = race.results.Count;
            for (int i = 0; i < n; i++)
            {
                var r = race.results[i];
                string hex = ColorUtility.ToHtmlStringRGB(Color.Lerp(r.color, Color.white, 0.35f));
                string time = r.finished ? RaceHUD.FormatTime(r.finishTime) : $"{Mathf.Clamp01(r.car ? r.car.progress / (CarRace.Laps * race.Track.Length) : 0f) * 100f:0}%";
                string tag = i == 0 ? "   <color=#FFD23F>неуязвимость</color>" : (i == n - 1 && n > 1 ? "   <color=#FF5A4A>без стрельбы</color>" : "");
                string me = r.isMe ? " (вы)" : "";
                sb.Append($"{i + 1}.  <color=#{hex}>{r.name}</color>{me}   <color=#BBBBBB>{time}</color>{tag}\n");
            }
            resultsText.text = sb.ToString();
            resultsFoot.text = $"Первый — {CarRace.RewardTime:0} сек. неуязвимости, последний — {CarRace.RewardTime:0} сек. без стрельбы";
            resultsRT.gameObject.SetActive(true);
        }

        public void Tick(CarRace race, float dt)
        {
            var me = race.Me;
            if (me == null || !me.car) return;
            var car = me.car;
            var track = race.Track;
            int place = race.PlaceOf(me);
            int total = 0;
            foreach (var r in race.standings) if (r.Participating) total++;
            posText.text = place.ToString();
            posOf.text = "/" + Mathf.Max(total, 1);
            int lap = me.Lap(track.Length);
            lapText.text = me.finished ? "ФИНИШ" : $"КРУГ {lap}/{CarRace.Laps}";
            float lapProg = Mathf.Repeat(Mathf.Max(0f, car.progress), track.Length);
            int cp = me.finished ? RaceTrack.Checkpoints : Mathf.Clamp(Mathf.FloorToInt(lapProg / (track.Length / RaceTrack.Checkpoints)), 0, RaceTrack.Checkpoints);
            cpText.text = $"КП {cp}/{RaceTrack.Checkpoints}";
            timerText.text = FormatTime(me.finished ? me.finishTime : race.RaceTime);
            if (race.FirstFinishT >= 0f && !me.finished && race.CurPhase == CarRace.Phase.Racing)
                timerText.text += $"   <color=#FF6A5A>{Mathf.Max(0f, CarRace.AfterFirst - (race.RaceTime - race.FirstFinishT)):0}</color>";
            timerText.supportRichText = true;

            // standings
            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                bool on = i < race.standings.Count;
                if (row.rt.gameObject.activeSelf != on) row.rt.gameObject.SetActive(on);
                if (!on) continue;
                var r = race.standings[i];
                row.chip.color = r.color;
                row.name.text = $"{i + 1}. {r.name}";
                row.name.color = r.isMe ? new Color(1f, 0.85f, 0.3f) : Color.white;
                if (r.finished) row.right.text = FormatTime(r.finishTime);
                else if (!r.Participating) row.right.text = "—";
                else if (r == me) row.right.text = "";
                else
                {
                    float gap = (r.car.progress - car.progress);
                    row.right.text = (gap >= 0f ? "+" : "−") + Mathf.Abs(gap).ToString("0") + " м";
                }
            }

            // speed
            float kmh = car.Speed * 3.6f;
            speedText.text = Mathf.RoundToInt(kmh).ToString();
            speedText.color = car.Boosting ? new Color(0.45f, 0.85f, 1f) : Color.white;
            SetFill(boostFill, car.boostT / 1.8f);
            SetFill(driftFill, car.drifting ? Mathf.Clamp01(car.driftCharge / 2f) : 0f);
            driftFill.color = car.DriftLevel == 2 ? new Color(1f, 0.55f, 0.1f) : car.DriftLevel == 1 ? new Color(0.35f, 0.65f, 1f) : new Color(0.7f, 0.7f, 0.7f);

            // buff slot (roulette while rolling)
            if (me.rollT > 0f)
            {
                rollAnim += dt * 14f;
                var fake = RaceItems.All[(int)rollAnim % RaceItems.All.Length];
                itemGlyph.text = RaceItems.Glyph(fake);
                itemName.text = RaceItems.Name(fake);
                itemBg.color = Color.Lerp(new Color(0f, 0f, 0f, 0.55f), RaceItems.Color(fake) * 0.6f, 0.5f);
                itemKey.text = "";
            }
            else if (me.item != RaceItem.None)
            {
                var c = RaceItems.Color(me.item);
                itemGlyph.text = RaceItems.Glyph(me.item);
                itemGlyph.color = Color.white;
                itemName.text = RaceItems.Name(me.item);
                float pulse = 0.55f + 0.15f * Mathf.Sin(Time.time * 6f);
                itemBg.color = new Color(c.r * pulse, c.g * pulse, c.b * pulse, 0.85f);
                itemKey.text = "[E]  " + RaceItems.Hint(me.item);
            }
            else
            {
                itemGlyph.text = "";
                itemName.text = "";
                itemBg.color = new Color(0f, 0f, 0f, 0.4f);
                itemKey.text = "";
            }

            // minimap dots
            for (int i = 0; i < dots.Count; i++)
            {
                var d = dots[i];
                var r = i < race.racers.Count ? race.racers[i] : null;
                bool on = r != null && r.Visible;
                if (d.gameObject.activeSelf != on) d.gameObject.SetActive(on);
                if (!on) continue;
                Vector2 uv = MapUV(r.car.pos);
                d.rectTransform.anchorMin = d.rectTransform.anchorMax = uv;
                d.rectTransform.anchoredPosition = Vector2.zero;
                d.color = r.color;
                d.rectTransform.sizeDelta = Vector2.one * (r.isMe ? 18f : 12f);
                if (r.isMe) d.transform.SetAsLastSibling();
            }

            // centre: countdown, GO
            string big = "", sub = "";
            if (race.CurPhase == CarRace.Phase.Intro) { big = ""; sub = "ГОНКА: " + CarRace.Laps + " КРУГА"; }
            else if (race.CurPhase == CarRace.Phase.Countdown)
            {
                int n = Mathf.CeilToInt(CarRace.CountTime - race.PhaseT);
                big = n.ToString();
                sub = "Приготовьтесь!";
                float frac = 1f - Mathf.Repeat(CarRace.CountTime - race.PhaseT, 1f);
                bigPop = frac;
            }
            else if (race.CurPhase == CarRace.Phase.Racing && race.PhaseT < 1.2f) { big = "СТАРТ!"; bigPop = race.PhaseT / 1.2f; }
            bigText.text = big;
            bigSub.text = sub;
            float sc = big.Length > 0 ? Mathf.Lerp(1.5f, 1f, Mathf.Clamp01(bigPop * 4f)) : 1f;
            bigText.rectTransform.localScale = Vector3.one * sc;
            bigText.color = race.CurPhase == CarRace.Phase.Racing ? new Color(0.35f, 1f, 0.45f, 1f - Mathf.Clamp01((bigPop - 0.6f) / 0.4f)) : Color.white;
            hintText.gameObject.SetActive(race.CurPhase != CarRace.Phase.Results && (race.CurPhase != CarRace.Phase.Racing || race.PhaseT < 8f));

            // call-outs
            if (!me.finished && lap != lastLap && race.CurPhase == CarRace.Phase.Racing)
            {
                lastLap = lap;
                if (lap == CarRace.Laps) Flash("ПОСЛЕДНИЙ КРУГ!", null, new Color(1f, 0.6f, 0.15f));
                ProcAudio.Play(Sfx.AbilityReady, 0.5f, 0.02f);
            }
            if (car.turboEvent != 0)
            {
                Flash(car.turboEvent == 2 ? "СУПЕР-ТУРБО!" : "МИНИ-ТУРБО!", null, car.turboEvent == 2 ? new Color(1f, 0.55f, 0.1f) : new Color(0.35f, 0.65f, 1f));
                car.turboEvent = 0;
            }
            flashT -= dt;
            float fa = Mathf.Clamp01(flashT / 0.4f);
            flashTitle.color = new Color(flashTitle.color.r, flashTitle.color.g, flashTitle.color.b, fa);
            flashSub.color = new Color(1f, 1f, 1f, fa * 0.85f);
            flashTitle.rectTransform.localScale = Vector3.one * (1f + Mathf.Clamp01(flashT - 1.7f) * 1.2f);

            string warn = "";
            if (race.RocketComing(me) && !me.finished) warn = car.shieldUp ? "РАКЕТА! (щит)" : "РАКЕТА СЗАДИ!";
            else if (me.wrongT > 1.2f) warn = "НЕ ТУДА! (R — на трассу)";
            warnText.text = warn;
            warnText.enabled = warn.Length > 0 && Mathf.Repeat(Time.time * 4f, 1f) < 0.7f;

            // speed lines
            float fx = Mathf.Clamp01((car.Speed - 26f) / 18f) * 0.55f + (car.Boosting ? 0.45f : 0f);
            for (int i = 0; i < lines.Count; i++)
            {
                var l = lines[i];
                float a = fx * (0.25f + 0.75f * Mathf.PerlinNoise(i * 3.1f, Time.time * 4f));
                l.img.color = new Color(1f, 1f, 1f, a * 0.5f);
                if (a < 0.01f) continue;
                float rad = 330f + Mathf.Repeat(Time.time * 900f + i * 137f, 380f);
                Vector2 dir = new Vector2(Mathf.Cos(l.ang * Mathf.Deg2Rad), Mathf.Sin(l.ang * Mathf.Deg2Rad));
                l.rt.anchoredPosition = new Vector2(dir.x * rad * 1.6f, dir.y * rad);
                l.rt.sizeDelta = new Vector2(3f, 80f + 160f * a);
                l.rt.localRotation = Quaternion.Euler(0f, 0f, l.ang - 90f);
            }
        }
    }
}
