using System.Collections.Generic;
using ColossalFramework;
using ColossalFramework.Math;
using UnityEngine;

namespace FreeFill.Data
{
    /// <summary>
    /// Border decorations: props, trees or networks along the edge of a fill. Like the Intersection
    /// Marking Tool does for its fillers they are not game objects: the placements are computed
    /// (again when the shape or the settings change) and the assets are rendered every frame.
    /// </summary>
    public static class Decorations
    {
        // Upper limits per fill so a long edge with a tiny distance cannot flood the screen.
        private const int MaxObjects = 800;
        private const int MaxNetworkNodes = 300;

        private static bool limitLogged;

        private struct Placement
        {
            public Vector3 Pos;
            public float Angle;
        }

        /// <summary>The computed placements of one fill with the assets they render.</summary>
        public sealed class Placed
        {
            public int Sig;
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
            DecalStyle s = r.Style;
            if (s.DecorKind == DecorKind.None || string.IsNullOrEmpty(s.DecorName) || !r.IsValid)
            {
                r.DecorPlaced = null;
                return;
            }

            int sig = Signature(r);
            if ((r.DecorPlaced == null || r.DecorPlaced.Sig != sig) && Time.unscaledTime - r.DecorBuiltAt > 0.15f)
            {
                r.DecorBuiltAt = Time.unscaledTime;
                try
                {
                    r.DecorPlaced = Build(r, sig);
                }
                catch (System.Exception e)
                {
                    Log.Exception(e);
                    r.DecorPlaced = new Placed();
                    r.DecorPlaced.Sig = sig;
                }
            }

            Placed d = r.DecorPlaced;
            if (d == null)
                return;

            if (d.Kind == DecorKind.Prop && d.Prop != null)
            {
                for (int i = 0; i < d.Pos.Length; i++)
                {
                    if (!cameraInfo.CheckRenderDistance(d.Pos[i], d.Prop.m_maxRenderDistance))
                        continue;
                    var rnd = new Randomizer(i + 1);
                    Color color = d.Prop.GetColor(ref rnd);
                    PropInstance.RenderInstance(cameraInfo, d.Prop, default(InstanceID), d.Pos[i], 1f, d.Angle[i], color, RenderManager.DefaultColorLocation, true);
                }
            }
            else if (d.Kind == DecorKind.Tree && d.Tree != null)
            {
                for (int i = 0; i < d.Pos.Length; i++)
                    TreeInstance.RenderInstance(cameraInfo, d.Tree, d.Pos[i], 1f, 1f, RenderManager.DefaultColorLocation, false);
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

            for (int i = 0; i < n; i++)
            {
                Vector3 a = d.Pos[i];
                Vector3 b = d.Pos[(i + 1) % n];
                Vector3 delta = b - a;
                float len = delta.magnitude;
                if (len < 0.01f)
                    continue;

                Vector3 mid = (a + b) * 0.5f;
                if (cameraInfo != null && !cameraInfo.CheckRenderDistance(mid, 200f))
                    continue;

                Vector3 dir = delta / len;
                Vector3 normal = new Vector3(-dir.z, 0f, dir.x).normalized;
                if (normal.sqrMagnitude < 0.5f)
                    normal = Vector3.right;

                Vector3 third = dir * (len / 3f);
                Vector3 la = a - normal * halfWidth;
                Vector3 lb = b - normal * halfWidth;
                Vector3 ra = a + normal * halfWidth;
                Vector3 rb = b + normal * halfWidth;
                Matrix4x4 left = NetSegment.CalculateControlMatrix(la, la + third, lb - third, lb, ra, ra + third, rb - third, rb, mid, 0.05f);
                Matrix4x4 right = NetSegment.CalculateControlMatrix(ra, ra + third, rb - third, rb, la, la + third, lb - third, lb, mid, 0.05f);
                Vector4 scale = new Vector4(1f / (2f * halfWidth), 1f / len, 1f, 1f);

                for (int j = 0; j < info.m_segments.Length; j++)
                {
                    NetInfo.Segment seg = info.m_segments[j];
                    if (seg.m_segmentMesh == null || seg.m_segmentMaterial == null)
                        continue;

                    nm.m_materialBlock.Clear();
                    nm.m_materialBlock.SetMatrix(nm.ID_LeftMatrix, left);
                    nm.m_materialBlock.SetMatrix(nm.ID_RightMatrix, right);
                    nm.m_materialBlock.SetVector(nm.ID_MeshScale, scale);
                    nm.m_materialBlock.SetColor(nm.ID_Color, info.m_color);
                    nm.m_drawCallData.m_defaultCalls++;
                    Graphics.DrawMesh(seg.m_segmentMesh, mid, Quaternion.identity, seg.m_segmentMaterial, info.m_prefabDataLayer, null, 0, nm.m_materialBlock);
                }
            }
        }

