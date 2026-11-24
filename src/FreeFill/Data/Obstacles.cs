using System.Collections.Generic;
using ColossalFramework;
using ColossalFramework.Math;
using FreeFill.Tool;
using UnityEngine;

namespace FreeFill.Data
{
    /// <summary>
    /// The things a fill must not cover when Override is off: road surfaces (up to the pavement
    /// edge) and building footprints, as convex polygons. Road areas are shrunk by a small
    /// amount so a fill that was snapped to a pavement edge still overlaps it slightly.
    /// </summary>
    public static class Obstacles
    {
        // Road areas are shrunk by this much (metres); it is smaller than the snap inset, so
        // snapped edges stay clear of the cut edge.
        private const float Shrink = 0.06f;

        private static bool errorLogged;

        // Increases whenever the cache is dropped (previews compare it to know they are stale).
        public static int Generation;

        // Obstacles are cached per 64 m cell: building them scans every road and building of the city.
        private const float CellSize = 64f;
        private const float CellLifetime = 30f;
        private const int MaxCells = 256;
        private const int MaxCellsPerQuery = 36;

        private sealed class Cell
        {
            public List<Vector3[]> Polys;
            public float Time;
        }

        private static readonly Dictionary<long, Cell> cells = new Dictionary<long, Cell>();
        private static readonly HashSet<long> seen = new HashSet<long>();

        /// <summary>Order-independent hash of a polygon, so copies of the same road piece from neighbouring cells count once.</summary>
        private static long PolyKey(Vector3[] poly)
        {
            unchecked
            {
                long sum = poly.Length;
                long xor = 0;
                for (int i = 0; i < poly.Length; i++)
                {
                    long q = ((long)Mathf.RoundToInt(poly[i].x * 20f) * 73856093L) ^ ((long)Mathf.RoundToInt(poly[i].z * 20f) * 19349663L);
                    sum += q;
                    xor ^= q * 31L;
                }
                return sum * 1000003L + xor;
            }
        }

        /// <summary>True for networks that lie on the ground like roads (not power lines, pipes or tunnels).</summary>
        private static bool IsSurfaceNet(NetInfo info)
        {
            if (info == null || info.m_class == null)
                return false;
            return (info.m_class.m_layer & ItemClass.Layer.Default) != 0;
        }

        /// <summary>Forgets the cached obstacles (roads or buildings changed).</summary>
        public static void Invalidate()
        {
            Generation++;
            cells.Clear();
        }

        /// <summary>Appends the convex obstacle polygons that touch the XZ bounds (with a margin).</summary>
        public static void Collect(Bounds bounds, List<Vector3[]> output, RoadEdge level = RoadEdge.Pavement)
        {
            Vector3 min = bounds.min - new Vector3(2f, 0f, 2f);
            Vector3 max = bounds.max + new Vector3(2f, 0f, 2f);
            int x0 = Mathf.FloorToInt(min.x / CellSize);
            int x1 = Mathf.FloorToInt(max.x / CellSize);
            int z0 = Mathf.FloorToInt(min.z / CellSize);
            int z1 = Mathf.FloorToInt(max.z / CellSize);
            if ((x1 - x0 + 1) * (z1 - z0 + 1) > MaxCellsPerQuery)
            {
                // Very large fill: one uncached pass.
                CollectRaw(min, max, output, level);
                return;
            }
            if (cells.Count > MaxCells)
                cells.Clear();

            seen.Clear();
            for (int cx = x0; cx <= x1; cx++)
            {
                for (int cz = z0; cz <= z1; cz++)
                {
                    long key = (((long)cx << 32) ^ (uint)cz) ^ ((long)level << 58);
                    Cell cell;
                    if (!cells.TryGetValue(key, out cell) || UnityEngine.Time.unscaledTime - cell.Time > CellLifetime)
                    {
                        cell = new Cell();
                        cell.Polys = new List<Vector3[]>();
                        cell.Time = UnityEngine.Time.unscaledTime;
                        CollectRaw(new Vector3(cx * CellSize - 2f, 0f, cz * CellSize - 2f),
                            new Vector3((cx + 1) * CellSize + 2f, 0f, (cz + 1) * CellSize + 2f), cell.Polys, level);
                        cells[key] = cell;
                    }
                    for (int i = 0; i < cell.Polys.Count; i++)
                    {
                        Vector3[] poly = cell.Polys[i];
                        if (!PolyOverlaps(poly, min, max) || !seen.Add(PolyKey(poly)))
                            continue;
                        output.Add(poly);
                    }
                }
            }
        }

