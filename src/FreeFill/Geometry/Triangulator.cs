using System.Collections.Generic;
using UnityEngine;

namespace FreeFill.Geometry
{
    /// <summary>Ear-clipping triangulation of simple polygons in the XZ plane.</summary>
    public static class Triangulator
    {
        /// <summary>Returns triangle indices into the polygon (empty when it cannot be triangulated).</summary>
        public static List<int> Triangulate(List<Vector3> polygon)
        {
            List<int> indices = new List<int>();
            int n = polygon.Count;
            if (n < 3)
                return indices;

            float area2 = 0f;
            for (int k = 0; k < n; k++)
            {
                Vector2 pk = XZ(polygon[k]);
                Vector2 pk1 = XZ(polygon[(k + 1) % n]);
                area2 += pk.x * pk1.y - pk1.x * pk.y;
            }
            bool reversed = area2 < 0f;

            var remaining = new List<int>(n);
            if (!reversed)
            {
                for (int i = 0; i < n; i++)
                    remaining.Add(i);
            }
            else
            {
                for (int i = 0; i < n; i++)
                    remaining.Add(n - 1 - i);
            }

            int guard = 0;
            int maxGuard = System.Math.Min(n * 4 + 8, 1000000);
            while (remaining.Count > 3 && guard < maxGuard)
            {
                guard++;
                bool clipped = false;
                for (int i = 0; i < remaining.Count; i++)
                {
                    int a = remaining[(i - 1 + remaining.Count) % remaining.Count];
                    int b = remaining[i];
                    int c = remaining[(i + 1) % remaining.Count];

                    Vector2 pa = XZ(polygon[a]);
                    Vector2 pb = XZ(polygon[b]);
                    Vector2 pc = XZ(polygon[c]);

                    if (!IsConvex(pa, pb, pc))
                        continue;

                    bool ear = true;
                    for (int j = 0; j < remaining.Count; j++)
                    {
                        int idx = remaining[j];
                        if (idx == a || idx == b || idx == c)
                            continue;
                        Vector2 p = XZ(polygon[idx]);
                        if (PointInTriangle(p, pa, pb, pc))
                        {
                            ear = false;
                            break;
                        }
                    }

                    if (ear)
                    {
                        indices.Add(a);
                        indices.Add(b);
                        indices.Add(c);
                        remaining.RemoveAt(i);
                        clipped = true;
                        break;
                    }
                }

                if (!clipped)
                {
                    int bestI = 0;
                    float bestCross = float.MinValue;
                    for (int i = 0; i < remaining.Count; i++)
                    {
                        int a = remaining[(i - 1 + remaining.Count) % remaining.Count];
                        int b = remaining[i];
                        int c = remaining[(i + 1) % remaining.Count];
                        float cr = Cross(XZ(polygon[a]), XZ(polygon[b]), XZ(polygon[c]));
                        if (cr > bestCross)
                        {
                            bestCross = cr;
                            bestI = i;
                        }
                    }
                    int fa = remaining[(bestI - 1 + remaining.Count) % remaining.Count];
                    int fb = remaining[bestI];
                    int fc = remaining[(bestI + 1) % remaining.Count];
                    indices.Add(fa);
                    indices.Add(fb);
                    indices.Add(fc);
                    remaining.RemoveAt(bestI);
                }
            }

            if (remaining.Count == 3)
            {
                indices.Add(remaining[0]);
                indices.Add(remaining[1]);
                indices.Add(remaining[2]);
            }

            return indices;
        }

        /// <summary>Projects a world point to the XZ plane.</summary>
        private static Vector2 XZ(Vector3 v) => new Vector2(v.x, v.z);

        /// <summary>True when the corner b of the triangle a, b, c turns counter-clockwise.</summary>
        private static bool IsConvex(Vector2 a, Vector2 b, Vector2 c)
        {
            return Cross(a, b, c) >= 0f;
        }

        /// <summary>Cross product of (b - a) and (c - a).</summary>
        private static float Cross(Vector2 a, Vector2 b, Vector2 c)
        {
            return (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
        }

        /// <summary>True when p lies inside the triangle a, b, c.</summary>
        private static bool PointInTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = Cross(a, b, p);
            float d2 = Cross(b, c, p);
            float d3 = Cross(c, a, p);
            bool hasNeg = (d1 < 0) || (d2 < 0) || (d3 < 0);
            bool hasPos = (d1 > 0) || (d2 > 0) || (d3 > 0);
            return !(hasNeg && hasPos);
        }
    }
}
