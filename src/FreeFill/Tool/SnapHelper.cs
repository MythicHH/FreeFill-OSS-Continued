using System.Collections.Generic;
using ColossalFramework;
using ColossalFramework.Math;
using FreeFill.Data;
using UnityEngine;

namespace FreeFill.Tool
{
    /// <summary>What a cursor position snapped to.</summary>
    public enum SnapKind
    {
        None,
        Close,
        Vertex,
        Edge,
        Road,
        Building,
        Angle,

        // Zoning cell targets: the centre of a cell, a corner where cells meet, and the
        // midpoint of a cell border (halfway between the two corners of that border).
        ZoningCenter,
        ZoningCorner,
        ZoningEdgeMid,
    }

    /// <summary>
    /// Result of a snap query: the position, what it snapped to (the strongest target when
    /// several apply), how many targets it satisfies at once and, when known, the direction and
    /// end points of the snapped edge.
    /// </summary>
    public struct SnapResult
    {
        public Vector3 Position;
        public SnapKind Kind;

        // Direction (XZ, unit) of the edge or wall that was snapped to.
        public Vector2 Dir;
        public bool HasDir;

        // End points of the snapped edge.
        public Vector3 EdgeA;
        public Vector3 EdgeB;
        public bool HasEdge;


        // Number of lines and points the position lies on at the same time.
        public int Constraints;

        // True when the position lies on the unlimited extension of an edge past its end.
        public bool OnExtension;

        public bool Snapped
        {
            get { return Kind != SnapKind.None; }
        }
    }

    /// <summary>A line that the last snap satisfied (drawn as a guide).</summary>
    public struct GuideLine
    {
        public Vector3 A;
        public Vector3 B;
        public SnapKind Kind;
    }

    /// <summary>Result of snapping the bend of a curved edge to the radius of a nearby curve.</summary>
    public struct BendSnap
    {
        public bool Snapped;
        public Vector3 A;
        public Vector3 B;
        public Vector3 Mid;
        public bool MovedA;
        public bool MovedB;
        public float Radius;
    }

    /// <summary>One sampled pavement edge, junction corner or road end of the network.</summary>
    internal struct RoadChain
    {
        public Vector3[] Pts;
        public bool ExtendStart;
        public bool ExtendEnd;
        public bool Curved;


        // The chain ends where the road simply continues into the next segment: no snap point there.
        public bool SkipStart;
        public bool SkipEnd;
    }

    /// <summary>
    /// Snapping of the cursor to fill edges, road pavement edges, buildings and angles. Every
    /// target is a point or a line; a position can lie on any number of them at once (a point
    /// where two lines cross, a line at an exact angle, ...). Points and crossings beat single
    /// lines; extensions and soft angle guides are weaker than real edges.
    /// </summary>
    public static class SnapHelper
    {
        // Snapping toggles (mirrored from the settings): straight lines (angles and own edges),
        // curves (radii), networks, buildings and other decals.
        public static bool SnapStraight = true;
        public static bool SnapCurves = true;
        public static bool SnapNetworks = true;
        public static bool SnapBuildings = true;
        public static bool SnapDecals = true;

        // Zoning cells: cell centres, corners and edge midpoints (mirrors the panel toggle).
        public static bool SnapZoning = true;

        // Guidelines: unlimited extensions of edges (mirrors the panel toggle).
        public static bool SnapGuides = true;



        // The extension the cursor snapped to last time; it stays captured while the cursor is near it.
        private static bool stickyOn;
        private static Vector3 stickyA;
        private static Vector3 stickyB;

        // Extra angle lines (origin x, origin z, direction x, direction z) inherited from targets that
        // earlier points snapped to; the caller fills it before a snap.
        public static readonly List<Vector4> ExtraRays = new List<Vector4>();

        // Road edges are only captured within this fraction of the normal pick radius (tight network
        // snapping).
        public const float RoadCaptureScale = 0.6f;


        // Width (metres) of the brown "ruined" ground strip the game paints around roads and road
        // ends; pavement edges and the ruin edge next to them are both snap targets.
        public const float RuinWidth = 1.5f;

        /// <summary>
        /// The width of the ruined ground strip around a road: the usual width when the road paints gravel or ruined
        /// ground beside it, none when it does not (such a road offers its pavement edge itself).
        /// </summary>
        public static float RuinWidthFor(NetInfo info)
        {
            return info != null && (info.m_createGravel || info.m_createRuining) ? RuinWidth : 0f;
        }

        // Pass as ignoreVertex to leave the ignored fill out of snapping completely.
        public const int IgnoreWholeRegion = -2;

        // Pick radius in screen pixels and the step of the angle snap.
        public static float PixelRadius = 22f;

        public static float AngleStepDeg = 15f;

        // Tolerance of the soft angle guides (degrees), length of the extension of an edge past
        // its end (metres) and tolerance for "lies on" (metres).
        private const float SoftAngleTolerance = 3.5f;
        private const float LongExtension = 4000f;

        // Length of the extension of an edge past its end (unlimited, as long as it gets).
        private static float ExtensionLength
        {
            get { return LongExtension; }
        }
        private const float OnLineTolerance = 0.08f;

        // Result of the most recent cursor snap, drawn by the overlay, and the lines it satisfied.
        public static SnapResult Last;
        public static readonly List<GuideLine> Guides = new List<GuideLine>();

        // Curve that the last bend snapped to (for the overlay); null when there is none.
        public static Vector3[] CurveGuide;

        /// <summary>Reads the toggles from the saved settings.</summary>
        public static void SyncFromSettings()
        {
            SnapStraight = FreeFill.ModSettings.SnapStraight.value;
            SnapCurves = FreeFill.ModSettings.SnapCurves.value;
            SnapNetworks = FreeFill.ModSettings.SnapNetworks.value;
            SnapBuildings = FreeFill.ModSettings.SnapBuildings.value;
            SnapDecals = FreeFill.ModSettings.SnapDecals.value;
            SnapZoning = FreeFill.ModSettings.SnapZoning.value;
            SnapGuides = FreeFill.ModSettings.SnapGuides.value;
        }

        /// <summary>True while Ctrl is held.</summary>
        public static bool CtrlHeld()
        {
            return Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
        }

        /// <summary>Pick radius converted to metres at the given position.</summary>
        public static float WorldRadius(Vector3 at)
        {
            return Mathf.Clamp(WorldPerPixel(at) * PixelRadius, 1.0f, 48f);
        }

        /// <summary>Metres per screen pixel at the given position.</summary>
        public static float WorldPerPixel(Vector3 at)
        {
            Camera cam = Camera.main;
            if (cam == null)
                return 0.2f;
            float dist = Vector3.Distance(cam.transform.position, at);
            return 2f * dist * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(Screen.height, 1);
        }

        // ------------------------------------------------------------------ candidates

        // A line target: a segment, or an infinite line through A and B.
        private struct Seg
        {
            public Vector3 A;
            public Vector3 B;
            public SnapKind Kind;
            public int Group;
            public bool Weak;
            public bool Line;
            public bool Strict;
            public bool Sticky;
            public float D2;
            public Vector3 Near;
        }

        // A point target.
        private struct Pt
        {
            public Vector3 P;
            public SnapKind Kind;
            public bool HasDir;
            public Vector2 Dir;
            public float D2;
        }

        private static readonly List<Seg> segList = new List<Seg>(256);
        private static readonly List<Pt> ptList = new List<Pt>(64);
        private static readonly List<RoadChain> chainBuf = new List<RoadChain>();
        private static readonly List<RoadChain> fitBuf = new List<RoadChain>();
        private static readonly int[] topIdx = new int[8];
        private static readonly int[] strictIdx = new int[6];

        // Cursor position and pick radius (metres) of the current query, fraction of the radius used
        // for road edges, and the next free edge group (edges of one group never cross each other).
        private static Vector3 cand;
        private static float candR;
        private static float roadCapture = 1f;
        private static int nextGroup;

        // Guidelines (extensions of edges, parallel and perpendicular guides) only capture the cursor this close (pixels).
        private const float GuidePixels = 5f;

        /// <summary>How close (metres) the cursor must be to a guideline to snap to it: a few pixels, never more than a few metres.</summary>
        private static float GuideReach()
        {
            return Mathf.Clamp(WorldPerPixel(cand) * GuidePixels, 0.25f, 2.5f);
        }

        /// <summary>Starts a query: forgets all targets.</summary>
        private static void BeginQuery(Vector3 candidate, float radius)
        {
            cand = candidate;
            candR = radius;
            roadCapture = 1f;
            nextGroup = 0;
            segList.Clear();
            ptList.Clear();
        }

        /// <summary>Offers a point target when it is inside the pick radius.</summary>
        private static void AddPoint(Vector3 p, SnapKind kind, float dirX = 0f, float dirZ = 0f, bool hasDir = false)
        {
            float dx = p.x - cand.x;
            float dz = p.z - cand.z;
            float d2 = dx * dx + dz * dz;
            if (d2 > candR * candR)
                return;
            Pt pt = new Pt();
            pt.P = p;
            pt.Kind = kind;
            pt.HasDir = hasDir;
            pt.Dir = new Vector2(dirX, dirZ);
            pt.D2 = d2;
            ptList.Add(pt);
        }

