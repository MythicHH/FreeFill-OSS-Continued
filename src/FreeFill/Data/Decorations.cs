using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using ColossalFramework;
using ColossalFramework.Math;
using UnityEngine;

namespace FreeFill.Data
{
    /// <summary>The game objects that decorate the edge of one fill (kept so they can be replaced or removed).</summary>
    public sealed class DecorState
    {
        public DecorKind Kind;
        public string Name;
        public int Sig;
        public bool Generated;
        public readonly List<ushort> Props = new List<ushort>();
        public readonly List<uint> Trees = new List<uint>();
        public readonly List<ushort> Nodes = new List<ushort>();
        public readonly List<ushort> Segments = new List<ushort>();

        public bool HasObjects
        {
            get { return Props.Count + Trees.Count + Nodes.Count + Segments.Count > 0; }
        }
    }

    /// <summary>
    /// Places props, trees or networks along the edge of a fill. The objects are real game objects
    /// (so they stay in the city if the mod is removed); they are replaced when the shape or the
    /// settings of the fill have been left alone for a moment, and removed with the fill.
    /// </summary>
    public static class Decorations
    {
        // Upper limits per fill so a long edge with a tiny distance cannot flood the city.
        private const int MaxObjects = 800;
        private const int MaxNetworkNodes = 300;

        // The edge must be left alone this long (seconds) before the objects are replaced.
        private const float Settle = 0.7f;

        private static bool limitLogged;

        private struct Placement
        {
            public Vector3 Pos;
            public float Angle;
        }

        // ---------------------------------------------------------------- update loop

        /// <summary>Called every frame: replaces the objects of fills whose shape or decoration changed.</summary>
        public static void Update()
        {
            for (int i = 0; i < RegionManager.Regions.Count; i++)
            {
                FillRegion r = RegionManager.Regions[i];
                if (r.DecorBusy)
                    continue;

                DecalStyle s = r.Style;
                bool want = r.IsValid && s.DecorKind != DecorKind.None && !string.IsNullOrEmpty(s.DecorName);
                if (!want)
                {
                    if (r.Decor.Generated)
                        Remove(r);
                    continue;
                }

                if (Time.unscaledTime < r.DecorCheckAt)
                    continue;
                r.DecorCheckAt = Time.unscaledTime + 0.25f;

                int sig = Signature(r);
                if (r.Decor.Generated && sig == r.Decor.Sig)
                {
                    r.DecorWantedSig = sig;
                    continue;
                }
                if (sig != r.DecorWantedSig)
                {
                    r.DecorWantedSig = sig;
                    r.DecorWantedTime = Time.unscaledTime;
                    continue;
                }
                if (Time.unscaledTime - r.DecorWantedTime < Settle || Input.GetMouseButton(0))
                    continue;

                Regenerate(r, sig);
            }
        }

