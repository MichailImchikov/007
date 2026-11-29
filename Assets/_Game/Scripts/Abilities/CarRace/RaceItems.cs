using UnityEngine;

namespace FPS
{
    /// <summary>Buffs picked up from the item boxes of the race (E to use).</summary>
    public enum RaceItem : byte { None, Nitro, Rocket, Oil, Shield, Hop }

    /// <summary>
    /// Names, colours and odds of the race buffs. Odds depend on the place: the leader mostly gets defensive
    /// items (oil, shield), the back of the pack gets nitro and homing rockets to catch up.
    /// </summary>
    public static class RaceItems
    {
        public static readonly RaceItem[] All = { RaceItem.Nitro, RaceItem.Rocket, RaceItem.Oil, RaceItem.Shield, RaceItem.Hop };

        public static string Name(RaceItem i)
        {
            switch (i)
            {
                case RaceItem.Nitro: return "НИТРО";
                case RaceItem.Rocket: return "РАКЕТА";
                case RaceItem.Oil: return "МАСЛО";
                case RaceItem.Shield: return "ЩИТ";
                case RaceItem.Hop: return "ПРЫЖОК";
            }
            return "";
        }

        public static string Hint(RaceItem i)
        {
            switch (i)
            {
                case RaceItem.Nitro: return "ускорение";
                case RaceItem.Rocket: return "в того, кто впереди";
                case RaceItem.Oil: return "лужа позади";
                case RaceItem.Shield: return "блокирует удар";
                case RaceItem.Hop: return "подскок";
            }
            return "";
        }

        public static string Glyph(RaceItem i)
        {
            switch (i)
            {
                case RaceItem.Nitro: return "»»";
                case RaceItem.Rocket: return "=>";
                case RaceItem.Oil: return "●";
                case RaceItem.Shield: return "◊";
                case RaceItem.Hop: return "^";
            }
            return "";
        }

        public static Color Color(RaceItem i)
        {
            switch (i)
            {
                case RaceItem.Nitro: return new Color(0.25f, 0.7f, 1f);
                case RaceItem.Rocket: return new Color(1f, 0.3f, 0.2f);
                case RaceItem.Oil: return new Color(0.55f, 0.4f, 0.85f);
                case RaceItem.Shield: return new Color(0.3f, 1f, 0.85f);
                case RaceItem.Hop: return new Color(1f, 0.85f, 0.2f);
            }
            return UnityEngine.Color.white;
        }

        /// <summary>Random buff; <paramref name="back"/> 0 = leader … 1 = last place.</summary>
        public static RaceItem Roll(float back)
        {
            back = Mathf.Clamp01(back);
            float[] w =
            {
                1f + 3f * back,        // nitro
                0.3f + 2.6f * back,    // rocket
                2.5f - 1.6f * back,    // oil
                2f - 1f * back,        // shield
                1.5f - 0.6f * back,    // hop
            };
            float total = 0f;
            foreach (var x in w) total += x;
            float r = Random.value * total;
            for (int i = 0; i < w.Length; i++)
            {
                r -= w[i];
                if (r <= 0f) return All[i];
            }
            return RaceItem.Nitro;
        }
    }
}