        /// <summary>Offers a line target when its closest point is inside the reach.</summary>
        private static void AddSeg(Vector3 a, Vector3 b, SnapKind kind, int group, bool weak, bool line, bool strict, float reach)
        {
            Vector2 pr = line ? ProjectToLine(cand, a, b) : ProjectToSegment2D(cand, a, b);
            float dx = pr.x - cand.x;
            float dz = pr.y - cand.z;
            float d2 = dx * dx + dz * dz;

            // A guide the cursor was snapped to stays captured while the cursor remains near it.
            bool sticky = weak && !line && stickyOn && Sq2D(a, stickyA) < 0.01f && Sq2D(b, stickyB) < 0.01f;
            float useReach = sticky ? reach * 1.25f : reach;
            if (d2 > useReach * useReach)
                return;
            Seg s = new Seg();
            s.A = a;
            s.B = b;
            s.Kind = kind;
            s.Group = group;
            s.Weak = weak;
            s.Line = line;
            s.Strict = strict;
            s.Sticky = sticky;
            s.D2 = d2;
            s.Near = new Vector3(pr.x, cand.y, pr.y);
            segList.Add(s);
        }

        private static void AddSeg(Vector3 a, Vector3 b, SnapKind kind, int group, bool weak = false)
        {
            AddSeg(a, b, kind, group, weak, false, false, weak ? GuideReach() : (kind == SnapKind.Road ? candR * roadCapture : candR));
        }

        // ------------------------------------------------------------------ snapping

        /// <summary>
        /// Snaps a position. Optional: the points of the shape being drawn (for closing and its own
        /// edges), a fill and vertex to ignore, the points that angles are measured from (with Ctrl
        /// the result lies on a multiple of the angle step from each of them) and the direction of
        /// the previous edge (for the soft parallel and perpendicular guides).
        /// </summary>
        public static SnapResult Snap(Vector3 candidate, List<Vector3> draft, FillRegion ignoreRegion, int ignoreVertex,
            List<Vector3> angleRefs, Vector2? softDir)
        {
            var res = new SnapResult { Position = candidate, Kind = SnapKind.None };
            Guides.Clear();
            chainBuf.Clear();

            float r = WorldRadius(candidate);
            BeginQuery(candidate, r);
            roadCapture = RoadCaptureScale;

            bool strict = CtrlHeld() && angleRefs != null && angleRefs.Count > 0;
            if (strict)
                AddStrictRays(angleRefs);
            else if (SnapStraight && softDir.HasValue && angleRefs != null && angleRefs.Count > 0)
                AddSoftRays(angleRefs[0], softDir.Value);

            // Angles inherited from the targets that earlier points snapped to.
            if (SnapStraight || strict)
            {
                for (int xi = 0; xi < ExtraRays.Count && xi < 6; xi++)
                    AddInheritedRay(ExtraRays[xi], strict);
            }

            if (draft != null)
            {
                int n = draft.Count;
                for (int di = 0; di < n - 1; di++)
                {
                    bool closing = di == 0 && n >= 3;
                    if (closing || SnapStraight)
                        AddPoint(draft[di], closing ? SnapKind.Close : SnapKind.Vertex);
                }
                if (SnapStraight)
                {
                    for (int de = 0; de < n - 2; de++)
                        AddSeg(draft[de], draft[de + 1], SnapKind.Edge, nextGroup++);
                }
            }

            if (SnapDecals)
            {
                OfferRegions(ignoreRegion, ignoreVertex, r);
                if (SnapGuides)
                    OfferRegionGuides(ignoreRegion, ignoreVertex);
            }
            if (SnapNetworks)
                OfferRoads(r);
            if (SnapBuildings)
                OfferBuildings(r);
            if (SnapZoning && !strict)
                OfferZoning(r);

            return Solve(res, draft, strict);
        }

        /// <summary>Snap without angle references.</summary>
        public static SnapResult Snap(Vector3 candidate, List<Vector3> draft, FillRegion ignoreRegion, int ignoreVertex)
        {
            return Snap(candidate, draft, ignoreRegion, ignoreVertex, null, null);
        }

        /// <summary>Adds, for every reference point, the line through it at the nearest multiple of the angle step.</summary>
        private static void AddStrictRays(List<Vector3> refs)
        {
            for (int i = 0; i < refs.Count; i++)
            {
                Vector3 o = refs[i];
                float dx = cand.x - o.x;
                float dz = cand.z - o.z;
                float len = Mathf.Sqrt(dx * dx + dz * dz);
                if (len < 1e-3f)
                    continue;
                float ang = Mathf.Round(Mathf.Atan2(dz, dx) * Mathf.Rad2Deg / AngleStepDeg) * AngleStepDeg * Mathf.Deg2Rad;
                Vector3 e = new Vector3(o.x + Mathf.Cos(ang), o.y, o.z + Mathf.Sin(ang));
                AddSeg(o, e, SnapKind.Angle, nextGroup++, false, true, true, 1e6f);
            }
        }

        /// <summary>
        /// A line through an earlier point along an angle taken from another target (continuing a
        /// previous angle). Exact with Ctrl, otherwise a soft guide along it and at a right angle.
        /// </summary>
        private static void AddInheritedRay(Vector4 ray, bool strict)
        {
            Vector3 o = new Vector3(ray.x, cand.y, ray.y);
            Vector2 d = new Vector2(ray.z, ray.w);
            if (d.sqrMagnitude < 1e-8f)
                return;
            d.Normalize();
            if (strict)
            {
                AddSeg(o, new Vector3(o.x + d.x, o.y, o.z + d.y), SnapKind.Angle, nextGroup++, false, true, true, 1e6f);
                return;
            }
            float dx = cand.x - o.x;
            float dz = cand.z - o.z;
            float len = Mathf.Sqrt(dx * dx + dz * dz);
            if (len < 0.5f)
                return;
            float reach = Mathf.Clamp(len * Mathf.Tan(SoftAngleTolerance * Mathf.Deg2Rad), 0.2f, GuideReach());
            AddSeg(o, new Vector3(o.x + d.x, o.y, o.z + d.y), SnapKind.Angle, nextGroup++, true, true, false, reach);
            AddSeg(o, new Vector3(o.x - d.y, o.y, o.z + d.x), SnapKind.Angle, nextGroup++, true, true, false, reach);
        }

        /// <summary>Soft guides: continue the previous edge or turn exactly 90 degrees from it.</summary>
        private static void AddSoftRays(Vector3 origin, Vector2 dir)
        {
            if (dir.sqrMagnitude < 1e-8f)
                return;
            Vector2 d = dir.normalized;
            float dx = cand.x - origin.x;
            float dz = cand.z - origin.z;
            float len = Mathf.Sqrt(dx * dx + dz * dz);
            if (len < 0.5f)
                return;
            float reach = Mathf.Clamp(len * Mathf.Tan(SoftAngleTolerance * Mathf.Deg2Rad), 0.2f, GuideReach());
            if (dx * d.x + dz * d.y > 0f)
                AddSeg(origin, new Vector3(origin.x + d.x, origin.y, origin.z + d.y), SnapKind.Angle, nextGroup++, true, true, false, reach);
            AddSeg(origin, new Vector3(origin.x - d.y, origin.y, origin.z + d.x), SnapKind.Angle, nextGroup++, true, true, false, reach);
        }

        /// <summary>Intersection of two infinite lines in the XZ plane; t1 and t2 are the positions along each.</summary>
        private static bool LineIntersect(Vector3 a1, Vector3 b1, Vector3 a2, Vector3 b2, out Vector3 x, out float t1, out float t2)
        {
            x = a1;
            t1 = 0f;
            t2 = 0f;
            float d1x = b1.x - a1.x;
            float d1z = b1.z - a1.z;
            float d2x = b2.x - a2.x;
            float d2z = b2.z - a2.z;
            float l1 = Mathf.Sqrt(d1x * d1x + d1z * d1z);
            float l2 = Mathf.Sqrt(d2x * d2x + d2z * d2z);
            if (l1 < 1e-5f || l2 < 1e-5f)
                return false;
            float denom = d1x * d2z - d1z * d2x;
            if (Mathf.Abs(denom) < 0.02f * l1 * l2)
                return false;
            float wx = a2.x - a1.x;
            float wz = a2.z - a1.z;
            t1 = (wx * d2z - wz * d2x) / denom;
            t2 = (wx * d1z - wz * d1x) / denom;
            x = new Vector3(a1.x + d1x * t1, a1.y, a1.z + d1z * t1);
            return true;
        }

        /// <summary>True when the position t along a target is on the target (lines are unlimited).</summary>
        private static bool OnTarget(Seg s, float t)
        {
            if (s.Line)
                return true;
            float len = Mathf.Sqrt(Sq2D(s.A, s.B));
            float tol = len > 1e-3f ? 0.3f / len : 0f;
            return t >= -tol && t <= 1f + tol;
        }

        /// <summary>Strongest kind of two crossing lines (real targets before angle guides).</summary>
        private static SnapKind CrossKind(Seg a, Seg b)
        {
            if (!a.Weak && a.Kind != SnapKind.Angle)
                return a.Kind;
            if (!b.Weak && b.Kind != SnapKind.Angle)
                return b.Kind;
            if (a.Kind != SnapKind.Angle)
                return a.Kind;
            return b.Kind;
        }

