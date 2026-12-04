using UnityEngine;
using UnityEngine.UI;

namespace FPS
{
    /// <summary>
    /// Animated casino/slot-machine reel inside the ability HUD icon for "Рулетка" (AbilityType.Roulette):
    /// continuously scrolls through abilities while ready, locks onto the rolled ability with a golden
    /// reveal pop during the freeze window, and then transitions cleanly to the rolled ability's cooldown.
    /// </summary>
    public partial class AbilityHUD
    {
        RectTransform rouletteViewport, rouletteFrame;
        readonly RectTransform[] rouletteTileRt = new RectTransform[3];
        readonly Image[] rouletteTileBg = new Image[3];
        readonly Text[] rouletteTileGlyph = new Text[3];
        readonly Image[] rouletteFrameBars = new Image[10];

        AbilityType[] reelOrder;
        float reelPos;

        public bool IsRouletteReelVisible => rouletteViewport && rouletteViewport.gameObject.activeInHierarchy;
        public float RouletteReelPos => reelPos;

        void BuildRoulette(RectTransform iconRt)
        {
            BuildReelOrder();

            rouletteViewport = Rect("RouletteReel", iconRt, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(70f, 70f));
            rouletteViewport.SetSiblingIndex(cdFill.transform.GetSiblingIndex());
            rouletteViewport.gameObject.AddComponent<RectMask2D>();

            for (int i = 0; i < 3; i++)
            {
                var tr = Rect("Tile" + i, rouletteViewport, new Vector2(0.5f, 0.5f), new Vector2(0f, (i - 1) * 70f), new Vector2(70f, 70f));
                rouletteTileRt[i] = tr;
                rouletteTileBg[i] = Img(tr, Color.gray);
                rouletteTileGlyph[i] = Txt(Rect("Glyph", tr, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(70f, 70f)),
                                           42, TextAnchor.MiddleCenter, Color.white, true);
            }

            // Cylindrical drum shading on top/bottom edges inside the viewport
            var topShadow = Rect("TopDrumShadow", rouletteViewport, new Vector2(0.5f, 1f), new Vector2(0f, -6f), new Vector2(70f, 12f));
            Img(topShadow, new Color(0f, 0f, 0f, 0.45f));
            var botShadow = Rect("BotDrumShadow", rouletteViewport, new Vector2(0.5f, 0f), new Vector2(0f, 6f), new Vector2(70f, 12f));
            Img(botShadow, new Color(0f, 0f, 0f, 0.45f));

            // Golden slot-machine border + center pointer ticks (above cdFill)
            rouletteFrame = Rect("RouletteFrame", iconRt, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(74f, 74f));
            rouletteFrame.SetSiblingIndex(cdFill.transform.GetSiblingIndex() + 1);
            Color gold = new Color(1f, 0.84f, 0.22f, 1f);
            rouletteFrameBars[0] = Img(Rect("Top", rouletteFrame, new Vector2(0.5f, 1f), new Vector2(0f, -1.5f), new Vector2(74f, 3f)), gold);
            rouletteFrameBars[1] = Img(Rect("Bot", rouletteFrame, new Vector2(0.5f, 0f), new Vector2(0f, 1.5f), new Vector2(74f, 3f)), gold);
            rouletteFrameBars[2] = Img(Rect("Left", rouletteFrame, new Vector2(0f, 0.5f), new Vector2(1.5f, 0f), new Vector2(3f, 74f)), gold);
            rouletteFrameBars[3] = Img(Rect("Right", rouletteFrame, new Vector2(1f, 0.5f), new Vector2(-1.5f, 0f), new Vector2(3f, 74f)), gold);
            rouletteFrameBars[4] = Img(Rect("PinL", rouletteFrame, new Vector2(0f, 0.5f), new Vector2(3f, 0f), new Vector2(6f, 12f)), gold);
            rouletteFrameBars[5] = Img(Rect("PinR", rouletteFrame, new Vector2(1f, 0.5f), new Vector2(-3f, 0f), new Vector2(6f, 12f)), gold);
            rouletteFrameBars[6] = Img(Rect("CornerTL", rouletteFrame, new Vector2(0f, 1f), new Vector2(1.5f, -1.5f), new Vector2(7f, 7f)), Color.white);
            rouletteFrameBars[7] = Img(Rect("CornerTR", rouletteFrame, new Vector2(1f, 1f), new Vector2(-1.5f, -1.5f), new Vector2(7f, 7f)), Color.white);
            rouletteFrameBars[8] = Img(Rect("CornerBL", rouletteFrame, new Vector2(0f, 0f), new Vector2(1.5f, 1.5f), new Vector2(7f, 7f)), Color.white);
            rouletteFrameBars[9] = Img(Rect("CornerBR", rouletteFrame, new Vector2(1f, 0f), new Vector2(-1.5f, 1.5f), new Vector2(7f, 7f)), Color.white);

            HideRouletteSlot();
        }

