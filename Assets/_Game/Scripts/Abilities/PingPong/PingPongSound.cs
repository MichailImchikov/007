using UnityEngine;

namespace FPS
{
    /// <summary>
    /// Procedural sounds of the ping-pong minigame (synthesized once, no assets): the paddle "pock", the softer
    /// wall tick, countdown beeps, the serve chime and the descending buzz of a missed ball.
    /// </summary>
    public static class PingPongSound
    {
        const int SR = 44100;
        public static AudioClip Pock, Wall, Beep, Go, Miss;

        public static void Ensure()
        {
            if (Pock && Wall && Beep && Go && Miss) return;
            var rng = new System.Random(4711);
            Pock = Make("pp_pock", 0.08f, t =>
                (Mathf.Sin(2f * Mathf.PI * 1250f * t) * 0.8f + Mathf.Sin(2f * Mathf.PI * 2650f * t) * 0.25f) * Mathf.Exp(-t / 0.012f)
                + ((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-t / 0.0015f) * 0.5f);
            Wall = Make("pp_wall", 0.05f, t =>
                Mathf.Sin(2f * Mathf.PI * 760f * t) * Mathf.Exp(-t / 0.008f) * 0.7f
                + ((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-t / 0.001f) * 0.3f);
            Beep = Make("pp_beep", 0.13f, t => Tone(880f, t) * Env(t, 0.13f) * 0.45f);
            Go = Make("pp_go", 0.28f, t => (Tone(1320f, t) + Tone(1980f, t) * 0.4f) * Env(t, 0.28f) * 0.4f);
            float phase = 0f;
            Miss = Make("pp_miss", 0.6f, t =>
            {
                float f = Mathf.Lerp(520f, 80f, t / 0.6f);
                phase += f / SR;
                float saw = (phase % 1f) * 2f - 1f;
                return saw * Mathf.Exp(-t / 0.35f) * 0.45f;
            });
        }

        static float Tone(float f, float t) { float s = Mathf.Sin(2f * Mathf.PI * f * t); return s + Mathf.Sin(6f * Mathf.PI * f * t) * 0.25f; }

        static float Env(float t, float len) => Mathf.Clamp01(t / 0.005f) * Mathf.Clamp01((len - t) / 0.04f);

        static AudioClip Make(string name, float len, System.Func<float, float> f)
        {
            int n = Mathf.CeilToInt(len * SR);
            var data = new float[n];
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(f(i / (float)SR), -1f, 1f);
            var c = AudioClip.Create(name, n, 1, SR, false);
            c.SetData(data, 0);
            return c;
        }
    }
}