        private static bool PolyOverlaps(Vector3[] poly, Vector3 min, Vector3 max)
        {
            float x0 = poly[0].x, x1 = poly[0].x, z0 = poly[0].z, z1 = poly[0].z;
            for (int i = 1; i < poly.Length; i++)
            {
                if (poly[i].x < x0) x0 = poly[i].x;
                if (poly[i].x > x1) x1 = poly[i].x;
                if (poly[i].z < z0) z0 = poly[i].z;
                if (poly[i].z > z1) z1 = poly[i].z;
            }
            return Overlaps(min, max, x0, z0, x1, z1);
        }

        private static void CollectRaw(Vector3 min, Vector3 max, List<Vector3[]> output, RoadEdge level)
        {
            try
            {
                CollectRoads(min, max, output, level);
                CollectBuildings(min, max, output);
            }
            catch (System.Exception e)
            {
                if (!errorLogged)
                {
                    errorLogged = true;
                    Log.Warning("obstacle detection failed: " + e.Message);
                }
            }
        }

        private static bool Overlaps(Vector3 min, Vector3 max, float x0, float z0, float x1, float z1)
        {
            return x0 <= max.x && x1 >= min.x && z0 <= max.z && z1 >= min.z;
        }

        private static void CollectBuildings(Vector3 min, Vector3 max, List<Vector3[]> output)
        {
            if (!Singleton<BuildingManager>.exists)
                return;
            Building[] buildings = Singleton<BuildingManager>.instance.m_buildings.m_buffer;
            for (int i = 1; i < buildings.Length; i++)
            {
                Building.Flags f = buildings[i].m_flags;
                if ((f & Building.Flags.Created) == 0 || (f & Building.Flags.Deleted) != 0)
                    continue;
                Vector3 p = buildings[i].m_position;
                int bw = buildings[i].Width;
                int bl = buildings[i].Length;
                float reach = 4f * Mathf.Sqrt(bw * bw + bl * bl) + 1f;
                if (!Overlaps(min, max, p.x - reach, p.z - reach, p.x + reach, p.z + reach))
                    continue;
                float ang = buildings[i].m_angle;
                float ca = Mathf.Cos(ang);
                float sa = Mathf.Sin(ang);
                output.Add(new[]
                {
                    SnapHelper.Corner(p, bw * 4f, bl * 4f, ca, sa, -1, -1),
                    SnapHelper.Corner(p, bw * 4f, bl * 4f, ca, sa, 1, -1),
                    SnapHelper.Corner(p, bw * 4f, bl * 4f, ca, sa, 1, 1),
                    SnapHelper.Corner(p, bw * 4f, bl * 4f, ca, sa, -1, 1),
                });
            }
        }

        /// <summary>How far (metres) the road area of a level lies outside the pavement edge (negative = inside).</summary>
        private static float LevelShift(RoadEdge level, NetInfo info)
        {
            if (level == RoadEdge.Ruin)
                return SnapHelper.RuinWidth;
            if (level == RoadEdge.Road && info != null && info.m_pavementWidth > 0.5f)
                return -info.m_pavementWidth;
            return 0f;
        }

