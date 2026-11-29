using System.Collections.Generic;
using ColossalFramework;
using ColossalFramework.Math;
using UnityEngine;

namespace FreeFill.Data
{
    /// <summary>
    /// Decorations of a fill: props, trees or networks along its edge and spread over its inside.
    /// Like the Intersection Marking Tool does for its fillers they are not game objects: the
    /// placements are computed (again when the shape or the settings change) and the assets are
    /// rendered every frame.
    /// </summary>
    public static class Decorations
    {
        // Upper limits per decoration so a long edge or a large area with a tiny distance cannot flood the screen.
        private const int MaxObjects = 800;
        private const int MaxNetworkNodes = 300;

        private static bool limitLogged;
        private static bool renderErrorLogged;

        private struct Placement
        {
            public Vector3 Pos;
            public float Angle;
        }

        /// <summary>The computed placements of one decoration with the asset they render.</summary>
        public sealed class Placed
        {
            public DecorKind Kind;
            public PropInfo Prop;
            public TreeInfo Tree;
            public NetInfo Net;
            public Vector3[] Pos = new Vector3[0];
            public float[] Angle = new float[0];
        }

        // ---------------------------------------------------------------- rendering

        /// <summary>Renders the decorations of a fill, recomputing the placements when the fill changed.</summary>
        public static void Render(RenderManager.CameraInfo cameraInfo, FillRegion r)
        {
            List<DecorEntry> entries = r.Style.Decors;
            bool any = false;
            for (int i = 0; i < entries.Count; i++)
                any |= entries[i].HasAsset;
            if (!any || !r.IsValid)
            {
                r.DecorPlaced = null;
                return;
            }

            int sig = Signature(r);
            if ((r.DecorPlaced == null || r.DecorSig != sig) && Time.unscaledTime - r.DecorBuiltAt > 0.15f)
            {
                r.DecorBuiltAt = Time.unscaledTime;
                r.DecorSig = sig;
                try
                {
                    r.DecorPlaced = Build(r);
                }
                catch (System.Exception e)
                {
                    Log.Exception(e);
                    r.DecorPlaced = new Placed[0];
                }
            }

            Placed[] all = r.DecorPlaced;
            if (all == null)
                return;
            for (int k = 0; k < all.Length; k++)
            {
                try
                {
                    RenderOne(cameraInfo, all[k]);
                }
                catch (System.Exception e)
                {
                    // Decorations must never take the decal itself down with them.
                    if (!renderErrorLogged)
                    {
                        renderErrorLogged = true;
                        Log.Warning("rendering a decoration failed: " + e);
                    }
                }
            }
        }

        private static void RenderOne(RenderManager.CameraInfo cameraInfo, Placed d)
        {
            float maxDist = ModSettings.RenderDistance.value > 0 ? ModSettings.RenderDistance.value : 1e9f;
            float maxSqr = maxDist * maxDist;

            // Props and trees are only drawn as full meshes, within the LOD switch distance of the asset (and the mod
            // distance). The game's LOD batches belong to real objects: queueing virtual instances there made some props
            // throw every frame (their LOD textures are only set up for props that exist in the city) and made tree
            // LODs flicker and drop out.
            if (d.Kind == DecorKind.Prop && d.Prop != null)
            {
                float reach = Mathf.Min(maxDist, d.Prop.m_lodRenderDistance);
                float reachSqr = reach * reach;
                for (int i = 0; i < d.Pos.Length; i++)
                {
                    if ((d.Pos[i] - cameraInfo.m_position).sqrMagnitude > reachSqr)
                        continue;
                    var rnd = new Randomizer(i + 1);
                    Color color = d.Prop.GetColor(ref rnd);
                    PropInstance.RenderInstance(cameraInfo, d.Prop, default(InstanceID), d.Pos[i], 1f, d.Angle[i], color, RenderManager.DefaultColorLocation, true);
                }
            }
            else if (d.Kind == DecorKind.Tree && d.Tree != null)
            {
                float reach = Mathf.Min(maxDist, d.Tree.m_lodRenderDistance);
                float reachSqr = reach * reach;
                for (int i = 0; i < d.Pos.Length; i++)
                {
                    if ((d.Pos[i] - cameraInfo.m_position).sqrMagnitude > reachSqr)
                        continue;
                    TreeInstance.RenderInstance(cameraInfo, d.Tree, d.Pos[i], 1f, 1f, RenderManager.DefaultColorLocation, false);
                }
            }
            else if (d.Kind == DecorKind.Network && d.Net != null && d.Pos.Length >= 2)
            {
                RenderNetwork(cameraInfo, d);
            }
        }