        /// <summary>Removes the objects of a fill that is deleted (or whose decoration was cleared).</summary>
        public static void Remove(FillRegion region)
        {
            if (region == null || !(region.DecorBusy || region.Decor.Generated || region.Decor.HasObjects))
                return;
            region.DecorBusy = true;
            Enqueue(() =>
            {
                try
                {
                    // Read when it runs: a replacement queued earlier has stored its objects by then.
                    DecorState current = region.Decor;
                    region.Decor = new DecorState();
                    ReleaseObjects(current);
                }
                catch (Exception e)
                {
                    Log.Exception(e);
                }
                finally
                {
                    region.DecorBusy = false;
                }
            });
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
                h = h * 31 + (s.SmartDetection && !s.Override ? 1 : 0);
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

        private static void Regenerate(FillRegion r, int sig)
        {
            DecalStyle s = r.Style;
            DecorKind kind = s.DecorKind;
            string name = s.DecorName;
            List<Placement> places = ComputePlacements(r, s);

            DecorState old = r.Decor;
            r.DecorBusy = true;
            Enqueue(() =>
            {
                try
                {
                    ReleaseObjects(old);
                    var state = new DecorState();
                    state.Kind = kind;
                    state.Name = name;
                    state.Sig = sig;
                    CreateObjects(state, places);
                    state.Generated = true;
                    r.Decor = state;
                }
                catch (Exception e)
                {
                    Log.Exception(e);
                    r.Decor = new DecorState();
                }
                finally
                {
                    r.DecorBusy = false;
                }
            });
        }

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
                Obstacles.Collect(new Bounds((min + max) * 0.5f, max - min + new Vector3(2f * Mathf.Abs(s.DecorOffset) + 6f, 0f, 2f * Mathf.Abs(s.DecorOffset) + 6f)), obstacles);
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

        // ---------------------------------------------------------------- simulation thread

        private static void Enqueue(Action action)
        {
            if (Singleton<SimulationManager>.exists)
                Singleton<SimulationManager>.instance.AddAction(action);
            else
                action();
        }

        private static void CreateObjects(DecorState state, List<Placement> places)
        {
            SimulationManager sm = Singleton<SimulationManager>.instance;
            Randomizer rnd = sm.m_randomizer;

            if (state.Kind == DecorKind.Prop)
            {
                PropInfo info = PrefabCollection<PropInfo>.FindLoaded(state.Name);
                if (info == null)
                    return;
                PropManager pm = Singleton<PropManager>.instance;
                for (int i = 0; i < places.Count; i++)
                {
                    ushort id;
                    if (pm.CreateProp(out id, ref rnd, info, places[i].Pos, places[i].Angle, true))
                        state.Props.Add(id);
                }
            }
            else if (state.Kind == DecorKind.Tree)
            {
                TreeInfo info = PrefabCollection<TreeInfo>.FindLoaded(state.Name);
                if (info == null)
                    return;
                TreeManager tm = Singleton<TreeManager>.instance;
                for (int i = 0; i < places.Count; i++)
                {
                    uint id;
                    if (tm.CreateTree(out id, ref rnd, info, places[i].Pos, true))
                        state.Trees.Add(id);
                }
            }
            else if (state.Kind == DecorKind.Network)
            {
                NetInfo info = PrefabCollection<NetInfo>.FindLoaded(state.Name);
                if (info == null || places.Count < 2)
                    return;
                NetManager nm = Singleton<NetManager>.instance;
                var nodes = new List<ushort>();
                for (int i = 0; i < places.Count; i++)
                {
                    ushort node;
                    if (nm.CreateNode(out node, ref rnd, info, places[i].Pos, sm.m_currentBuildIndex))
                    {
                        sm.m_currentBuildIndex++;
                        nodes.Add(node);
                        state.Nodes.Add(node);
                    }
                    else
                    {
                        nodes.Add(0);
                    }
                }

                // A closed loop of straight segments around the edge.
                for (int i = 0; i < nodes.Count; i++)
                {
                    int j = (i + 1) % nodes.Count;
                    if (nodes[i] == 0 || nodes[j] == 0)
                        continue;
                    Vector3 d = places[j].Pos - places[i].Pos;
                    if (d.sqrMagnitude < 1e-4f)
                        continue;
                    d.Normalize();
                    ushort seg;
                    if (nm.CreateSegment(out seg, ref rnd, info, nodes[i], nodes[j], d, -d, sm.m_currentBuildIndex, sm.m_currentBuildIndex, false))
                    {
                        sm.m_currentBuildIndex += 2u;
                        state.Segments.Add(seg);
                    }
                }
            }
        }

        /// <summary>Releases the objects of a state (only those that still exist and still are what was placed).</summary>
        private static void ReleaseObjects(DecorState state)
        {
            if (state == null)
                return;

            if (state.Props.Count > 0 && Singleton<PropManager>.exists)
            {
                PropManager pm = Singleton<PropManager>.instance;
                for (int i = 0; i < state.Props.Count; i++)
                {
                    ushort id = state.Props[i];
                    if (id == 0 || id >= pm.m_props.m_buffer.Length)
                        continue;
                    if ((pm.m_props.m_buffer[id].m_flags & (ushort)PropInstance.Flags.Created) == 0)
                        continue;
                    PropInfo info = pm.m_props.m_buffer[id].Info;
                    if (info == null || info.name != state.Name)
                        continue;
                    pm.ReleaseProp(id);
                }
            }

            if (state.Trees.Count > 0 && Singleton<TreeManager>.exists)
            {
                TreeManager tm = Singleton<TreeManager>.instance;
                for (int i = 0; i < state.Trees.Count; i++)
                {
                    uint id = state.Trees[i];
                    if (id == 0 || id >= tm.m_trees.m_buffer.Length)
                        continue;
                    if ((tm.m_trees.m_buffer[id].m_flags & (ushort)TreeInstance.Flags.Created) == 0)
                        continue;
                    TreeInfo info = tm.m_trees.m_buffer[id].Info;
                    if (info == null || info.name != state.Name)
                        continue;
                    tm.ReleaseTree(id);
                }
            }

            if ((state.Segments.Count > 0 || state.Nodes.Count > 0) && Singleton<NetManager>.exists)
            {
                NetManager nm = Singleton<NetManager>.instance;
                for (int i = 0; i < state.Segments.Count; i++)
                {
                    ushort id = state.Segments[i];
                    if (id == 0 || id >= nm.m_segments.m_buffer.Length)
                        continue;
                    if ((nm.m_segments.m_buffer[id].m_flags & NetSegment.Flags.Created) == NetSegment.Flags.None)
                        continue;
                    NetInfo info = nm.m_segments.m_buffer[id].Info;
                    if (info == null || info.name != state.Name)
                        continue;
                    nm.ReleaseSegment(id, true);
                }
                for (int i = 0; i < state.Nodes.Count; i++)
                {
                    ushort id = state.Nodes[i];
                    if (id == 0 || id >= nm.m_nodes.m_buffer.Length)
                        continue;
                    if ((nm.m_nodes.m_buffer[id].m_flags & NetNode.Flags.Created) == NetNode.Flags.None)
                        continue;
                    NetInfo info = nm.m_nodes.m_buffer[id].Info;
                    if (info == null || info.name != state.Name || nm.m_nodes.m_buffer[id].CountSegments() != 0)
                        continue;
                    nm.ReleaseNode(id);
                }
            }
        }

        // ---------------------------------------------------------------- savegame

        /// <summary>Writes the ids of the placed objects below a region element.</summary>
        public static void WriteState(System.Xml.XmlElement regionEl, FillRegion region)
        {
            DecorState d = region.Decor;
            if (d == null || !d.Generated || !d.HasObjects)
                return;
            var doc = regionEl.OwnerDocument;
            System.Xml.XmlElement el = doc.CreateElement("Decor");
            el.SetAttribute("kind", ((int)d.Kind).ToString(CultureInfo.InvariantCulture));
            el.SetAttribute("name", d.Name ?? string.Empty);
            el.SetAttribute("sig", d.Sig.ToString(CultureInfo.InvariantCulture));
            el.SetAttribute("props", Join(d.Props));
            el.SetAttribute("trees", Join(d.Trees));
            el.SetAttribute("nodes", Join(d.Nodes));
            el.SetAttribute("segs", Join(d.Segments));
            regionEl.AppendChild(el);
        }

        /// <summary>Reads the ids of the placed objects of a region element.</summary>
        public static void ReadState(System.Xml.XmlElement regionEl, FillRegion region)
        {
            System.Xml.XmlElement el = regionEl["Decor"];
            if (el == null)
                return;
            int kind = ParseInt(el.GetAttribute("kind"));
            if (kind < 1 || kind > 3)
                return;
            var d = new DecorState();
            d.Kind = (DecorKind)kind;
            d.Name = el.GetAttribute("name");
            d.Sig = ParseInt(el.GetAttribute("sig"));
            ParseList(el.GetAttribute("props"), d.Props);
            ParseList(el.GetAttribute("nodes"), d.Nodes);
            ParseList(el.GetAttribute("segs"), d.Segments);
            var trees = new List<uint>();
            string[] parts = (el.GetAttribute("trees") ?? string.Empty).Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                uint v;
                if (uint.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out v))
                    d.Trees.Add(v);
            }
            d.Generated = true;
            region.Decor = d;
        }

        private static int ParseInt(string s)
        {
            int v;
            return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : 0;
        }

        private static void ParseList(string text, List<ushort> into)
        {
            string[] parts = (text ?? string.Empty).Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                ushort v;
                if (ushort.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out v))
                    into.Add(v);
            }
        }

        private static string Join(List<ushort> ids)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < ids.Count; i++)
            {
                if (i > 0)
                    sb.Append(',');
                sb.Append(ids[i].ToString(CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        private static string Join(List<uint> ids)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < ids.Count; i++)
            {
                if (i > 0)
                    sb.Append(',');
                sb.Append(ids[i].ToString(CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }
    }
}
