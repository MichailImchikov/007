using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace FPS
{
    public enum DestructMaterial
    {
        Concrete,
        Wood,
        Metal,
        PlasterBrick,
        Glass
    }

    public struct ShardMeshData
    {
        public Mesh mesh;
        public Vector3 metricCentroid;
        public Vector3 metricMin;
        public Vector3 metricMax;
        public float approxVolume;
        public Vector3 size;
    }

    /// <summary>
    /// Procedural 3D Voronoi polyhedron fracturing, non-overlapping box subtraction,
    /// jagged breach rims, readable-mesh hole carving, and cached procedural crack/fracture textures.
    /// </summary>
    public static class FractureMeshGen
    {
        struct PolyFace
        {
            public List<Vector3> verts;
            public Vector3 normal;
            public bool isOuter;
            public int axis; // 0:X, 1:Y, 2:Z
        }

        const float Eps = 1e-4f;

        // ------------------------------------------------------------------ 3D Voronoi Shards

        /// <summary>
        /// Generates irregular 3D convex Voronoi shards filling [regionMinMetric, regionMaxMetric].
        /// Outer faces lying on origMetric bounds use Submesh 0 with UV mapped to origMetric (keeps original texture).
        /// Interior fractured faces use Submesh 1 with world-scale UVs (rough broken interior material).
        /// </summary>
        public static List<ShardMeshData> GenerateVoronoiShards(
            Bounds origMetric,
            Vector3 regionMinMetric,
            Vector3 regionMaxMetric,
            Vector3 impactMetric,
            int count,
            int seed)
        {
            var result = new List<ShardMeshData>(count);
            Vector3 regSize = regionMaxMetric - regionMinMetric;
            if (regSize.x <= 0.0005f && regSize.y <= 0.0005f && regSize.z <= 0.0005f) return result;

            // Expand paper-thin objects (glass panes, signs, fences, sheet metal) so shards remain solid 3D hulls
            for (int a = 0; a < 3; a++)
            {
                if (regSize[a] < 0.032f)
                {
                    float mid = (regionMinMetric[a] + regionMaxMetric[a]) * 0.5f;
                    regionMinMetric[a] = mid - 0.016f;
                    regionMaxMetric[a] = mid + 0.016f;
                }
            }
            regSize = regionMaxMetric - regionMinMetric;
            if (origMetric.size.x < 0.032f || origMetric.size.y < 0.032f || origMetric.size.z < 0.032f)
            {
                Vector3 oMin = origMetric.min, oMax = origMetric.max;
                for (int a = 0; a < 3; a++)
                {
                    if (oMax[a] - oMin[a] < 0.032f)
                    {
                        float mid = (oMin[a] + oMax[a]) * 0.5f;
                        oMin[a] = Mathf.Min(mid - 0.016f, regionMinMetric[a]);
                        oMax[a] = Mathf.Max(mid + 0.016f, regionMaxMetric[a]);
                    }
                }
                origMetric.SetMinMax(oMin, oMax);
            }

            var rng = new System.Random(seed);
            count = Mathf.Clamp(count, 4, 30);
            var seeds = new Vector3[count];

            int nearCount = Mathf.Max(2, Mathf.RoundToInt(count * 0.26f));
            for (int i = 0; i < count; i++)
            {
                Vector3 p = new Vector3(
                    Mathf.Lerp(regionMinMetric.x, regionMaxMetric.x, (float)rng.NextDouble()),
                    Mathf.Lerp(regionMinMetric.y, regionMaxMetric.y, (float)rng.NextDouble()),
                    Mathf.Lerp(regionMinMetric.z, regionMaxMetric.z, (float)rng.NextDouble()));

                if (i < nearCount)
                {
                    // Bias inner seeds toward impact center for smaller, sharper splinters near the hit
                    float pull = Mathf.Lerp(0.25f, 0.58f, (float)rng.NextDouble());
                    p = Vector3.Lerp(p, impactMetric, pull);
                    p = Vector3.Max(regionMinMetric + regSize * 0.04f, Vector3.Min(regionMaxMetric - regSize * 0.04f, p));
                }
                seeds[i] = p;
            }

            var neighbors = new List<(int idx, float d2)>(count);
            var clipPts = new List<Vector3>(16);

            for (int i = 0; i < count; i++)
            {
                var faces = CreateBoxPolyhedron(origMetric, regionMinMetric, regionMaxMetric);
                Vector3 si = seeds[i];

                neighbors.Clear();
                for (int j = 0; j < count; j++)
                {
                    if (i == j) continue;
                    neighbors.Add((j, (seeds[j] - si).sqrMagnitude));
                }
                neighbors.Sort((a, b) => a.d2.CompareTo(b.d2));

                int maxPlanes = Mathf.Min(neighbors.Count, 11);
                for (int k = 0; k < maxPlanes; k++)
                {
                    Vector3 sj = seeds[neighbors[k].idx];
                    Vector3 diff = sj - si;
                    float dist = diff.magnitude;
                    if (dist < 1e-4f) continue;

                    Vector3 n = diff / dist;
                    // Deterministic symmetric jitter per unordered pair (i, j) so adjacent shards stay reasonably complementary
                    int pairHash = (Mathf.Min(i, neighbors[k].idx) * 73856093) ^ (Mathf.Max(i, neighbors[k].idx) * 19349663) ^ seed;
                    var pr = new System.Random(pairHash);
                    Vector3 jit = new Vector3((float)pr.NextDouble() - 0.5f, (float)pr.NextDouble() - 0.5f, (float)pr.NextDouble() - 0.5f) * 0.08f;
                    n = (n + jit).normalized;

                    Vector3 mid = (si + sj) * 0.5f;
                    ClipPolyhedron(faces, mid, n, clipPts);
                    if (faces.Count < 4) break;
                }

                if (faces.Count < 4) continue;
                if (TryBuildShardMesh(faces, origMetric, out ShardMeshData shard))
                    result.Add(shard);
            }

            return result;
        }

        /// <summary>
        /// Generates a jagged irregular Voronoi breach inside [regionMinMetric, regionMaxMetric].
        /// Cells inside a multi-harmonic radial contour become flying <paramref name="detachedShards"/>;
        /// outer cells become static jagged <paramref name="borderCells"/> forming an irregular wall opening.
        /// </summary>
        public static void GenerateVoronoiBreach(
            Bounds origMetric,
            Vector3 regionMinMetric,
            Vector3 regionMaxMetric,
            Vector3 impactMetric,
            int thinAxis,
            float openRadiusMetric,
            int totalCells,
            int seed,
            out List<ShardMeshData> detachedShards,
            out List<ShardMeshData> borderCells)
        {
            var all = GenerateVoronoiShards(origMetric, regionMinMetric, regionMaxMetric, impactMetric, totalCells, seed);
            detachedShards = new List<ShardMeshData>(all.Count);
            borderCells = new List<ShardMeshData>(all.Count);
            if (all.Count == 0) return;

            int uAxis = (thinAxis + 1) % 3;
            int vAxis = (thinAxis + 2) % 3;
            var rng = new System.Random(seed ^ 0x517CC1B7);
            float p1 = (float)rng.NextDouble() * 6.283185f;
            float p2 = (float)rng.NextDouble() * 6.283185f;
            float p3 = (float)rng.NextDouble() * 6.283185f;

            var dists = new List<(ShardMeshData shard, float dist)>(all.Count);
            for (int i = 0; i < all.Count; i++)
            {
                var sd = all[i];
                float du = sd.metricCentroid[uAxis] - impactMetric[uAxis];
                float dv = sd.metricCentroid[vAxis] - impactMetric[vAxis];
                float d = Mathf.Sqrt(du * du + dv * dv);
                float ang = Mathf.Atan2(dv, du);
                float jaggedR = openRadiusMetric * (
                    0.86f
                    + 0.24f * Mathf.Sin(ang * 3f + p1)
                    + 0.16f * Mathf.Cos(ang * 5f + p2)
                    + 0.10f * Mathf.Sin(ang * 7f + p3));

                if (d <= jaggedR) detachedShards.Add(sd);
                else dists.Add((sd, d));
            }

            // Guarantee enough detached cells scaled to breach radius so small weapons stay compact and blasts open wide
            int minDetached = Mathf.Min(Mathf.Clamp(Mathf.RoundToInt(3f + openRadiusMetric * 2.5f), 3, 10), all.Count);
            if (detachedShards.Count < minDetached && dists.Count > 0)
            {
                dists.Sort((a, b) => a.dist.CompareTo(b.dist));
                int take = Mathf.Min(minDetached - detachedShards.Count, dists.Count);
                for (int i = 0; i < take; i++) detachedShards.Add(dists[i].shard);
                for (int i = take; i < dists.Count; i++) borderCells.Add(dists[i].shard);
            }
            else
            {
                for (int i = 0; i < dists.Count; i++) borderCells.Add(dists[i].shard);
            }
        }

        /// <summary>
        /// Combines a list of static Voronoi border cells into a single 2-submesh Mesh in the parent object's local space.
        /// </summary>
        public static Mesh CombineBorderCellsToLocalMesh(List<ShardMeshData> cells, Vector3 absLossyScale, Vector3 signScale)
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris0 = new List<int>();
            var tris1 = new List<int>();

            float invX = 1f / Mathf.Max(0.01f, absLossyScale.x);
            float invY = 1f / Mathf.Max(0.01f, absLossyScale.y);
            float invZ = 1f / Mathf.Max(0.01f, absLossyScale.z);

            for (int c = 0; c < cells.Count; c++)
            {
                var cell = cells[c];
                if (!cell.mesh) continue;
                var cv = cell.mesh.vertices;
                var cn = cell.mesh.normals;
                var cuv = cell.mesh.uv;
                int baseIdx = verts.Count;

                for (int i = 0; i < cv.Length; i++)
                {
                    Vector3 mp = cell.metricCentroid + cv[i];
                    verts.Add(new Vector3(mp.x * invX, mp.y * invY, mp.z * invZ));
                    Vector3 n = i < cn.Length ? Vector3.Scale(cn[i], absLossyScale).normalized : Vector3.up;
                    norms.Add(n);
                    uvs.Add(i < cuv.Length ? cuv[i] : Vector2.zero);
                }

                if (cell.mesh.subMeshCount > 0)
                {
                    var t0 = cell.mesh.GetTriangles(0);
                    for (int i = 0; i < t0.Length; i++) tris0.Add(baseIdx + t0[i]);
                }
                if (cell.mesh.subMeshCount > 1)
                {
                    var t1 = cell.mesh.GetTriangles(1);
                    for (int i = 0; i < t1.Length; i++) tris1.Add(baseIdx + t1[i]);
                }
            }

            var mesh = new Mesh { name = "VoronoiBreachBorder" };
            if (verts.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(tris0, 0);
            mesh.SetTriangles(tris1, 1);
            mesh.RecalculateBounds();
            return mesh;
        }

        static List<PolyFace> CreateBoxPolyhedron(Bounds orig, Vector3 min, Vector3 max)
        {
            const float T = 0.004f;
            float x0 = min.x, x1 = max.x;
            float y0 = min.y, y1 = max.y;
            float z0 = min.z, z1 = max.z;

            var list = new List<PolyFace>(12)
            {
                new PolyFace {
                    verts = new List<Vector3> { new Vector3(x0, y0, z0), new Vector3(x0, y0, z1), new Vector3(x0, y1, z1), new Vector3(x0, y1, z0) },
                    normal = Vector3.left, isOuter = Mathf.Abs(x0 - orig.min.x) < T, axis = 0
                },
                new PolyFace {
                    verts = new List<Vector3> { new Vector3(x1, y0, z1), new Vector3(x1, y0, z0), new Vector3(x1, y1, z0), new Vector3(x1, y1, z1) },
                    normal = Vector3.right, isOuter = Mathf.Abs(x1 - orig.max.x) < T, axis = 0
                },
                new PolyFace {
                    verts = new List<Vector3> { new Vector3(x0, y0, z1), new Vector3(x0, y0, z0), new Vector3(x1, y0, z0), new Vector3(x1, y0, z1) },
                    normal = Vector3.down, isOuter = Mathf.Abs(y0 - orig.min.y) < T, axis = 1
                },
                new PolyFace {
                    verts = new List<Vector3> { new Vector3(x0, y1, z0), new Vector3(x0, y1, z1), new Vector3(x1, y1, z1), new Vector3(x1, y1, z0) },
                    normal = Vector3.up, isOuter = Mathf.Abs(y1 - orig.max.y) < T, axis = 1
                },
                new PolyFace {
                    verts = new List<Vector3> { new Vector3(x1, y0, z0), new Vector3(x0, y0, z0), new Vector3(x0, y1, z0), new Vector3(x1, y1, z0) },
                    normal = Vector3.back, isOuter = Mathf.Abs(z0 - orig.min.z) < T, axis = 2
                },
                new PolyFace {
                    verts = new List<Vector3> { new Vector3(x0, y0, z1), new Vector3(x1, y0, z1), new Vector3(x1, y1, z1), new Vector3(x0, y1, z1) },
                    normal = Vector3.forward, isOuter = Mathf.Abs(z1 - orig.max.z) < T, axis = 2
                },
            };
            return list;
        }

        static void ClipPolyhedron(List<PolyFace> faces, Vector3 planePt, Vector3 planeN, List<Vector3> capPts)
        {
            capPts.Clear();

            for (int f = faces.Count - 1; f >= 0; f--)
            {
                var face = faces[f];
                var v = face.verts;
                int n = v.Count;
                if (n < 3) { faces.RemoveAt(f); continue; }

                var outV = new List<Vector3>(n + 2);
                for (int i = 0; i < n; i++)
                {
                    Vector3 a = v[i];
                    Vector3 b = v[(i + 1) % n];
                    float da = Vector3.Dot(a - planePt, planeN);
                    float db = Vector3.Dot(b - planePt, planeN);
                    bool aIn = da <= Eps;
                    bool bIn = db <= Eps;

                    if (aIn) outV.Add(a);
                    if (aIn != bIn)
                    {
                        float denom = da - db;
                        float t = Mathf.Abs(denom) > 1e-6f ? Mathf.Clamp01(da / denom) : 0.5f;
                        Vector3 inter = Vector3.Lerp(a, b, t);
                        outV.Add(inter);
                        AddUniquePoint(capPts, inter);
                    }
                    else if (Mathf.Abs(da) <= Eps)
                    {
                        AddUniquePoint(capPts, a);
                    }
                }

                // Deduplicate tiny adjacent edges
                for (int i = outV.Count - 1; i >= 0 && outV.Count > 2; i--)
                {
                    Vector3 next = outV[(i + 1) % outV.Count];
                    if ((outV[i] - next).sqrMagnitude < 1e-7f) outV.RemoveAt(i);
                }

                if (outV.Count < 3) faces.RemoveAt(f);
                else
                {
                    face.verts = outV;
                    faces[f] = face;
                }
            }

            if (capPts.Count < 3) return;

            // Order cap polygon vertices CCW (in Unity left-handed coords: Cross(U, V) == planeN)
            Vector3 c = Vector3.zero;
            for (int i = 0; i < capPts.Count; i++) c += capPts[i];
            c /= capPts.Count;

            Vector3 refAxis = Mathf.Abs(planeN.y) < 0.9f ? Vector3.up : Vector3.right;
            Vector3 u = Vector3.Cross(planeN, refAxis).normalized;
            Vector3 w = Vector3.Cross(planeN, u).normalized; // Cross(u, w) == planeN? Check: Cross(u, Cross(n, u)) = n! Wait: let's verify:
            // If n=(0,0,1), ref=(0,1,0) -> u = Cross((0,0,1),(0,1,0)) = (-1,0,0).
            // w = Cross((0,0,1), (-1,0,0)) = (0,-1,0). Cross(u, w) = Cross((-1,0,0),(0,-1,0)) = (0,0,1) == n!
            capPts.Sort((p, q) =>
            {
                Vector3 dp = p - c;
                Vector3 dq = q - c;
                float ap = Mathf.Atan2(Vector3.Dot(dp, w), Vector3.Dot(dp, u));
                float aq = Mathf.Atan2(Vector3.Dot(dq, w), Vector3.Dot(dq, u));
                return ap.CompareTo(aq);
            });

            faces.Add(new PolyFace
            {
                verts = new List<Vector3>(capPts),
                normal = planeN,
                isOuter = false,
                axis = DominantAxis(planeN)
            });
        }

        static void AddUniquePoint(List<Vector3> pts, Vector3 p)
        {
            for (int i = 0; i < pts.Count; i++)
                if ((pts[i] - p).sqrMagnitude < 1e-6f) return;
            pts.Add(p);
        }

        static int DominantAxis(Vector3 n)
        {
            float ax = Mathf.Abs(n.x), ay = Mathf.Abs(n.y), az = Mathf.Abs(n.z);
            if (ax >= ay && ax >= az) return 0;
            return ay >= az ? 1 : 2;
        }

        static bool TryBuildShardMesh(List<PolyFace> faces, Bounds origMetric, out ShardMeshData data)
        {
            data = default;
            Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            Vector3 sum = Vector3.zero;
            int totalVerts = 0;

            for (int f = 0; f < faces.Count; f++)
            {
                var fv = faces[f].verts;
                for (int i = 0; i < fv.Count; i++)
                {
                    Vector3 p = fv[i];
                    sum += p;
                    totalVerts++;
                    min = Vector3.Min(min, p);
                    max = Vector3.Max(max, p);
                }
            }

            Vector3 size = max - min;
            if (totalVerts < 4 || size.x < 0.004f || size.y < 0.004f || size.z < 0.004f) return false;

            Vector3 centroid = sum / totalVerts;
            float vol = 0f;

            var verts = new List<Vector3>(totalVerts);
            var norms = new List<Vector3>(totalVerts);
            var uvs = new List<Vector2>(totalVerts);
            var trisOuter = new List<int>(totalVerts);
            var trisInner = new List<int>(totalVerts);

            for (int f = 0; f < faces.Count; f++)
            {
                var face = faces[f];
                var fv = face.verts;
                if (fv.Count < 3) continue;

                int baseIdx = verts.Count;
                for (int i = 0; i < fv.Count; i++)
                {
                    Vector3 wp = fv[i];
                    verts.Add(wp - centroid);
                    norms.Add(face.normal);
                    uvs.Add(face.isOuter ? OuterUV(wp, origMetric, face.axis) : InnerUV(wp, face.axis));
                }

                var targetTris = face.isOuter ? trisOuter : trisInner;
                Vector3 a = fv[0] - centroid;
                for (int i = 1; i < fv.Count - 1; i++)
                {
                    Vector3 b = fv[i] - centroid;
                    Vector3 c = fv[i + 1] - centroid;
                    vol += Vector3.Dot(a, Vector3.Cross(b, c)) / 6f;
                    targetTris.Add(baseIdx);
                    targetTris.Add(baseIdx + i);
                    targetTris.Add(baseIdx + i + 1);
                }
            }

            vol = Mathf.Abs(vol);
            if (vol < 1e-7f || (trisOuter.Count + trisInner.Count) < 12) return false;

            var mesh = new Mesh { name = "VoronoiShard" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);

            if (trisOuter.Count > 0 && trisInner.Count > 0)
            {
                mesh.subMeshCount = 2;
                mesh.SetTriangles(trisOuter, 0);
                mesh.SetTriangles(trisInner, 1);
            }
            else if (trisOuter.Count > 0)
            {
                mesh.subMeshCount = 2;
                mesh.SetTriangles(trisOuter, 0);
                mesh.SetTriangles(Array.Empty<int>(), 1);
            }
            else
            {
                mesh.subMeshCount = 2;
                mesh.SetTriangles(Array.Empty<int>(), 0);
                mesh.SetTriangles(trisInner, 1);
            }
            mesh.RecalculateBounds();

            data = new ShardMeshData
            {
                mesh = mesh,
                metricCentroid = centroid,
                metricMin = min,
                metricMax = max,
                approxVolume = vol,
                size = size
            };
            return true;
        }

        // ------------------------------------------------------------------ Support Connectivity Pruning

        /// <summary>
        /// Runs a connectivity BFS from <paramref name="remainderBoxesMetric"/> through <paramref name="borderCells"/>.
        /// Any border cell not solidly connected (by face/edge contact) to a supported remainder box is moved out of
        /// <paramref name="borderCells"/> into <paramref name="fallenCells"/> so it drops physically instead of floating.
        /// </summary>
        public static void PruneUnsupportedBorderCells(
            List<Bounds> remainderBoxesMetric,
            List<ShardMeshData> borderCells,
            List<ShardMeshData> fallenCells)
        {
            int n = borderCells.Count;
            if (n == 0) return;

            if (remainderBoxesMetric == null || remainderBoxesMetric.Count == 0)
            {
                fallenCells.AddRange(borderCells);
                borderCells.Clear();
                return;
            }

            var visited = new bool[n];
            var queue = new Queue<int>(n);

            // 1. Seed BFS with border cells firmly touching at least one remainder box (2+ overlapping axes)
            for (int i = 0; i < n; i++)
            {
                var c = borderCells[i];
                for (int b = 0; b < remainderBoxesMetric.Count; b++)
                {
                    if (CellTouchesBox(c, remainderBoxesMetric[b]))
                    {
                        visited[i] = true;
                        queue.Enqueue(i);
                        break;
                    }
                }
            }

            // Cache metric-space vertices only if BFS runs
            Vector3[][] worldVerts = null;
            if (queue.Count > 0)
            {
                worldVerts = new Vector3[n][];
                for (int i = 0; i < n; i++)
                {
                    var m = borderCells[i].mesh;
                    var lv = m.vertices;
                    var wv = new Vector3[lv.Length];
                    Vector3 cen = borderCells[i].metricCentroid;
                    for (int k = 0; k < lv.Length; k++) wv[k] = cen + lv[k];
                    worldVerts[i] = wv;
                }
            }

            // 2. BFS across adjacent border cells sharing an edge/face (>= 2 separated contact vertices)
            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                var cA = borderCells[cur];
                var vA = worldVerts[cur];
                for (int j = 0; j < n; j++)
                {
                    if (visited[j]) continue;
                    var cB = borderCells[j];
                    if (!AabbNear(cA.metricMin, cA.metricMax, cB.metricMin, cB.metricMax, 0.035f)) continue;
                    if (CellsShareEdge(vA, worldVerts[j]))
                    {
                        visited[j] = true;
                        queue.Enqueue(j);
                    }
                }
            }

            // 3. Partition supported vs floating cells
            int write = 0;
            for (int i = 0; i < n; i++)
            {
                if (visited[i]) borderCells[write++] = borderCells[i];
                else fallenCells.Add(borderCells[i]);
            }
            if (write < n) borderCells.RemoveRange(write, n - write);
        }

        static bool CellTouchesBox(ShardMeshData c, Bounds box)
        {
            if (!AabbNear(c.metricMin, c.metricMax, box.min, box.max, 0.03f)) return false;
            int solidAxes = 0;
            for (int k = 0; k < 3; k++)
            {
                float ov = Mathf.Min(c.metricMax[k], box.max[k]) - Mathf.Max(c.metricMin[k], box.min[k]);
                float minReq = Mathf.Min(0.06f, box.size[k] * 0.45f);
                if (ov > minReq) solidAxes++;
            }
            return solidAxes >= 2;
        }

        static bool AabbNear(Vector3 minA, Vector3 maxA, Vector3 minB, Vector3 maxB, float pad) =>
            maxA.x + pad >= minB.x && minA.x - pad <= maxB.x &&
            maxA.y + pad >= minB.y && minA.y - pad <= maxB.y &&
            maxA.z + pad >= minB.z && minA.z - pad <= maxB.z;

        static bool CellsShareEdge(Vector3[] vA, Vector3[] vB)
        {
            bool hasFirst = false;
            Vector3 firstPt = Vector3.zero;
            for (int i = 0; i < vA.Length; i++)
            {
                Vector3 pa = vA[i];
                for (int j = 0; j < vB.Length; j++)
                {
                    if ((pa - vB[j]).sqrMagnitude > 0.0016f) continue; // > 0.04m
                    if (!hasFirst)
                    {
                        hasFirst = true;
                        firstPt = pa;
                    }
                    else if ((pa - firstPt).sqrMagnitude > 0.0025f) // separated by > 0.05m -> real shared edge/face
                    {
                        return true;
                    }
                    break;
                }
            }
            return false;
        }

        /// <summary>
        /// Checks remainder boxes of a carved BoxCollider for physical support (touching origLocal base/ground or an
        /// adjacent static collider on an outer boundary face) and removes disconnected floating islands.
        /// </summary>
        public static void PruneFloatingRemainderBoxes(
            Transform tr,
            Bounds origLocal,
            Vector3 absLossyScale,
            bool isFloor,
            Collider selfOrigCollider,
            int structureId,
            List<Bounds> boxes,
            List<Bounds> floatingBoxes)
        {
            int n = boxes.Count;
            if (n == 0) return;

            var anchored = new bool[n];
            var queue = new Queue<int>(n);
            float tolX = 0.04f / absLossyScale.x;
            float tolY = 0.04f / absLossyScale.y;
            float tolZ = 0.04f / absLossyScale.z;

            for (int i = 0; i < n; i++)
            {
                Bounds b = boxes[i];
                bool ok = false;
                if (isFloor)
                {
                    ok = b.min.x <= origLocal.min.x + tolX || b.max.x >= origLocal.max.x - tolX
                      || b.min.z <= origLocal.min.z + tolZ || b.max.z >= origLocal.max.z - tolZ;
                }
                else
                {
                    if (b.min.y <= origLocal.min.y + tolY)
                        ok = true;
                    else
                        ok = BoxTouchesExternalStatic(tr, origLocal, b, absLossyScale, selfOrigCollider, structureId);
                }

                if (ok)
                {
                    anchored[i] = true;
                    queue.Enqueue(i);
                }
            }

            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                Bounds bA = boxes[cur];
                for (int j = 0; j < n; j++)
                {
                    if (anchored[j]) continue;
                    if (BoxesTouchSolidly(bA, boxes[j], absLossyScale))
                    {
                        anchored[j] = true;
                        queue.Enqueue(j);
                    }
                }
            }

            int write = 0;
            for (int i = 0; i < n; i++)
            {
                if (anchored[i]) boxes[write++] = boxes[i];
                else floatingBoxes.Add(boxes[i]);
            }
            if (write < n) boxes.RemoveRange(write, n - write);
        }

        static bool BoxesTouchSolidly(Bounds a, Bounds b, Vector3 absScale)
        {
            Vector3 minA = Vector3.Scale(a.min, absScale), maxA = Vector3.Scale(a.max, absScale);
            Vector3 minB = Vector3.Scale(b.min, absScale), maxB = Vector3.Scale(b.max, absScale);
            if (!AabbNear(minA, maxA, minB, maxB, 0.03f)) return false;

            int solid = 0;
            for (int k = 0; k < 3; k++)
            {
                float ov = Mathf.Min(maxA[k], maxB[k]) - Mathf.Max(minA[k], minB[k]);
                float sizeMin = Mathf.Min(maxA[k] - minA[k], maxB[k] - minB[k]);
                if (ov > Mathf.Min(0.06f, sizeMin * 0.45f)) solid++;
            }
            return solid >= 2;
        }

        static readonly Collider[] overlapCheckBuf = new Collider[24];

        public static bool BoxTouchesExternalStatic(Transform tr, Bounds origLocal, Bounds b, Vector3 absScale, Collider selfOrigCol, int structureId)
        {
            // Check boundary faces (X-, X+, Z-, Z+, Y+) against adjacent static world geometry
            for (int axis = 0; axis < 3; axis++)
            {
                float tol = 0.04f / absScale[axis];
                for (int dir = -1; dir <= 1; dir += 2)
                {
                    if (axis == 1 && dir == -1) continue; // bottom already checked via origLocal.min.y
                    bool onBoundary = dir < 0
                        ? b.min[axis] <= origLocal.min[axis] + tol
                        : b.max[axis] >= origLocal.max[axis] - tol;
                    if (!onBoundary) continue;

                    Vector3 faceCenterL = b.center;
                    faceCenterL[axis] = (dir < 0 ? b.min[axis] : b.max[axis]) + dir * (0.04f / absScale[axis]);
                    Vector3 halfExtL = b.extents * 0.92f;
                    halfExtL[axis] = 0.06f / absScale[axis];

                    Vector3 worldCenter = tr.TransformPoint(faceCenterL);
                    Vector3 worldHalf = Vector3.Scale(halfExtL, absScale);
                    int cnt = Physics.OverlapBoxNonAlloc(worldCenter, worldHalf, overlapCheckBuf, tr.rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                    for (int k = 0; k < cnt; k++)
                    {
                        var col = overlapCheckBuf[k];
                        if (!col || col == selfOrigCol || col.gameObject.layer == 2) continue;
                        if (col.TryGetComponent<SubColliderLink>(out var link) && link.structureId == structureId) continue;
                        if (col.GetComponentInParent<Combatant>() || col.GetComponent<WorldChunkTag>()) continue;
                        if (col.attachedRigidbody && !col.attachedRigidbody.isKinematic) continue;
                        return true;
                    }
                }
            }
            return false;
        }

        static Vector2 OuterUV(Vector3 p, Bounds orig, int axis)
        {
            float ux = Mathf.InverseLerp(orig.min.x, orig.max.x, p.x);
            float uy = Mathf.InverseLerp(orig.min.y, orig.max.y, p.y);
            float uz = Mathf.InverseLerp(orig.min.z, orig.max.z, p.z);
            return axis switch
            {
                0 => new Vector2(uz, uy),
                1 => new Vector2(ux, uz),
                _ => new Vector2(ux, uy)
            };
        }

        static Vector2 InnerUV(Vector3 p, int axis)
        {
            return axis switch
            {
                0 => new Vector2(p.z, p.y) * 0.55f,
                1 => new Vector2(p.x, p.z) * 0.55f,
                _ => new Vector2(p.x, p.y) * 0.55f
            };
        }

        // ------------------------------------------------------------------ 3D Box Subtraction & Sub-Box Meshes

        /// <summary>
        /// Splits every box in <paramref name="boxes"/> that overlaps <paramref name="hole"/> into up to 6
        /// non-overlapping remainder boxes along X, Y, Z.
        /// </summary>
        public static void SubtractBox(List<Bounds> boxes, Bounds hole)
        {
            const float MinKeep = 0.03f;
            for (int i = boxes.Count - 1; i >= 0; i--)
            {
                Bounds b = boxes[i];
                if (!b.Intersects(hole)) continue;

                // Clamp hole intersection to box b
                Vector3 imin = Vector3.Max(b.min, hole.min);
                Vector3 imax = Vector3.Min(b.max, hole.max);
                if (imax.x - imin.x <= 0.005f || imax.y - imin.y <= 0.005f || imax.z - imin.z <= 0.005f) continue;

                boxes.RemoveAt(i);

                // Left / Right (X)
                if (imin.x - b.min.x > MinKeep)
                    AddBox(boxes, b.min.x, b.min.y, b.min.z, imin.x, b.max.y, b.max.z);
                if (b.max.x - imax.x > MinKeep)
                    AddBox(boxes, imax.x, b.min.y, b.min.z, b.max.x, b.max.y, b.max.z);

                // Bottom / Top (Y) inside [imin.x, imax.x]
                if (imin.y - b.min.y > MinKeep)
                    AddBox(boxes, imin.x, b.min.y, b.min.z, imax.x, imin.y, b.max.z);
                if (b.max.y - imax.y > MinKeep)
                    AddBox(boxes, imin.x, imax.y, b.min.z, imax.x, b.max.y, b.max.z);

                // Back / Front (Z) inside [imin.x..imax.x, imin.y..imax.y]
                if (imin.z - b.min.z > MinKeep)
                    AddBox(boxes, imin.x, imin.y, b.min.z, imax.x, imax.y, imin.z);
                if (b.max.z - imax.z > MinKeep)
                    AddBox(boxes, imin.x, imin.y, imax.z, imax.x, imax.y, b.max.z);
            }
        }

        static void AddBox(List<Bounds> list, float x0, float y0, float z0, float x1, float y1, float z1)
        {
            var b = new Bounds();
            b.SetMinMax(new Vector3(x0, y0, z0), new Vector3(x1, y1, z1));
            list.Add(b);
        }

        /// <summary>
        /// Builds a 24-vertex box mesh in local space of the original object.
        /// Exterior faces matching <paramref name="origLocal"/> go to Submesh 0 (original material + seamless UV);
        /// newly exposed cut interior faces go to Submesh 1 (rough fracture material).
        /// </summary>
        public static Mesh BuildSubBoxMesh(Bounds localSub, Bounds origLocal, Vector3 absLossyScale)
        {
            const float T = 0.004f;
            Vector3 mn = localSub.min, mx = localSub.max;
            Vector3 oMn = origLocal.min, oMx = origLocal.max;

            var verts = new List<Vector3>(24);
            var norms = new List<Vector3>(24);
            var uvs = new List<Vector2>(24);
            var trisOuter = new List<int>(36);
            var trisInner = new List<int>(36);

            void Quad(Vector3 v0, Vector3 v1, Vector3 v2, Vector3 v3, Vector3 n, int axis, bool isOuter)
            {
                int b = verts.Count;
                verts.Add(v0); verts.Add(v1); verts.Add(v2); verts.Add(v3);
                norms.Add(n); norms.Add(n); norms.Add(n); norms.Add(n);

                void AddUv(Vector3 p)
                {
                    if (isOuter)
                    {
                        uvs.Add(OuterUV(p, origLocal, axis));
                    }
                    else
                    {
                        Vector3 mp = Vector3.Scale(p, absLossyScale);
                        uvs.Add(InnerUV(mp, axis));
                    }
                }
                AddUv(v0); AddUv(v1); AddUv(v2); AddUv(v3);

                var t = isOuter ? trisOuter : trisInner;
                t.Add(b); t.Add(b + 1); t.Add(b + 2);
                t.Add(b); t.Add(b + 2); t.Add(b + 3);
            }

            // -X, +X
            Quad(new Vector3(mn.x, mn.y, mn.z), new Vector3(mn.x, mn.y, mx.z), new Vector3(mn.x, mx.y, mx.z), new Vector3(mn.x, mx.y, mn.z),
                Vector3.left, 0, Mathf.Abs(mn.x - oMn.x) < T);
            Quad(new Vector3(mx.x, mn.y, mx.z), new Vector3(mx.x, mn.y, mn.z), new Vector3(mx.x, mx.y, mn.z), new Vector3(mx.x, mx.y, mx.z),
                Vector3.right, 0, Mathf.Abs(mx.x - oMx.x) < T);
            // -Y, +Y
            Quad(new Vector3(mn.x, mn.y, mx.z), new Vector3(mn.x, mn.y, mn.z), new Vector3(mx.x, mn.y, mn.z), new Vector3(mx.x, mn.y, mx.z),
                Vector3.down, 1, Mathf.Abs(mn.y - oMn.y) < T);
            Quad(new Vector3(mn.x, mx.y, mn.z), new Vector3(mn.x, mx.y, mx.z), new Vector3(mx.x, mx.y, mx.z), new Vector3(mx.x, mx.y, mn.z),
                Vector3.up, 1, Mathf.Abs(mx.y - oMx.y) < T);
            // -Z, +Z
            Quad(new Vector3(mx.x, mn.y, mn.z), new Vector3(mn.x, mn.y, mn.z), new Vector3(mn.x, mx.y, mn.z), new Vector3(mx.x, mx.y, mn.z),
                Vector3.back, 2, Mathf.Abs(mn.z - oMn.z) < T);
            Quad(new Vector3(mn.x, mn.y, mx.z), new Vector3(mx.x, mn.y, mx.z), new Vector3(mx.x, mx.y, mx.z), new Vector3(mn.x, mx.y, mx.z),
                Vector3.forward, 2, Mathf.Abs(mx.z - oMx.z) < T);

            var mesh = new Mesh { name = "CarvedSubBox" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(trisOuter, 0);
            mesh.SetTriangles(trisInner, 1);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Builds a visual-only mesh of jagged fractured teeth along the inner edges of a carved hole
        /// so openings look rough and blasted instead of perfectly rectangular.
        /// </summary>
        public static Mesh BuildJaggedHoleRim(Bounds holeLocal, int thinAxis, Vector3 absLossyScale, int seed)
        {
            var rng = new System.Random(seed);
            int uAxis = (thinAxis + 1) % 3;
            int vAxis = (thinAxis + 2) % 3;

            Vector3 c = holeLocal.center;
            Vector3 ext = holeLocal.extents;
            float uHalf = ext[uAxis], vHalf = ext[vAxis], tHalf = ext[thinAxis];

            var verts = new List<Vector3>(16 * 24);
            var norms = new List<Vector3>(16 * 24);
            var uvs = new List<Vector2>(16 * 24);
            var tris = new List<int>(16 * 36);

            void AddTooth(Vector3 minL, Vector3 maxL, Quaternion localTilt)
            {
                Vector3 center = (minL + maxL) * 0.5f;
                Vector3 h = (maxL - minL) * 0.5f;
                if (h.x < 0.003f || h.y < 0.003f || h.z < 0.003f) return;

                Vector3[] corners =
                {
                    new Vector3(-h.x, -h.y, -h.z), new Vector3(h.x, -h.y, -h.z),
                    new Vector3(h.x,  h.y, -h.z), new Vector3(-h.x,  h.y, -h.z),
                    new Vector3(-h.x, -h.y,  h.z), new Vector3(h.x, -h.y,  h.z),
                    new Vector3(h.x,  h.y,  h.z), new Vector3(-h.x,  h.y,  h.z),
                };
                for (int i = 0; i < 8; i++) corners[i] = center + localTilt * corners[i];

                int[,] faceIdx =
                {
                    {0, 4, 7, 3}, {5, 1, 2, 6},
                    {4, 0, 1, 5}, {3, 7, 6, 2},
                    {1, 0, 3, 2}, {4, 5, 6, 7}
                };
                for (int f = 0; f < 6; f++)
                {
                    Vector3 v0 = corners[faceIdx[f, 0]], v1 = corners[faceIdx[f, 1]], v2 = corners[faceIdx[f, 2]], v3 = corners[faceIdx[f, 3]];
                    Vector3 n = Vector3.Cross(v1 - v0, v2 - v0).normalized;
                    int b = verts.Count;
                    verts.Add(v0); verts.Add(v1); verts.Add(v2); verts.Add(v3);
                    norms.Add(n); norms.Add(n); norms.Add(n); norms.Add(n);
                    Vector3 mp = Vector3.Scale(center, absLossyScale);
                    Vector2 uv = InnerUV(mp, f / 2);
                    uvs.Add(uv); uvs.Add(uv + Vector2.right * 0.15f); uvs.Add(uv + Vector2.one * 0.15f); uvs.Add(uv + Vector2.up * 0.15f);
                    tris.Add(b); tris.Add(b + 1); tris.Add(b + 2);
                    tris.Add(b); tris.Add(b + 2); tris.Add(b + 3);
                }
            }

            // Spawn 3-4 jagged teeth along each of the 4 sides of the hole
            for (int side = 0; side < 4; side++)
            {
                bool alongU = side < 2;
                float sign = (side % 2 == 0) ? -1f : 1f;
                int count = 3 + rng.Next(2);
                for (int i = 0; i < count; i++)
                {
                    float frac = ((i + 0.5f) / count) * 2f - 1f + ((float)rng.NextDouble() - 0.5f) * 0.2f;
                    frac = Mathf.Clamp(frac, -0.82f, 0.82f);

                    float toothDepth = (alongU ? vHalf : uHalf) * Mathf.Lerp(0.08f, 0.22f, (float)rng.NextDouble());
                    float toothSpan = (alongU ? uHalf : vHalf) * Mathf.Lerp(0.18f, 0.34f, (float)rng.NextDouble());
                    float toothThick = tHalf * Mathf.Lerp(0.55f, 0.96f, (float)rng.NextDouble());
                    float tOff = ((float)rng.NextDouble() - 0.5f) * (tHalf - toothThick * 0.5f);

                    Vector3 tc = c;
                    tc[thinAxis] += tOff;
                    if (alongU)
                    {
                        tc[uAxis] += frac * uHalf * 0.85f;
                        tc[vAxis] += sign * (vHalf - toothDepth * 0.4f);
                    }
                    else
                    {
                        tc[vAxis] += frac * vHalf * 0.85f;
                        tc[uAxis] += sign * (uHalf - toothDepth * 0.4f);
                    }

                    Vector3 hs = Vector3.zero;
                    hs[thinAxis] = toothThick * 0.95f;
                    hs[uAxis] = alongU ? toothSpan : toothDepth * 0.55f;
                    hs[vAxis] = alongU ? toothDepth * 0.55f : toothSpan;

                    Quaternion tilt = Quaternion.Euler(
                        ((float)rng.NextDouble() - 0.5f) * 18f,
                        ((float)rng.NextDouble() - 0.5f) * 18f,
                        ((float)rng.NextDouble() - 0.5f) * 18f);

                    AddTooth(tc - hs, tc + hs, tilt);
                }
            }

            var mesh = new Mesh { name = "JaggedHoleRim" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        // ------------------------------------------------------------------ Universal Mesh Capture & Carving

        public struct MeshHoleSpec
        {
            public Vector3 metricCenter;
            public float worldRadius;
            public int seed;
        }

        public sealed class CachedMeshData
        {
            public Vector3[] vertices;
            public Vector3[] normals;
            public Vector4[] tangents;
            public Vector2[] uvs;
            public Color32[] colors32;
            public int[][] subMeshTris;
            public Bounds localBounds;
        }

        static readonly Dictionary<int, CachedMeshData> meshCache = new Dictionary<int, CachedMeshData>();

        public static CachedMeshData CaptureMeshData(Mesh src)
        {
            if (!src) return null;
            int id = src.GetInstanceID();
            if (meshCache.TryGetValue(id, out var cached)) return cached;

            CachedMeshData data = src.isReadable ? CaptureReadableMesh(src) : CaptureNonReadableMesh(src);
            if (data != null) meshCache[id] = data;
            return data;
        }

        static CachedMeshData CaptureReadableMesh(Mesh src)
        {
            int vCount = src.vertexCount;
            int subCount = src.subMeshCount;
            if (vCount <= 0 || subCount <= 0) return null;

            var verts = src.vertices;
            var norms = src.normals;
            var tans = src.tangents;
            var uvs = src.uv;
            var cols = src.colors32;
            var subTris = new int[subCount][];
            for (int s = 0; s < subCount; s++)
            {
                var desc = src.GetSubMesh(s);
                subTris[s] = desc.topology == MeshTopology.Triangles ? src.GetTriangles(s) : Array.Empty<int>();
            }
            if (norms == null || norms.Length != vCount) norms = ComputeVertexNormals(verts, subTris);

            return new CachedMeshData
            {
                vertices = verts,
                normals = norms,
                tangents = tans != null && tans.Length == vCount ? tans : null,
                uvs = uvs != null && uvs.Length == vCount ? uvs : new Vector2[vCount],
                colors32 = cols != null && cols.Length == vCount ? cols : null,
                subMeshTris = subTris,
                localBounds = src.bounds
            };
        }

        static CachedMeshData CaptureNonReadableMesh(Mesh src)
        {
            int vCount = src.vertexCount;
            int subCount = src.subMeshCount;
            if (vCount <= 0 || subCount <= 0) return null;

            var attrs = src.GetVertexAttributes();
            var byStream = new Dictionary<int, List<(VertexAttribute attr, VertexAttributeFormat fmt, int dim, int offset)>>();
            for (int i = 0; i < attrs.Length; i++)
            {
                var a = attrs[i];
                if (a.attribute != VertexAttribute.Position &&
                    a.attribute != VertexAttribute.Normal &&
                    a.attribute != VertexAttribute.Tangent &&
                    a.attribute != VertexAttribute.TexCoord0 &&
                    a.attribute != VertexAttribute.Color)
                    continue;
                int off = src.GetVertexAttributeOffset(a.attribute);
                if (!byStream.TryGetValue(a.stream, out var list))
                {
                    list = new List<(VertexAttribute, VertexAttributeFormat, int, int)>(4);
                    byStream[a.stream] = list;
                }
                list.Add((a.attribute, a.format, a.dimension, off));
            }

            var vertices = new Vector3[vCount];
            Vector3[] normals = null;
            Vector4[] tangents = null;
            Vector2[] uvs = null;
            Color32[] colors = null;
            bool hasPos = false;

            foreach (var kv in byStream)
            {
                using var vb = src.GetVertexBuffer(kv.Key);
                if (vb == null || !vb.IsValid()) return null;
                int stride = vb.stride;
                var req = AsyncGPUReadback.Request(vb);
                req.WaitForCompletion();
                if (req.hasError) return null;
                var data = req.GetData<byte>();
                if (data.Length < vCount * stride) return null;

                var fields = kv.Value;
                for (int f = 0; f < fields.Count; f++)
                {
                    var (attr, fmt, dim, off) = fields[f];
                    if (attr == VertexAttribute.Position)
                    {
                        hasPos = true;
                        for (int i = 0; i < vCount; i++)
                        {
                            int b = i * stride + off;
                            vertices[i] = new Vector3(
                                ReadScalar(data, b, fmt, 0),
                                dim > 1 ? ReadScalar(data, b, fmt, 1) : 0f,
                                dim > 2 ? ReadScalar(data, b, fmt, 2) : 0f);
                        }
                    }
                    else if (attr == VertexAttribute.Normal)
                    {
                        normals = new Vector3[vCount];
                        for (int i = 0; i < vCount; i++)
                        {
                            int b = i * stride + off;
                            normals[i] = new Vector3(
                                ReadScalar(data, b, fmt, 0),
                                dim > 1 ? ReadScalar(data, b, fmt, 1) : 0f,
                                dim > 2 ? ReadScalar(data, b, fmt, 2) : 0f);
                        }
                    }
                    else if (attr == VertexAttribute.Tangent)
                    {
                        tangents = new Vector4[vCount];
                        for (int i = 0; i < vCount; i++)
                        {
                            int b = i * stride + off;
                            tangents[i] = new Vector4(
                                ReadScalar(data, b, fmt, 0),
                                dim > 1 ? ReadScalar(data, b, fmt, 1) : 0f,
                                dim > 2 ? ReadScalar(data, b, fmt, 2) : 0f,
                                dim > 3 ? ReadScalar(data, b, fmt, 3) : 1f);
                        }
                    }
                    else if (attr == VertexAttribute.TexCoord0)
                    {
                        uvs = new Vector2[vCount];
                        for (int i = 0; i < vCount; i++)
                        {
                            int b = i * stride + off;
                            uvs[i] = new Vector2(
                                ReadScalar(data, b, fmt, 0),
                                dim > 1 ? ReadScalar(data, b, fmt, 1) : 0f);
                        }
                    }
                    else if (attr == VertexAttribute.Color)
                    {
                        colors = new Color32[vCount];
                        for (int i = 0; i < vCount; i++)
                        {
                            int b = i * stride + off;
                            if (fmt == VertexAttributeFormat.UNorm8)
                            {
                                colors[i] = new Color32(
                                    data[b],
                                    dim > 1 ? data[b + 1] : (byte)255,
                                    dim > 2 ? data[b + 2] : (byte)255,
                                    dim > 3 ? data[b + 3] : (byte)255);
                            }
                            else
                            {
                                colors[i] = new Color(
                                    Mathf.Clamp01(ReadScalar(data, b, fmt, 0)),
                                    dim > 1 ? Mathf.Clamp01(ReadScalar(data, b, fmt, 1)) : 1f,
                                    dim > 2 ? Mathf.Clamp01(ReadScalar(data, b, fmt, 2)) : 1f,
                                    dim > 3 ? Mathf.Clamp01(ReadScalar(data, b, fmt, 3)) : 1f);
                            }
                        }
                    }
                }
            }

            if (!hasPos) return null;

            var subTris = new int[subCount][];
            using (var ib = src.GetIndexBuffer())
            {
                if (ib == null || !ib.IsValid()) return null;
                var reqI = AsyncGPUReadback.Request(ib);
                reqI.WaitForCompletion();
                if (reqI.hasError) return null;
                var idata = reqI.GetData<byte>();
                bool is32 = src.indexFormat == IndexFormat.UInt32;
                int idxSize = is32 ? 4 : 2;
                for (int s = 0; s < subCount; s++)
                {
                    var desc = src.GetSubMesh(s);
                    if (desc.topology != MeshTopology.Triangles || desc.indexCount < 3)
                    {
                        subTris[s] = Array.Empty<int>();
                        continue;
                    }
                    int triLen = (desc.indexCount / 3) * 3;
                    var arr = new int[triLen];
                    int baseV = desc.baseVertex;
                    int start = desc.indexStart;
                    for (int k = 0; k < triLen; k++)
                    {
                        int byteOff = (start + k) * idxSize;
                        int raw = is32 ? ReadInt32(idata, byteOff) : ReadUInt16(idata, byteOff);
                        int idx = raw + baseV;
                        arr[k] = (idx >= 0 && idx < vCount) ? idx : 0;
                    }
                    subTris[s] = arr;
                }
            }

            if (normals == null) normals = ComputeVertexNormals(vertices, subTris);

            return new CachedMeshData
            {
                vertices = vertices,
                normals = normals,
                tangents = tangents,
                uvs = uvs ?? new Vector2[vCount],
                colors32 = colors,
                subMeshTris = subTris,
                localBounds = src.bounds
            };
        }

        static int ReadUInt16(NativeArray<byte> data, int off) => data[off] | (data[off + 1] << 8);

        static int ReadInt32(NativeArray<byte> data, int off) =>
            data[off] | (data[off + 1] << 8) | (data[off + 2] << 16) | (data[off + 3] << 24);

        static float ReadScalar(NativeArray<byte> data, int baseOff, VertexAttributeFormat fmt, int comp)
        {
            switch (fmt)
            {
                case VertexAttributeFormat.Float32:
                    return BitConverter.Int32BitsToSingle(ReadInt32(data, baseOff + comp * 4));
                case VertexAttributeFormat.Float16:
                    return Mathf.HalfToFloat((ushort)ReadUInt16(data, baseOff + comp * 2));
                case VertexAttributeFormat.UNorm8:
                    return data[baseOff + comp] / 255f;
                case VertexAttributeFormat.SNorm8:
                    return Mathf.Max(-1f, (sbyte)data[baseOff + comp] / 127f);
                case VertexAttributeFormat.UNorm16:
                    return ReadUInt16(data, baseOff + comp * 2) / 65535f;
                case VertexAttributeFormat.SNorm16:
                    return Mathf.Max(-1f, (short)ReadUInt16(data, baseOff + comp * 2) / 32767f);
                default:
                    return 0f;
            }
        }

        static Vector3[] ComputeVertexNormals(Vector3[] verts, int[][] subTris)
        {
            var norms = new Vector3[verts.Length];
            for (int s = 0; s < subTris.Length; s++)
            {
                var tris = subTris[s];
                for (int t = 0; t + 2 < tris.Length; t += 3)
                {
                    int i0 = tris[t], i1 = tris[t + 1], i2 = tris[t + 2];
                    Vector3 n = Vector3.Cross(verts[i1] - verts[i0], verts[i2] - verts[i0]);
                    norms[i0] += n;
                    norms[i1] += n;
                    norms[i2] += n;
                }
            }
            for (int i = 0; i < norms.Length; i++)
            {
                float m = norms[i].sqrMagnitude;
                norms[i] = m > 1e-10f ? norms[i] / Mathf.Sqrt(m) : Vector3.up;
            }
            return norms;
        }

        /// <summary>
        /// Produces a carved copy of a mesh (readable or GPU-readback) by adaptively subdividing triangles in metric
        /// space near active holes, removing jagged radial contours, and pruning unsupported disconnected islands.
        /// </summary>
        public static Mesh CarveReadableMesh(
            CachedMeshData src,
            Vector3 absLossyScale,
            bool isFloor,
            Transform hostTransform,
            Collider selfOrigCol,
            int structureId,
            List<MeshHoleSpec> holes,
            int newestHoleIndex,
            out Bounds newestRemovedMetricBounds,
            out bool removedAnyForNewest,
            out List<Bounds> severedMetricIslands)
        {
            newestRemovedMetricBounds = default;
            removedAnyForNewest = false;
            severedMetricIslands = new List<Bounds>();

            var verts = new List<Vector3>(src.vertices);
            var mVerts = new List<Vector3>(src.vertices.Length);
            for (int i = 0; i < src.vertices.Length; i++)
                mVerts.Add(Vector3.Scale(src.vertices[i], absLossyScale));

            var norms = new List<Vector3>(src.normals != null && src.normals.Length == src.vertices.Length ? src.normals : new Vector3[src.vertices.Length]);
            var uvs = new List<Vector2>(src.uvs != null && src.uvs.Length == src.vertices.Length ? src.uvs : new Vector2[src.vertices.Length]);
            var tans = src.tangents != null && src.tangents.Length == src.vertices.Length ? new List<Vector4>(src.tangents) : null;
            var cols = src.colors32 != null && src.colors32.Length == src.vertices.Length ? new List<Color32>(src.colors32) : null;

            int subCount = src.subMeshTris.Length;
            var keptSub = new List<int>[subCount];
            var edgeMidCache = new Dictionary<long, int>(256);

            // Precompute deterministic jagged phases per hole
            var p1Arr = new float[holes.Count];
            var p2Arr = new float[holes.Count];
            for (int h = 0; h < holes.Count; h++)
            {
                var hrng = new System.Random(holes[h].seed ^ 0x3D1F9A);
                p1Arr[h] = (float)hrng.NextDouble() * 6.283185f;
                p2Arr[h] = (float)hrng.NextDouble() * 6.283185f;
            }

            Vector3 newMinM = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 newMaxM = new Vector3(float.MinValue, float.MinValue, float.MinValue);

            int totalOrigTris = 0;
            for (int s = 0; s < subCount; s++)
            {
                var input = src.subMeshTris[s];
                totalOrigTris += input.Length / 3;
                var current = new List<int>(input);

                // Adaptive metric subdivision (up to 4 passes) with shared edge midpoint vertices
                for (int pass = 0; pass < 4; pass++)
                {
                    edgeMidCache.Clear();
                    var next = new List<int>(current.Count);
                    bool anySplit = false;
                    for (int t = 0; t + 2 < current.Count; t += 3)
                    {
                        int i0 = current[t], i1 = current[t + 1], i2 = current[t + 2];
                        Vector3 p0 = mVerts[i0], p1 = mVerts[i1], p2 = mVerts[i2];
                        if (ShouldSubdivideMetric(p0, p1, p2, holes))
                        {
                            anySplit = true;
                            int m01 = GetOrCreateMidVertex(i0, i1, edgeMidCache, verts, mVerts, norms, tans, uvs, cols);
                            int m12 = GetOrCreateMidVertex(i1, i2, edgeMidCache, verts, mVerts, norms, tans, uvs, cols);
                            int m20 = GetOrCreateMidVertex(i2, i0, edgeMidCache, verts, mVerts, norms, tans, uvs, cols);
                            next.Add(i0); next.Add(m01); next.Add(m20);
                            next.Add(m01); next.Add(i1); next.Add(m12);
                            next.Add(m20); next.Add(m12); next.Add(i2);
                            next.Add(m01); next.Add(m12); next.Add(m20);
                        }
                        else
                        {
                            next.Add(i0); next.Add(i1); next.Add(i2);
                        }
                    }
                    current = next;
                    if (!anySplit) break;
                }

                // Filter triangles against jagged radial hole contours and drop degenerate triangles
                var kept = new List<int>(current.Count);
                for (int t = 0; t + 2 < current.Count; t += 3)
                {
                    int i0 = current[t], i1 = current[t + 1], i2 = current[t + 2];
                    Vector3 a = mVerts[i0], b = mVerts[i1], c = mVerts[i2];
                    if (Vector3.Cross(b - a, c - a).sqrMagnitude < 1e-11f) continue;

                    Vector3 cenM = (a + b + c) / 3f;
                    int hitHole = -1;
                    for (int h = 0; h < holes.Count; h++)
                    {
                        var hole = holes[h];
                        if (IsPointInJaggedHole(cenM, hole, p1Arr[h], p2Arr[h]) ||
                            ((IsPointInJaggedHole(a, hole, p1Arr[h], p2Arr[h]) ? 1 : 0) +
                             (IsPointInJaggedHole(b, hole, p1Arr[h], p2Arr[h]) ? 1 : 0) +
                             (IsPointInJaggedHole(c, hole, p1Arr[h], p2Arr[h]) ? 1 : 0)) >= 2)
                        {
                            hitHole = h;
                            break;
                        }
                    }

                    if (hitHole >= 0)
                    {
                        if (hitHole == newestHoleIndex)
                        {
                            removedAnyForNewest = true;
                            newMinM = Vector3.Min(newMinM, Vector3.Min(a, Vector3.Min(b, c)));
                            newMaxM = Vector3.Max(newMaxM, Vector3.Max(a, Vector3.Max(b, c)));
                        }
                    }
                    else
                    {
                        kept.Add(i0); kept.Add(i1); kept.Add(i2);
                    }
                }
                keptSub[s] = kept;
            }

            // Guarantee small-caliber breaches on coarse/sparse meshes always open at least the closest triangle
            if (newestHoleIndex >= 0 && newestHoleIndex < holes.Count && !removedAnyForNewest)
            {
                var nh = holes[newestHoleIndex];
                float maxR2 = (nh.worldRadius * 2.4f) * (nh.worldRadius * 2.4f);
                int bestSub = -1, bestT = -1;
                float bestD2 = float.MaxValue;
                for (int s = 0; s < subCount; s++)
                {
                    var k = keptSub[s];
                    for (int t = 0; t + 2 < k.Count; t += 3)
                    {
                        Vector3 cen = (mVerts[k[t]] + mVerts[k[t + 1]] + mVerts[k[t + 2]]) / 3f;
                        float d2 = (cen - nh.metricCenter).sqrMagnitude;
                        if (d2 < bestD2 && d2 <= maxR2) { bestD2 = d2; bestSub = s; bestT = t; }
                    }
                }
                if (bestSub >= 0)
                {
                    var k = keptSub[bestSub];
                    Vector3 a = mVerts[k[bestT]], b = mVerts[k[bestT + 1]], c = mVerts[k[bestT + 2]];
                    newMinM = Vector3.Min(a, Vector3.Min(b, c));
                    newMaxM = Vector3.Max(a, Vector3.Max(b, c));
                    removedAnyForNewest = true;
                    k.RemoveRange(bestT, 3);
                }
            }

            if (removedAnyForNewest)
                newestRemovedMetricBounds.SetMinMax(newMinM, newMaxM);

            // Connected-component island pruning so severed tops/islands of trees, poles, and walls fall down
            PruneFloatingMeshIslands(
                keptSub, mVerts, src.localBounds, absLossyScale, isFloor, hostTransform, selfOrigCol, structureId,
                Mathf.Max(1, totalOrigTris), severedMetricIslands);

            var mesh = new Mesh { name = "CarvedReadableMesh" };
            if (verts.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            if (tans != null) mesh.SetTangents(tans);
            mesh.SetUVs(0, uvs);
            if (cols != null) mesh.SetColors(cols);
            mesh.subMeshCount = subCount;
            for (int s = 0; s < subCount; s++)
                mesh.SetTriangles(keptSub[s], s);
            mesh.RecalculateBounds();
            return mesh;
        }

        static bool IsPointInJaggedHole(Vector3 pM, MeshHoleSpec hole, float p1, float p2)
        {
            Vector3 d = pM - hole.metricCenter;
            float dist2 = d.sqrMagnitude;
            float maxR = hole.worldRadius * 1.28f;
            if (dist2 > maxR * maxR) return false;
            float dist = Mathf.Sqrt(dist2);
            if (dist <= hole.worldRadius * 0.62f) return true;
            float ang1 = Mathf.Atan2(d.y, d.x + d.z);
            float ang2 = Mathf.Atan2(d.z, d.x);
            float rJagged = hole.worldRadius * (0.88f + 0.15f * Mathf.Sin(ang1 * 3f + p1) + 0.10f * Mathf.Cos(ang2 * 5f + p2));
            return dist <= rJagged;
        }

        static bool ShouldSubdivideMetric(Vector3 a, Vector3 b, Vector3 c, List<MeshHoleSpec> holes)
        {
            float eMax2 = Mathf.Max((b - a).sqrMagnitude, Mathf.Max((c - b).sqrMagnitude, (a - c).sqrMagnitude));
            Vector3 cen = (a + b + c) / 3f;
            float triRad = Mathf.Sqrt(eMax2) * 0.62f;

            for (int i = 0; i < holes.Count; i++)
            {
                float r = holes[i].worldRadius;
                float minEdge = Mathf.Max(0.24f, r * 0.42f);
                if (eMax2 < minEdge * minEdge) continue;
                float reach = r * 1.25f + triRad;
                if ((cen - holes[i].metricCenter).sqrMagnitude <= reach * reach)
                    return true;
            }
            return false;
        }

        static int GetOrCreateMidVertex(
            int ia,
            int ib,
            Dictionary<long, int> cache,
            List<Vector3> verts,
            List<Vector3> mVerts,
            List<Vector3> norms,
            List<Vector4> tans,
            List<Vector2> uvs,
            List<Color32> cols)
        {
            int lo = ia < ib ? ia : ib;
            int hi = ia < ib ? ib : ia;
            long key = ((long)lo << 32) | (uint)hi;
            if (cache.TryGetValue(key, out int existing)) return existing;

            int idx = verts.Count;
            verts.Add((verts[ia] + verts[ib]) * 0.5f);
            mVerts.Add((mVerts[ia] + mVerts[ib]) * 0.5f);
            Vector3 nSum = norms[ia] + norms[ib];
            norms.Add(nSum.sqrMagnitude > 1e-8f ? nSum.normalized : norms[ia]);
            if (tans != null)
            {
                Vector4 ta = tans[ia], tb = tans[ib];
                Vector3 txyz = new Vector3(ta.x + tb.x, ta.y + tb.y, ta.z + tb.z);
                txyz = txyz.sqrMagnitude > 1e-8f ? txyz.normalized : new Vector3(ta.x, ta.y, ta.z);
                tans.Add(new Vector4(txyz.x, txyz.y, txyz.z, ta.w));
            }
            uvs.Add((uvs[ia] + uvs[ib]) * 0.5f);
            if (cols != null) cols.Add(Color32.Lerp(cols[ia], cols[ib], 0.5f));
            cache[key] = idx;
            return idx;
        }

        struct QuantKey : IEquatable<QuantKey>
        {
            public int x, y, z;
            public QuantKey(Vector3 p)
            {
                x = Mathf.RoundToInt(p.x * 40f); // 0.025m spatial weld
                y = Mathf.RoundToInt(p.y * 40f);
                z = Mathf.RoundToInt(p.z * 40f);
            }
            public bool Equals(QuantKey other) => x == other.x && y == other.y && z == other.z;
            public override bool Equals(object obj) => obj is QuantKey other && Equals(other);
            public override int GetHashCode() => (x * 73856093) ^ (y * 19349663) ^ (z * 83492791);
        }

        static void PruneFloatingMeshIslands(
            List<int>[] keptSub,
            List<Vector3> mVerts,
            Bounds origLocalBounds,
            Vector3 absScale,
            bool isFloor,
            Transform hostTransform,
            Collider selfOrigCol,
            int structureId,
            int totalOrigTris,
            List<Bounds> severedMetricIslands)
        {
            int totalKept = 0;
            for (int s = 0; s < keptSub.Length; s++) totalKept += keptSub[s].Count / 3;
            if (totalKept <= 1) return;

            var triSub = new int[totalKept];
            var triIdx0 = new int[totalKept];
            var triIdx1 = new int[totalKept];
            var triIdx2 = new int[totalKept];
            var triComp = new int[totalKept];
            var qVertToTris = new Dictionary<QuantKey, List<int>>(totalKept);

            int cursor = 0;
            for (int s = 0; s < keptSub.Length; s++)
            {
                var k = keptSub[s];
                for (int t = 0; t + 2 < k.Count; t += 3)
                {
                    int id = cursor++;
                    triSub[id] = s;
                    triIdx0[id] = k[t];
                    triIdx1[id] = k[t + 1];
                    triIdx2[id] = k[t + 2];
                    triComp[id] = -1;

                    for (int v = 0; v < 3; v++)
                    {
                        int vi = v == 0 ? triIdx0[id] : v == 1 ? triIdx1[id] : triIdx2[id];
                        var qk = new QuantKey(mVerts[vi]);
                        if (!qVertToTris.TryGetValue(qk, out var list))
                        {
                            list = new List<int>(4);
                            qVertToTris[qk] = list;
                        }
                        list.Add(id);
                    }
                }
            }

            Vector3 origMinM = Vector3.Scale(origLocalBounds.min, absScale);
            Vector3 origMaxM = Vector3.Scale(origLocalBounds.max, absScale);

            var queue = new Queue<int>(128);
            var compBoundsList = new List<Bounds>();
            var compAnchored = new List<bool>();
            int compCount = 0;

            for (int i = 0; i < totalKept; i++)
            {
                if (triComp[i] >= 0) continue;
                int cid = compCount++;
                triComp[i] = cid;
                queue.Enqueue(i);

                Vector3 cMin = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
                Vector3 cMax = new Vector3(float.MinValue, float.MinValue, float.MinValue);
                int cTris = 0;

                while (queue.Count > 0)
                {
                    int cur = queue.Dequeue();
                    cTris++;
                    int a = triIdx0[cur], b = triIdx1[cur], c = triIdx2[cur];
                    cMin = Vector3.Min(cMin, Vector3.Min(mVerts[a], Vector3.Min(mVerts[b], mVerts[c])));
                    cMax = Vector3.Max(cMax, Vector3.Max(mVerts[a], Vector3.Max(mVerts[b], mVerts[c])));

                    for (int v = 0; v < 3; v++)
                    {
                        int vi = v == 0 ? a : v == 1 ? b : c;
                        var qk = new QuantKey(mVerts[vi]);
                        if (!qVertToTris.TryGetValue(qk, out var adj)) continue;
                        for (int j = 0; j < adj.Count; j++)
                        {
                            int nb = adj[j];
                            if (triComp[nb] < 0)
                            {
                                triComp[nb] = cid;
                                queue.Enqueue(nb);
                            }
                        }
                    }
                }

                Bounds cb = new Bounds();
                cb.SetMinMax(cMin, cMax);
                compBoundsList.Add(cb);

                bool anchored;
                if (isFloor)
                {
                    anchored = cMin.x <= origMinM.x + 0.08f || cMax.x >= origMaxM.x - 0.08f
                            || cMin.z <= origMinM.z + 0.08f || cMax.z >= origMaxM.z - 0.08f
                            || cTris >= totalOrigTris * 0.45f;
                }
                else
                {
                    anchored = cMin.y <= origMinM.y + 0.12f;
                    if (!anchored && hostTransform != null)
                    {
                        Bounds localB = new Bounds(
                            new Vector3(cb.center.x / absScale.x, cb.center.y / absScale.y, cb.center.z / absScale.z),
                            new Vector3(cb.size.x / absScale.x, cb.size.y / absScale.y, cb.size.z / absScale.z));
                        anchored = BoxTouchesExternalStatic(hostTransform, origLocalBounds, localB, absScale, selfOrigCol, structureId);
                    }
                }
                compAnchored.Add(anchored);
            }

            if (compCount <= 1 && compAnchored[0]) return;

            bool anyFloating = false;
            for (int c = 0; c < compCount; c++)
            {
                if (!compAnchored[c])
                {
                    anyFloating = true;
                    Bounds fb = compBoundsList[c];
                    if (fb.size.x >= 0.03f && fb.size.y >= 0.03f && fb.size.z >= 0.03f && severedMetricIslands.Count < 6)
                        severedMetricIslands.Add(fb);
                }
            }
            if (!anyFloating) return;

            for (int s = 0; s < keptSub.Length; s++) keptSub[s].Clear();
            for (int i = 0; i < totalKept; i++)
            {
                if (compAnchored[triComp[i]])
                {
                    var k = keptSub[triSub[i]];
                    k.Add(triIdx0[i]);
                    k.Add(triIdx1[i]);
                    k.Add(triIdx2[i]);
                }
            }
        }

        // ------------------------------------------------------------------ Procedural Textures & Materials

        static Texture2D crackTex;
        static readonly Dictionary<int, Material> interiorMatCache = new Dictionary<int, Material>();
        static readonly Dictionary<int, Material> exteriorMatCache = new Dictionary<int, Material>();
        static readonly Dictionary<DestructMaterial, Texture2D> interiorTexCache = new Dictionary<DestructMaterial, Texture2D>();

        public static void ClearCaches()
        {
            if (crackTex) { UnityEngine.Object.Destroy(crackTex); crackTex = null; }
            foreach (var kv in interiorMatCache) if (kv.Value) UnityEngine.Object.Destroy(kv.Value);
            interiorMatCache.Clear();
            foreach (var kv in exteriorMatCache) if (kv.Value) UnityEngine.Object.Destroy(kv.Value);
            exteriorMatCache.Clear();
            foreach (var kv in interiorTexCache) if (kv.Value) UnityEngine.Object.Destroy(kv.Value);
            interiorTexCache.Clear();
            meshCache.Clear();
        }

        /// <summary>
        /// 512x512 RGBA procedural crack map:
        /// R = fissure core, G = pale chipped rim, B = radial growth order (0..1), A = crack mask.
        /// </summary>
        public static Texture2D GetCrackTexture()
        {
            if (crackTex) return crackTex;
            const int N = 512;
            var pixels = new Color[N * N];
            float[] core = new float[N * N];
            float[] chip = new float[N * N];
            float[] order = new float[N * N];
            for (int i = 0; i < order.Length; i++) order[i] = 1f;

            var rng = new System.Random(7077);

            void Plot(float px, float py, float rad, float cVal, float chVal, float ordVal)
            {
                int x0 = Mathf.Max(0, Mathf.FloorToInt(px - rad - 1));
                int x1 = Mathf.Min(N - 1, Mathf.CeilToInt(px + rad + 1));
                int y0 = Mathf.Max(0, Mathf.FloorToInt(py - rad - 1));
                int y1 = Mathf.Min(N - 1, Mathf.CeilToInt(py + rad + 1));
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float d = Mathf.Sqrt((x - px) * (x - px) + (y - py) * (y - py));
                        int idx = y * N + x;
                        float cf = Mathf.Clamp01(1f - d / Mathf.Max(0.75f, rad));
                        float chf = Mathf.Clamp01(1f - Mathf.Abs(d - rad * 1.15f) / Mathf.Max(1f, rad * 0.9f));
                        if (cf > 0.01f)
                        {
                            core[idx] = Mathf.Max(core[idx], cf * cVal);
                            order[idx] = Mathf.Min(order[idx], ordVal);
                        }
                        if (chf > 0.01f)
                        {
                            chip[idx] = Mathf.Max(chip[idx], chf * chVal);
                            order[idx] = Mathf.Min(order[idx], ordVal);
                        }
                    }
            }

            void TraceCrack(Vector2 pos, float angle, float length, float width, int depth)
            {
                int steps = Mathf.Max(8, Mathf.RoundToInt(length * 0.45f));
                float stepLen = length / steps;
                for (int s = 0; s < steps; s++)
                {
                    float frac = s / (float)steps;
                    angle += ((float)rng.NextDouble() - 0.5f) * 0.42f;
                    pos += new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * stepLen;
                    if (pos.x < 4 || pos.x >= N - 4 || pos.y < 4 || pos.y >= N - 4) break;

                    float dist01 = Vector2.Distance(pos, new Vector2(N * 0.5f, N * 0.5f)) / (N * 0.48f);
                    float w = width * Mathf.Lerp(1f, 0.35f, frac);
                    Plot(pos.x, pos.y, w, Mathf.Lerp(1f, 0.55f, frac), 0.7f, Mathf.Clamp01(dist01));

                    if (depth > 0 && s > 2 && rng.NextDouble() < 0.09)
                    {
                        float branchAng = angle + (rng.NextDouble() < 0.5 ? 1f : -1f) * Mathf.Lerp(0.45f, 1.1f, (float)rng.NextDouble());
                        TraceCrack(pos, branchAng, length * 0.52f, width * 0.68f, depth - 1);
                    }
                }
            }

            Vector2 center = new Vector2(N * 0.5f, N * 0.5f);
            int mainRays = 11;
            for (int i = 0; i < mainRays; i++)
            {
                float a = (i / (float)mainRays) * Mathf.PI * 2f + ((float)rng.NextDouble() - 0.5f) * 0.3f;
                TraceCrack(center, a, N * Mathf.Lerp(0.28f, 0.44f, (float)rng.NextDouble()), 3.2f, 2);
            }
            // Central shatter pit
            Plot(center.x, center.y, 13f, 1f, 0.9f, 0f);

            for (int i = 0; i < pixels.Length; i++)
            {
                float a = Mathf.Clamp01(Mathf.Max(core[i], chip[i] * 0.85f));
                pixels[i] = new Color(core[i], chip[i], order[i], a);
            }

            crackTex = new Texture2D(N, N, TextureFormat.RGBA32, true)
            {
                name = "DestructionCrackTex",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            crackTex.SetPixels(pixels);
            crackTex.Apply(true);
            return crackTex;
        }

        public static Material GetInteriorMaterial(DestructMaterial mat, Color sourceColor)
        {
            // Quantize color so we reuse a small bounded pool of materials
            int qr = Mathf.RoundToInt(Mathf.Clamp01(sourceColor.r) * 7f);
            int qg = Mathf.RoundToInt(Mathf.Clamp01(sourceColor.g) * 7f);
            int qb = Mathf.RoundToInt(Mathf.Clamp01(sourceColor.b) * 7f);
            int key = ((int)mat << 12) | (qr << 8) | (qg << 4) | qb;
            if (interiorMatCache.TryGetValue(key, out var cached) && cached) return cached;

            Color qCol = new Color(qr / 7f, qg / 7f, qb / 7f, 1f);
            Color tint = mat switch
            {
                DestructMaterial.Wood => Color.Lerp(qCol, new Color(0.62f, 0.44f, 0.25f), 0.45f),
                DestructMaterial.Metal => Color.Lerp(qCol, new Color(0.45f, 0.48f, 0.52f), 0.55f),
                DestructMaterial.PlasterBrick => Color.Lerp(qCol, new Color(0.58f, 0.42f, 0.34f), 0.45f),
                DestructMaterial.Glass => new Color(0.72f, 0.88f, 0.96f, 0.72f),
                _ => Color.Lerp(qCol, new Color(0.42f, 0.42f, 0.43f), 0.5f) * 0.86f
            };

            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (!shader) shader = Shader.Find("Standard");
            var m = new Material(shader) { name = "FractureInterior_" + mat };
            m.SetTexture("_BaseMap", GetInteriorTexture(mat));
            m.SetColor("_BaseColor", tint);
            m.SetFloat("_Metallic", mat == DestructMaterial.Metal ? 0.72f : 0f);
            m.SetFloat("_Smoothness", mat == DestructMaterial.Glass ? 0.88f : mat == DestructMaterial.Metal ? 0.55f : 0.14f);
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", Color.black);
            interiorMatCache[key] = m;
            return m;
        }

        public static Material GetExteriorMaterial(DestructMaterial mat, Color sourceColor)
        {
            int qr = Mathf.RoundToInt(Mathf.Clamp01(sourceColor.r) * 7f);
            int qg = Mathf.RoundToInt(Mathf.Clamp01(sourceColor.g) * 7f);
            int qb = Mathf.RoundToInt(Mathf.Clamp01(sourceColor.b) * 7f);
            int key = ((int)mat << 12) | (qr << 8) | (qg << 4) | qb;
            if (exteriorMatCache.TryGetValue(key, out var cached) && cached) return cached;

            Color qCol = new Color(qr / 7f, qg / 7f, qb / 7f, 1f);
            Color tint = mat switch
            {
                DestructMaterial.Wood => Color.Lerp(qCol, new Color(0.68f, 0.50f, 0.30f), 0.3f),
                DestructMaterial.Metal => Color.Lerp(qCol, new Color(0.54f, 0.57f, 0.61f), 0.35f),
                DestructMaterial.PlasterBrick => Color.Lerp(qCol, new Color(0.76f, 0.64f, 0.50f), 0.3f),
                DestructMaterial.Glass => new Color(0.76f, 0.90f, 0.98f, 0.72f),
                _ => Color.Lerp(qCol, new Color(0.64f, 0.62f, 0.58f), 0.25f)
            };

            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (!shader) shader = Shader.Find("Standard");
            var m = new Material(shader) { name = "FractureExterior_" + mat };
            m.SetTexture("_BaseMap", GetInteriorTexture(mat));
            m.SetColor("_BaseColor", tint);
            m.SetFloat("_Metallic", mat == DestructMaterial.Metal ? 0.65f : 0f);
            m.SetFloat("_Smoothness", mat == DestructMaterial.Glass ? 0.90f : mat == DestructMaterial.Metal ? 0.62f : 0.28f);
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", Color.black);
            exteriorMatCache[key] = m;
            return m;
        }

        static Texture2D GetInteriorTexture(DestructMaterial mat)
        {
            if (interiorTexCache.TryGetValue(mat, out var t) && t) return t;
            const int N = 128;
            var px = new Color[N * N];
            float o = (int)mat * 23.7f;
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = x / (float)N, v = y / (float)N;
                    float nx = Mathf.Cos(u * Mathf.PI * 2f) * 2.5f;
                    float ny = Mathf.Sin(u * Mathf.PI * 2f) * 2.5f;
                    float n1 = Mathf.PerlinNoise(nx + o + v * 10f, ny + o);
                    float n2 = Mathf.PerlinNoise(nx * 4f - o, ny * 4f + v * 28f);
                    float val = mat == DestructMaterial.Wood
                        ? Mathf.Lerp(0.55f, 1.0f, Mathf.PerlinNoise(u * 4f + o, v * 28f + n1 * 1.5f))
                        : Mathf.Lerp(0.45f, 1.0f, n1 * 0.55f + n2 * 0.45f);
                    px[y * N + x] = new Color(val, val * 0.98f, val * 0.96f, 1f);
                }
            t = new Texture2D(N, N, TextureFormat.RGBA32, true)
            {
                name = "FractureTex_" + mat,
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear
            };
            t.SetPixels(px);
            t.Apply(true);
            interiorTexCache[mat] = t;
            return t;
        }
    }
}