        /// <summary>Draws the network pieces directly: NetTool has no public render helpers.</summary>
        private static void RenderNetwork(RenderManager.CameraInfo cameraInfo, Placed d)
        {
            NetInfo info = d.Net;
            NetManager nm = Singleton<NetManager>.instance;
            float halfWidth = Mathf.Max(info.m_halfWidth, 0.1f);
            int n = d.Pos.Length;
            if (n < 2)
                return;

            // Mitred ribbon: at every node the left and right corners are shared by the two segments that meet there
            // (the corners of the offset lines), so joints neither overlap nor leave gaps, also at the corners of the fill.
            var edgeNormal = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 e = d.Pos[(i + 1) % n] - d.Pos[i];
                e.y = 0f;
                edgeNormal[i] = e.sqrMagnitude > 1e-6f ? new Vector3(-e.z, 0f, e.x).normalized : Vector3.right;
            }
            var left = new Vector3[n];
            var right = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 n1 = edgeNormal[(i - 1 + n) % n];
                Vector3 n2 = edgeNormal[i];
                Vector3 miter = (n1 + n2) / Mathf.Max(1f + Vector3.Dot(n1, n2), 0.35f) * halfWidth;
                left[i] = d.Pos[i] - miter;
                right[i] = d.Pos[i] + miter;
            }