        /// <summary>Picks the final position from the collected points and lines.</summary>
        private static SnapResult Solve(SnapResult res, List<Vector3> draft, bool strict)
        {
            Vector3 pos;
            SnapKind kind;
            int prim;
            int primPt;
            bool found = strict
                ? SolveStrict(draft, out pos, out kind, out prim, out primPt)
                : SolveFree(out pos, out kind, out prim, out primPt);
            if (!found)
                return res;

            res.Position = pos;
            res.Kind = kind;
            res.OnExtension = prim >= 0 && segList[prim].Weak && segList[prim].Kind != SnapKind.Angle && !segList[prim].Line;
            stickyOn = res.OnExtension;
            if (stickyOn)
            {
                stickyA = segList[prim].A;
                stickyB = segList[prim].B;
            }
            if (prim >= 0 && segList[prim].Kind != SnapKind.Angle)
            {
                Seg ps = segList[prim];
                float ex = ps.B.x - ps.A.x;
                float ez = ps.B.z - ps.A.z;
                float el = Mathf.Sqrt(ex * ex + ez * ez);
                if (el > 1e-4f)
                {
                    res.HasDir = true;
                    res.Dir = new Vector2(ex / el, ez / el);
                    res.HasEdge = true;
                    res.EdgeA = ps.A;
                    res.EdgeB = ps.B;
                }
            }
            else if (primPt >= 0 && ptList[primPt].HasDir)
            {
                res.HasDir = true;
                res.Dir = ptList[primPt].Dir;
            }

            // Everything the position lies on, drawn as guides.
            int count = 0;
            for (int gi = 0; gi < ptList.Count; gi++)
            {
                if (Sq2D(ptList[gi].P, pos) < OnLineTolerance * OnLineTolerance)
                    count++;
            }
            for (int gs = 0; gs < segList.Count; gs++)
            {
                Seg sg = segList[gs];
                Vector2 pr = sg.Line ? ProjectToLine(pos, sg.A, sg.B) : ProjectToSegment2D(pos, sg.A, sg.B);
                float qx = pr.x - pos.x;
                float qz = pr.y - pos.z;
                if (qx * qx + qz * qz > OnLineTolerance * OnLineTolerance)
                    continue;
                count++;
                if (Guides.Count < 8)
                {
                    GuideLine gl = new GuideLine();
                    gl.A = sg.A;
                    gl.B = (sg.Line || Sq2D(sg.A, sg.B) > 250000f) ? new Vector3(pos.x, pos.y, pos.z) : sg.B;
                    gl.Kind = sg.Kind;
                    Guides.Add(gl);
                }
            }
            res.Constraints = count;
            return res;
        }

        /// <summary>
        /// Ctrl: the position lies on the angle line of every reference point. Where those lines
        /// cross, or cross a real edge, or pass through a point, the position goes there.
        /// </summary>
        private static bool SolveStrict(List<Vector3> draft, out Vector3 pos, out SnapKind kind, out int prim, out int primPt)
        {
            pos = cand;
            kind = SnapKind.Angle;
            prim = -1;
            primPt = -1;

            // Closing the polygon beats the angle.
            if (draft != null && draft.Count > 0)
            {
                for (int ci = 0; ci < ptList.Count; ci++)
                {
                    if (ptList[ci].Kind == SnapKind.Close)
                    {
                        pos = draft[0];
                        kind = SnapKind.Close;
                        primPt = ci;
                        return true;
                    }
                }
            }

            // Every angle line (up to six, nearest first). Where two of them cross close to the
            // cursor the position goes there, so any number of angles can be satisfied together.
            int count = 0;
            for (int si = 0; si < segList.Count; si++)
            {
                if (!segList[si].Strict)
                    continue;
                float d = segList[si].D2;
                int at = count;
                while (at > 0 && segList[strictIdx[at - 1]].D2 > d)
                    at--;
                if (at >= strictIdx.Length)
                    continue;
                int last = count < strictIdx.Length ? count : strictIdx.Length - 1;
                for (int m = last; m > at; m--)
                    strictIdx[m] = strictIdx[m - 1];
                strictIdx[at] = si;
                if (count < strictIdx.Length)
                    count++;
            }
            if (count == 0)
                return false;

            Vector3 x;
            float t1;
            float t2;
            float bestCross = 64f * candR * candR;
            bool haveCross = false;
            for (int ia = 0; ia < count; ia++)
            {
                for (int ib = ia + 1; ib < count; ib++)
                {
                    Seg sa = segList[strictIdx[ia]];
                    Seg sb = segList[strictIdx[ib]];
                    if (!LineIntersect(sa.A, sa.B, sb.A, sb.B, out x, out t1, out t2))
                        continue;
                    float far2 = Sq2D(x, cand);
                    if (far2 < bestCross)
                    {
                        bestCross = far2;
                        pos = new Vector3(x.x, cand.y, x.z);
                        prim = strictIdx[ia];
                        haveCross = true;
                    }
                }
            }
            if (haveCross)
                return true;

            Seg ray = segList[strictIdx[0]];
            int first = strictIdx[0];

            // A real edge or a point on the angle line.
            float best = candR * candR;
            bool have = false;
            for (int pi = 0; pi < ptList.Count; pi++)
            {
                Vector2 pr = ProjectToLine(ptList[pi].P, ray.A, ray.B);
                float ox = pr.x - ptList[pi].P.x;
                float oz = pr.y - ptList[pi].P.z;
                if (ox * ox + oz * oz > 0.16f)
                    continue;
                if (ptList[pi].D2 < best)
                {
                    best = ptList[pi].D2;
                    pos = new Vector3(ptList[pi].P.x, cand.y, ptList[pi].P.z);
                    kind = ptList[pi].Kind;
                    primPt = pi;
                    prim = -1;
                    have = true;
                }
            }
            for (int ei = 0; ei < segList.Count; ei++)
            {
                Seg other = segList[ei];
                if (other.Strict || other.Weak)
                    continue;
                if (!LineIntersect(ray.A, ray.B, other.A, other.B, out x, out t1, out t2) || !OnTarget(other, t2))
                    continue;
                float xd2 = Sq2D(x, cand);
                if (xd2 < best)
                {
                    best = xd2;
                    pos = new Vector3(x.x, cand.y, x.z);
                    kind = other.Kind;
                    prim = ei;
                    primPt = -1;
                    have = true;
                }
            }
            if (have)
                return true;

            Vector2 onRay = ProjectToLine(cand, ray.A, ray.B);
            pos = new Vector3(onRay.x, cand.y, onRay.y);
            prim = first;
            return true;
        }

        /// <summary>
        /// No strict angle: the nearest point or crossing of two lines wins, then the nearest line
        /// (extensions and soft guides only when clearly closer than a real edge).
        /// </summary>
        private static bool SolveFree(out Vector3 pos, out SnapKind kind, out int prim, out int primPt)
        {
            pos = cand;
            kind = SnapKind.None;
            prim = -1;
            primPt = -1;
            float bestScore = float.MaxValue;
            bool haveNode = false;

            for (int pi = 0; pi < ptList.Count; pi++)
            {
                if (ptList[pi].D2 < bestScore)
                {
                    bestScore = ptList[pi].D2;
                    pos = new Vector3(ptList[pi].P.x, cand.y, ptList[pi].P.z);
                    kind = ptList[pi].Kind;
                    primPt = pi;
                    haveNode = true;
                }
            }
            if (kind == SnapKind.Close)
                pos = ptList[primPt].P;

            int top = SelectNearest();
            for (int ia = 0; ia < top; ia++)
            {
                for (int ib = ia + 1; ib < top; ib++)
                {
                    Seg sa = segList[topIdx[ia]];
                    Seg sb = segList[topIdx[ib]];
                    if (sa.Group >= 0 && sa.Group == sb.Group)
                        continue;
                    Vector3 x;
                    float t1;
                    float t2;
                    if (!LineIntersect(sa.A, sa.B, sb.A, sb.B, out x, out t1, out t2))
                        continue;
                    if (!OnTarget(sa, t1) || !OnTarget(sb, t2))
                        continue;
                    float xd2 = Sq2D(x, cand);
                    if (xd2 > candR * candR)
                        continue;
                    float score = (sa.Weak || sb.Weak) ? xd2 * 2.25f : xd2;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        pos = new Vector3(x.x, cand.y, x.z);
                        kind = CrossKind(sa, sb);
                        prim = (!sa.Weak && sa.Kind != SnapKind.Angle) ? topIdx[ia] : topIdx[ib];
                        primPt = -1;
                        haveNode = true;
                    }
                }
            }
            if (haveNode)
                return true;

            int strong = -1;
            int weak = -1;
            int stickySeg = -1;
            for (int li = 0; li < segList.Count; li++)
            {
                if (segList[li].Sticky && (stickySeg < 0 || segList[li].D2 < segList[stickySeg].D2))
                    stickySeg = li;
                if (segList[li].Weak)
                {
                    if (weak < 0 || segList[li].D2 < segList[weak].D2)
                        weak = li;
                }
                else if (strong < 0 || segList[li].D2 < segList[strong].D2)
                {
                    strong = li;
                }
            }
            int pick;
            if (stickySeg >= 0)
                pick = stickySeg;
            else if (strong >= 0 && weak >= 0)
                pick = segList[weak].D2 < segList[strong].D2 * 0.6f ? weak : strong;
            else
                pick = strong >= 0 ? strong : weak;
            if (pick < 0)
                return false;
            pos = segList[pick].Near;
            kind = segList[pick].Kind;
            prim = pick;
            return true;
        }

        /// <summary>Fills topIdx with the indices of the nearest lines (up to 8) and returns how many.</summary>
        private static int SelectNearest()
        {
            int count = 0;
            for (int i = 0; i < segList.Count; i++)
            {
                float d = segList[i].D2;
                int at = count;
                while (at > 0 && segList[topIdx[at - 1]].D2 > d)
                    at--;
                if (at >= topIdx.Length)
                    continue;
                int last = count < topIdx.Length ? count : topIdx.Length - 1;
                for (int m = last; m > at; m--)
                    topIdx[m] = topIdx[m - 1];
                topIdx[at] = i;
                if (count < topIdx.Length)
                    count++;
            }
            return count;
        }