        private static void CollectRoads(Vector3 min, Vector3 max, List<Vector3[]> output, RoadEdge level)
        {
            if (!Singleton<NetManager>.exists)
                return;
            NetManager nm = Singleton<NetManager>.instance;
            NetNode[] nodes = nm.m_nodes.m_buffer;
            NetSegment[] segs = nm.m_segments.m_buffer;
            TerrainManager tm = Singleton<TerrainManager>.exists ? Singleton<TerrainManager>.instance : null;

            for (int i = 1; i < segs.Length; i++)
            {
                NetSegment.Flags f = segs[i].m_flags;
                if ((f & NetSegment.Flags.Created) == 0 || (f & NetSegment.Flags.Deleted) != 0)
                    continue;
                ushort sn = segs[i].m_startNode;
                ushort en = segs[i].m_endNode;
                if (sn == 0 || en == 0)
                    continue;
                NetInfo info = segs[i].Info;
                if (!IsSurfaceNet(info))
                    continue;
                Vector3 a = nodes[sn].m_position;
                Vector3 b = nodes[en].m_position;
                float chord = Mathf.Sqrt(SnapHelper.Sq2D(a, b));
                float pad = info.m_halfWidth + chord * 0.35f + 2f;
                if (!Overlaps(min, max, Mathf.Min(a.x, b.x) - pad, Mathf.Min(a.z, b.z) - pad,
                    Mathf.Max(a.x, b.x) + pad, Mathf.Max(a.z, b.z) + pad))
                    continue;

                ushort sid = (ushort)i;
                Vector3 sl, sld, sr, srd, el, eld, er, erd;
                bool sls, srs, els, ers;
                segs[i].CalculateCorner(sid, true, true, true, out sl, out sld, out sls);
                segs[i].CalculateCorner(sid, true, true, false, out sr, out srd, out srs);
                segs[i].CalculateCorner(sid, true, false, true, out el, out eld, out els);
                segs[i].CalculateCorner(sid, true, false, false, out er, out erd, out ers);

                Bezier3 side1, side2;
                if (SnapHelper.Sq2D(sl, el) <= SnapHelper.Sq2D(sl, er))
                {
                    side1 = SnapHelper.MakeSide(sl, sld, sls, el, eld, els);
                    side2 = SnapHelper.MakeSide(sr, srd, srs, er, erd, ers);
                }
                else
                {
                    side1 = SnapHelper.MakeSide(sl, sld, sls, er, erd, ers);
                    side2 = SnapHelper.MakeSide(sr, srd, srs, el, eld, els);
                }
                AddStrip(side1, side2, LevelShift(level, info), tm, output);
            }

            AddJunctions(nodes, segs, min, max, tm, output, level);
        }

        /// <summary>The road surface of a segment as convex strips between its two pavement edges.</summary>
        private static void AddStrip(Bezier3 side1, Bezier3 side2, float shift, TerrainManager tm, List<Vector3[]> output)
        {
            float len = Mathf.Sqrt(SnapHelper.Sq2D(side1.a, side1.d)) * 1.15f + 1f;
            int steps = Mathf.Clamp(Mathf.CeilToInt(len / 3f), 4, 64);
            var l = new Vector3[steps + 1];
            var r = new Vector3[steps + 1];
            var ok = new bool[steps + 1];
            for (int k = 0; k <= steps; k++)
            {
                float t = (float)k / steps;
                Vector3 p1 = side1.Position(t);
                Vector3 p2 = side2.Position(t);
                float ox = p2.x - p1.x;
                float oz = p2.z - p1.z;
                float width = Mathf.Sqrt(ox * ox + oz * oz);
                float inset = width > 1f ? Shrink - shift : 0f;
                float ux = width > 1e-3f ? ox / width : 0f;
                float uz = width > 1e-3f ? oz / width : 0f;
                l[k] = new Vector3(p1.x + ux * inset, p1.y, p1.z + uz * inset);
                r[k] = new Vector3(p2.x - ux * inset, p2.y, p2.z - uz * inset);
                ok[k] = width - 2f * inset > 0.3f && SnapHelper.RoadSampleOnGround(p1, tm) && SnapHelper.RoadSampleOnGround(p2, tm);
            }

            int runStart = -1;
            for (int k = 0; k <= steps + 1; k++)
            {
                bool good = k <= steps && ok[k];
                if (good && runStart < 0)
                {
                    runStart = k;
                }
                else if (!good && runStart >= 0)
                {
                    EmitStrips(l, r, runStart, k - 1, output);
                    runStart = -1;
                }
            }
        }

        /// <summary>Splits a run of samples into the longest convex strips.</summary>
        private static void EmitStrips(Vector3[] l, Vector3[] r, int first, int last, List<Vector3[]> output)
        {
            int start = first;
            while (start < last)
            {
                int end = start + 1;
                while (end < last && IsConvexStrip(l, r, start, end + 1))
                    end++;
                int count = end - start + 1;
                var poly = new Vector3[count * 2];
                for (int m = 0; m < count; m++)
                {
                    poly[m] = l[start + m];
                    poly[count * 2 - 1 - m] = r[start + m];
                }
                output.Add(poly);
                start = end;
            }
        }

