using System.Collections.Generic;
using UnityEngine;

namespace FreeFill.Geometry
{
    /// <summary>Boolean helpers on convex polygons in the XZ plane, used to cut overlapping fills apart.</summary>
    public static class ConvexOps
    {
        // Pieces smaller than this (square metres) are dropped as slivers.
        private const float MinPieceArea = 0.05f;

        /// <summary>
        /// Subtracts the convex polygon cut from the convex polygon subject. The remainder is
        /// appended to output as convex pieces with at most MaxVertices vertices each.
        /// </summary>
        public static void Subtract(Vector3[] subject, Vector3[] cut, List<Vector3[]> output)
        {
            if (subject == null || subject.Length < 3)
                return;
            if (cut == null || cut.Length < 3)
            {
                output.Add(subject);
                return;
            }

            List<Vector3> rest = new List<Vector3>(subject);
            if (SignedArea(rest) < 0f)
                rest.Reverse();
            List<Vector3> hole = new List<Vector3>(cut);
            if (SignedArea(hole) < 0f)
                hole.Reverse();

            int n = hole.Count;
            for (int i = 0; i < n; i++)
            {
                Vector3 a = hole[i];
                Vector3 b = hole[(i + 1) % n];

                List<Vector3> outside = ClipHalfPlane(rest, a, b, false);
                AddLimited(outside, output);

                rest = ClipHalfPlane(rest, a, b, true);
                if (rest.Count < 3)
                    return;
            }
        }

        /// <summary>True when the XZ bounding boxes of two polygons overlap.</summary>
        public static bool BoundsOverlap(Vector3[] a, Vector3[] b)
        {
            float aMinX, aMaxX, aMinZ, aMaxZ, bMinX, bMaxX, bMinZ, bMaxZ;
            Bounds2D(a, out aMinX, out aMaxX, out aMinZ, out aMaxZ);
            Bounds2D(b, out bMinX, out bMaxX, out bMinZ, out bMaxZ);
            return aMinX <= bMaxX && aMaxX >= bMinX && aMinZ <= bMaxZ && aMaxZ >= bMinZ;
        }

        /// <summary>XZ bounding box of a polygon.</summary>
        private static void Bounds2D(Vector3[] p, out float minX, out float maxX, out float minZ, out float maxZ)
        {
            minX = maxX = p[0].x;
            minZ = maxZ = p[0].z;
            for (int i = 1; i < p.Length; i++)
            {
                if (p[i].x < minX) minX = p[i].x;
                if (p[i].x > maxX) maxX = p[i].x;
                if (p[i].z < minZ) minZ = p[i].z;
                if (p[i].z > maxZ) maxZ = p[i].z;
            }
        }

        /// <summary>Signed area; positive for counter-clockwise polygons in XZ.</summary>
        private static float SignedArea(List<Vector3> p)
        {
            float area = 0f;
            for (int i = 0; i < p.Count; i++)
            {
                Vector3 c = p[i];
                Vector3 n = p[(i + 1) % p.Count];
                area += c.x * n.z - n.x * c.z;
            }
            return area * 0.5f;
        }

        /// <summary>Which side of the directed line a to b a point lies on (positive = left).</summary>
        private static float Side(Vector3 a, Vector3 b, Vector3 p)
        {
            return (b.x - a.x) * (p.z - a.z) - (b.z - a.z) * (p.x - a.x);
        }

        /// <summary>Sutherland-Hodgman clip of a convex polygon against one half plane.</summary>
        private static List<Vector3> ClipHalfPlane(List<Vector3> poly, Vector3 a, Vector3 b, bool keepLeft)
        {
            var result = new List<Vector3>(poly.Count + 2);
            int n = poly.Count;
            float sign = keepLeft ? 1f : -1f;
            for (int i = 0; i < n; i++)
            {
                Vector3 p = poly[i];
                Vector3 q = poly[(i + 1) % n];
                float dp = Side(a, b, p) * sign;
                float dq = Side(a, b, q) * sign;
                bool pIn = dp >= 0f;
                bool qIn = dq >= 0f;
                if (pIn)
                    result.Add(p);
                if (pIn != qIn)
                    result.Add(Vector3.Lerp(p, q, dp / (dp - dq)));
            }
            return result;
        }

        /// <summary>
        /// Adds a convex polygon to the output, dropping slivers and splitting it when it has too
        /// many vertices.
        /// </summary>
        private static void AddLimited(List<Vector3> poly, List<Vector3[]> output)
        {
            if (poly.Count < 3 || Mathf.Abs(SignedArea(poly)) < MinPieceArea)
                return;
            if (poly.Count <= PolygonSplitter.MaxVertices)
            {
                output.Add(poly.ToArray());
                return;
            }

            int mid = poly.Count / 2;
            var first = new List<Vector3>();
            var second = new List<Vector3>();
            for (int i = 0; i <= mid; i++)
                first.Add(poly[i]);
            for (int i = mid; i < poly.Count; i++)
                second.Add(poly[i]);
            second.Add(poly[0]);
            AddLimited(first, output);
            AddLimited(second, output);
        }
    }
}