            for (int i = 0; i < n; i++)
            {
                int k = (i + 1) % n;
                Vector3 a = d.Pos[i];
                Vector3 b = d.Pos[k];
                Vector3 delta = b - a;
                float len = delta.magnitude;
                if (len < 0.01f)
                    continue;

                Vector3 mid = (a + b) * 0.5f;
                if (cameraInfo != null && !cameraInfo.CheckRenderDistance(mid, 200f))
                    continue;

                // Straight sides: the control points lie on the line between the corners.
                Vector3 la = left[i], lb = left[k], ra = right[i], rb = right[k];
                Vector3 thirdL = (lb - la) / 3f;
                Vector3 thirdR = (rb - ra) / 3f;
                Matrix4x4 leftMatrix = NetSegment.CalculateControlMatrix(la, la + thirdL, lb - thirdL, lb, ra, ra + thirdR, rb - thirdR, rb, mid, 0.05f);
                Matrix4x4 rightMatrix = NetSegment.CalculateControlMatrix(ra, ra + thirdR, rb - thirdR, rb, la, la + thirdL, lb - thirdL, lb, mid, 0.05f);
                Vector4 scale = new Vector4(1f / (2f * halfWidth), 1f / len, 1f, 1f);

                for (int j = 0; j < info.m_segments.Length; j++)
                {
                    NetInfo.Segment seg = info.m_segments[j];
                    if (seg.m_segmentMesh == null || seg.m_segmentMaterial == null)
                        continue;

                    // Parts that need segment flags (stop lines, crossings, bends, ...) are the perpendicular
                    // rectangles that appeared at every joint: only the plain parts are drawn.
                    bool turnAround;
                    if (!seg.CheckFlags(NetSegment.Flags.None, NetSegment.Flags2.None, out turnAround) || turnAround)
                        continue;

                    nm.m_materialBlock.Clear();
                    nm.m_materialBlock.SetMatrix(nm.ID_LeftMatrix, leftMatrix);
                    nm.m_materialBlock.SetMatrix(nm.ID_RightMatrix, rightMatrix);
                    nm.m_materialBlock.SetVector(nm.ID_MeshScale, scale);
                    nm.m_materialBlock.SetColor(nm.ID_Color, info.m_color);
                    nm.m_drawCallData.m_defaultCalls++;
                    Graphics.DrawMesh(seg.m_segmentMesh, mid, Quaternion.identity, seg.m_segmentMaterial, info.m_prefabDataLayer, null, 0, nm.m_materialBlock);
                }
            }
        }

        private static Placed[] Build(FillRegion r)
        {
            DecalStyle s = r.Style;
            Vector3[] outline = r.GetOutline();
            var result = new List<Placed>();
            if (outline.Length < 3)
                return result.ToArray();

            // Obstacles (roads, buildings) keep props and trees away when smart detection is on.
            List<Vector3[]> obstacles = null;
            if (s.SmartDetection && !s.Override)
            {
                obstacles = new List<Vector3[]>();
                Vector3 min = outline[0];
                Vector3 max = outline[0];
                for (int i = 1; i < outline.Length; i++)
                {
                    min = Vector3.Min(min, outline[i]);
                    max = Vector3.Max(max, outline[i]);
                }
                Obstacles.Collect(new Bounds((min + max) * 0.5f, max - min + new Vector3(30f, 0f, 30f)), obstacles, s.EdgeLevel);
            }

            for (int e = 0; e < s.Decors.Count; e++)
            {
                DecorEntry entry = s.Decors[e];
                if (!entry.HasAsset)
                    continue;
                var d = new Placed();
                d.Kind = entry.Kind;
                if (d.Kind == DecorKind.Prop)
                    d.Prop = PrefabCollection<PropInfo>.FindLoaded(entry.Name);
                else if (d.Kind == DecorKind.Tree)
                    d.Tree = PrefabCollection<TreeInfo>.FindLoaded(entry.Name);
                else
                    d.Net = PrefabCollection<NetInfo>.FindLoaded(entry.Name);
                if (d.Prop == null && d.Tree == null && d.Net == null)
                    continue;

                List<Placement> places = entry.Zone == DecorZone.Edge
                    ? (entry.Kind == DecorKind.Network ? PlaceNetwork(outline, entry) : PlaceOnEdge(outline, entry, obstacles))
                    : PlaceInside(outline, entry, obstacles);
                d.Pos = new Vector3[places.Count];
                d.Angle = new float[places.Count];
                for (int i = 0; i < places.Count; i++)
                {
                    d.Pos[i] = places[i].Pos;
                    d.Angle[i] = places[i].Angle;
                }
                result.Add(d);
            }
            return result.ToArray();
        }

        // ---------------------------------------------------------------- signature

        /// <summary>Hash of the shape of a fill and of its decoration settings.</summary>
        private static int Signature(FillRegion r)
        {
            unchecked
            {
                int h = 17;
                r.EnsureHandles();
                for (int i = 0; i < r.Points.Count; i++)
                {
                    h = h * 31 + Mathf.RoundToInt(r.Points[i].x * 20f);
                    h = h * 31 + Mathf.RoundToInt(r.Points[i].z * 20f);
                    if (r.Handles[i].HasValue)
                    {
                        h = h * 31 + Mathf.RoundToInt(r.Handles[i].Value.x * 20f);
                        h = h * 31 + Mathf.RoundToInt(r.Handles[i].Value.z * 20f);
                    }
                }
                DecalStyle s = r.Style;
                h = h * 31 + (s.SmartDetection && !s.Override ? 1 + (int)s.EdgeLevel : 0);
                for (int i = 0; i < s.Decors.Count; i++)
                {
                    DecorEntry d = s.Decors[i];
                    h = h * 31 + (int)d.Zone;
                    h = h * 31 + (int)d.Kind;
                    h = h * 31 + HashString(d.Name);
                    h = h * 31 + Mathf.RoundToInt(d.Spacing * 10f);
                    h = h * 31 + Mathf.RoundToInt(d.Offset * 10f);
                    h = h * 31 + Mathf.RoundToInt(d.Jitter * 100f);
                    h = h * 31 + Mathf.RoundToInt(d.Rotation * 10f);
                }
                return h;
            }
        }

        private static int HashString(string s)
        {
            unchecked
            {
                int h = 23;
                if (s != null)
                {
                    for (int i = 0; i < s.Length; i++)
                        h = h * 31 + s[i];
                }
                return h;
            }
        }

        // ---------------------------------------------------------------- placement

        /// <summary>Positions along the edge (angle follows the edge plus the rotation).</summary>
        private static List<Placement> PlaceOnEdge(Vector3[] outline, DecorEntry entry, List<Vector3[]> obstacles)
        {
            var result = new List<Placement>();
            int n = outline.Length;

            float area = 0f;
            for (int i = 0; i < n; i++)
            {
                Vector3 a = outline[i];
                Vector3 b = outline[(i + 1) % n];
                area += a.x * b.z - b.x * a.z;
            }
            float side = area > 0f ? 1f : -1f;

            float spacing = Mathf.Max(entry.Spacing, 1f);
            int cap = MaxObjects;
            float rot = entry.Rotation * Mathf.Deg2Rad;

            TerrainManager tm = Singleton<TerrainManager>.instance;
            bool ownedOnly = ModSettings.RespectOwnedTiles.value && Singleton<GameAreaManager>.exists;
            float next = 0f;
            for (int i = 0; i < n && result.Count < cap; i++)
            {
                Vector3 a = outline[i];
                Vector3 b = outline[(i + 1) % n];
                float dx = b.x - a.x;
                float dz = b.z - a.z;
                float len = Mathf.Sqrt(dx * dx + dz * dz);
                if (len < 1e-3f)
                    continue;
                float ux = dx / len;
                float uz = dz / len;
                float nx = uz * side;
                float nz = -ux * side;
                float angle = Mathf.Atan2(-ux, uz) + rot;

                while (next <= len && result.Count < cap)
                {
                    // Jitter: wander along the edge and a little across it (deterministic per object).
                    float along = (Hash01(result.Count, 0, 3) - 0.5f) * entry.Jitter * spacing;
                    float across = (Hash01(result.Count, 0, 4) - 0.5f) * entry.Jitter * spacing * 0.5f;
                    float px = a.x + ux * (next + along) + nx * (entry.Offset + across);
                    float pz = a.z + uz * (next + along) + nz * (entry.Offset + across);
                    var pos = new Vector3(px, 0f, pz);
                    pos.y = tm.SampleDetailHeight(pos);
                    next += spacing;
                    if (!Allowed(pos, obstacles, ownedOnly))
                        continue;
                    var p = new Placement();
                    p.Pos = pos;
                    p.Angle = angle;
                    result.Add(p);
                }
                next -= len;
            }
            LogLimit(result.Count >= cap, cap);
            return result;
        }

        /// <summary>
        /// Nodes of a network around the edge: sharp corners are nodes, the stretches between them are
        /// divided evenly, so the segments lie on the edge (curves are followed by short segments).
        /// </summary>
        private static List<Placement> PlaceNetwork(Vector3[] outline, DecorEntry entry)
        {
            var result = new List<Placement>();

            // Distinct points of the closed outline.
            var pts = new List<Vector2>();
            for (int i = 0; i < outline.Length; i++)
            {
                var p = new Vector2(outline[i].x, outline[i].z);
                if (pts.Count == 0 || (p - pts[pts.Count - 1]).sqrMagnitude > 0.01f)
                    pts.Add(p);
            }
            if (pts.Count > 1 && (pts[0] - pts[pts.Count - 1]).sqrMagnitude <= 0.01f)
                pts.RemoveAt(pts.Count - 1);
            int m = pts.Count;
            if (m < 3)
                return result;

            float area = 0f;
            for (int i = 0; i < m; i++)
            {
                Vector2 a = pts[i];
                Vector2 b = pts[(i + 1) % m];
                area += a.x * b.y - b.x * a.y;
            }
            float side = area > 0f ? 1f : -1f;

            float perimeter = 0f;
            var dirs = new Vector2[m];
            var lens = new float[m];
            for (int i = 0; i < m; i++)
            {
                Vector2 d = pts[(i + 1) % m] - pts[i];
                lens[i] = d.magnitude;
                dirs[i] = lens[i] > 1e-4f ? d / lens[i] : Vector2.zero;
                perimeter += lens[i];
            }
            float spacing = Mathf.Max(Mathf.Max(entry.Spacing, 6f), perimeter / MaxNetworkNodes);

            // Sharp corners start a new run.
            var sharp = new bool[m];
            int firstSharp = -1;
            for (int i = 0; i < m; i++)
            {
                Vector2 dIn = dirs[(i - 1 + m) % m];
                Vector2 dOut = dirs[i];
                sharp[i] = Vector2.Dot(dIn, dOut) < 0.9f;
                if (sharp[i] && firstSharp < 0)
                    firstSharp = i;
            }
            int startIndex = firstSharp < 0 ? 0 : firstSharp;
            if (firstSharp < 0)
                sharp[0] = true;

            var nodes = new List<Vector2>();
            int idx = startIndex;
            int visited = 0;
            while (visited < m)
            {
                // The run from vertex idx to the next sharp vertex.
                int runStart = idx;
                float runLen = 0f;
                int count = 0;
                do
                {
                    runLen += lens[idx];
                    idx = (idx + 1) % m;
                    count++;
                }
                while (!sharp[idx] && count < m);
                visited += count;

                Vector2 nIn = Perp(dirs[(runStart - 1 + m) % m], side);
                Vector2 nOut = Perp(dirs[runStart], side);
                Vector2 miter = (nIn + nOut) / Mathf.Max(1f + Vector2.Dot(nIn, nOut), 0.35f);
                nodes.Add(pts[runStart] + miter * entry.Offset);

                int segCount = Mathf.Max(1, Mathf.RoundToInt(runLen / spacing));
                int seg = runStart;
                float segStart = 0f;
                for (int j = 1; j < segCount; j++)
                {
                    float dist = runLen * j / segCount;
                    while (seg != idx && segStart + lens[seg] < dist)
                    {
                        segStart += lens[seg];
                        seg = (seg + 1) % m;
                    }
                    Vector2 pos = pts[seg] + dirs[seg] * (dist - segStart);
                    nodes.Add(pos + Perp(dirs[seg], side) * entry.Offset);
                }
            }

            // Heights: never below the ground between two nodes, slightly raised against flickering.
            TerrainManager tm = Singleton<TerrainManager>.instance;
            int n = nodes.Count;
            var h = new float[n];
            var hMid = new float[n];
            for (int i = 0; i < n; i++)
            {
                h[i] = tm.SampleDetailHeight(new Vector3(nodes[i].x, 0f, nodes[i].y));
                Vector2 mid = (nodes[i] + nodes[(i + 1) % n]) * 0.5f;
                hMid[i] = tm.SampleDetailHeight(new Vector3(mid.x, 0f, mid.y));
            }
            for (int i = 0; i < n; i++)
            {
                float y = Mathf.Max(h[i], Mathf.Max(hMid[i], hMid[(i - 1 + n) % n])) + 0.1f;
                var pl = new Placement();
                pl.Pos = new Vector3(nodes[i].x, y, nodes[i].y);
                result.Add(pl);
            }
            return result;
        }

        private static Vector2 Perp(Vector2 dir, float side)
        {
            return new Vector2(dir.y * side, -dir.x * side);
        }

        /// <summary>
        /// Quads covering the network decorations of a fill (centre line plus half the width on both sides):
        /// the decal is cut out there so it does not project onto the networks.
        /// </summary>
        public static void AddNetworkCuts(FillRegion r, List<Vector3[]> output)
        {
            List<DecorEntry> entries = r.Style.Decors;
            Vector3[] outline = null;
            for (int e = 0; e < entries.Count; e++)
            {
                DecorEntry entry = entries[e];
                if (entry.Zone != DecorZone.Edge || entry.Kind != DecorKind.Network || !entry.HasAsset)
                    continue;
                NetInfo info = PrefabCollection<NetInfo>.FindLoaded(entry.Name);
                if (info == null)
                    continue;
                if (outline == null)
                    outline = r.GetOutline();
                if (outline.Length < 3)
                    return;
                List<Placement> nodes = PlaceNetwork(outline, entry);
                float hw = info.m_halfWidth;
                for (int i = 0; i < nodes.Count; i++)
                {
                    Vector3 a = nodes[i].Pos;
                    Vector3 b = nodes[(i + 1) % nodes.Count].Pos;
                    float dx = b.x - a.x;
                    float dz = b.z - a.z;
                    float len = Mathf.Sqrt(dx * dx + dz * dz);
                    if (len < 0.1f)
                        continue;
                    var n = new Vector3(dz / len * hw, 0f, -dx / len * hw);
                    output.Add(new[] { a + n, b + n, b - n, a - n });
                }
            }
        }

        /// <summary>Positions on a jittered grid inside the fill (networks are not placed inside).</summary>
        private static List<Placement> PlaceInside(Vector3[] outline, DecorEntry entry, List<Vector3[]> obstacles)
        {
            var result = new List<Placement>();
            if (entry.Kind == DecorKind.Network)
                return result;

            Vector3 min = outline[0];
            Vector3 max = outline[0];
            for (int i = 1; i < outline.Length; i++)
            {
                min = Vector3.Min(min, outline[i]);
                max = Vector3.Max(max, outline[i]);
            }
            float spacing = Mathf.Max(entry.Spacing, 1f);

            // Keep the grid even when the area is too large for the limit: widen it instead of cutting it off.
            float areaBox = Mathf.Max((max.x - min.x) * (max.z - min.z), 1f);
            spacing = Mathf.Max(spacing, Mathf.Sqrt(areaBox / MaxObjects));

            TerrainManager tm = Singleton<TerrainManager>.instance;
            bool ownedOnly = ModSettings.RespectOwnedTiles.value && Singleton<GameAreaManager>.exists;
            float angle = entry.Rotation * Mathf.Deg2Rad;
            int cols = Mathf.CeilToInt((max.x - min.x) / spacing);
            int rows = Mathf.CeilToInt((max.z - min.z) / spacing);
            for (int ix = 0; ix < cols && result.Count < MaxObjects; ix++)
            {
                for (int iz = 0; iz < rows && result.Count < MaxObjects; iz++)
                {
                    float jx = (Hash01(ix, iz, 1) - 0.5f) * entry.Jitter * spacing;
                    float jz = (Hash01(ix, iz, 2) - 0.5f) * entry.Jitter * spacing;
                    float px = min.x + (ix + 0.5f) * spacing + jx;
                    float pz = min.z + (iz + 0.5f) * spacing + jz;
                    if (!InsidePolygon(outline, px, pz))
                        continue;
                    var pos = new Vector3(px, 0f, pz);
                    pos.y = tm.SampleDetailHeight(pos);
                    if (!Allowed(pos, obstacles, ownedOnly))
                        continue;
                    var p = new Placement();
                    p.Pos = pos;
                    p.Angle = angle;
                    result.Add(p);
                }
            }
            return result;
        }

        private static bool Allowed(Vector3 pos, List<Vector3[]> obstacles, bool ownedOnly)
        {
            if (obstacles != null && InsideAny(obstacles, pos.x, pos.z))
                return false;
            if (ownedOnly && Singleton<GameAreaManager>.instance.PointOutOfArea(pos))
                return false;
            return true;
        }

        private static void LogLimit(bool reached, int cap)
        {
            if (reached && !limitLogged)
            {
                limitLogged = true;
                Log.Warning("border decoration limit reached (" + cap + " objects per decoration); raise the distance for longer edges.");
            }
        }

        /// <summary>Deterministic pseudo random number 0..1 for a grid cell.</summary>
        private static float Hash01(int x, int z, int salt)
        {
            unchecked
            {
                uint h = (uint)(x * 73856093) ^ (uint)(z * 19349663) ^ (uint)(salt * 83492791);
                h ^= h >> 13;
                h *= 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / (float)0x1000000;
            }
        }

        private static bool InsideAny(List<Vector3[]> polys, float x, float z)
        {
            for (int i = 0; i < polys.Count; i++)
            {
                if (InsideConvex(polys[i], x, z))
                    return true;
            }
            return false;
        }

        /// <summary>Point-in-convex-polygon test (either winding).</summary>
        private static bool InsideConvex(Vector3[] poly, float x, float z)
        {
            float sign = 0f;
            for (int i = 0; i < poly.Length; i++)
            {
                Vector3 a = poly[i];
                Vector3 b = poly[(i + 1) % poly.Length];
                float cross = (b.x - a.x) * (z - a.z) - (b.z - a.z) * (x - a.x);
                if (Mathf.Abs(cross) < 1e-5f)
                    continue;
                float c = cross > 0f ? 1f : -1f;
                if (sign == 0f)
                    sign = c;
                else if (c != sign)
                    return false;
            }
            return true;
        }

        /// <summary>Even-odd point-in-polygon test in the XZ plane.</summary>
        private static bool InsidePolygon(Vector3[] poly, float x, float z)
        {
            bool inside = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                if ((poly[i].z > z) != (poly[j].z > z) &&
                    x < (poly[j].x - poly[i].x) * (z - poly[i].z) / (poly[j].z - poly[i].z) + poly[i].x)
                    inside = !inside;
            }
            return inside;
        }
    }
}
