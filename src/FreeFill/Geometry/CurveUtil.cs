using System.Collections.Generic;
using UnityEngine;

namespace FreeFill.Geometry
{
    /// <summary>
    /// Smooth closed curves through control points (used to convert old saves that stored smoothed
    /// polygons).
    /// </summary>
    public static class CurveUtil
    {
        /// <summary>
        /// Catmull-Rom subdivision of a closed polygon with the given number of samples per span.
        /// </summary>
        public static List<Vector3> SubdivideClosed(List<Vector3> control, int subdivPerSpan)
        {
            var outPts = new List<Vector3>(control.Count * Mathf.Max(subdivPerSpan, 1));
            if (control == null || control.Count < 3 || subdivPerSpan <= 1)
            {
                if (control != null)
                    outPts.AddRange(control);
                return outPts;
            }
            int n = control.Count;
            for (int i = 0; i < n; i++)
            {
                Vector3 p0 = control[(i - 1 + n) % n];
                Vector3 p1 = control[i];
                Vector3 p2 = control[(i + 1) % n];
                Vector3 p3 = control[(i + 2) % n];
                for (int s = 0; s < subdivPerSpan; s++)
                {
                    float t = (float)s / subdivPerSpan;
                    outPts.Add(CatmullRom(p0, p1, p2, p3, t));
                }
            }
            return outPts;
        }

        /// <summary>Point on a Catmull-Rom spline segment between p1 and p2.</summary>
        public static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t2 = t * t;
            float t3 = t2 * t;
            return 0.5f * ((2f * p1) + (-p0 + p2) * t +
                (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
                (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }
    }
}
