using System.Collections.Generic;
using FreeFill.Render;
using UnityEngine;

namespace FreeFill.Data
{
    /// <summary>
    /// One fill: a closed polygon in world coordinates plus its style. Edge i runs from Points[i]
    /// to Points[i + 1]; an edge may be curved by a control point in Handles[i].
    /// </summary>
    public class FillRegion
    {
        // Polygon vertices (world coordinates, including height).
        public List<Vector3> Points = new List<Vector3>();

        // Per-edge control point of a quadratic Bezier; null means a straight edge. Always kept the
        // same length as Points.
        public List<Vector3?> Handles = new List<Vector3?>();

        // Look of the fill.
        public DecalStyle Style = new DecalStyle();

        // Curve quality: curved edges are drawn with CurveSegments(CurveSubdiv) straight pieces.
        public int CurveSubdiv = 4;

        // Set when the render data must be rebuilt.
        private bool dirty = true;

        // Convex pieces of the drawn outline, cached for trimming other fills against this one.
        public List<Vector3[]> PieceCache;

        public bool Dirty
        {
            get { return dirty; }
            set
            {
                dirty = value;
                if (value)
                    PieceCache = null;
            }
        }

        // True once the neighbours of this dirty fill were told to rebuild; reset after its own
        // rebuild.
        public bool DirtyPropagated;

        // Render data built from this fill.
        public DecalData CachedData;

        // Do not build or draw before this time (after a failed build).
        public float RetryAt;

        // Hash of the buildings around this fill at its last build; a change rebuilds only this fill.
        public int BuildingSig;
        public bool BuildingSigValid;

        // Border decoration objects placed for this fill, and the bookkeeping of the update loop
        // (the settings it last saw, when they last changed, and whether a replacement is running).
        public DecorState Decor = new DecorState();
        public int DecorWantedSig;
        public float DecorWantedTime;
        public float DecorCheckAt;
        public volatile bool DecorBusy;

        // Dithered fade band around the fill (mesh data) and the settings it was built for.
        public EdgeFade.Built FadeMesh;
        public int FadeSig;
        public float FadeBuiltAt;

        // Cached bounds of the outline.
        public Bounds Bounds;
        public bool BoundsValid;

        /// <summary>A fill needs at least three points.</summary>
        public bool IsValid => Points.Count >= 3;

        /// <summary>Number of straight pieces used for one curved edge.</summary>
        public static int CurveSegments(int subdiv)
        {
            return Mathf.Clamp(subdiv * 4, 8, 48);
        }

        /// <summary>Keeps Handles the same length as Points (missing entries become straight edges).</summary>
        public void EnsureHandles()
        {
            while (Handles.Count < Points.Count)
                Handles.Add(null);
            if (Handles.Count > Points.Count)
                Handles.RemoveRange(Points.Count, Handles.Count - Points.Count);
        }

        /// <summary>Copy of the handles, used for undo.</summary>
        public List<Vector3?> SnapshotHandles()
        {
            EnsureHandles();
            return new List<Vector3?>(Handles);
        }

        public bool HasCurvedEdges
        {
            get
            {
                EnsureHandles();
                for (int i = 0; i < Handles.Count; i++)
                {
                    if (Handles[i].HasValue)
                        return true;
                }
                return false;
            }
        }

        /// <summary>Point on a quadratic Bezier curve.</summary>
        public static Vector3 Quad(Vector3 a, Vector3 c, Vector3 b, float t)
        {
            float u = 1f - t;
            return (u * u) * a + (2f * u * t) * c + (t * t) * b;
        }

        /// <summary>Control point that makes the curve pass through the given midpoint.</summary>
        public static Vector3 HandleFromMid(Vector3 a, Vector3 b, Vector3 mid)
        {
            return 2f * mid - 0.5f * (a + b);
        }

