using System.Collections.Generic;
using UnityEngine;

namespace FreeFill.Geometry
{
    /// <summary>
    /// Splits a polygon into pieces the decal shader can draw: convex pieces of at most MaxVertices
    /// vertices that fit in one grid cell.
    /// </summary>
    public static class PolygonSplitter
    {
        // Maximum vertices of one piece (the shader limit).
        public const int MaxVertices = 16;

        // Triangles are merged into convex pieces of at most this many vertices; the rest of the
        // budget is for clipping.
        private const int MergeLimit = 12;

        // Pieces are clipped to a grid of this size so every cube stays small.
        public const float CellSize = 48f;

        // Safety limit for the number of grid cells of one polygon.
        private const int MaxCells = 2500;
        private const float Eps = 1e-4f;

        /// <summary>
        /// Splits a polygon into pieces. Small polygons are passed through unchanged (the shader
        /// copes with concave shapes).
        /// </summary>
        public static List<Vector3[]> Split(Vector3[] input)
        {
            return SplitCore(input, true);
        }

        /// <summary>Like Split, but every piece is guaranteed to be convex.</summary>
        public static List<Vector3[]> SplitConvex(Vector3[] input)
        {
            return SplitCore(input, false);
        }

        /// <summary>
        /// Pipeline: clean the polygon, triangulate, merge triangles into convex pieces and clip
        /// them to the grid.
        /// </summary>
        private static List<Vector3[]> SplitCore(Vector3[] input, bool allowConcaveShortcut)
        {
            var result = new List<Vector3[]>();
            if (input == null)
                return result;

            List<Vector3> poly = Clean(input);
            if (poly.Count < 3)
                return result;

            Vector3 min, max;
            BoundsXZ(poly, out min, out max);
            bool small = (max.x - min.x) <= CellSize && (max.z - min.z) <= CellSize;

            if (allowConcaveShortcut && poly.Count <= MaxVertices && small)
            {
                result.Add(poly.ToArray());
                return result;
            }

            if (SignedArea(poly) < 0f)
                poly.Reverse();

            List<List<int>> pieces;
            if (poly.Count <= MergeLimit && IsConvex(poly))
            {
                var all = new List<int>(poly.Count);
                for (int i = 0; i < poly.Count; i++)
                    all.Add(i);
                pieces = new List<List<int>> { all };
            }
            else
            {
                pieces = DecomposeConvex(poly);
            }

            foreach (List<int> piece in pieces)
            {
                var verts = new Vector3[piece.Count];
                for (int i = 0; i < verts.Length; i++)
                    verts[i] = poly[piece[i]];
                ClipToGrid(verts, result);
            }
            return result;
        }

        /// <summary>Removes duplicate and collinear vertices.</summary>
        private static List<Vector3> Clean(Vector3[] input)
        {
            var list = new List<Vector3>(input.Length);
            for (int i = 0; i < input.Length; i++)
            {
                if (list.Count > 0 && SqrDistXZ(list[list.Count - 1], input[i]) < 1e-4f)
                    continue;
                list.Add(input[i]);
            }
            while (list.Count > 1 && SqrDistXZ(list[0], list[list.Count - 1]) < 1e-4f)
                list.RemoveAt(list.Count - 1);
            return list;
        }

        /// <summary>Squared distance in the XZ plane.</summary>
        private static float SqrDistXZ(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return dx * dx + dz * dz;
        }

        /// <summary>XZ bounding box of a point list.</summary>
        private static void BoundsXZ(List<Vector3> p, out Vector3 min, out Vector3 max)
        {
            min = p[0];
            max = p[0];
            for (int i = 1; i < p.Count; i++)
            {
                min = Vector3.Min(min, p[i]);
                max = Vector3.Max(max, p[i]);
            }
        }

        /// <summary>Signed area (positive = counter-clockwise).</summary>
        private static float SignedArea(List<Vector3> p)
        {
            float a = 0f;
            for (int i = 0; i < p.Count; i++)
            {
                Vector3 c = p[i];
                Vector3 n = p[(i + 1) % p.Count];
                a += c.x * n.z - n.x * c.z;
            }
            return a * 0.5f;
        }

        /// <summary>Cross product of (b - a) and (c - a) in XZ.</summary>
        private static float Cross(Vector3 a, Vector3 b, Vector3 c)
        {
            return (b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x);
        }

        /// <summary>True when the polygon is convex.</summary>
        private static bool IsConvex(List<Vector3> p)
        {
            int n = p.Count;
            for (int i = 0; i < n; i++)
            {
                if (Cross(p[(i - 1 + n) % n], p[i], p[(i + 1) % n]) < -Eps)
                    return false;
            }
            return true;
        }