        // ------------------------------------------------------------------ fills

        // Reusable buffer for edge samples.
        private static readonly List<Vector3> edgeBuf = new List<Vector3>();

        /// <summary>
        /// Offers the vertices and edges of every fill (curved edges are offered along the curve).
        /// </summary>
        private static void OfferRegions(FillRegion ignoreRegion, int ignoreVertex, float r)
        {
            List<FillRegion> regions = RegionManager.Regions;
            for (int ri = 0; ri < regions.Count; ri++)
            {
                FillRegion region = regions[ri];
                if (!region.IsValid)
                    continue;
                region.EnsureHandles();

                List<Vector3> pts = region.Points;
                float minX = pts[0].x, maxX = pts[0].x, minZ = pts[0].z, maxZ = pts[0].z;
                for (int i = 1; i < pts.Count; i++)
                {
                    Vector3 p = pts[i];
                    if (p.x < minX) minX = p.x;
                    if (p.x > maxX) maxX = p.x;
                    if (p.z < minZ) minZ = p.z;
                    if (p.z > maxZ) maxZ = p.z;
                }
                for (int i = 0; i < region.Handles.Count; i++)
                {
                    if (!region.Handles[i].HasValue)
                        continue;
                    Vector3 h = region.Handles[i].Value;
                    if (h.x < minX) minX = h.x;
                    if (h.x > maxX) maxX = h.x;
                    if (h.z < minZ) minZ = h.z;
                    if (h.z > maxZ) maxZ = h.z;
                }
                if (cand.x < minX - r || cand.x > maxX + r || cand.z < minZ - r || cand.z > maxZ + r)
                    continue;

                bool self = ReferenceEquals(region, ignoreRegion);
                if (self && ignoreVertex == IgnoreWholeRegion)
                    continue;
                int n = pts.Count;
                for (int i = 0; i < n; i++)
                {
                    if (self && i == ignoreVertex)
                        continue;
                    AddPoint(pts[i], SnapKind.Vertex);
                }

                for (int e = 0; e < n; e++)
                {
                    if (self && ignoreVertex >= 0 && (e == ignoreVertex || e == (ignoreVertex - 1 + n) % n))
                        continue;

                    Vector3 a = pts[e];
                    Vector3 b = pts[(e + 1) % n];
                    int group = nextGroup++;
                    if (!region.Handles[e].HasValue)
                    {
                        AddSeg(a, b, SnapKind.Edge, group);
                    }
                    else
                    {
                        edgeBuf.Clear();
                        region.EdgeSamples(e, edgeBuf);
                        for (int k = 0; k < edgeBuf.Count - 1; k++)
                            AddSeg(edgeBuf[k], edgeBuf[k + 1], SnapKind.Edge, group);
                    }
                }
            }
        }

        /// <summary>
        /// Guidelines of every fill: the unlimited extension of each straight edge, wherever the
        /// cursor is (the guide is far longer than the fill).
        /// </summary>
        private static void OfferRegionGuides(FillRegion ignoreRegion, int ignoreVertex)
        {
            List<FillRegion> regions = RegionManager.Regions;
            for (int ri = 0; ri < regions.Count; ri++)
            {
                FillRegion region = regions[ri];
                if (!region.IsValid)
                    continue;
                bool self = ReferenceEquals(region, ignoreRegion);
                if (self && (ignoreVertex == IgnoreWholeRegion || ignoreVertex >= 0))
                    continue;
                region.EnsureHandles();
                int n = region.Points.Count;
                for (int e = 0; e < n; e++)
                {
                    if (region.Handles[e].HasValue)
                        continue;
                    OfferExtension(region.Points[e], region.Points[(e + 1) % n], nextGroup++, SnapKind.Edge);
                }
            }
        }

        /// <summary>
        /// Offers the straight extension of an edge past both of its ends so new shapes can line
        /// up with the side of an existing one beyond its corner.
        /// </summary>
        private static void OfferExtension(Vector3 a, Vector3 b, int group, SnapKind kind)
        {
            float bax = b.x - a.x;
            float baz = b.z - a.z;
            float len = Mathf.Sqrt(bax * bax + baz * baz);
            if (!SnapGuides || len < 1f)
                return;
            Vector3 dir = new Vector3(bax / len, 0f, baz / len);
            AddSeg(b, b + dir * ExtensionLength, kind, group, true);
            AddSeg(a - dir * ExtensionLength, a, kind, group, true);
        }

        // ------------------------------------------------------------------ network

        // Each kind of failure is logged only once.
        private static bool roadErrorLogged;
        private static bool buildingErrorLogged;
        private static bool zoningErrorLogged;

        /// <summary>
        /// Offers the outer edges of the road network (the ruin strip edge, or the pavement edge
        /// itself on roads that paint neither), the rounded corners at junctions and the ends of
        /// dead-end roads. The straight ends of an edge continue as weak extensions.
        /// </summary>
        private static void OfferRoads(float r)
        {
            try
            {
                chainBuf.Clear();
                GatherRoadChains(cand, r, chainBuf);
                for (int ci = 0; ci < chainBuf.Count; ci++)
                {
                    RoadChain chain = chainBuf[ci];
                    Vector3[] cp = chain.Pts;
                    int group = nextGroup++;
                    for (int k = 0; k < cp.Length - 1; k++)
                    {
                        AddSeg(cp[k], cp[k + 1], SnapKind.Road, group);
                    }
                    if (cp.Length >= 2)
                    {
                        if (!chain.SkipStart)
                            AddPoint(cp[0], SnapKind.Road);
                        if (!chain.SkipEnd)
                            AddPoint(cp[cp.Length - 1], SnapKind.Road);
                    }
                    if (SnapGuides && chain.ExtendStart && !chain.SkipStart && cp.Length >= 2)
                    {
                        Vector3 ds = Dir3(cp[1], cp[0]);
                        AddSeg(cp[0], cp[0] + ds * ExtensionLength, SnapKind.Road, group, true);
                    }
                    if (SnapGuides && chain.ExtendEnd && !chain.SkipEnd && cp.Length >= 2)
                    {
                        Vector3 de = Dir3(cp[cp.Length - 2], cp[cp.Length - 1]);
                        AddSeg(cp[cp.Length - 1], cp[cp.Length - 1] + de * ExtensionLength, SnapKind.Road, group, true);
                    }
                }
            }
            catch (System.Exception e)
            {
                if (!roadErrorLogged)
                {
                    roadErrorLogged = true;
                    Log.Warning("network snapping failed: " + e.Message);
                }
            }
        }

        /// <summary>Unit direction (XZ, y = 0) from one point to another.</summary>
        private static Vector3 Dir3(Vector3 from, Vector3 to)
        {
            float x = to.x - from.x;
            float z = to.z - from.z;
            float l = Mathf.Sqrt(x * x + z * z);
            return l < 1e-4f ? Vector3.zero : new Vector3(x / l, 0f, z / l);
        }

        /// <summary>Squared distance in the XZ plane.</summary>
        internal static float Sq2D(Vector3 p, Vector3 q)
        {
            float dx = p.x - q.x;
            float dz = p.z - q.z;
            return dx * dx + dz * dz;
        }

        /// <summary>Edge curve between two segment corners, built the way the game builds it.</summary>
        internal static Bezier3 MakeSide(Vector3 p0, Vector3 d0, bool s0, Vector3 p1, Vector3 d1, bool s1)
        {
            Vector3 m1, m2;
            NetSegment.CalculateMiddlePoints(p0, d0, p1, d1, s0, s1, out m1, out m2);
            return new Bezier3(p0, m1, m2, p1);
        }

        /// <summary>Cheap reject: true when the control polygon of the curve comes near the point.</summary>
        private static bool BezierNear(Bezier3 bz, Vector3 center, float margin)
        {
            float minX = Mathf.Min(Mathf.Min(bz.a.x, bz.b.x), Mathf.Min(bz.c.x, bz.d.x));
            float maxX = Mathf.Max(Mathf.Max(bz.a.x, bz.b.x), Mathf.Max(bz.c.x, bz.d.x));
            float minZ = Mathf.Min(Mathf.Min(bz.a.z, bz.b.z), Mathf.Min(bz.c.z, bz.d.z));
            float maxZ = Mathf.Max(Mathf.Max(bz.a.z, bz.b.z), Mathf.Max(bz.c.z, bz.d.z));
            return center.x >= minX - margin && center.x <= maxX + margin && center.z >= minZ - margin && center.z <= maxZ + margin;
        }

        /// <summary>
        /// True for samples on the ground; bridges and tunnels are skipped. Heights are compared
        /// with the final terrain.
        /// </summary>
        internal static bool RoadSampleOnGround(Vector3 p, TerrainManager tm)
        {
            if (tm == null)
                return true;
            float rel = p.y - tm.SampleDetailHeight(p);
            return rel < 6f && rel > -6f;
        }

        /// <summary>
        /// Samples the ruin edges (outer edge of the ruined ground strip) along roads, at junction corners
        /// and around road ends near a point into chains.
        /// </summary>
        internal static void GatherRoadChains(Vector3 center, float r, List<RoadChain> output)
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

                Vector3 a = nodes[sn].m_position;
                Vector3 b = nodes[en].m_position;