        private static bool IsConvexStrip(Vector3[] l, Vector3[] r, int from, int to)
        {
            int count = to - from + 1;
            int n = count * 2;
            float sign = 0f;
            for (int i = 0; i < n; i++)
            {
                Vector3 p0 = StripPoint(l, r, from, count, (i + n - 1) % n);
                Vector3 p1 = StripPoint(l, r, from, count, i);
                Vector3 p2 = StripPoint(l, r, from, count, (i + 1) % n);
                float cross = (p1.x - p0.x) * (p2.z - p1.z) - (p1.z - p0.z) * (p2.x - p1.x);
                if (Mathf.Abs(cross) < 1e-4f)
                    continue;
                if (sign == 0f)
                    sign = cross > 0f ? 1f : -1f;
                else if ((cross > 0f ? 1f : -1f) != sign)
                    return false;
            }
            return true;
        }

        private static Vector3 StripPoint(Vector3[] l, Vector3[] r, int from, int count, int index)
        {
            return index < count ? l[from + index] : r[from + (count * 2 - 1 - index)];
        }

        /// <summary>Junction areas as triangle fans from the node to the rounded pavement corners and the segment ends.</summary>
        private static void AddJunctions(NetNode[] nodes, NetSegment[] segs, Vector3 min, Vector3 max, TerrainManager tm, List<Vector3[]> output, RoadEdge level)
        {
            for (int n = 1; n < nodes.Length; n++)
            {
                NetNode.Flags nf = nodes[n].m_flags;
                if ((nf & NetNode.Flags.Created) == 0 || (nf & NetNode.Flags.Deleted) != 0)
                    continue;
                Vector3 np = nodes[n].m_position;
                if (!Overlaps(min, max, np.x - 45f, np.z - 45f, np.x + 45f, np.z + 45f))
                    continue;
                if (!SnapHelper.RoadSampleOnGround(np, tm))
                    continue;
                if (!IsSurfaceNet(nodes[n].Info))
                    continue;

                int cnt = SnapHelper.NodeSegments(nodes, segs, n, nodeIds, nodeStart);
                for (int q = 0; q < cnt; q++)
                {
                    Vector3 pl, dl, pr, dr;
                    bool sl, sr;
                    ushort id = nodeIds[q];
                    segs[id].CalculateCorner(id, true, nodeStart[q], true, out pl, out dl, out sl);
                    segs[id].CalculateCorner(id, true, nodeStart[q], false, out pr, out dr, out sr);
                    float js = LevelShift(level, segs[id].Info);
                    float wx = pl.x - pr.x;
                    float wz = pl.z - pr.z;
                    float wl = Mathf.Sqrt(wx * wx + wz * wz);
                    if (wl > 0.1f)
                    {
                        // Push both corners sideways by the level shift.
                        float ux = wx / wl;
                        float uz = wz / wl;
                        if (wl + 2f * js > 0.3f)
                        {
                            pl = new Vector3(pl.x + ux * js, pl.y, pl.z + uz * js);
                            pr = new Vector3(pr.x - ux * js, pr.y, pr.z - uz * js);
                            output.Add(new[] { np, pl, pr });
                        }
                    }
                }
                if (cnt == 0)
                    continue;
                for (int q = 0; q < (cnt == 1 ? 1 : cnt); q++)
                {
                    // A lone road end is rounded like the game draws it; junctions get their kerb arcs.
                    Bezier3 curve;
                    float arcShift = LevelShift(level, segs[nodeIds[q]].Info);
                    bool have = cnt == 1
                        ? SnapHelper.DeadEndCurve(segs, nodeIds[0], nodeStart[0], out curve)
                        : SnapHelper.NodeCorner(np, segs, q, (q + 1) % cnt, out curve);
                    if (!have)
                        continue;
                    Vector3 prev = Vector3.zero;
                    for (int k = 0; k <= 8; k++)
                    {
                        Vector3 p = curve.Position(k / 8f);
                        float dx = np.x - p.x;
                        float dz = np.z - p.z;
                        float lq = Mathf.Sqrt(dx * dx + dz * dz);
                        if (lq > 1e-3f)
                            p = new Vector3(p.x + dx / lq * Mathf.Min(Shrink - arcShift, lq * 0.9f), p.y, p.z + dz / lq * Mathf.Min(Shrink - arcShift, lq * 0.9f));
                        if (k > 0)
                            output.Add(new[] { np, prev, p });
                        prev = p;
                    }
                }
            }
        }

        private static readonly ushort[] nodeIds = new ushort[8];
        private static readonly bool[] nodeStart = new bool[8];
    }
}