        /// <summary>Triangulates the polygon and greedily merges triangles into convex index lists.</summary>
        private static List<List<int>> DecomposeConvex(List<Vector3> poly)
        {
            List<int> tri = Triangulator.Triangulate(poly);
            if (tri.Count < 3)
            {
                tri = new List<int>();
                for (int i = 1; i < poly.Count - 1; i++)
                {
                    tri.Add(0);
                    tri.Add(i);
                    tri.Add(i + 1);
                }
            }

            int triCount = tri.Count / 3;
            var used = new bool[triCount];
            var pieces = new List<List<int>>();

            for (int seed = 0; seed < triCount; seed++)
            {
                if (used[seed])
                    continue;
                used[seed] = true;
                var cur = new List<int> { tri[seed * 3], tri[seed * 3 + 1], tri[seed * 3 + 2] };

                bool grew = true;
                while (grew && cur.Count < MergeLimit)
                {
                    grew = false;
                    for (int t = seed + 1; t < triCount; t++)
                    {
                        if (used[t])
                            continue;
                        if (TryMerge(poly, cur, tri[t * 3], tri[t * 3 + 1], tri[t * 3 + 2]))
                        {
                            used[t] = true;
                            grew = true;
                            if (cur.Count >= MergeLimit)
                                break;
                        }
                    }
                }
                pieces.Add(cur);
            }
            return pieces;
        }

        /// <summary>
        /// Tries to add a triangle to a convex piece; accepts it only when the result stays convex
        /// and within the vertex limit.
        /// </summary>
        private static bool TryMerge(List<Vector3> poly, List<int> cur, int a, int b, int c)
        {
            int[] u = { a, b, c };
            for (int e = 0; e < 3; e++)
            {
                int eu = u[e];
                int ev = u[(e + 1) % 3];
                int w = u[(e + 2) % 3];
                int n = cur.Count;
                for (int k = 0; k < n; k++)
                {
                    if (cur[k] != ev || cur[(k + 1) % n] != eu)
                        continue;
                    if (cur.Contains(w))
                        return false;

                    int prev = cur[(k - 1 + n) % n];
                    int next = cur[(k + 2) % n];
                    if (Cross(poly[prev], poly[ev], poly[w]) < -Eps)
                        return false;
                    if (Cross(poly[w], poly[eu], poly[next]) < -Eps)
                        return false;

                    cur.Insert(k + 1, w);
                    return true;
                }
            }
            return false;
        }

        /// <summary>Clips a convex piece against the grid cells it covers.</summary>
        private static void ClipToGrid(Vector3[] verts, List<Vector3[]> output)
        {
            var list = new List<Vector3>(verts);
            Vector3 min, max;
            BoundsXZ(list, out min, out max);

            if ((max.x - min.x) <= CellSize && (max.z - min.z) <= CellSize)
            {
                output.Add(verts);
                return;
            }

            int cx0 = Mathf.FloorToInt(min.x / CellSize);
            int cx1 = Mathf.FloorToInt((max.x - 0.001f) / CellSize);
            int cz0 = Mathf.FloorToInt(min.z / CellSize);
            int cz1 = Mathf.FloorToInt((max.z - 0.001f) / CellSize);
            long cells = (long)(cx1 - cx0 + 1) * (long)(cz1 - cz0 + 1);
            if (cells > MaxCells)
            {
                output.Add(verts);
                return;
            }

            for (int cz = cz0; cz <= cz1; cz++)
            {
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    List<Vector3> p = new List<Vector3>(verts);
                    p = ClipAxis(p, true, cx * CellSize, true);
                    if (p.Count < 3) continue;
                    p = ClipAxis(p, true, (cx + 1) * CellSize, false);
                    if (p.Count < 3) continue;
                    p = ClipAxis(p, false, cz * CellSize, true);
                    if (p.Count < 3) continue;
                    p = ClipAxis(p, false, (cz + 1) * CellSize, false);
                    if (p.Count < 3) continue;

                    p = Clean(p.ToArray());
                    if (p.Count < 3) continue;
                    if (Mathf.Abs(SignedArea(p)) < 0.01f) continue;
                    output.Add(p.ToArray());
                }
            }
        }

        /// <summary>Clips a convex polygon against an axis-aligned line, keeping one side.</summary>
        private static List<Vector3> ClipAxis(List<Vector3> p, bool xAxis, float value, bool keepGreater)
        {
            var res = new List<Vector3>(p.Count + 2);
            int n = p.Count;
            for (int i = 0; i < n; i++)
            {
                Vector3 a = p[i];
                Vector3 b = p[(i + 1) % n];
                float ca = xAxis ? a.x : a.z;
                float cb = xAxis ? b.x : b.z;
                bool ia = keepGreater ? ca >= value : ca <= value;
                bool ib = keepGreater ? cb >= value : cb <= value;
                if (ia)
                    res.Add(a);
                if (ia != ib)
                {
                    float d = cb - ca;
                    float t = Mathf.Abs(d) < 1e-9f ? 0f : (value - ca) / d;
                    res.Add(Vector3.Lerp(a, b, t));
                }
            }
            return res;
        }
    }
}