                float chord = Mathf.Sqrt((b.x - a.x) * (b.x - a.x) + (b.z - a.z) * (b.z - a.z));
                float chordDist = DistanceToSegment2D(center, a, b);
                if (chordDist > r + 16f + chord * 0.35f)
                    continue;

                NetInfo info = segs[i].Info;
                if (info == null || info.m_class == null || (info.m_class.m_layer & ItemClass.Layer.Default) == 0)
                    continue;
                float hw = info.m_halfWidth;
                if (chordDist > hw + r + 0.35f * chord + 1f)
                    continue;

                ushort sid = (ushort)i;
                Vector3 sl, sld, sr, srd, el, eld, er, erd;
                bool sls, srs, els, ers;
                segs[i].CalculateCorner(sid, true, true, true, out sl, out sld, out sls);
                segs[i].CalculateCorner(sid, true, true, false, out sr, out srd, out srs);
                segs[i].CalculateCorner(sid, true, false, true, out el, out eld, out els);
                segs[i].CalculateCorner(sid, true, false, false, out er, out erd, out ers);

                Bezier3 side1, side2;
                if (Sq2D(sl, el) <= Sq2D(sl, er))
                {
                    side1 = MakeSide(sl, sld, sls, el, eld, els);
                    side2 = MakeSide(sr, srd, srs, er, erd, ers);
                }
                else
                {
                    side1 = MakeSide(sl, sld, sls, er, erd, ers);
                    side2 = MakeSide(sr, srd, srs, el, eld, els);
                }