        private static Placed Build(FillRegion r, int sig)
        {
            DecalStyle s = r.Style;
            var d = new Placed();
            d.Sig = sig;
            d.Kind = s.DecorKind;
            if (d.Kind == DecorKind.Prop)
                d.Prop = PrefabCollection<PropInfo>.FindLoaded(s.DecorName);
            else if (d.Kind == DecorKind.Tree)
                d.Tree = PrefabCollection<TreeInfo>.FindLoaded(s.DecorName);
            else if (d.Kind == DecorKind.Network)
                d.Net = PrefabCollection<NetInfo>.FindLoaded(s.DecorName);
            if (d.Prop == null && d.Tree == null && d.Net == null)
                return d;

            List<Placement> places = ComputePlacements(r, s);
            d.Pos = new Vector3[places.Count];
            d.Angle = new float[places.Count];
            for (int i = 0; i < places.Count; i++)
            {
                d.Pos[i] = places[i].Pos;
                d.Angle[i] = places[i].Angle;
            }
            return d;
        }

        // ---------------------------------------------------------------- signature

        /// <summary>Hash of the shape and of the decoration settings of a fill.</summary>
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
                h = h * 31 + (int)s.DecorKind;
                h = h * 31 + HashString(s.DecorName);
                h = h * 31 + Mathf.RoundToInt(s.DecorSpacing * 10f);
                h = h * 31 + Mathf.RoundToInt(s.DecorOffset * 10f);
                h = h * 31 + Mathf.RoundToInt(s.DecorRotation * 10f);
                h = h * 31 + (s.SmartDetection && !s.Override ? 1 + (int)s.EdgeLevel : 0);
                return h == 0 ? 1 : h;
            }
        }

        /// <summary>Stable string hash (the built-in one may differ between runs).</summary>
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

        /// <summary>Positions (and prop angles) along the edge of the fill.</summary>
        private static List<Placement> ComputePlacements(FillRegion r, DecalStyle s)
        {
            var result = new List<Placement>();
            Vector3[] outline = r.GetOutline();
            int n = outline.Length;
            if (n < 3)
                return result;

            float area = 0f;
            for (int i = 0; i < n; i++)
            {
                Vector3 a = outline[i];
                Vector3 b = outline[(i + 1) % n];
                area += a.x * b.z - b.x * a.z;
            }
            float side = area > 0f ? 1f : -1f;

            float spacing = Mathf.Max(s.DecorSpacing, s.DecorKind == DecorKind.Network ? 6f : 1f);
            int cap = s.DecorKind == DecorKind.Network ? MaxNetworkNodes : MaxObjects;
            float rot = s.DecorRotation * Mathf.Deg2Rad;

            // Obstacles (roads, buildings) keep props and trees away when smart detection is on.
            List<Vector3[]> obstacles = null;
            if (s.SmartDetection && !s.Override && s.DecorKind != DecorKind.Network)
            {
                obstacles = new List<Vector3[]>();
                Vector3 min = outline[0];
                Vector3 max = outline[0];
                for (int i = 1; i < n; i++)
                {
                    min = Vector3.Min(min, outline[i]);
                    max = Vector3.Max(max, outline[i]);
                }
                Obstacles.Collect(new Bounds((min + max) * 0.5f, max - min + new Vector3(2f * Mathf.Abs(s.DecorOffset) + 6f, 0f, 2f * Mathf.Abs(s.DecorOffset) + 6f)), obstacles, s.EdgeLevel);
            }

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
                    float px = a.x + ux * next + nx * s.DecorOffset;
                    float pz = a.z + uz * next + nz * s.DecorOffset;
                    var pos = new Vector3(px, 0f, pz);
                    pos.y = tm.SampleDetailHeight(pos);
                    next += spacing;

                    if (obstacles != null && InsideAny(obstacles, px, pz))
                        continue;
                    if (ownedOnly && Singleton<GameAreaManager>.instance.PointOutOfArea(pos))
                        continue;
                    var p = new Placement();
                    p.Pos = pos;
                    p.Angle = angle;
                    result.Add(p);
                }
                next -= len;
            }

            if (result.Count >= cap && !limitLogged)
            {
                limitLogged = true;
                Log.Warning("border decoration limit reached (" + cap + " objects per fill); raise the distance for longer edges.");
            }
            return result;
        }

        internal static bool InsideAnyPublic(List<Vector3[]> polys, float x, float z)
        {
            return InsideAny(polys, x, z);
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
        internal static bool InsideConvex(Vector3[] poly, float x, float z)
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
    }
}
