using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FPS
{
    /// <summary>A boost pad lying on the road: driving over it gives a short boost.</summary>
    public class BoostPad
    {
        public float s, lat;
        public const float HalfLen = 3f, HalfWid = 1.8f;
    }

    /// <summary>A floating item box: driving through it gives a random buff (local cars only), respawns after a moment.</summary>
    public class ItemBox
    {
        public float s, lat;
        public Vector3 pos;
        public Transform t;
        public Material mat;
        public float respawn;
        public bool Up => respawn <= 0f;
    }

    /// <summary>
    /// The race circuit "Гонки": built at runtime far above every map (around <see cref="Center"/>) and fully
    /// deterministic from a seed, so every machine builds the same track. One hand-designed layout (long start
    /// straight, fast sweepers, a chicane, a tight hairpin, a jump) varied by the seed: mirrored, rotated, stretched,
    /// with its own hills, banking, item boxes and boost pads.
    ///
    /// The cars don't use the physics engine: everything they need is analytic. <see cref="Project"/> maps a
    /// world point to track coordinates (s = distance along the centre line, lat = sideways offset, + to the right),
    /// <see cref="Height"/> gives the road surface (hills, banked turns, the ramp) and the barriers are simply
    /// |lat| ≤ <see cref="WallLat"/> — no tunnelling, no stuck cars, perfect sliding along walls.
    /// </summary>
    public class RaceTrack
    {
        public const float HalfWidth = 7.5f, CurbWidth = 1.2f, WallHeight = 1.1f, WallThick = 0.5f;
        /// <summary>Inner face of the barriers (the curbs are drivable).</summary>
        public const float WallLat = HalfWidth + CurbWidth;
        public const int Checkpoints = 8;
        public const float RampLen = 16f, RampHeight = 2.1f;
        public static readonly Vector3 Center = new Vector3(0f, 3000f, 0f);

        // the layout (metres, before scaling); index 1 is the start / finish line on the long straight
        static readonly Vector2[] Template =
        {
            new Vector2(-160, -120), new Vector2(-40, -124), new Vector2(80, -120), new Vector2(160, -95), new Vector2(200, -30),
            new Vector2(190, 50), new Vector2(140, 95), new Vector2(95, 80), new Vector2(55, 105), new Vector2(45, 150),
            new Vector2(44, 190), new Vector2(32, 220), new Vector2(8, 230), new Vector2(-12, 212), new Vector2(-16, 170),
            new Vector2(-30, 120), new Vector2(-70, 92), new Vector2(-130, 108), new Vector2(-185, 70), new Vector2(-210, -10),
            new Vector2(-200, -85),
        };

        public int N { get; private set; }
        public float Length { get; private set; }
        public float Ds { get; private set; }
        public float GroundY { get; private set; }
        public float RampS { get; private set; }
        public float SunYaw { get; private set; }
        /// <summary>Plan extents of the centre line (x, z) for the minimap.</summary>
        public Rect Plan { get; private set; }
        public GameObject Root { get; private set; }
        /// <summary>The five start lights on the gantry.</summary>
        public Renderer[] StartLamps { get; private set; }

        Vector3[] pos, tan, right;
        float[] bank, curv, line, speed;
        public readonly List<BoostPad> pads = new List<BoostPad>();
        public readonly List<ItemBox> boxes = new List<ItemBox>();

        // ------------------------------------------------------------------ queries

        public float Wrap(float s)
        {
            s %= Length;
            if (s < 0f) s += Length;
            return s;
        }

        /// <summary>a − b along the loop, in (−L/2, L/2].</summary>
        public float Delta(float a, float b)
        {
            float d = Wrap(a - b);
            if (d > Length * 0.5f) d -= Length;
            return d;
        }

        void Seg(float s, out int i, out int j, out float u)
        {
            float f = Wrap(s) / Ds;
            i = (int)f;
            if (i >= N) i = N - 1;
            u = f - i;
            j = (i + 1) % N;
        }

        public Vector3 CenterAt(float s) { Seg(s, out int i, out int j, out float u); return Vector3.Lerp(pos[i], pos[j], u); }
        public Vector3 Tangent(float s) { Seg(s, out int i, out int j, out float u); return Vector3.Slerp(tan[i], tan[j], u); }
        public Vector3 Right(float s) { var t = Tangent(s); return new Vector3(t.z, 0f, -t.x); }
        public float BankAt(float s) { Seg(s, out int i, out int j, out float u); return Mathf.Lerp(bank[i], bank[j], u); }
        public float Curv(float s) { Seg(s, out int i, out int j, out float u); return Mathf.Lerp(curv[i], curv[j], u); }
        public float LineLat(float s) { Seg(s, out int i, out int j, out float u); return Mathf.Lerp(line[i], line[j], u); }
        public float AISpeed(float s) { Seg(s, out int i, out int j, out float u); return Mathf.Lerp(speed[i], speed[j], u); }
        public float TangentYaw(float s) { var t = Tangent(s); return Mathf.Atan2(t.x, t.z) * Mathf.Rad2Deg; }

        /// <summary>Extra height of the jump ramp (a curved kicker over the full width).</summary>
        public float Ramp(float s)
        {
            float d = Wrap(s - RampS);
            if (d >= RampLen) return 0f;
            float u = d / RampLen;
            return RampHeight * u * u;
        }

        public bool OnRamp(float s) => Wrap(s - RampS) < RampLen;

        float RoadHeight(float s, float lat) => CenterAt(s).y + lat * BankAt(s);

        /// <summary>Drivable surface height (road, banking, ramp).</summary>
        public float Height(float s, float lat) => RoadHeight(s, lat) + Ramp(s);

        /// <summary>Surface point at track coordinates.</summary>
        public Vector3 Point(float s, float lat)
        {
            Vector3 p = CenterAt(s) + Right(s) * lat;
            p.y = Height(s, lat);
            return p;
        }

        Vector3 RoadPoint(float s, float lat)
        {
            Vector3 p = CenterAt(s) + Right(s) * lat;
            p.y = RoadHeight(s, lat);
            return p;
        }

        /// <summary>Road slope along the track (rise per metre, ramp excluded).</summary>
        public float Slope(float s) => (CenterAt(s + 1f).y - CenterAt(s - 1f).y) * 0.5f;

        /// <summary>World point → track coordinates, searching around <paramref name="hint"/> (± window metres).</summary>
        public float Project(Vector3 p, float hint, out float lat, int window = 40)
        {
            int h = Mathf.RoundToInt(Wrap(hint) / Ds) % N;
            int best = h;
            float bd = float.MaxValue;
            window = Mathf.Min(window, N / 2);
            for (int k = -window; k <= window; k++)
            {
                int i = ((h + k) % N + N) % N;
                float dx = p.x - pos[i].x, dz = p.z - pos[i].z;
                float d = dx * dx + dz * dz;
                if (d < bd) { bd = d; best = i; }
            }
            float s;
            int nx = (best + 1) % N;
            float t = SegT(p, pos[best], pos[nx]);
            if (t >= 0f) s = (best + Mathf.Min(t, 1f)) * Ds;
            else
            {
                int pv = (best - 1 + N) % N;
                s = (best - 1 + Mathf.Clamp01(SegT(p, pos[pv], pos[best]))) * Ds;
            }
            s = Wrap(s);
            Vector3 c = CenterAt(s), r = Right(s);
            lat = (p.x - c.x) * r.x + (p.z - c.z) * r.z;
            return s;
        }

        static float SegT(Vector3 p, Vector3 a, Vector3 b)
        {
            float abx = b.x - a.x, abz = b.z - a.z;
            float l2 = abx * abx + abz * abz;
            if (l2 < 1e-6f) return 0f;
            return ((p.x - a.x) * abx + (p.z - a.z) * abz) / l2;
        }

        /// <summary>Projection with a full search (for points with no history).</summary>
        public float ProjectGlobal(Vector3 p, out float lat) => Project(p, 0f, out lat, N / 2 + 1);

        /// <summary>Start grid: two staggered columns behind the line.</summary>
        public void GridSlot(int k, out float s, out float lat)
        {
            int row = k / 2, col = k % 2;
            s = Wrap(-9f - row * 8f - col * 4f);
            lat = col == 0 ? -3.6f : 3.6f;
        }

        public float CheckpointS(int k) => Wrap(k * Length / Checkpoints);

        // ------------------------------------------------------------------ build

        public static RaceTrack Build(int seed, Transform parent)
        {
            var t = new RaceTrack();
            t.Generate(seed);
            t.BuildGeometry(seed, parent);
            return t;
        }

        public void Destroy()
        {
            if (Root) Object.Destroy(Root);
            Root = null;
            foreach (var o in owned) if (o) Object.Destroy(o);
            owned.Clear();
        }

        /// <summary>Meshes and materials made for this track only (freed with it).</summary>
        readonly List<Object> owned = new List<Object>();

        void Generate(int seed)
        {
            var rnd = new System.Random(seed);
            bool mirror = rnd.NextDouble() < 0.5;
            float rot = (float)rnd.NextDouble() * 360f;
            float sx = 0.92f + (float)rnd.NextDouble() * 0.16f, sz = 0.92f + (float)rnd.NextDouble() * 0.16f;
            float ph1 = (float)rnd.NextDouble() * 6.283f, ph2 = (float)rnd.NextDouble() * 6.283f;
            float amp1 = 2.5f + (float)rnd.NextDouble() * 1.5f, amp2 = 1.2f + (float)rnd.NextDouble() * 1.2f;
            SunYaw = (float)rnd.NextDouble() * 360f;
            float[] padR = new float[5];
            for (int i = 0; i < padR.Length; i++) padR[i] = (float)rnd.NextDouble();

            float scale = 0.88f;
            for (int attempt = 0; attempt < 4; attempt++)
            {
                var ctrl = new Vector2[Template.Length];
                Quaternion q = Quaternion.Euler(0f, rot, 0f);
                for (int i = 0; i < ctrl.Length; i++)
                {
                    Vector2 v = Template[i];
                    Vector3 w = q * new Vector3(v.x * (mirror ? -1f : 1f) * sx * scale, 0f, v.y * sz * scale);
                    ctrl[i] = new Vector2(w.x, w.z);
                }
                Resample(ctrl);
                ComputeFrames();
                float minR = float.MaxValue;
                for (int i = 0; i < N; i++) if (Mathf.Abs(curv[i]) > 1e-5f) minR = Mathf.Min(minR, 1f / Mathf.Abs(curv[i]));
                if (minR >= 11.5f || attempt == 3) break;
                scale *= Mathf.Clamp(11.5f / minR, 1.03f, 1.25f);
            }

            // hills (flat around the start line), then frames again with the heights in
            float minH = float.MaxValue;
            for (int k = 0; k < N; k++)
            {
                float s = k * Ds;
                float fromStart = Mathf.Min(s, Length - s);
                float flat = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((fromStart - 30f) / 70f));
                float h = (amp1 * Mathf.Sin(6.283f * 2f * s / Length + ph1) + amp2 * Mathf.Sin(6.283f * 3f * s / Length + ph2)) * flat;
                pos[k].y = Center.y + h;
                minH = Mathf.Min(minH, pos[k].y);
            }
            GroundY = minH - 4f;

            // jump ramp: on the straightest stretch of the middle of the lap
            float bestS = Length * 0.5f, bestC = float.MaxValue;
            for (float s = Length * 0.25f; s < Length * 0.8f; s += 5f)
            {
                float mc = 0f;
                for (float d = -45f; d <= 55f; d += 3f) mc = Mathf.Max(mc, Mathf.Abs(Curv(s + d)));
                if (mc < bestC) { bestC = mc; bestS = s; }
            }
            RampS = bestS;
            // no banking on the jump
            for (int k = 0; k < N; k++)
            {
                float d = Mathf.Abs(Delta(k * Ds, RampS + RampLen * 0.5f));
                bank[k] *= Mathf.Clamp01((d - 30f) / 20f);
            }

            // AI racing line (inside of the coming turn) and target speed
            line = new float[N];
            var raw = new float[N];
            for (int k = 0; k < N; k++)
            {
                float a = 0f;
                for (int d = 0; d < 25; d++) a += curv[(k + d) % N];
                raw[k] = Mathf.Clamp(a / 25f * 160f, -1f, 1f) * (HalfWidth - 2.2f);
            }
            Smooth(raw, 10, 4);
            System.Array.Copy(raw, line, N);
            speed = new float[N];
            for (int k = 0; k < N; k++) speed[k] = Mathf.Min(41f, Mathf.Sqrt(26f / Mathf.Max(Mathf.Abs(curv[k]), 1e-4f)));
            for (int pass = 0; pass < 2; pass++)
                for (int k = N - 1; k >= 0; k--)
                {
                    float nextV = speed[(k + 1) % N];
                    speed[k] = Mathf.Min(speed[k], Mathf.Sqrt(nextV * nextV + 2f * 17f * Ds));
                }

            // item box rows and boost pads
            float[] rows = { 0.2f, 0.52f, 0.8f };
            foreach (float f in rows)
            {
                float s = f * Length;
                if (Mathf.Abs(Delta(s, RampS)) < 60f) s += 90f;
                foreach (float l in new[] { -5.4f, -1.8f, 1.8f, 5.4f })
                    boxes.Add(new ItemBox { s = Wrap(s), lat = l });
            }
            float[] padAt = { 0.1f, 0.38f, 0.66f, 0.92f };
            for (int i = 0; i < padAt.Length; i++)
            {
                float s = padAt[i] * Length;
                for (int guard = 0; guard < 6; guard++)
                {
                    bool bad = Mathf.Abs(Delta(s, RampS)) < 50f;
                    foreach (var b in boxes) if (Mathf.Abs(Delta(s, b.s)) < 25f) bad = true;
                    if (!bad) break;
                    s += 30f;
                }
                pads.Add(new BoostPad { s = Wrap(s), lat = (padR[i] - 0.5f) * 8f });
            }
            pads.Add(new BoostPad { s = Wrap(RampS - 24f), lat = 0f });
        }

        void Resample(Vector2[] ctrl)
        {
            int n = ctrl.Length;
            const int Sub = 24;
            var dense = new List<Vector2>(n * Sub);
            for (int k = 0; k < n; k++)
            {
                int i = (k + 1) % n; // start at control point 1 (the start line)
                Vector2 p0 = ctrl[(i - 1 + n) % n], p1 = ctrl[i], p2 = ctrl[(i + 1) % n], p3 = ctrl[(i + 2) % n];
                for (int j = 0; j < Sub; j++) dense.Add(CatmullRom(p0, p1, p2, p3, j / (float)Sub));
            }
            int m = dense.Count;
            var cum = new float[m + 1];
            for (int i = 1; i <= m; i++) cum[i] = cum[i - 1] + Vector2.Distance(dense[i - 1], dense[i % m]);
            Length = cum[m];
            N = Mathf.Max(64, Mathf.RoundToInt(Length));
            Ds = Length / N;
            pos = new Vector3[N];
            int seg = 0;
            for (int k = 0; k < N; k++)
            {
                float s = k * Ds;
                while (seg < m - 1 && cum[seg + 1] < s) seg++;
                float u = Mathf.InverseLerp(cum[seg], cum[seg + 1], s);
                Vector2 v = Vector2.Lerp(dense[seg], dense[(seg + 1) % m], u);
                pos[k] = new Vector3(Center.x + v.x, Center.y, Center.z + v.y);
            }
            float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
            foreach (var p in pos) { x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); z0 = Mathf.Min(z0, p.z); z1 = Mathf.Max(z1, p.z); }
            Plan = Rect.MinMaxRect(x0, z0, x1, z1);
        }

        /// <summary>Centripetal Catmull-Rom (no loops or cusps).</summary>
        static Vector2 CatmullRom(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
        {
            float t0 = 0f;
            float t1 = t0 + Mathf.Sqrt(Mathf.Max(Vector2.Distance(p0, p1), 1e-4f));
            float t2 = t1 + Mathf.Sqrt(Mathf.Max(Vector2.Distance(p1, p2), 1e-4f));
            float t3 = t2 + Mathf.Sqrt(Mathf.Max(Vector2.Distance(p2, p3), 1e-4f));
            float tt = Mathf.Lerp(t1, t2, t);
            Vector2 a1 = (t1 - tt) / (t1 - t0) * p0 + (tt - t0) / (t1 - t0) * p1;
            Vector2 a2 = (t2 - tt) / (t2 - t1) * p1 + (tt - t1) / (t2 - t1) * p2;
            Vector2 a3 = (t3 - tt) / (t3 - t2) * p2 + (tt - t2) / (t3 - t2) * p3;
            Vector2 b1 = (t2 - tt) / (t2 - t0) * a1 + (tt - t0) / (t2 - t0) * a2;
            Vector2 b2 = (t3 - tt) / (t3 - t1) * a2 + (tt - t1) / (t3 - t1) * a3;
            return (t2 - tt) / (t2 - t1) * b1 + (tt - t1) / (t2 - t1) * b2;
        }

        void ComputeFrames()
        {
            tan = new Vector3[N];
            right = new Vector3[N];
            curv = new float[N];
            bank = new float[N];
            for (int k = 0; k < N; k++)
            {
                Vector3 d = pos[(k + 1) % N] - pos[(k - 1 + N) % N];
                d.y = 0f;
                tan[k] = d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.forward;
                right[k] = new Vector3(tan[k].z, 0f, -tan[k].x);
            }
            for (int k = 0; k < N; k++)
            {
                Vector3 a = tan[(k - 2 + N) % N], b = tan[(k + 2) % N];
                float cr = a.z * b.x - a.x * b.z, dt = a.x * b.x + a.z * b.z;
                curv[k] = Mathf.Atan2(cr, dt) / (4f * Ds); // > 0: turning right
            }
            Smooth(curv, 3, 3);
            for (int k = 0; k < N; k++) bank[k] = Mathf.Clamp(-curv[k] * 10f, -0.21f, 0.21f); // the outside of the turn is higher
            Smooth(bank, 8, 3);
        }

        void Smooth(float[] a, int radius, int passes)
        {
            var tmp = new float[a.Length];
            for (int p = 0; p < passes; p++)
            {
                for (int k = 0; k < a.Length; k++)
                {
                    float sum = 0f;
                    for (int d = -radius; d <= radius; d++) sum += a[((k + d) % a.Length + a.Length) % a.Length];
                    tmp[k] = sum / (2 * radius + 1);
                }
                System.Array.Copy(tmp, a, a.Length);
            }
        }

        // ------------------------------------------------------------------ geometry

        class MeshBuf
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<int> t = new List<int>();

            /// <summary>Quad a0-a1 (one edge, along the length) / b0-b1 (other edge), facing <paramref name="want"/>.</summary>
            public void Quad(Vector3 a0, Vector3 a1, Vector3 b0, Vector3 b1, Vector2 ua0, Vector2 ua1, Vector2 ub0, Vector2 ub1, Vector3 want)
            {
                int i = v.Count;
                v.Add(a0); v.Add(a1); v.Add(b0); v.Add(b1);
                uv.Add(ua0); uv.Add(ua1); uv.Add(ub0); uv.Add(ub1);
                Vector3 n = Vector3.Cross(a1 - a0, b0 - a0);
                if (Vector3.Dot(n, want) >= 0f) { t.Add(i); t.Add(i + 1); t.Add(i + 2); t.Add(i + 2); t.Add(i + 1); t.Add(i + 3); }
                else { t.Add(i); t.Add(i + 2); t.Add(i + 1); t.Add(i + 2); t.Add(i + 3); t.Add(i + 1); }
            }

            public GameObject Make(string name, Transform parent, Material m, List<Object> owned, bool shadows = true)
            {
                var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(v);
                mesh.SetUVs(0, uv);
                mesh.SetTriangles(t, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                owned.Add(mesh);
                var go = new GameObject(name);
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = m;
                r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                return go;
            }
        }

        void BuildGeometry(int seed, Transform parent)
        {
            Root = new GameObject("RaceTrack");
            Root.transform.SetParent(parent, false);
            var tr = Root.transform;
            EnsureMaterials();

            var road = new MeshBuf();
            var curbs = new MeshBuf();
            var walls = new MeshBuf();
            var bank2 = new MeshBuf();
            for (int i = 0; i < N; i++)
            {
                float sa = i * Ds, sb = (i + 1) * Ds;
                Vector3 up = Vector3.up;
                road.Quad(RoadPoint(sa, -HalfWidth), RoadPoint(sb, -HalfWidth), RoadPoint(sa, HalfWidth), RoadPoint(sb, HalfWidth),
                          new Vector2(0f, sa / 8f), new Vector2(0f, sb / 8f), new Vector2(1f, sa / 8f), new Vector2(1f, sb / 8f), up);
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 lift = Vector3.up * 0.02f;
                    Vector3 ra = Right(sa) * side, rb = Right(sb) * side;
                    curbs.Quad(RoadPoint(sa, side * HalfWidth) + lift, RoadPoint(sb, side * HalfWidth) + lift,
                               RoadPoint(sa, side * WallLat) + lift + Vector3.up * 0.03f, RoadPoint(sb, side * WallLat) + lift + Vector3.up * 0.03f,
                               new Vector2(0f, sa / 3f), new Vector2(0f, sb / 3f), new Vector2(1f, sa / 3f), new Vector2(1f, sb / 3f), up);

                    Vector3 ia = RoadPoint(sa, side * WallLat), ib = RoadPoint(sb, side * WallLat);
                    Vector3 ta = ia + up * WallHeight, tb = ib + up * WallHeight;
                    Vector3 oa = RoadPoint(sa, side * (WallLat + WallThick)), ob = RoadPoint(sb, side * (WallLat + WallThick));
                    oa.y = ta.y; ob.y = tb.y;
                    walls.Quad(ia, ib, ta, tb, new Vector2(sa / 4f, 0f), new Vector2(sb / 4f, 0f), new Vector2(sa / 4f, 1f), new Vector2(sb / 4f, 1f), -ra);
                    walls.Quad(ta, tb, oa, ob, new Vector2(sa / 4f, 0.95f), new Vector2(sb / 4f, 0.95f), new Vector2(sa / 4f, 1f), new Vector2(sb / 4f, 1f), up);

                    // embankment down to the ground (kept short on the inside of tight turns)
                    float ka = Curv(sa), kb = Curv(sb);
                    float maxA = side * ka > 0f ? Mathf.Max(0f, 1f / Mathf.Max(Mathf.Abs(ka), 1e-4f) - WallLat - 1.5f) : 8f;
                    float maxB = side * kb > 0f ? Mathf.Max(0f, 1f / Mathf.Max(Mathf.Abs(kb), 1e-4f) - WallLat - 1.5f) : 8f;
                    Vector3 ga = oa + ra * Mathf.Min(maxA, (oa.y - GroundY) * 0.7f), gb = ob + rb * Mathf.Min(maxB, (ob.y - GroundY) * 0.7f);
                    ga.y = GroundY - 0.05f; gb.y = GroundY - 0.05f;
                    bank2.Quad(oa, ob, ga, gb, new Vector2(oa.x / 8f, oa.z / 8f + oa.y / 8f), new Vector2(ob.x / 8f, ob.z / 8f + ob.y / 8f),
                               new Vector2(ga.x / 8f, ga.z / 8f), new Vector2(gb.x / 8f, gb.z / 8f), ra + up * 0.5f);
                }
            }
            road.Make("Road", tr, matAsphalt, owned, false);
            curbs.Make("Curbs", tr, matCurb, owned, false);
            walls.Make("Barriers", tr, matBarrier, owned);
            bank2.Make("Embankment", tr, matGrass, owned, false);

            BuildRamp(tr);
            BuildGround(tr);
            BuildStart(tr);
            BuildCheckpoints(tr);
            BuildPadsAndBoxes(tr);

            var decor = new GameObject("Decor");
            decor.transform.SetParent(tr, false);
            BuildDecor(decor.transform, seed);
            StaticBatchingUtility.Combine(decor);
        }

        void BuildRamp(Transform tr)
        {
            var m = new MeshBuf();
            const int Steps = 16;
            for (int k = 0; k < Steps; k++)
            {
                float sa = RampS + RampLen * k / Steps, sb = RampS + RampLen * (k + 1) / Steps;
                Vector3 la = Point(sa, -WallLat), lb = Point(sb, -WallLat), ra = Point(sa, WallLat), rb = Point(sb, WallLat);
                float va = k / (float)Steps * 4f, vb = (k + 1) / (float)Steps * 4f;
                m.Quad(la, lb, ra, rb, new Vector2(0f, va), new Vector2(0f, vb), new Vector2(4f, va), new Vector2(4f, vb), Vector3.up);
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 ta = side < 0 ? la : ra, tb = side < 0 ? lb : rb;
                    Vector3 ba = RoadPoint(sa, side * WallLat), bb = RoadPoint(sb, side * WallLat);
                    m.Quad(ba, bb, ta, tb, new Vector2(0f, 0f), new Vector2(0.3f, 0f), new Vector2(0f, 0.2f), new Vector2(0.3f, 0.2f), Right(sa) * side);
                }
            }
            // the lip: the vertical face at the end
            float se = RampS + RampLen - 0.01f;
            m.Quad(RoadPoint(se, -WallLat), RoadPoint(se, WallLat), Point(se, -WallLat), Point(se, WallLat),
                   Vector2.zero, new Vector2(4f, 0f), new Vector2(0f, 0.5f), new Vector2(4f, 0.5f), Tangent(se));
            m.Make("Ramp", tr, matRamp, owned);
        }

        void BuildGround(Transform tr)
        {
            var m = new MeshBuf();
            Vector2 c = Plan.center;
            const float H = 2600f;
            float y = GroundY - 0.1f;
            Vector3 a0 = new Vector3(c.x - H, y, c.y - H), a1 = new Vector3(c.x - H, y, c.y + H), b0 = new Vector3(c.x + H, y, c.y - H), b1 = new Vector3(c.x + H, y, c.y + H);
            m.Quad(a0, a1, b0, b1, new Vector2(a0.x, a0.z) / 8f, new Vector2(a1.x, a1.z) / 8f, new Vector2(b0.x, b0.z) / 8f, new Vector2(b1.x, b1.z) / 8f, Vector3.up);
            m.Make("Ground", tr, matGrass, owned, false);
        }

        void BuildStart(Transform tr)
        {
            // checkered line
            var m = new MeshBuf();
            Vector3 lift = Vector3.up * 0.035f;
            m.Quad(RoadPoint(-1.6f, -HalfWidth) + lift, RoadPoint(0f, -HalfWidth) + lift, RoadPoint(-1.6f, HalfWidth) + lift, RoadPoint(0f, HalfWidth) + lift,
                   new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 0f), new Vector2(1f, 1f), Vector3.up);
            // grid boxes
            for (int k = 0; k < 12; k++)
            {
                GridSlot(k, out float s, out float lat);
                float sf = s + 2.6f;
                m.Quad(RoadPoint(sf, lat - 1.3f) + lift, RoadPoint(sf + 0.25f, lat - 1.3f) + lift, RoadPoint(sf, lat + 1.3f) + lift, RoadPoint(sf + 0.25f, lat + 1.3f) + lift,
                       new Vector2(0f, 0f), new Vector2(0f, 0.05f), new Vector2(0.06f, 0f), new Vector2(0.06f, 0.05f), Vector3.up);
            }
            m.Make("StartLine", tr, matChecker, owned, false);

            // gantry
            Vector3 c = RoadPoint(0f, 0f);
            Quaternion q = Quaternion.LookRotation(Tangent(0f));
            var g = AbilityProps.Root("Gantry", tr);
            g.SetPositionAndRotation(c, q);
            float half = WallLat + 1.2f;
            var steel = AbilityProps.Mat(new Color(0.2f, 0.21f, 0.24f), 0f, 0.6f, 0.8f);
            AbilityProps.Part(PrimitiveType.Cube, g, new Vector3(-half, 4f, 0f), new Vector3(1f, 8f, 1f), steel);
            AbilityProps.Part(PrimitiveType.Cube, g, new Vector3(half, 4f, 0f), new Vector3(1f, 8f, 1f), steel);
            AbilityProps.Part(PrimitiveType.Cube, g, new Vector3(0f, 7.6f, 0f), new Vector3(half * 2f + 1f, 1.6f, 0.9f), matChecker);
            var red = AbilityProps.Mat(new Color(0.8f, 0.1f, 0.12f), 0.4f);
            AbilityProps.Part(PrimitiveType.Cube, g, new Vector3(0f, 8.6f, 0f), new Vector3(half * 2f + 1f, 0.4f, 1f), red);
            StartLamps = new Renderer[5];
            for (int i = 0; i < 5; i++)
            {
                var lamp = AbilityProps.Part(PrimitiveType.Sphere, g, new Vector3((i - 2f) * 1.5f, 6.2f, -0.5f), Vector3.one * 0.9f, LampOff, null, false);
                StartLamps[i] = lamp.GetComponent<Renderer>();
            }
            AbilityProps.Part(PrimitiveType.Cube, g, new Vector3(0f, 6.2f, -0.05f), new Vector3(8.2f, 1.3f, 0.5f), AbilityProps.Mat(new Color(0.05f, 0.05f, 0.06f)));
        }

        void BuildCheckpoints(Transform tr)
        {
            var post = AbilityProps.Mat(new Color(0.9f, 0.9f, 0.92f), 0f, 0.5f);
            var flag = AbilityProps.Mat(new Color(0.15f, 0.85f, 1f), 1.6f);
            for (int k = 1; k < Checkpoints; k++)
            {
                float s = CheckpointS(k);
                if (Mathf.Abs(Delta(s, RampS + RampLen * 0.5f)) < 14f) continue;
                Quaternion q = Quaternion.LookRotation(Tangent(s));
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 p = RoadPoint(s, side * (WallLat + 0.25f)) + Vector3.up * WallHeight;
                    var t = AbilityProps.Root("CP" + k, tr);
                    t.SetPositionAndRotation(p, q);
                    AbilityProps.Part(PrimitiveType.Cylinder, t, new Vector3(0f, 2.2f, 0f), new Vector3(0.22f, 2.2f, 0.22f), post);
                    AbilityProps.Part(PrimitiveType.Cube, t, new Vector3(-side * 0.7f, 3.9f, 0f), new Vector3(1.4f, 0.8f, 0.06f), flag, null, false);
                }
            }
        }

        void BuildPadsAndBoxes(Transform tr)
        {
            var pm = new MeshBuf();
            foreach (var p in pads)
            {
                Vector3 lift = Vector3.up * 0.04f;
                float s0 = p.s - BoostPad.HalfLen, s1 = p.s + BoostPad.HalfLen;
                pm.Quad(RoadPoint(s0, p.lat - BoostPad.HalfWid) + lift, RoadPoint(s1, p.lat - BoostPad.HalfWid) + lift,
                        RoadPoint(s0, p.lat + BoostPad.HalfWid) + lift, RoadPoint(s1, p.lat + BoostPad.HalfWid) + lift,
                        new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 0f), new Vector2(1f, 1f), Vector3.up);
            }
            pm.Make("BoostPads", tr, matPad, owned, false);

            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            int n = 0;
            foreach (var b in boxes)
            {
                b.pos = Point(b.s, b.lat) + Vector3.up * 1.2f;
                var t = AbilityProps.Root("ItemBox" + n++, tr);
                t.position = b.pos;
                b.mat = new Material(AbilityProps.Mat(new Color(0.9f, 0.5f, 1f), 1.2f, 0.9f)) { name = "RaceItemBox" };
                owned.Add(b.mat);
                AbilityProps.Part(PrimitiveType.Cube, t, Vector3.zero, Vector3.one * 1.35f, b.mat, null, false);
                for (int f = 0; f < 4; f++)
                {
                    var q = new GameObject("Q");
                    q.transform.SetParent(t, false);
                    q.transform.localRotation = Quaternion.Euler(0f, f * 90f, 0f);
                    q.transform.localPosition = q.transform.localRotation * new Vector3(0f, 0f, -0.69f);
                    var tm = q.AddComponent<TextMesh>();
                    tm.font = font;
                    tm.text = "?";
                    tm.fontSize = 64;
                    tm.characterSize = 0.14f;
                    tm.anchor = TextAnchor.MiddleCenter;
                    tm.alignment = TextAlignment.Center;
                    tm.color = Color.white;
                    tm.fontStyle = FontStyle.Bold;
                    var mr = q.GetComponent<MeshRenderer>();
                    mr.sharedMaterial = font.material;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                }
                b.t = t;
            }
        }

        // ------------------------------------------------------------------ scenery

        void BuildDecor(Transform tr, int seed)
        {
            var rnd = new System.Random(seed * 7 + 13);
            float R() => (float)rnd.NextDouble();
            var cone = ConeMesh();
            var trunk = AbilityProps.Mat(new Color(0.33f, 0.22f, 0.13f), 0f, 0.1f);
            var leaves = new[] { AbilityProps.Mat(new Color(0.12f, 0.36f, 0.14f), 0f, 0.1f), AbilityProps.Mat(new Color(0.18f, 0.44f, 0.16f), 0f, 0.1f), AbilityProps.Mat(new Color(0.1f, 0.3f, 0.18f), 0f, 0.1f) };

            // trees around the circuit (not too close to the road)
            Rect area = new Rect(Plan.xMin - 160f, Plan.yMin - 160f, Plan.width + 320f, Plan.height + 320f);
            int placed = 0;
            for (int attempt = 0; attempt < 900 && placed < 260; attempt++)
            {
                Vector3 p = new Vector3(area.x + R() * area.width, GroundY, area.y + R() * area.height);
                float sc = 0.8f + R() * 0.9f;
                if (NearTrack(p, WallLat + 9f + sc * 3f)) continue;
                var t = AbilityProps.Root("Tree", tr);
                t.position = p;
                t.rotation = Quaternion.Euler(0f, R() * 360f, 0f);
                t.localScale = Vector3.one * sc;
                AbilityProps.Part(PrimitiveType.Cylinder, t, new Vector3(0f, 1.5f, 0f), new Vector3(0.6f, 1.5f, 0.6f), trunk);
                var lm = leaves[rnd.Next(leaves.Length)];
                ConePart(t, cone, new Vector3(0f, 2.2f, 0f), new Vector3(4.2f, 5.5f, 4.2f), lm);
                ConePart(t, cone, new Vector3(0f, 5.2f, 0f), new Vector3(3.1f, 4.2f, 3.1f), lm);
                placed++;
            }

            // mountains far away (fog turns them blue)
            var rock = AbilityProps.Mat(new Color(0.38f, 0.4f, 0.36f), 0f, 0.05f);
            var snow = AbilityProps.Mat(new Color(0.92f, 0.94f, 0.97f), 0f, 0.3f);
            Vector3 mid = new Vector3(Plan.center.x, GroundY, Plan.center.y);
            for (int i = 0; i < 18; i++)
            {
                float a = i / 18f * 6.283f + R() * 0.25f;
                float d = 850f + R() * 500f;
                float h = 160f + R() * 260f, w = 260f + R() * 220f;
                Vector3 p = mid + new Vector3(Mathf.Cos(a) * d, -20f, Mathf.Sin(a) * d);
                ConePart(tr, cone, p, new Vector3(w * 2f, h, w * 2f), rock, false);
                ConePart(tr, cone, p + Vector3.up * h * 0.62f, new Vector3(w * 2f * 0.38f, h * 0.38f + 0.5f, w * 2f * 0.38f), snow, false);
            }

            // grandstand on the outside of the start straight
            float ss = Wrap(-28f);
            Vector3 centroid = new Vector3(Plan.center.x, 0f, Plan.center.y);
            Vector3 rt = Right(ss);
            int side = Vector3.Dot(rt, CenterAt(ss) - centroid) > 0f ? 1 : -1;
            var stand = AbilityProps.Root("Grandstand", tr);
            stand.SetPositionAndRotation(RoadPoint(ss, side * (WallLat + 5f)), Quaternion.LookRotation(Tangent(ss)));
            var concrete = AbilityProps.Mat(new Color(0.62f, 0.62f, 0.6f), 0f, 0.2f);
            var roof = AbilityProps.Mat(new Color(0.85f, 0.2f, 0.15f), 0f, 0.4f, 0.3f);
            float baseDrop = stand.position.y - GroundY;
            AbilityProps.Part(PrimitiveType.Cube, stand, new Vector3(side * 4.5f, -baseDrop * 0.5f, 0f), new Vector3(10f, baseDrop, 64f), concrete);
            Material[] crowd =
            {
                AbilityProps.Mat(new Color(0.9f, 0.2f, 0.2f)), AbilityProps.Mat(new Color(0.2f, 0.4f, 0.9f)), AbilityProps.Mat(new Color(0.95f, 0.85f, 0.2f)),
                AbilityProps.Mat(new Color(0.95f, 0.95f, 0.95f)), AbilityProps.Mat(new Color(0.2f, 0.7f, 0.3f)), AbilityProps.Mat(new Color(0.15f, 0.15f, 0.18f)),
            };
            for (int k = 0; k < 5; k++)
            {
                float x = side * (k * 1.7f + 0.85f);
                float top = (k + 1) * 0.9f;
                AbilityProps.Part(PrimitiveType.Cube, stand, new Vector3(x, top * 0.5f, 0f), new Vector3(1.7f, top, 60f), concrete);
                for (int j = 0; j < 34; j++)
                {
                    float z = -29f + R() * 58f;
                    AbilityProps.Part(PrimitiveType.Cube, stand, new Vector3(x + side * (R() - 0.5f) * 0.6f, top + 0.4f, z), new Vector3(0.45f, 0.8f, 0.35f), crowd[rnd.Next(crowd.Length)], null, false);
                }
            }
            for (int z = -1; z <= 1; z += 2)
                AbilityProps.Part(PrimitiveType.Cube, stand, new Vector3(side * 9f, 4.5f, z * 29f), new Vector3(0.4f, 9f, 0.4f), concrete);
            AbilityProps.Part(PrimitiveType.Cube, stand, new Vector3(side * 4.8f, 9.1f, 0f), new Vector3(10.5f, 0.3f, 62f), roof);

            // chevron boards on the outside of the tight turns
            var board = AbilityProps.Mat(new Color(0.06f, 0.06f, 0.07f));
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            float lastS = -999f;
            for (int i = 0; i < N; i++)
            {
                float s = i * Ds;
                float k = curv[i];
                if (Mathf.Abs(k) < 1f / 32f || Mathf.Abs(Curv(s - 1f)) > Mathf.Abs(k) || Mathf.Abs(Curv(s + 1f)) > Mathf.Abs(k)) continue;
                if (lastS > -100f && Mathf.Abs(Delta(s, lastS)) < 60f) continue;
                lastS = s;
                int outside = k > 0f ? -1 : 1;
                for (int j = -1; j <= 1; j++)
                {
                    float sb = s + j * 9f;
                    Vector3 p = RoadPoint(sb, outside * (WallLat + 0.3f)) + Vector3.up * (WallHeight + 1.1f);
                    var t = AbilityProps.Root("Chevron", tr);
                    Vector3 toRoad = -Right(sb) * outside;
                    t.SetPositionAndRotation(p, Quaternion.LookRotation(-toRoad));
                    AbilityProps.Part(PrimitiveType.Cube, t, Vector3.zero, new Vector3(2.6f, 1.2f, 0.1f), board);
                    var q = new GameObject("Arrow");
                    q.transform.SetParent(t, false);
                    q.transform.localPosition = new Vector3(0f, 0f, -0.07f);
                    var tm = q.AddComponent<TextMesh>();
                    tm.font = font; tm.fontSize = 64; tm.characterSize = 0.13f; tm.anchor = TextAnchor.MiddleCenter;
                    tm.text = k > 0f ? ">>>" : "<<<";
                    tm.color = new Color(1f, 0.85f, 0.1f);
                    tm.fontStyle = FontStyle.Bold;
                    var mr = q.GetComponent<MeshRenderer>();
                    mr.sharedMaterial = font.material;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                }
            }
        }

        bool NearTrack(Vector3 p, float dist)
        {
            float d2 = dist * dist;
            for (int i = 0; i < N; i += 3)
            {
                float dx = p.x - pos[i].x, dz = p.z - pos[i].z;
                if (dx * dx + dz * dz < d2) return true;
            }
            return false;
        }

        static Mesh coneMesh;

        static Mesh ConeMesh()
        {
            if (coneMesh) return coneMesh;
            const int Seg = 10;
            var v = new List<Vector3>();
            var t = new List<int>();
            for (int i = 0; i < Seg; i++)
            {
                float a0 = i / (float)Seg * 6.283f, a1 = (i + 1) / (float)Seg * 6.283f;
                int b = v.Count;
                v.Add(new Vector3(Mathf.Sin(a0) * 0.5f, 0f, Mathf.Cos(a0) * 0.5f));
                v.Add(new Vector3(0f, 1f, 0f));
                v.Add(new Vector3(Mathf.Sin(a1) * 0.5f, 0f, Mathf.Cos(a1) * 0.5f));
                t.Add(b); t.Add(b + 1); t.Add(b + 2);
            }
            coneMesh = new Mesh { name = "RaceCone" };
            coneMesh.SetVertices(v);
            coneMesh.SetTriangles(t, 0);
            coneMesh.RecalculateNormals();
            coneMesh.RecalculateBounds();
            return coneMesh;
        }

        static void ConePart(Transform parent, Mesh mesh, Vector3 localPos, Vector3 scale, Material m, bool shadows = true)
        {
            var go = new GameObject("Cone");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            if (!shadows) r.shadowCastingMode = ShadowCastingMode.Off;
        }

        // ------------------------------------------------------------------ materials

        static Material matAsphalt, matCurb, matBarrier, matGrass, matChecker, matRamp, matPad;
        public static Material LampOff, LampRed, LampGreen;

        static void EnsureMaterials()
        {
            if (matAsphalt) return;
            var rnd = new System.Random(77);
            float Rn() => (float)rnd.NextDouble();
            matAsphalt = Lit("RaceAsphalt", Tex(128, 256, (x, y) =>
            {
                float n = 0.19f + Mathf.PerlinNoise(x * 0.11f, y * 0.11f) * 0.05f + (Rn() - 0.5f) * 0.05f;
                bool edge = (x >= 3 && x <= 6) || (x >= 121 && x <= 124);
                bool mid = x >= 62 && x <= 65 && y < 128;
                if (edge || mid) n = 0.86f;
                return new Color(n, n, n * 1.04f);
            }), 0.3f);
            matCurb = Lit("RaceCurb", Tex(4, 64, (x, y) => y < 32 ? new Color(0.85f, 0.1f, 0.1f) : new Color(0.95f, 0.95f, 0.95f)), 0.4f);
            matBarrier = Lit("RaceBarrier", Tex(64, 64, (x, y) =>
            {
                if (x < 2) return new Color(0.1f, 0.1f, 0.12f);
                if (y > 26 && y < 38) return new Color(0.95f, 0.95f, 0.95f);
                if (y > 58) return new Color(0.85f, 0.15f, 0.1f);
                return new Color(0.12f, 0.3f, 0.8f);
            }), 0.5f);
            matGrass = Lit("RaceGrass", Tex(128, 128, (x, y) =>
            {
                float n = Mathf.PerlinNoise(x * 0.09f, y * 0.09f) * 0.7f + Mathf.PerlinNoise(x * 0.4f + 50f, y * 0.4f) * 0.3f;
                n += (Rn() - 0.5f) * 0.12f;
                return new Color(0.16f + n * 0.08f, 0.32f + n * 0.14f, 0.12f + n * 0.05f);
            }), 0.05f);
            matChecker = Lit("RaceChecker", Tex(16, 4, (x, y) => ((x + y) % 2 == 0) ? Color.white : new Color(0.05f, 0.05f, 0.05f), FilterMode.Point), 0.3f);
            matRamp = Lit("RaceRamp", Tex(64, 64, (x, y) => ((x + y) / 16) % 2 == 0 ? new Color(0.95f, 0.75f, 0.1f) : new Color(0.08f, 0.08f, 0.08f)), 0.4f);
            var padTex = Tex(64, 128, (x, y) =>
            {
                float cx = Mathf.Abs(x - 31.5f) / 32f;
                float ph = Mathf.Repeat(y / 42.6f - cx * 0.9f, 1f);
                bool chev = ph > 0.55f && ph < 0.85f && cx < 0.85f;
                bool rim = x < 3 || x > 60;
                if (chev) return new Color(1f, 0.62f, 0.08f);
                if (rim) return new Color(0.1f, 0.85f, 1f);
                return new Color(0.06f, 0.07f, 0.1f);
            });
            matPad = Lit("RaceBoostPad", padTex, 0.6f);
            matPad.EnableKeyword("_EMISSION");
            matPad.SetTexture("_EmissionMap", padTex);
            matPad.SetColor("_EmissionColor", Color.white * 2.2f);
            matPad.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            LampOff = AbilityProps.Mat(new Color(0.12f, 0.1f, 0.1f), 0f, 0.8f);
            LampRed = AbilityProps.Mat(new Color(1f, 0.08f, 0.05f), 4f, 0.8f);
            LampGreen = AbilityProps.Mat(new Color(0.1f, 1f, 0.25f), 4f, 0.8f);
        }

        static Material Lit(string name, Texture2D tex, float smooth)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", 0f);
            m.enableInstancing = true;
            return m;
        }

        static Texture2D Tex(int w, int h, System.Func<int, int, Color> f, FilterMode filter = FilterMode.Trilinear)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, filter != FilterMode.Point) { wrapMode = TextureWrapMode.Repeat, filterMode = filter, anisoLevel = 8 };
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    px[y * w + x] = f(x, y);
            t.SetPixels(px);
            t.Apply(filter != FilterMode.Point);
            return t;
        }
    }
}