                float margin = r + 2f;
                if (!BezierNear(side1, center, margin) && !BezierNear(side2, center, margin))
                    continue;
                AddSideChains(side1, side2, RuinWidthFor(segs[i].Info), IsContinuation(nodes, segs[i].m_startNode), IsContinuation(nodes, segs[i].m_endNode), tm, output);
            }

            AddNodeChains(nodes, segs, center, r, tm, output);
        }

        /// <summary>Samples both edges of a segment together so they can be moved inward by the same amount.</summary>
        /// <summary>True when a node only joins two segments (the road continues through it).</summary>
        private static bool IsContinuation(NetNode[] nodes, ushort node)
        {
            return node != 0 && nodes[node].CountSegments() == 2;
        }

        /// <summary>
        /// The outer edge of the ruined ground strip along both sides of a segment (the pavement edge pushed
        /// outwards by the ruin width). Roads without a gravel or ruin strip have ruin 0, so their pavement
        /// edge itself is offered; every network has snap lines.
        /// </summary>
        private static void AddSideChains(Bezier3 side1, Bezier3 side2, float ruin, bool openStart, bool openEnd, TerrainManager tm, List<RoadChain> output)
        {
            float len = Mathf.Sqrt(Sq2D(side1.a, side1.d)) * 1.15f + 1f;
            int steps = Mathf.Clamp(Mathf.CeilToInt(len / 3f), 4, 64);
            var r1 = new Vector3[steps + 1];
            var r2 = new Vector3[steps + 1];
            var ok = new bool[steps + 1];
            for (int k = 0; k <= steps; k++)
            {
                float t = (float)k / steps;
                Vector3 p1 = side1.Position(t);
                Vector3 p2 = side2.Position(t);
                float ox = p2.x - p1.x;
                float oz = p2.z - p1.z;
                float width = Mathf.Sqrt(ox * ox + oz * oz);
                if (width < 1f)
                {
                    // Degenerate segment end (both corners on top of each other): no edge here.
                    r1[k] = p1;
                    r2[k] = p2;
                    ok[k] = false;
                    continue;
                }
                float ux = ox / width;
                float uz = oz / width;
                r1[k] = new Vector3(p1.x - ux * ruin, p1.y, p1.z - uz * ruin);
                r2[k] = new Vector3(p2.x + ux * ruin, p2.y, p2.z + uz * ruin);
                ok[k] = RoadSampleOnGround(p1, tm) && RoadSampleOnGround(p2, tm);
            }
            EmitRuns(r1, ok, steps, true, output, openStart, openEnd);
            EmitRuns(r2, ok, steps, true, output, openStart, openEnd);
        }

        /// <summary>Turns runs of valid samples into chains.</summary>
        private static void EmitRuns(Vector3[] c, bool[] ok, int steps, bool extendEnds, List<RoadChain> output, bool openStart = false, bool openEnd = false)
        {
            int start = -1;
            for (int k = 0; k <= steps + 1; k++)
            {
                bool good = k <= steps && ok[k];
                if (good && start < 0)
                {
                    start = k;
                }
                else if (!good && start >= 0)
                {
                    int end = k - 1;
                    if (end > start)
                    {
                        var pts = new Vector3[end - start + 1];
                        System.Array.Copy(c, start, pts, 0, pts.Length);
                        RoadChain chain = new RoadChain();
                        chain.Pts = pts;
                        chain.ExtendStart = extendEnds && start == 0;
                        chain.ExtendEnd = extendEnds && end == steps;
                        chain.Curved = ChainDeviation(pts) > 0.25f;
                        chain.SkipStart = extendEnds && start == 0 && openStart;
                        chain.SkipEnd = extendEnds && end == steps && openEnd;
                        output.Add(chain);
                    }
                    start = -1;
                }
            }
        }

        /// <summary>Largest distance of an inner point of a chain from the chord between its ends.</summary>
        private static float ChainDeviation(Vector3[] pts)
        {
            if (pts.Length < 3)
                return 0f;
            Vector3 a = pts[0];
            Vector3 b = pts[pts.Length - 1];
            float worst = 0f;
            for (int i = 1; i < pts.Length - 1; i++)
            {
                Vector2 pr = ProjectToLine(pts[i], a, b);
                float dx = pr.x - pts[i].x;
                float dz = pr.y - pts[i].z;
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d > worst)
                    worst = d;
            }
            return worst;
        }

        // Segments of the node being processed, sorted by angle.
        private static readonly ushort[] nsIds = new ushort[8];
        private static readonly bool[] nsStart = new bool[8];
        private static readonly float[] nsAng = new float[8];

        /// <summary>Adds the rounded pavement corners at every junction near the point and the ends of dead-end roads.</summary>
        private static void AddNodeChains(NetNode[] nodes, NetSegment[] segs, Vector3 center, float r, TerrainManager tm, List<RoadChain> output)
        {
            for (int n = 1; n < nodes.Length; n++)
            {
                NetNode.Flags nf = nodes[n].m_flags;
                if ((nf & NetNode.Flags.Created) == 0 || (nf & NetNode.Flags.Deleted) != 0)
                    continue;
                Vector3 np = nodes[n].m_position;
                float ndx = center.x - np.x;
                float ndz = center.z - np.z;
                float lim = r + 40f;
                if (ndx * ndx + ndz * ndz > lim * lim)
                    continue;

                int cnt = SortedNodeSegments(nodes, segs, n);
                if (cnt == 1)
                {
                    Bezier3 endCurve;
                    if (DeadEndCurve(segs, nsIds[0], nsStart[0], out endCurve))
                        AddArcChain(endCurve, np, RuinWidthFor(segs[nsIds[0]].Info), tm, output);
                    continue;
                }
                if (cnt < 2)
                    continue;

                for (int q = 0; q < cnt; q++)
                {
                    Bezier3 curve;
                    if (TryJunctionCurve(np, segs, q, (q + 1) % cnt, out curve))
                        AddArcChain(curve, np, Mathf.Max(RuinWidthFor(segs[nsIds[q]].Info), RuinWidthFor(segs[nsIds[(q + 1) % cnt]].Info)), tm, output);
                }
            }
        }

        /// <summary>
        /// Segments of a node sorted by angle (counter-clockwise) into nsIds / nsStart; returns the
        /// count.
        /// </summary>
        private static int SortedNodeSegments(NetNode[] nodes, NetSegment[] segs, int n)
        {
            int cnt = 0;
            for (int i = 0; i < 8; i++)
            {
                ushort id = nodes[n].GetSegment(i);
                if (id == 0)
                    continue;
                NetSegment.Flags f = segs[id].m_flags;
                if ((f & NetSegment.Flags.Created) == 0 || (f & NetSegment.Flags.Deleted) != 0)
                    continue;
                bool isStart = segs[id].m_startNode == n;
                Vector3 d = isStart ? segs[id].m_startDirection : segs[id].m_endDirection;
                float ang = Mathf.Atan2(d.z, d.x);
                int at = cnt;
                while (at > 0 && nsAng[at - 1] > ang)
                {
                    nsIds[at] = nsIds[at - 1];
                    nsStart[at] = nsStart[at - 1];
                    nsAng[at] = nsAng[at - 1];
                    at--;
                }
                nsIds[at] = id;
                nsStart[at] = isStart;
                nsAng[at] = ang;
                cnt++;
            }
            return cnt;
        }

        /// <summary>
        /// The corner of a segment end that faces the next segment counter-clockwise (ccw) or
        /// clockwise, chosen by geometry so no left/right convention is needed.
        /// </summary>
        private static void FacingCorner(Vector3 np, NetSegment[] segs, ushort id, bool isStart, bool ccw, out Vector3 pos, out Vector3 dir)
        {
            Vector3 pl, dl, pr, dr;
            bool sl, sr;
            segs[id].CalculateCorner(id, true, isStart, true, out pl, out dl, out sl);
            segs[id].CalculateCorner(id, true, isStart, false, out pr, out dr, out sr);
            Vector3 outDir = isStart ? segs[id].m_startDirection : segs[id].m_endDirection;
            float cl = outDir.x * (pl.z - np.z) - outDir.z * (pl.x - np.x);
            float cr = outDir.x * (pr.z - np.z) - outDir.z * (pr.x - np.x);
            bool pickLeft = ccw ? cl > cr : cl < cr;
            pos = pickLeft ? pl : pr;
            dir = pickLeft ? dl : dr;
        }

        /// <summary>
        /// The pavement corner curve between sorted node segments a and b (b follows a counter-clockwise).
        /// Valid after SortedNodeSegments for the same node.
        /// </summary>
        private static bool TryJunctionCurve(Vector3 np, NetSegment[] segs, int a, int b, out Bezier3 curve)
        {
            curve = default(Bezier3);
            if (a == b)
                return false;
            Vector3 pa, da, pb, db;
            FacingCorner(np, segs, nsIds[a], nsStart[a], true, out pa, out da);
            FacingCorner(np, segs, nsIds[b], nsStart[b], false, out pb, out db);
            if (Sq2D(pa, pb) < 0.25f)
                return false;
            curve = MakeSide(pa, -da, true, pb, -db, true);
            return true;
        }

        /// <summary>
        /// Smart fitting: a block corner p near the sharp corner that two ruin edges would form at a
        /// junction is replaced by the rounded corner curve of the ruin edge (points ordered from prev towards next).
        /// </summary>
        public static bool FindJunctionCornerArc(Vector3 p, Vector3 prev, Vector3 next, float maxDist, List<Vector3> arc)
        {
            arc.Clear();
            try
            {
                if (!Singleton<NetManager>.exists)
                    return false;
                NetManager nm = Singleton<NetManager>.instance;
                NetNode[] nodes = nm.m_nodes.m_buffer;
                NetSegment[] segs = nm.m_segments.m_buffer;
                TerrainManager tm = Singleton<TerrainManager>.exists ? Singleton<TerrainManager>.instance : null;

                float bestD = maxDist * maxDist;
                bool found = false;
                Bezier3 bestCurve = default(Bezier3);
                Vector3 bestNode = Vector3.zero;
                float bestRuin = 0f;
                float lim = maxDist + 40f;
                for (int n = 1; n < nodes.Length; n++)
                {
                    NetNode.Flags nf = nodes[n].m_flags;
                    if ((nf & NetNode.Flags.Created) == 0 || (nf & NetNode.Flags.Deleted) != 0)
                        continue;
                    Vector3 np = nodes[n].m_position;
                    if (Sq2D(np, p) > lim * lim)
                        continue;
                    int cnt = SortedNodeSegments(nodes, segs, n);
                    if (cnt < 2)
                        continue;
                    for (int q = 0; q < cnt; q++)
                    {
                        int r = (q + 1) % cnt;
                        Vector3 pa, da, pb, db;
                        FacingCorner(np, segs, nsIds[q], nsStart[q], true, out pa, out da);
                        FacingCorner(np, segs, nsIds[r], nsStart[r], false, out pb, out db);
                        if (Sq2D(pa, pb) < 0.25f)
                            continue;
                        Vector3 x;
                        float t1;
                        float t2;
                        if (!LineIntersect(pa, pa + da, pb, pb + db, out x, out t1, out t2))
                            continue;
                        float d2 = Sq2D(x, p);
                        float ruin = Mathf.Max(RuinWidthFor(segs[nsIds[q]].Info), RuinWidthFor(segs[nsIds[r]].Info));
                        if (d2 < bestD)
                        {
                            bestD = d2;
                            bestCurve = MakeSide(pa, -da, true, pb, -db, true);
                            bestNode = np;
                            bestRuin = ruin;
                            found = true;
                        }
                    }
                }
                if (!found)
                    return false;

                float len = Mathf.Sqrt(Sq2D(bestCurve.a, bestCurve.d)) * 1.15f + 1f;
                int steps = Mathf.Clamp(Mathf.CeilToInt(len / 1.5f), 6, 32);
                Vector3[] ring = RuinArc(bestCurve, bestNode, steps, bestRuin);
                for (int k = 0; k <= steps; k++)
                {
                    if (!RoadSampleOnGround(bestCurve.Position((float)k / steps), tm))
                    {
                        arc.Clear();
                        return false;
                    }
                    arc.Add(ring[k]);
                }
                if (Sq2D(arc[0], prev) > Sq2D(arc[arc.Count - 1], prev))
                    arc.Reverse();
                return arc.Count >= 2;
            }
            catch (System.Exception e)
            {
                arc.Clear();
                if (!roadErrorLogged)
                {
                    roadErrorLogged = true;
                    Log.Warning("junction corner fit failed: " + e.Message);
                }
                return false;
            }
        }

        /// <summary>
        /// Samples a junction corner curve, moved outwards by the ruin width (nothing when the road paints
        /// no gravel or ruin strip, so the pavement corner itself is offered).
        /// </summary>
        private static void AddArcChain(Bezier3 curve, Vector3 np, float ruin, TerrainManager tm, List<RoadChain> output)
        {
            float len = Mathf.Sqrt(Sq2D(curve.a, curve.d)) * 1.15f + 1f;
            int steps = Mathf.Clamp(Mathf.CeilToInt(len / 1.5f), 6, 32);
            var ok = new bool[steps + 1];
            for (int k = 0; k <= steps; k++)
                ok[k] = RoadSampleOnGround(curve.Position((float)k / steps), tm);

            int before = output.Count;
            EmitRuns(RuinArc(curve, np, steps, ruin), ok, steps, false, output);
            for (int i = before; i < output.Count; i++)
            {
                RoadChain ch = output[i];
                ch.Curved = true;
                output[i] = ch;
            }
        }

        /// <summary>
        /// The points of a corner or end curve moved outwards by the ruin width along the normal of the curve
        /// (the side facing away from the node).
        /// </summary>
        internal static Vector3[] RuinArc(Bezier3 curve, Vector3 np, int steps, float ruin)
        {
            var outer = new Vector3[steps + 1];
            for (int k = 0; k <= steps; k++)
            {
                Vector3 p = curve.Position((float)k / steps);
                Vector3 pa = curve.Position(Mathf.Max(0f, (k - 0.5f) / steps));
                Vector3 pb = curve.Position(Mathf.Min(1f, (k + 0.5f) / steps));
                float tx = pb.x - pa.x;
                float tz = pb.z - pa.z;
                float tl = Mathf.Sqrt(tx * tx + tz * tz);
                float nx = tl > 1e-4f ? tz / tl : 0f;
                float nz = tl > 1e-4f ? -tx / tl : 0f;
                if (nx * (p.x - np.x) + nz * (p.z - np.z) < 0f)
                {
                    nx = -nx;
                    nz = -nz;
                }
                outer[k] = new Vector3(p.x + nx * ruin, p.y, p.z + nz * ruin);
            }
            return outer;
        }

        /// <summary>
        /// The rounded end of a road that does not continue, as the game builds it (the same curve IMT
        /// follows between the two corners of a lone segment end): from the right corner, towards
        /// the node and round, to the left corner.
        /// </summary>
        internal static bool DeadEndCurve(NetSegment[] segs, ushort id, bool isStart, out Bezier3 curve)
        {
            curve = default(Bezier3);
            Vector3 pl, dl, pr, dr;
            bool sl, sr;
            segs[id].CalculateCorner(id, true, isStart, true, out pl, out dl, out sl);
            segs[id].CalculateCorner(id, true, isStart, false, out pr, out dr, out sr);
            if (Sq2D(pl, pr) < 0.25f)
                return false;
            Vector3 m1, m2;
            NetSegment.CalculateMiddlePoints(pr, -dr, pl, -dl, true, true, out m1, out m2);
            curve = new Bezier3(pr, m1, m2, pl);
            return true;
        }

        /// <summary>Segments of a node sorted by angle (ids and whether the node is the segment start); returns the count. Call NodeCorner afterwards for the same node.</summary>
        internal static int NodeSegments(NetNode[] nodes, NetSegment[] segs, int n, ushort[] ids, bool[] starts)
        {
            int cnt = SortedNodeSegments(nodes, segs, n);
            for (int i = 0; i < cnt; i++)
            {
                ids[i] = nsIds[i];
                starts[i] = nsStart[i];
            }
            return cnt;
        }

        /// <summary>The pavement corner curve between sorted node segments a and b (valid after NodeSegments for that node).</summary>
        internal static bool NodeCorner(Vector3 np, NetSegment[] segs, int a, int b, out Bezier3 curve)
        {
            return TryJunctionCurve(np, segs, a, b, out curve);
        }

        // ------------------------------------------------------------------ buildings

        /// <summary>Offers the corners and walls of nearby buildings.</summary>
        private static void OfferBuildings(float r)
        {
            try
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
                    float reach = 4f * Mathf.Sqrt(bw * bw + bl * bl) + r + 2f;
                    float dx = p.x - cand.x;
                    float dz = p.z - cand.z;
                    if (dx * dx + dz * dz > reach * reach)
                        continue;

                    float w = bw * 4f;
                    float l = bl * 4f;
                    float ang = buildings[i].m_angle;
                    float ca = Mathf.Cos(ang);
                    float sa = Mathf.Sin(ang);

                    Vector3 c0 = Corner(p, w, l, ca, sa, -1, -1);
                    Vector3 c1 = Corner(p, w, l, ca, sa, 1, -1);
                    Vector3 c2 = Corner(p, w, l, ca, sa, 1, 1);
                    Vector3 c3 = Corner(p, w, l, ca, sa, -1, 1);

                    AddPoint(c0, SnapKind.Building, ca, sa, true);
                    AddPoint(c1, SnapKind.Building, ca, sa, true);
                    AddPoint(c2, SnapKind.Building, ca, sa, true);
                    AddPoint(c3, SnapKind.Building, ca, sa, true);
                    OfferWall(c0, c1);
                    OfferWall(c1, c2);
                    OfferWall(c2, c3);
                    OfferWall(c3, c0);
                }
            }
            catch (System.Exception e)
            {
                if (!buildingErrorLogged)
                {
                    buildingErrorLogged = true;
                    Log.Warning("building snapping failed: " + e.Message);
                }
            }
        }

        /// <summary>Offers one wall and its extension.</summary>
        private static void OfferWall(Vector3 a, Vector3 b)
        {
            int group = nextGroup++;
            OfferExtension(a, b, group, SnapKind.Building);
            AddSeg(a, b, SnapKind.Building, group);
        }

        /// <summary>Corner of a building footprint.</summary>
        internal static Vector3 Corner(Vector3 p, float halfW, float halfL, float ca, float sa, int sx, int sz)
        {
            float ox = sx * halfW * ca - sz * halfL * sa;
            float oz = sx * halfW * sa + sz * halfL * ca;
            return new Vector3(p.x + ox, p.y, p.z + oz);
        }

        // ------------------------------------------------------------------ zoning cells

        // Zoning cells are 8x8 m and exist only along roads with zoning enabled: the cells belong
        // to zone blocks that run along the road (up to 4 cells deep per side, up to 8 cells long).
        private const float ZoningCellSize = 8f;
        private const int ZoningColumns = 4;

        /// <summary>
        /// Offers the centres, corners and edge midpoints of nearby zoning cells as point targets.
        /// A cell (row, col) spans [row-4, row-3] x [col-4, col-3] in cell units from the block
        /// origin; its centre sits at (row-3.5, col-3.5). colDir points away from the road,
        /// rowDir runs along it. The nearest target wins in Solve.
        /// </summary>
        private static void OfferZoning(float r)
        {
            try
            {
                ZoneManager manager = Singleton<ZoneManager>.instance;
                if (manager == null)
                    return;

                ZoneBlock[] blocks = manager.m_blocks.m_buffer;

                // Walk the whole buffer: m_blockCount is only a bookkeeping counter and misses
                // slots that live beyond it (ZoningAdjuster does the same), so blocks past it
                // would never be offered.
                int count = blocks.Length;

                // Cells reach at most ~50 m from the block origin, so blocks farther than this
                // cannot contribute.
                float reach = r + 55f;
                float reach2 = reach * reach;

                for (int i = 0; i < count; i++)
                {
                    ZoneBlock block = blocks[i];
                    uint flags = block.m_flags;

                    // Snap to every block that exists, whatever its state (a building on top,
                    // invalid cells, collapsed ...); only empty slots are skipped.
                    if (flags == 0u)
                        continue;

                    Vector3 origin = block.m_position;
                    float dx = origin.x - cand.x;
                    float dz = origin.z - cand.z;
                    if (dx * dx + dz * dz > reach2)
                        continue;

                    int rowCount = (int)((flags & 0xFF00u) >> 8);

                    // Vanilla blocks hold up to 8 cells, but longer mod-created segments exist;
                    // only skip empty or absurd counts.
                    if (rowCount <= 0 || rowCount > 32)
                        continue;

                    float ca = Mathf.Cos(block.m_angle);
                    float sa = Mathf.Sin(block.m_angle);

                    // 8 m per cell: colDir points away from the road, rowDir runs along it.
                    Vector3 colDir = new Vector3(ca * ZoningCellSize, 0f, sa * ZoningCellSize);
                    Vector3 rowDir = new Vector3(colDir.z, 0f, -colDir.x);

                    // All cells of the block are offered, not just the ones the game marks valid:
                    // buildings, terrain and the road-access cascade clear those bits, but the cells
                    // are still physically there and should be snap targets.
                    for (int row = 0; row < rowCount; row++)
                    {
                        for (int col = 0; col < ZoningColumns; col++)
                        {
                            float ro = row - 3.5f;
                            float co = col - 3.5f;
                            Vector3 centre = origin + ro * rowDir + co * colDir;

                            // The centre of the cell.
                            AddPoint(centre, SnapKind.ZoningCenter);

                            // The four corners where zoning cells meet.
                            AddPoint(centre - 0.5f * rowDir - 0.5f * colDir, SnapKind.ZoningCorner);
                            AddPoint(centre - 0.5f * rowDir + 0.5f * colDir, SnapKind.ZoningCorner);
                            AddPoint(centre + 0.5f * rowDir - 0.5f * colDir, SnapKind.ZoningCorner);
                            AddPoint(centre + 0.5f * rowDir + 0.5f * colDir, SnapKind.ZoningCorner);

                            // The four edge midpoints (halfway between the two corners of each border).
                            AddPoint(centre - 0.5f * rowDir, SnapKind.ZoningEdgeMid);
                            AddPoint(centre + 0.5f * rowDir, SnapKind.ZoningEdgeMid);
                            AddPoint(centre - 0.5f * colDir, SnapKind.ZoningEdgeMid);
                            AddPoint(centre + 0.5f * colDir, SnapKind.ZoningEdgeMid);
                        }
                    }
                }
            }
            catch (System.Exception e)
            {
                if (!zoningErrorLogged)
                {
                    zoningErrorLogged = true;
                    Log.Warning("zoning snapping failed: " + e.Message);
                }
            }
        }

        // ------------------------------------------------------------------ fit, prediction, guides

        /// <summary>
        /// Smart detection: the closest point on a road pavement edge within maxDist. False when no
        /// edge is near, so nothing that is not there is fitted to.
        /// </summary>
        public static bool FitToRoadEdge(Vector3 p, float maxDist, out Vector3 fitted)
        {
            fitted = p;
            try
            {
                fitBuf.Clear();
                GatherRoadChains(p, maxDist, fitBuf);
                float best = maxDist * maxDist;
                bool found = false;
                for (int ci = 0; ci < fitBuf.Count; ci++)
                {
                    Vector3[] cp = fitBuf[ci].Pts;
                    for (int k = 0; k < cp.Length - 1; k++)
                    {
                        Vector2 pr = ProjectToSegment2D(p, cp[k], cp[k + 1]);
                        float dx = pr.x - p.x;
                        float dz = pr.y - p.z;
                        float d2 = dx * dx + dz * dz;
                        if (d2 < best)
                        {
                            best = d2;
                            fitted = new Vector3(pr.x, p.y, pr.y);
                            found = true;
                        }
                    }
                }
                return found;
            }
            catch (System.Exception e)
            {
                if (!roadErrorLogged)
                {
                    roadErrorLogged = true;
                    Log.Warning("network fit failed: " + e.Message);
                }
                return false;
            }
        }

        /// <summary>
        /// Direction (XZ, unit) of the closest oriented target (wall, road edge, fill side) around
        /// a point. Honours the snapping toggles. Used to predict how a rectangle is oriented.
        /// </summary>
        public static bool PredictDirection(Vector3 p, float radius, out Vector2 dir, out float distance)
        {
            dir = Vector2.zero;
            distance = 0f;
            BeginQuery(p, radius);
            if (SnapDecals)
                OfferRegions(null, -1, radius);
            if (SnapNetworks)
                OfferRoads(radius);
            if (SnapBuildings)
                OfferBuildings(radius);

            float best = float.MaxValue;
            bool have = false;
            for (int si = 0; si < segList.Count; si++)
            {
                Seg s = segList[si];
                if (s.Weak || s.D2 >= best)
                    continue;
                float ex = s.B.x - s.A.x;
                float ez = s.B.z - s.A.z;
                float el = Mathf.Sqrt(ex * ex + ez * ez);
                if (el < 1e-4f)
                    continue;
                best = s.D2;
                dir = new Vector2(ex / el, ez / el);
                have = true;
            }
            for (int pi = 0; pi < ptList.Count; pi++)
            {
                if (!ptList[pi].HasDir || ptList[pi].D2 >= best)
                    continue;
                best = ptList[pi].D2;
                dir = ptList[pi].Dir;
                have = true;
            }
            if (have)
                distance = Mathf.Sqrt(best);
            return have;
        }

        /// <summary>
        /// Collects fill vertices and building corners around a point; rectangles line their sides
        /// up with them.
        /// </summary>
        public static void CollectGuidePoints(Vector3 center, float radius, List<Vector3> output)
        {
            float r2 = radius * radius;
            if (SnapDecals)
            {
                List<FillRegion> regions = RegionManager.Regions;
                for (int ri = 0; ri < regions.Count; ri++)
                {
                    List<Vector3> pts = regions[ri].Points;
                    for (int i = 0; i < pts.Count; i++)
                    {
                        if (Sq2D(pts[i], center) <= r2)
                            output.Add(pts[i]);
                    }
                }
            }
            if (!SnapBuildings || !Singleton<BuildingManager>.exists)
                return;
            try
            {
                Building[] buildings = Singleton<BuildingManager>.instance.m_buildings.m_buffer;
                for (int i = 1; i < buildings.Length; i++)
                {
                    Building.Flags f = buildings[i].m_flags;
                    if ((f & Building.Flags.Created) == 0 || (f & Building.Flags.Deleted) != 0)
                        continue;
                    Vector3 p = buildings[i].m_position;
                    int bw = buildings[i].Width;
                    int bl = buildings[i].Length;
                    float reach = 4f * Mathf.Sqrt(bw * bw + bl * bl) + radius + 2f;
                    if (Sq2D(p, center) > reach * reach)
                        continue;
                    float ang = buildings[i].m_angle;
                    float ca = Mathf.Cos(ang);
                    float sa = Mathf.Sin(ang);
                    for (int sx = -1; sx <= 1; sx += 2)
                    {
                        for (int sz = -1; sz <= 1; sz += 2)
                        {
                            Vector3 c = Corner(p, bw * 4f, bl * 4f, ca, sa, sx, sz);
                            if (Sq2D(c, center) <= r2)
                                output.Add(c);
                        }
                    }
                }
            }
            catch (System.Exception e)
            {
                if (!buildingErrorLogged)
                {
                    buildingErrorLogged = true;
                    Log.Warning("building guides failed: " + e.Message);
                }
            }
        }

        /// <summary>Projection of a point onto the infinite line through a and b (XZ).</summary>
        public static Vector2 ProjectToLine(Vector3 p, Vector3 a, Vector3 b)
        {
            float bax = b.x - a.x;
            float baz = b.z - a.z;
            float denom = bax * bax + baz * baz;
            if (denom < 1e-6f)
                return new Vector2(a.x, a.z);
            float t = ((p.x - a.x) * bax + (p.z - a.z) * baz) / denom;
            return new Vector2(a.x + bax * t, a.z + baz * t);
        }

        /// <summary>Closest point of a segment to a point (XZ).</summary>
        private static Vector2 ProjectToSegment2D(Vector3 p, Vector3 a, Vector3 b)
        {
            float pax = p.x - a.x;
            float paz = p.z - a.z;
            float bax = b.x - a.x;
            float baz = b.z - a.z;
            float denom = bax * bax + baz * baz;
            float t = denom > 1e-6f ? (pax * bax + paz * baz) / denom : 0f;
            t = Mathf.Clamp01(t);
            return new Vector2(a.x + bax * t, a.z + baz * t);
        }

        /// <summary>Distance from a point to a segment (XZ).</summary>
        private static float DistanceToSegment2D(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector2 pr = ProjectToSegment2D(p, a, b);
            float dx = pr.x - p.x;
            float dz = pr.y - p.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        // ------------------------------------------------------------------ curves

        private static readonly List<Vector3[]> curveTargets = new List<Vector3[]>();

        /// <summary>
        /// Snaps the bend of a curved edge (end points a and b) to the radius of the nearest curve:
        /// a pavement corner, a curved road edge or a curved edge of another fill. The curve keeps
        /// its end points and takes the radius of the target; an end point that already lies close
        /// to the target circle moves onto it, so the curve follows the target exactly. Snapping
        /// needs the Snap curves toggle or Ctrl.
        /// </summary>
        public static bool SnapBend(Vector3 a, Vector3 b, Vector3 cursor, FillRegion ignoreRegion, out BendSnap result)
        {
            result = default(BendSnap);
            CurveGuide = null;
            if (!SnapCurves && !CtrlHeld())
                return false;

            float reach = Mathf.Max(WorldRadius(cursor) * 2f, 3f);
            Vector3 chordMid = (a + b) * 0.5f;
            curveTargets.Clear();
            if (SnapNetworks)
            {
                try
                {
                    chainBuf.Clear();
                        GatherRoadChains(cursor, reach + Mathf.Sqrt(Sq2D(a, b)), chainBuf);
                        for (int ci = 0; ci < chainBuf.Count; ci++)
                    {
                        if (chainBuf[ci].Curved)
                            curveTargets.Add(chainBuf[ci].Pts);
                    }
                }
                catch (System.Exception e)
                {
                        if (!roadErrorLogged)
                    {
                        roadErrorLogged = true;
                        Log.Warning("curve snapping failed: " + e.Message);
                    }
                }
            }
            if (SnapDecals)
            {
                List<FillRegion> regions = RegionManager.Regions;
                for (int ri = 0; ri < regions.Count; ri++)
                {
                    FillRegion region = regions[ri];
                    if (!region.IsValid || ReferenceEquals(region, ignoreRegion))
                        continue;
                    region.EnsureHandles();
                    for (int e = 0; e < region.Points.Count; e++)
                    {
                        if (!region.Handles[e].HasValue)
                            continue;
                        edgeBuf.Clear();
                        region.EdgeSamples(e, edgeBuf);
                        curveTargets.Add(edgeBuf.ToArray());
                    }
                }
            }

            // Nearest target and the sample of it that is closest to the cursor.
            Vector3[] best = null;
            int bestIndex = -1;
            float bestD2 = reach * reach;
            for (int ti = 0; ti < curveTargets.Count; ti++)
            {
                Vector3[] poly = curveTargets[ti];
                for (int k = 0; k < poly.Length - 1; k++)
                {
                    // The curve being shaped counts as near a target when its end points, its middle
                    // or the cursor are near it, not only the cursor.
                    for (int probe = 0; probe < 4; probe++)
                    {
                        Vector3 pp = probe == 0 ? cursor : (probe == 1 ? chordMid : (probe == 2 ? a : b));
                        Vector2 pr = ProjectToSegment2D(pp, poly[k], poly[k + 1]);
                        float dx = pr.x - pp.x;
                        float dz = pr.y - pp.z;
                        float d2 = dx * dx + dz * dz;
                        if (d2 < bestD2)
                        {
                            bestD2 = d2;
                            best = poly;
                            bestIndex = k;
                        }
                    }
                }
            }
            if (best == null)
                return false;

            // Circle through three samples around the nearest point.
            float total = 0f;
            for (int m = 0; m < best.Length - 1; m++)
                total += Mathf.Sqrt(Sq2D(best[m], best[m + 1]));
            float window = Mathf.Clamp(total * 0.25f, 3f, 10f);
            int i0 = bestIndex;
            float walked = 0f;
            while (i0 > 0 && walked < window)
            {
                walked += Mathf.Sqrt(Sq2D(best[i0], best[i0 - 1]));
                i0--;
            }
            int i1 = bestIndex + 1;
            walked = 0f;
            while (i1 < best.Length - 1 && walked < window)
            {
                walked += Mathf.Sqrt(Sq2D(best[i1], best[i1 + 1]));
                i1++;
            }
            if (i1 - i0 < 2)
                return false;

            Vector2 centre;
            float radius;
            if (!CircleThrough(best[i0], best[(i0 + i1) / 2], best[i1], out centre, out radius))
                return false;
            if (radius < 1f || radius > 500f)
                return false;

            CurveGuide = best;

            // End points close to the circle move onto it.
            float tolerance = Mathf.Clamp(radius * 0.06f, 0.5f, 2f);
            Vector3 pa = a;
            Vector3 pb = b;
            bool movedA = false;
            bool movedB = false;
            float da = Mathf.Sqrt((a.x - centre.x) * (a.x - centre.x) + (a.z - centre.y) * (a.z - centre.y));
            float db = Mathf.Sqrt((b.x - centre.x) * (b.x - centre.x) + (b.z - centre.y) * (b.z - centre.y));
            if (da > 1e-3f && Mathf.Abs(da - radius) <= tolerance)
            {
                pa = new Vector3(centre.x + (a.x - centre.x) / da * radius, a.y, centre.y + (a.z - centre.y) / da * radius);
                movedA = true;
            }
            if (db > 1e-3f && Mathf.Abs(db - radius) <= tolerance)
            {
                pb = new Vector3(centre.x + (b.x - centre.x) / db * radius, b.y, centre.y + (b.z - centre.y) / db * radius);
                movedB = true;
            }

            float vx = pb.x - pa.x;
            float vz = pb.z - pa.z;
            float chordLen = Mathf.Sqrt(vx * vx + vz * vz);
            if (chordLen < 0.5f || chordLen >= 2f * radius * 0.999f)
                return false;

            // The arc of that radius through both end points on the same side as the target circle.
            float mx = (pa.x + pb.x) * 0.5f;
            float mz = (pa.z + pb.z) * 0.5f;
            float nx = -vz / chordLen;
            float nz = vx / chordLen;
            float side = (centre.x - mx) * nx + (centre.y - mz) * nz;
            float sideSign = side >= 0f ? 1f : -1f;
            float h = Mathf.Sqrt(Mathf.Max(radius * radius - chordLen * chordLen * 0.25f, 0f));
            float bulge = radius - h;
            Vector3 mid = new Vector3(mx - nx * sideSign * bulge, (pa.y + pb.y) * 0.5f, mz - nz * sideSign * bulge);

            result.Snapped = true;
            result.A = pa;
            result.B = pb;
            result.Mid = mid;
            result.MovedA = movedA;
            result.MovedB = movedB;
            result.Radius = radius;
            return true;
        }

        /// <summary>Circle through three points in the XZ plane (centre as x, z).</summary>
        private static bool CircleThrough(Vector3 p, Vector3 q, Vector3 s, out Vector2 centre, out float radius)
        {
            centre = Vector2.zero;
            radius = 0f;
            float bx = q.x - p.x;
            float bz = q.z - p.z;
            float cx = s.x - p.x;
            float cz = s.z - p.z;
            float d = 2f * (bx * cz - bz * cx);
            if (Mathf.Abs(d) < 1e-4f)
                return false;
            float b2 = bx * bx + bz * bz;
            float c2 = cx * cx + cz * cz;
            float ux = (cz * b2 - bz * c2) / d;
            float uz = (bx * c2 - cx * b2) / d;
            radius = Mathf.Sqrt(ux * ux + uz * uz);
            centre = new Vector2(p.x + ux, p.z + uz);
            return true;
        }
    }
}