        void BuildReelOrder()
        {
            var pool = AbilityDB.RoulettePool;
            if (pool == null || pool.Length == 0)
            {
                reelOrder = new[] { AbilityType.BlackHole, AbilityType.TimeDome, AbilityType.ThunderDash };
                return;
            }
            reelOrder = (AbilityType[])pool.Clone();
            for (int i = reelOrder.Length - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                var tmp = reelOrder[i];
                reelOrder[i] = reelOrder[j];
                reelOrder[j] = tmp;
            }
        }

        void HideRouletteSlot()
        {
            if (rouletteViewport) rouletteViewport.gameObject.SetActive(false);
            if (rouletteFrame) rouletteFrame.gameObject.SetActive(false);
            if (glyph) glyph.enabled = true;
        }

        void SetFrameColor(Color c)
        {
            for (int i = 0; i < rouletteFrameBars.Length; i++)
                if (rouletteFrameBars[i]) rouletteFrameBars[i].color = c;
        }

        bool UpdateRouletteSlot(float dt)
        {
            if (!user || user.Type != AbilityType.Roulette)
            {
                HideRouletteSlot();
                return false;
            }

            slotGroup.alpha = 1f;
            infoText.supportRichText = true;

            if (user.RouletteFrozen)
            {
                var rolledInfo = AbilityDB.Get(user.RouletteRolled != AbilityType.None ? user.RouletteRolled : AbilityType.Roulette);
                if (rouletteViewport) rouletteViewport.gameObject.SetActive(false);
                if (rouletteFrame) rouletteFrame.gameObject.SetActive(true);
                glyph.enabled = true;

                iconBg.color = rolledInfo.color;
                glyph.text = rolledInfo.glyph;
                nameText.text = rolledInfo.name;
                nameText.color = Color.Lerp(Color.white, rolledInfo.color, 0.35f);
                infoText.text = user.RoulettePendingCooldown > 0f
                    ? $"<color=#ffd75a>ВЫПАЛО!</color>   откат {user.RoulettePendingCooldown:0} с…"
                    : "<color=#ffd75a>ВЫПАЛО!</color>   откат сброшен!";
                cdFill.fillAmount = 0f;

                float flash = 0.35f + 0.35f * Mathf.Sin(Time.unscaledTime * 14f);
                SetFrameColor(Color.Lerp(new Color(1f, 0.82f, 0.2f), Color.white, flash));

                float pop = 1f + Mathf.Exp(-user.RouletteFreezeElapsed * 7f) * 0.24f;
                iconBg.rectTransform.localScale = Vector3.one * pop;
                return true;
            }

            if (user.Cooldown <= 0f)
            {
                if (reelOrder == null || reelOrder.Length == 0) BuildReelOrder();
                if (rouletteViewport) rouletteViewport.gameObject.SetActive(true);
                if (rouletteFrame) rouletteFrame.gameObject.SetActive(true);
                glyph.enabled = false;

                int n = reelOrder.Length;
                reelPos = (reelPos + dt * 7.5f) % n;
                int baseIdx = Mathf.FloorToInt(reelPos);
                float frac = reelPos - baseIdx;

                for (int k = 0; k < 3; k++)
                {
                    int idx = (baseIdx + k - 1 + n) % n;
                    var aInfo = AbilityDB.Get(reelOrder[idx]);
                    rouletteTileRt[k].anchoredPosition = new Vector2(0f, (k - 1 - frac) * 70f);
                    rouletteTileBg[k].color = aInfo.color;
                    rouletteTileGlyph[k].text = aInfo.glyph;
                }

                var curInfo = AbilityDB.Get(reelOrder[baseIdx % n]);
                iconBg.color = curInfo.color;
                nameText.text = "Рулетка: " + curInfo.name;
                nameText.color = Color.Lerp(Color.white, curInfo.color, 0.45f);
                infoText.text = "<b>[V]</b> — остановить рулетку!";
                cdFill.fillAmount = 0f;

                SetFrameColor(new Color(1f, 0.84f, 0.22f, 0.95f));
                float pulse = 1f + Mathf.Sin(Time.unscaledTime * 6f) * 0.03f;
                iconBg.rectTransform.localScale = Vector3.one * pulse;
                return true;
            }

            // Cooldown state after freeze ends
            HideRouletteSlot();
            var shownInfo = AbilityDB.Get(user.RouletteRolled != AbilityType.None ? user.RouletteRolled : AbilityType.Roulette);
            iconBg.color = shownInfo.color * new Color(0.55f, 0.55f, 0.55f, 1f);
            glyph.text = shownInfo.glyph;
            nameText.text = shownInfo.name;
            nameText.color = Color.Lerp(Color.white, shownInfo.color, 0.35f);
            infoText.text = $"перезарядка {user.Cooldown:0.0} с";
            cdFill.fillAmount = Mathf.Clamp01(user.Cooldown / Mathf.Max(0.01f, user.CooldownTotal));
            iconBg.rectTransform.localScale = Vector3.one;
            return true;
        }
    }
}