        /// <summary>Point the curve passes at t = 0.5; it is shown as the bend dot.</summary>
        public static Vector3 MidOfHandle(Vector3 a, Vector3 b, Vector3 c)
        {
            return 0.25f * a + 0.5f * c + 0.25f * b;
        }

        /// <summary>
        /// Appends the start point of an edge and, when it is curved, its interior samples (not the
        /// end point).
        /// </summary>
        public static void AppendEdge(List<Vector3> dst, Vector3 a, Vector3 b, Vector3? handle, int segs)
        {
            dst.Add(a);
            if (!handle.HasValue)
                return;
            Vector3 c = handle.Value;
            for (int k = 1; k < segs; k++)
                dst.Add(Quad(a, c, b, (float)k / segs));
        }

        /// <summary>All samples of one edge including both end points.</summary>
        public void EdgeSamples(int edge, List<Vector3> dst)
        {
            EnsureHandles();
            int n = Points.Count;
            Vector3 a = Points[edge];
            Vector3 b = Points[(edge + 1) % n];
            AppendEdge(dst, a, b, Handles[edge], CurveSegments(CurveSubdiv));
            dst.Add(b);
        }

        /// <summary>
        /// The outline as drawn: straight edges stay exact and curved edges are subdivided.
        /// Snapping, picking, overlays and rendering use it.
        /// </summary>
        public Vector3[] GetOutline()
        {
            if (!HasCurvedEdges)
                return Points.ToArray();
            int n = Points.Count;
            int segs = CurveSegments(CurveSubdiv);
            var list = new List<Vector3>(n * 4);
            for (int i = 0; i < n; i++)
                AppendEdge(list, Points[i], Points[(i + 1) % n], Handles[i], segs);
            return list.ToArray();
        }

        /// <summary>
        /// Inserts a vertex on an edge. A curved edge is split so its shape is kept. Returns the
        /// new vertex index.
        /// </summary>
        public int InsertVertex(int edge, Vector3 pos)
        {
            EnsureHandles();
            int n = Points.Count;
            edge = Mathf.Clamp(edge, 0, n - 1);
            Vector3 a = Points[edge];
            Vector3 b = Points[(edge + 1) % n];
            Vector3? left = null;
            Vector3? right = null;
            Vector3? cur = Handles[edge];
            if (cur.HasValue)
            {
                Vector3 c = cur.Value;
                float bestT = 0.5f;
                float bestD = float.MaxValue;
                for (int k = 1; k < 64; k++)
                {
                    float t = k / 64f;
                    Vector3 q = Quad(a, c, b, t);
                    float ddx = q.x - pos.x;
                    float ddz = q.z - pos.z;
                    float dd = ddx * ddx + ddz * ddz;
                    if (dd < bestD)
                    {
                        bestD = dd;
                        bestT = t;
                    }
                }
                Vector3 q0 = Vector3.Lerp(a, c, bestT);
                Vector3 q1 = Vector3.Lerp(c, b, bestT);
                pos = Vector3.Lerp(q0, q1, bestT);
                left = q0;
                right = q1;
            }
            Points.Insert(edge + 1, pos);
            Handles[edge] = left;
            Handles.Insert(edge + 1, right);
            Dirty = true;
            return edge + 1;
        }

        /// <summary>Removes a vertex; the two edges that met there become one straight edge.</summary>
        public void RemoveVertex(int index)
        {
            EnsureHandles();
            if (index < 0 || index >= Points.Count || Points.Count <= 3)
                return;
            Points.RemoveAt(index);
            Handles.RemoveAt(index);
            int prev = index == 0 ? Points.Count - 1 : index - 1;
            Handles[prev] = null;
            Dirty = true;
        }

        /// <summary>Frees the render data; it is rebuilt on the next draw.</summary>
        public void ReleaseRender()
        {
            if (FadeMesh != null)
            {
                FadeMesh.Dispose();
                FadeMesh = null;
            }
            if (CachedData != null)
            {
                CachedData.Dispose();
                CachedData = null;
            }
            Dirty = true;
        }
    }
}
