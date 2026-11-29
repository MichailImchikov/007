using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FPS
{
    /// <summary>
    /// Effects and procedural sounds of the car race: shared particle systems (tyre smoke, drift sparks, boost
    /// flames, dust), skid marks (one ring-buffer mesh for every car) and the synthesized clips (engine loop whose
    /// pitch follows the revs, tyre screech loop, boost whoosh, countdown beeps).
    /// </summary>
    public static class RaceFX
    {
        static GameObject host;
        static ParticleSystem smoke, spark, flame, dust;
        static SkidMarks skids;
        static AudioSource[] src2D;
        static int srcIdx;

        public static SkidMarks Skids => skids;

        public static void Ensure(Transform parent)
        {
            if (host) return;
            host = new GameObject("RaceFX");
            host.transform.SetParent(parent, false);
            var soft = FX.SoftCircle(64, 2.2f);
            smoke = MakePS("TyreSmoke", FX.MakeParticleMat("RaceSmoke", FX.SmokeTex(64, 9), false, Color.white), 1500, true, false, 0.2f);
            dust = MakePS("Dust", FX.MakeParticleMat("RaceDust", FX.SmokeTex(64, 4), false, Color.white), 600, true, false, 0.1f);
            spark = MakePS("Sparks", FX.MakeParticleMat("RaceSpark", soft, true, new Color(3f, 3f, 3f, 1f)), 800, false, true, 0f);
            flame = MakePS("Flames", FX.MakeParticleMat("RaceFlame", soft, true, new Color(2.5f, 2.5f, 2.5f, 1f)), 800, false, false, 0f);
            var sk = new GameObject("SkidMarks");
            sk.transform.SetParent(host.transform, false);
            skids = sk.AddComponent<SkidMarks>();
            src2D = new AudioSource[6];
            for (int i = 0; i < src2D.Length; i++)
            {
                var s = host.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.spatialBlend = 0f;
                src2D[i] = s;
            }
        }

        public static void Clear()
        {
            foreach (var ps in new[] { smoke, spark, flame, dust }) if (ps) ps.Clear();
            if (skids) skids.Clear();
        }

        static ParticleSystem MakePS(string name, Material mat, int max, bool grow, bool stretch, float fadeIn)
        {
            var go = new GameObject(name);
            go.transform.SetParent(host.transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = max;
            main.startSpeed = 0f;
            main.gravityModifier = 0f;
            var em = ps.emission;
            em.enabled = false;
            em.rateOverTime = 0f;
            var sh = ps.shape;
            sh.enabled = false;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      fadeIn > 0f
                          ? new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, fadeIn), new GradientAlphaKey(0f, 1f) }
                          : new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);
            var sz = ps.sizeOverLifetime;
            sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, grow ? AnimationCurve.Linear(0f, 0.5f, 1f, 2f) : AnimationCurve.Linear(0f, 1f, 1f, 0.2f));
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            if (stretch)
            {
                r.renderMode = ParticleSystemRenderMode.Stretch;
                r.velocityScale = 0.035f;
                r.lengthScale = 1.2f;
            }
            ps.Play();
            return ps;
        }

        static void Emit(ParticleSystem ps, Vector3 p, Vector3 v, float size, float life, Color c)
        {
            if (!ps) return;
            var ep = new ParticleSystem.EmitParams
            {
                position = p, velocity = v, startSize = size, startLifetime = life, startColor = c,
                rotation = Random.Range(0f, 360f), applyShapeToPosition = false
            };
            ps.Emit(ep, 1);
        }

        public static void Smoke(Vector3 p, Vector3 v, float size, float alpha)
            => Emit(smoke, p, v + Random.insideUnitSphere * 0.6f + Vector3.up * 0.7f, size * Random.Range(0.8f, 1.2f), Random.Range(0.9f, 1.6f), new Color(0.92f, 0.92f, 0.94f, alpha));

        public static void Dust(Vector3 p, Vector3 v, float size, Color c)
            => Emit(dust, p, v + Random.insideUnitSphere * 1.2f + Vector3.up, size, Random.Range(0.7f, 1.3f), c);

        public static void Spark(Vector3 p, Vector3 v, Color c)
            => Emit(spark, p, v + Random.insideUnitSphere * 3f + Vector3.up * 2f, Random.Range(0.05f, 0.11f), Random.Range(0.15f, 0.35f), c);

        public static void Flame(Vector3 p, Vector3 v, float size, Color c)
            => Emit(flame, p, v + Random.insideUnitSphere * 0.4f, size * Random.Range(0.8f, 1.2f), Random.Range(0.08f, 0.16f), c);

        public static void Burst(Vector3 p, int n, Color c, float speed)
        {
            for (int i = 0; i < n; i++) Emit(spark, p, Random.onUnitSphere * speed + Vector3.up * speed * 0.4f, Random.Range(0.06f, 0.14f), Random.Range(0.25f, 0.6f), c);
        }

        // ------------------------------------------------------------------ audio

        public static void Play(AudioClip clip, float volume, float pitch = 1f)
        {
            if (!clip || src2D == null) return;
            srcIdx = (srcIdx + 1) % src2D.Length;
            var s = src2D[srcIdx];
            if (!s) return;
            s.pitch = pitch;
            s.PlayOneShot(clip, volume * ProcAudio.MasterVolume);
        }

        static AudioClip engine, screech, whoosh, beep, beepGo, fanfare;
        const int SR = 44100;

        /// <summary>One-second seamless engine loop around 60 Hz (pitch it up with the revs).</summary>
        public static AudioClip Engine => engine ? engine : engine = MakeEngine();
        public static AudioClip Screech => screech ? screech : screech = MakeScreech();
        public static AudioClip Whoosh => whoosh ? whoosh : whoosh = MakeWhoosh();
        public static AudioClip Beep => beep ? beep : beep = MakeBeep(660f, 0.22f);
        public static AudioClip BeepGo => beepGo ? beepGo : beepGo = MakeBeep(990f, 0.55f);
        public static AudioClip Fanfare => fanfare ? fanfare : fanfare = MakeFanfare();

        static AudioClip Clip(string name, float[] d)
        {
            var c = AudioClip.Create(name, d.Length, 1, SR, false);
            c.SetData(d, 0);
            return c;
        }

        static void Normalize(float[] d, float peak)
        {
            float m = 0f;
            foreach (var v in d) m = Mathf.Max(m, Mathf.Abs(v));
            if (m < 1e-5f) return;
            float k = peak / m;
            for (int i = 0; i < d.Length; i++) d[i] *= k;
        }

        static AudioClip MakeEngine()
        {
            int n = SR;
            var d = new float[n];
            var rnd = new System.Random(5);
            float lp = 0f;
            const float f = 60f; // integer cycles per second: the loop wraps cleanly
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                float ph = 2f * Mathf.PI * f * t;
                // firing pulses: a rich harmonic stack with a slow "lope" (half-order modulation)
                float s = Mathf.Sin(ph) * 0.55f + Mathf.Sin(ph * 2f + 0.4f) * 0.4f + Mathf.Sin(ph * 3f + 1.2f) * 0.26f
                        + Mathf.Sin(ph * 4f + 0.7f) * 0.18f + Mathf.Sin(ph * 6f) * 0.1f + Mathf.Sin(ph * 8f + 2f) * 0.06f;
                s *= 0.8f + 0.2f * Mathf.Sin(ph * 0.5f);
                float saw = Mathf.Repeat(f * 2f * t, 1f) - 0.5f;
                s += saw * 0.18f;
                float w = (float)(rnd.NextDouble() * 2.0 - 1.0);
                lp += (w - lp) * 0.12f;
                s += lp * 0.35f * (0.6f + 0.4f * Mathf.Sin(ph));
                d[i] = s;
            }
            int fade = SR / 50;
            for (int i = 0; i < fade; i++) d[i] = Mathf.Lerp(d[n - fade + i], d[i], i / (float)fade);
            var trimmed = new float[n - fade];
            System.Array.Copy(d, trimmed, n - fade);
            Normalize(trimmed, 0.75f);
            return Clip("race_engine", trimmed);
        }

        static AudioClip MakeScreech()
        {
            int n = SR;
            var d = new float[n];
            var rnd = new System.Random(11);
            float b1 = 0f, b2 = 0f;
            // resonant band-pass around ~1.4 kHz (tyre squeal) + a wobbling tone
            float fc = 1400f, q = 9f;
            float w0 = 2f * Mathf.PI * fc / SR, alpha = Mathf.Sin(w0) / (2f * q);
            float a0 = 1f + alpha, a1 = -2f * Mathf.Cos(w0), a2 = 1f - alpha;
            float x1 = 0f, x2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                float x = (float)(rnd.NextDouble() * 2.0 - 1.0);
                float y = (alpha * x - alpha * x2 - a1 * b1 - a2 * b2) / a0;
                x2 = x1; x1 = x; b2 = b1; b1 = y;
                float tone = Mathf.Sin(2f * Mathf.PI * (900f * t + 6f * Mathf.Sin(2f * Mathf.PI * 7f * t) / (2f * Mathf.PI * 7f) * 40f));
                d[i] = y * 2.2f + tone * 0.12f;
            }
            int fade = SR / 20;
            for (int i = 0; i < fade; i++) d[i] = Mathf.Lerp(d[n - fade + i], d[i], i / (float)fade);
            var trimmed = new float[n - fade];
            System.Array.Copy(d, trimmed, n - fade);
            Normalize(trimmed, 0.5f);
            return Clip("race_screech", trimmed);
        }

        static AudioClip MakeWhoosh()
        {
            int n = (int)(SR * 0.8f);
            var d = new float[n];
            var rnd = new System.Random(21);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                float w = (float)(rnd.NextDouble() * 2.0 - 1.0);
                float k = Mathf.Lerp(0.03f, 0.35f, t * (2f - t));
                lp += (w - lp) * k;
                float env = Mathf.Clamp01(t * 12f) * Mathf.Pow(1f - t, 1.6f);
                float tone = Mathf.Sin(2f * Mathf.PI * (180f + 500f * t) * t * 0.8f) * 0.25f;
                d[i] = (lp * 1.3f + tone) * env;
            }
            Normalize(d, 0.8f);
            return Clip("race_whoosh", d);
        }

        static AudioClip MakeBeep(float freq, float len)
        {
            int n = (int)(SR * len);
            var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                float env = Mathf.Clamp01(t * 300f) * Mathf.Clamp01((len - t) / 0.06f);
                d[i] = (Mathf.Sin(2f * Mathf.PI * freq * t) * 0.7f + Mathf.Sin(2f * Mathf.PI * freq * 2f * t) * 0.2f) * env * 0.6f;
            }
            return Clip("race_beep" + freq, d);
        }

        static AudioClip MakeFanfare()
        {
            float[] notes = { 523.25f, 659.25f, 783.99f, 1046.5f };
            float len = 0.9f;
            int n = (int)(SR * len);
            var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                float s = 0f;
                for (int k = 0; k < notes.Length; k++)
                {
                    float st = k * 0.11f;
                    if (t < st) continue;
                    float lt = t - st;
                    float env = Mathf.Clamp01(lt * 80f) * Mathf.Exp(-lt * (k == notes.Length - 1 ? 2.5f : 7f));
                    s += (Mathf.Sin(2f * Mathf.PI * notes[k] * lt) + 0.3f * Mathf.Sin(4f * Mathf.PI * notes[k] * lt)) * env;
                }
                d[i] = s;
            }
            Normalize(d, 0.6f);
            return Clip("race_fanfare", d);
        }
    }

    /// <summary>Skid marks of every car: one dynamic mesh, a ring buffer of quads laid behind the rear wheels.</summary>
    public class SkidMarks : MonoBehaviour
    {
        const int Max = 2000;
        Mesh mesh;
        Vector3[] verts;
        Color32[] cols;
        int next;
        bool dirty;
        readonly Dictionary<int, (Vector3 l, Vector3 r)> last = new Dictionary<int, (Vector3, Vector3)>();
        static Material mat;

        void Awake()
        {
            verts = new Vector3[Max * 4];
            cols = new Color32[Max * 4];
            var uv = new Vector2[Max * 4];
            var tris = new int[Max * 6];
            for (int i = 0; i < Max; i++)
            {
                int v = i * 4, t = i * 6;
                tris[t] = v; tris[t + 1] = v + 2; tris[t + 2] = v + 1;
                tris[t + 3] = v + 1; tris[t + 4] = v + 2; tris[t + 5] = v + 3;
                uv[v] = new Vector2(0f, 0f); uv[v + 1] = new Vector2(1f, 0f); uv[v + 2] = new Vector2(0f, 1f); uv[v + 3] = new Vector2(1f, 1f);
            }
            mesh = new Mesh { name = "SkidMarks", indexFormat = IndexFormat.UInt32 };
            mesh.MarkDynamic();
            mesh.vertices = verts;
            mesh.uv = uv;
            mesh.colors32 = cols;
            mesh.triangles = tris;
            mesh.bounds = new Bounds(RaceTrack.Center, Vector3.one * 6000f);
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = gameObject.AddComponent<MeshRenderer>();
            if (!mat)
            {
                var tex = new Texture2D(4, 16, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < 16; y++) for (int x = 0; x < 4; x++) tex.SetPixel(x, y, new Color(1f, 1f, 1f, x == 0 || x == 3 ? 0.4f : 1f));
                tex.Apply();
                mat = FX.MakeParticleMat("RaceSkid", tex, false, new Color(0.05f, 0.05f, 0.05f, 0.75f), true);
            }
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        public void Clear()
        {
            last.Clear();
            for (int i = 0; i < verts.Length; i++) verts[i] = Vector3.zero;
            dirty = true;
        }

        /// <summary>Extends the mark of one wheel (key) to <paramref name="p"/>; intensity 0..1.</summary>
        public void Add(int key, Vector3 p, Vector3 side, float intensity)
        {
            p += Vector3.up * 0.04f;
            side *= 0.17f;
            Vector3 l = p - side, r = p + side;
            if (last.TryGetValue(key, out var prev))
            {
                if ((prev.l - l).sqrMagnitude < 0.25f) return; // keep segments ~0.5 m
                if ((prev.l - l).sqrMagnitude > 9f) { last[key] = (l, r); return; }
                int v = next * 4;
                verts[v] = prev.l; verts[v + 1] = prev.r; verts[v + 2] = l; verts[v + 3] = r;
                byte a = (byte)(Mathf.Clamp01(intensity) * 255f);
                var c = new Color32(255, 255, 255, a);
                cols[v] = c; cols[v + 1] = c; cols[v + 2] = c; cols[v + 3] = c;
                next = (next + 1) % Max;
                dirty = true;
            }
            last[key] = (l, r);
        }

        public void Break(int key) => last.Remove(key);

        void LateUpdate()
        {
            if (!dirty) return;
            dirty = false;
            mesh.vertices = verts;
            mesh.colors32 = cols;
        }
    }
}
