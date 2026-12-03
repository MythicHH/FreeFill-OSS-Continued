using System.Collections.Generic;
using ColossalFramework;
using ColossalFramework.Math;
using FreeFill.Render;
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
            public NetPiece[] Pieces;
            public Vector4 NetScale;
            public Vector3[] Pos = new Vector3[0];
            public float[] Angle = new float[0];
        }

        /// <summary>One drawn piece of a network: a mesh of the network stretched along a straight segment of the edge.</summary>
        public struct NetPiece
        {
            public NetInfo.Segment Segment;
            public Vector3 Position;
            public Matrix4x4 Left;
            public Matrix4x4 Right;
            public Color Color;
            public Texture SurfaceTexA;
            public Texture SurfaceTexB;
            public Texture HeightMap;
            public Vector4 HeightMapping;
            public Vector4 SurfaceMapping;
        }

        // Within this distance the meshes are drawn one by one, beyond it as combined LOD batches (as the Intersection Marking Tool does).
        private const float NetworkNearDistance = 500f;

        /// <summary>The networks that can decorate an edge: decoration walls and fences, as in the Intersection Marking Tool (no roads).</summary>
        public static bool IsValidNetwork(NetInfo info)
        {
            return info != null && info.m_segments != null && info.m_segments.Length != 0 && info.m_netAI is DecorationWallAI;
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
                r.DecorPlaced = Build(r);
            }

            Placed[] all = r.DecorPlaced;
            if (all == null)
                return;
            for (int k = 0; k < all.Length; k++)
                RenderOne(cameraInfo, all[k]);
        }

        /// <summary>The render distance of the mod settings, squared (0 = unlimited).</summary>
        private static float RenderDistanceSqr()
        {
            float d = ModSettings.RenderDistance.value > 0 ? ModSettings.RenderDistance.value : 1e9f;
            return d * d;
        }

        private static void RenderOne(RenderManager.CameraInfo cameraInfo, Placed d)
        {
            float maxDist = Mathf.Sqrt(RenderDistanceSqr());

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
            else if (d.Kind == DecorKind.Network && d.Pieces != null)
            {
                RenderNetwork(cameraInfo, d);
            }
        }

        /// <summary>Draws the network pieces directly: NetTool has no public render helpers.</summary>
        /// <summary>
        /// Draws the pieces of a network the way the Intersection Marking Tool does: every mesh of the network that
        /// needs no segment flags is drawn within the near distance with its left and right control matrices (and the
        /// terrain surface or height map it asks for), farther away through the network's combined LOD batches.
        /// </summary>
        private static void RenderNetwork(RenderManager.CameraInfo cameraInfo, Placed d)
        {
            NetManager nm = Singleton<NetManager>.instance;
            float nearSqr = NetworkNearDistance * NetworkNearDistance;
            float farSqr = RenderDistanceSqr();

            for (int i = 0; i < d.Pieces.Length; i++)
            {
                NetPiece piece = d.Pieces[i];
                float distSqr = (piece.Position - cameraInfo.m_position).sqrMagnitude;
                if (distSqr > farSqr)
                    continue;

                if (distSqr <= nearSqr)
                {
                    nm.m_materialBlock.Clear();
                    nm.m_materialBlock.SetMatrix(nm.ID_LeftMatrix, piece.Left);
                    nm.m_materialBlock.SetMatrix(nm.ID_RightMatrix, piece.Right);
                    nm.m_materialBlock.SetVector(nm.ID_MeshScale, d.NetScale);
                    nm.m_materialBlock.SetColor(nm.ID_Color, piece.Color);
                    if (piece.Segment.m_requireSurfaceMaps)
                    {
                        if (piece.SurfaceTexA != null)
                            nm.m_materialBlock.SetTexture(nm.ID_SurfaceTexA, piece.SurfaceTexA);
                        if (piece.SurfaceTexB != null)
                            nm.m_materialBlock.SetTexture(nm.ID_SurfaceTexB, piece.SurfaceTexB);
                        nm.m_materialBlock.SetVector(nm.ID_SurfaceMapping, piece.SurfaceMapping);
                    }
                    else if (piece.Segment.m_requireHeightMap)
                    {
                        if (piece.HeightMap != null)
                            nm.m_materialBlock.SetTexture(nm.ID_HeightMap, piece.HeightMap);
                        nm.m_materialBlock.SetVector(nm.ID_HeightMapping, piece.HeightMapping);
                        nm.m_materialBlock.SetVector(nm.ID_SurfaceMapping, piece.SurfaceMapping);
                    }

                    nm.m_drawCallData.m_defaultCalls++;
                    Graphics.DrawMesh(piece.Segment.m_segmentMesh, piece.Position, Quaternion.identity, piece.Segment.m_segmentMaterial, DecalRenderer.RoadLayer, null, 0, nm.m_materialBlock);
                }
                else
                {
                    NetInfo.LodValue lod = piece.Segment.m_combinedLod;
                    if (lod == null)
                        continue;

                    // A batch holds one set of surface or height maps: send it when the maps change.
                    if (piece.Segment.m_requireSurfaceMaps && piece.SurfaceTexA != lod.m_surfaceTexA)
                    {
                        if (piece.SurfaceTexA == null || piece.SurfaceTexB == null)
                            continue;
                        if (lod.m_lodCount != 0)
                            NetSegment.RenderLod(cameraInfo, lod);
                        lod.m_surfaceTexA = piece.SurfaceTexA;
                        lod.m_surfaceTexB = piece.SurfaceTexB;
                        lod.m_surfaceMapping = piece.SurfaceMapping;
                    }
                    else if (piece.Segment.m_requireHeightMap && piece.HeightMap != lod.m_heightMap)
                    {
                        if (piece.HeightMap == null)
                            continue;
                        if (lod.m_lodCount != 0)
                            NetSegment.RenderLod(cameraInfo, lod);
                        lod.m_heightMap = piece.HeightMap;
                        lod.m_heightMapping = piece.HeightMapping;
                        lod.m_surfaceMapping = piece.SurfaceMapping;
                    }

                    lod.m_leftMatrices[lod.m_lodCount] = piece.Left;
                    lod.m_rightMatrices[lod.m_lodCount] = piece.Right;
                    lod.m_meshScales[lod.m_lodCount] = d.NetScale;
                    lod.m_meshLocations[lod.m_lodCount] = piece.Position;
                    lod.m_lodMin = Vector3.Min(lod.m_lodMin, piece.Position);
                    lod.m_lodMax = Vector3.Max(lod.m_lodMax, piece.Position);
                    if (++lod.m_lodCount == lod.m_leftMatrices.Length)
                        NetSegment.RenderLod(cameraInfo, lod);
                }
            }
        }

        /// <summary>
        /// The pieces of a network around a closed list of nodes. The sides of the network are offset from the line by half
        /// its width, with the corner points shared by the two pieces that meet at a node (mitred), so pieces neither
        /// overlap nor leave gaps at the corners of a fill. The mesh is stretched over each piece (its scale is set from
        /// the length of the mesh, not of the piece).
        /// </summary>
        private static NetPiece[] BuildPieces(NetInfo info, List<Placement> nodes)
        {
            var pieces = new List<NetPiece>();
            int n = nodes.Count;
            if (n < 2)
                return pieces.ToArray();

            float halfWidth = info.m_halfWidth;
            var normal = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 e = nodes[(i + 1) % n].Pos - nodes[i].Pos;
                e.y = 0f;
                // The travel direction turned clockwise, as the Intersection Marking Tool does.
                normal[i] = e.sqrMagnitude > 1e-6f ? new Vector3(e.z, 0f, -e.x).normalized : Vector3.right;
            }
            var left = new Vector3[n];
            var right = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 n1 = normal[(i - 1 + n) % n];
                Vector3 n2 = normal[i];
                Vector3 miter = (n1 + n2) / Mathf.Max(1f + Vector3.Dot(n1, n2), 0.35f) * halfWidth;
                left[i] = nodes[i].Pos - miter;
                right[i] = nodes[i].Pos + miter;
            }

            TerrainManager tm = Singleton<TerrainManager>.instance;
            for (int i = 0; i < n; i++)
            {
                int k = (i + 1) % n;
                Vector3 a = nodes[i].Pos;
                Vector3 b = nodes[k].Pos;
                if ((b - a).sqrMagnitude < 1e-4f)
                    continue;

                Vector3 position = (a + b) * 0.5f;
                Vector3 la = left[i], lb = left[k], ra = right[i], rb = right[k];
                Vector3 thirdL = (lb - la) / 3f;
                Vector3 thirdR = (rb - ra) / 3f;
                Matrix4x4 leftMatrix = NetSegment.CalculateControlMatrix(la, la + thirdL, lb - thirdL, lb, ra, ra + thirdR, rb - thirdR, rb, position, 0.05f);
                Matrix4x4 rightMatrix = NetSegment.CalculateControlMatrix(ra, ra + thirdR, rb - thirdR, rb, la, la + thirdL, lb - thirdL, lb, position, 0.05f);

                for (int j = 0; j < info.m_segments.Length; j++)
                {
                    NetInfo.Segment segment = info.m_segments[j];
                    if (!segment.CheckFlags(NetSegment.Flags.None, NetSegment.Flags2.None, out _))
                        continue;

                    var piece = new NetPiece();
                    piece.Segment = segment;
                    piece.Position = position;
                    piece.Left = leftMatrix;
                    piece.Right = rightMatrix;
                    piece.Color = info.m_color;
                    if (segment.m_requireSurfaceMaps)
                        tm.GetSurfaceMapping(position, out piece.SurfaceTexA, out piece.SurfaceTexB, out piece.SurfaceMapping);
                    else if (segment.m_requireHeightMap)
                        tm.GetHeightMapping(position, out piece.HeightMap, out piece.HeightMapping, out piece.SurfaceMapping);
                    pieces.Add(piece);
                }
            }
            return pieces.ToArray();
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
                Obstacles.Collect(new Bounds((min + max) * 0.5f, max - min + new Vector3(30f, 0f, 30f)), obstacles);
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
                if (d.Prop == null && d.Tree == null && !IsValidNetwork(d.Net))
                    continue;

                List<Placement> places = entry.Zone == DecorZone.Edge
                    ? (entry.Kind == DecorKind.Network ? PlaceNetwork(outline, entry) : PlaceOnEdge(outline, entry, obstacles))
                    : PlaceInside(outline, entry, obstacles);
                if (entry.Invert)
                    places.Reverse();
                if (d.Net != null)
                {
                    d.Pieces = BuildPieces(d.Net, places);
                    d.NetScale = new Vector4(1f / (d.Net.m_halfWidth * 2f), 1f / d.Net.m_segmentLength, 1f, 1f);
                }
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
                h = h * 31 + (s.SmartDetection && !s.Override ? 1 : 0);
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
                    h = h * 31 + (d.Invert ? 1 : 0);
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
                    if (!Allowed(pos, obstacles))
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

            // Heights: never below the ground between two nodes.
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
                float y = Mathf.Max(h[i], Mathf.Max(hMid[i], hMid[(i - 1 + n) % n]));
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
                if (!IsValidNetwork(info))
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
                    if (!Allowed(pos, obstacles))
                        continue;
                    var p = new Placement();
                    p.Pos = pos;
                    p.Angle = angle;
                    result.Add(p);
                }
            }
            return result;
        }

        private static bool Allowed(Vector3 pos, List<Vector3[]> obstacles)
        {
            if (obstacles != null && InsideAny(obstacles, pos.x, pos.z))
                return false;
            if (!OwnedAreas.IsAllowed(pos))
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
