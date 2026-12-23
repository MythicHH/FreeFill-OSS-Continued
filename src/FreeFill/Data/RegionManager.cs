using System.Collections.Generic;
using ColossalFramework;
using FreeFill.Render;
using UnityEngine;

namespace FreeFill.Data
{
    /// <summary>Holds every fill, finds decal assets, builds and draws the render data of the fills.</summary>
    public static class RegionManager
    {
        // All fills in drawing order (earlier fills win overlaps unless a later fill overrides).
        public static readonly List<FillRegion> Regions = new List<FillRegion>();

        /// <summary>Forgets every fill and the asset cache (used on level load and unload).</summary>
        public static void Reset()
        {
            for (int i = 0; i < Regions.Count; i++)
                Regions[i].ReleaseRender();
            Regions.Clear();
            Obstacles.Invalidate();
            decalCacheDirty = true;
        }

        // Cached list of decal assets and whether it must be rebuilt.
        private static List<PropInfo> decalAssets;
        private static bool decalCacheDirty = true;

        // Increases whenever the asset list changes, so UI filters know to refresh.
        public static int AssetCacheGeneration { get; private set; }

        /// <summary>All loaded decal assets (cached).</summary>
        public static List<PropInfo> GetDecalAssets()
        {
            if (decalCacheDirty)
            {
                decalAssets = new List<PropInfo>();
                int count = PrefabCollection<PropInfo>.LoadedCount();
                for (uint i = 0; i < count; i++)
                {
                    PropInfo info = PrefabCollection<PropInfo>.GetLoaded(i);
                    if (IsValidDecal(info))
                        decalAssets.Add(info);
                }
                decalAssets.Sort((a, b) => string.Compare(a.name, b.name, System.StringComparison.Ordinal));
                decalCacheDirty = false;
                AssetCacheGeneration++;
                Log.Message($"decal asset cache rebuilt: {decalAssets.Count} decal props of {count} total props.");
            }
            return decalAssets;
        }

        /// <summary>True for props that are decals this mod can draw.</summary>
        public static bool IsValidDecal(PrefabInfo info)
        {
            PropInfo prop = info as PropInfo;
            return prop != null && prop.m_isDecal && !prop.m_isMarker;
        }

        /// <summary>Finds a decal asset by its name.</summary>
        public static PropInfo FindDecal(string name)
        {
            if (string.IsNullOrEmpty(name))
                return null;
            PropInfo info = PrefabCollection<PropInfo>.FindLoaded(name);
            return IsValidDecal(info) ? info : null;
        }

        /// <summary>Forces the asset list to be rebuilt on next use.</summary>
        public static void InvalidateDecalCache()
        {
            decalCacheDirty = true;
        }

        /// <summary>
        /// Marks every fill whose bounds touch the given fill for rebuilding. Fills are trimmed
        /// against each other, so adding, removing or editing one changes how its neighbours are
        /// drawn.
        /// </summary>
        public static void NotifyRegionChanged(FillRegion changed)
        {
            if (changed == null || !changed.IsValid)
                return;
            Bounds b = GetBounds(changed);
            for (int i = 0; i < Regions.Count; i++)
            {
                FillRegion other = Regions[i];
                if (ReferenceEquals(other, changed) || !other.IsValid || other.Dirty)
                    continue;
                if (BoundsTouch(b, GetBounds(other)))
                {
                    other.Dirty = true;
                    other.DirtyPropagated = true;
                }
            }
        }

        /// <summary>True when the XZ bounds of two fills touch (with a 1 m margin).</summary>
        private static bool BoundsTouch(Bounds a, Bounds b)
        {
            return a.min.x <= b.max.x + 1f && a.max.x >= b.min.x - 1f && a.min.z <= b.max.z + 1f && a.max.z >= b.min.z - 1f;
        }

        /// <summary>Dirty fills drag their overlapping neighbours along (once per fill, before drawing).</summary>
        private static void PropagateDirty()
        {
            List<FillRegion> dirty = null;
            for (int i = 0; i < Regions.Count; i++)
            {
                if (Regions[i].Dirty && !Regions[i].DirtyPropagated && Regions[i].IsValid)
                {
                    if (dirty == null)
                        dirty = new List<FillRegion>();
                    dirty.Add(Regions[i]);
                }
            }
            if (dirty == null)
                return;
            for (int i = 0; i < dirty.Count; i++)
            {
                dirty[i].DirtyPropagated = true;
                NotifyRegionChanged(dirty[i]);
            }
        }

        // Signature of the road network at the last check and time of the next check.
        private static int lastNetworkSignature;
        private static float nextNetworkCheck;

        /// <summary>
        /// Fills with smart detection follow the road network and the buildings: about once a second
        /// they are checked and every such fill is rebuilt when something changed.
        /// </summary>
        public static void CheckNetworkChanged()
        {
            if (Time.unscaledTime < nextNetworkCheck)
                return;
            nextNetworkCheck = Time.unscaledTime + 1f;

            bool anyFit = false;
            for (int i = 0; i < Regions.Count; i++)
            {
                if (Regions[i].Style.SmartDetection && Regions[i].IsValid)
                {
                    anyFit = true;
                    break;
                }
            }
            if (!anyFit)
                return;

            // Roads changed: every smart fill is rebuilt (rare).
            int signature = NetworkSignature();
            bool roadsChanged = signature != lastNetworkSignature;
            lastNetworkSignature = signature;
            if (roadsChanged)
                Obstacles.Invalidate();

            // Buildings change all the time, so each fill only looks at the buildings around it.
            for (int i = 0; i < Regions.Count; i++)
            {
                FillRegion region = Regions[i];
                if (!region.Style.SmartDetection || !region.IsValid)
                    continue;
                if (roadsChanged)
                {
                    region.Dirty = true;
                    continue;
                }
                if (region.Style.Override)
                    continue;
                int sig = BuildingHash(GetBounds(region));
                if (!region.BuildingSigValid)
                {
                    region.BuildingSig = sig;
                    region.BuildingSigValid = true;
                }
                else if (sig != region.BuildingSig)
                {
                    region.BuildingSig = sig;
                    Obstacles.Invalidate();
                    region.Dirty = true;
                }
            }
        }

        /// <summary>Hash of the buildings whose footprint can touch the bounds.</summary>
        private static int BuildingHash(Bounds bounds)
        {
            if (!Singleton<BuildingManager>.exists)
                return 0;
            Building[] buildings = Singleton<BuildingManager>.instance.m_buildings.m_buffer;
            Vector3 min = bounds.min;
            Vector3 max = bounds.max;
            unchecked
            {
                int h = 17;
                for (int bi = 1; bi < buildings.Length; bi++)
                {
                    Building.Flags bf = buildings[bi].m_flags;
                    if ((bf & Building.Flags.Created) == 0 || (bf & Building.Flags.Deleted) != 0)
                        continue;
                    Vector3 p = buildings[bi].m_position;
                    float reach = 4f * Mathf.Sqrt(buildings[bi].Width * buildings[bi].Width + buildings[bi].Length * buildings[bi].Length) + 3f;
                    if (p.x + reach < min.x || p.x - reach > max.x || p.z + reach < min.z || p.z - reach > max.z)
                        continue;
                    h = h * 31 + bi;
                    h = h * 31 + (int)(p.x * 4f);
                    h = h * 31 + (int)(p.z * 4f);
                }
                return h;
            }
        }

        /// <summary>
        /// Cheap hash of all segments (end positions and half width); it changes when roads are
        /// added, removed, moved or upgraded.
        /// </summary>
        private static int NetworkSignature()
        {
            if (!Singleton<NetManager>.exists)
                return 0;
            NetManager nm = Singleton<NetManager>.instance;
            NetSegment[] segs = nm.m_segments.m_buffer;
            NetNode[] nodes = nm.m_nodes.m_buffer;
            unchecked
            {
                int h = 17;
                for (int i = 1; i < segs.Length; i++)
                {
                    NetSegment.Flags f = segs[i].m_flags;
                    if ((f & NetSegment.Flags.Created) == 0 || (f & NetSegment.Flags.Deleted) != 0)
                        continue;
                    ushort sn = segs[i].m_startNode;
                    ushort en = segs[i].m_endNode;
                    h = h * 31 + i;
                    h = h * 31 + (int)(nodes[sn].m_position.x * 8f);
                    h = h * 31 + (int)(nodes[sn].m_position.z * 8f);
                    h = h * 31 + (int)(nodes[en].m_position.x * 8f);
                    h = h * 31 + (int)(nodes[en].m_position.z * 8f);
                    NetInfo info = segs[i].Info;
                    if (info != null)
                        h = h * 31 + (int)(info.m_halfWidth * 10f);
                }
                return h;
            }
        }

        // At most this many fills are rebuilt per frame; the old data keeps being drawn for the
        // rest.
        private const int MaxRebuildsPerFrame = 8;
        private static float nextBuildLog;

        // Upper limit of fragments that one piece may be cut into by obstacles.
        private const int MaxPiecesPerCut = 150;

        /// <summary>Draws all visible fills, rebuilding dirty ones (distance and count limits apply).</summary>
        public static void RenderAll(RenderManager.CameraInfo cameraInfo)
        {
            Camera cam = Camera.main;
            Vector3 camPos = cam != null ? cam.transform.position : Vector3.zero;
            int maxCount = ModSettings.MaxRenderCount.value > 0 ? ModSettings.MaxRenderCount.value : int.MaxValue;

            int rendered = 0;
            float maxDist = ModSettings.RenderDistance.value > 0 ? ModSettings.RenderDistance.value : float.MaxValue;

            PropagateDirty();
            int rebuilds = 0;
            Plane[] frustum = cam != null ? GeometryUtility.CalculateFrustumPlanes(cam) : null;

            for (int i = 0; i < Regions.Count; i++)
            {
                FillRegion region = Regions[i];
                if (!region.IsValid)
                    continue;

                Bounds bounds = GetBounds(region);
                float radius = bounds.extents.magnitude;
                float limit = maxDist == float.MaxValue ? float.MaxValue : maxDist + radius;
                if (limit != float.MaxValue && (bounds.center - camPos).sqrMagnitude > limit * limit)
                    continue;

                // Fills outside the view are neither built nor drawn.
                // (Never skipped when the camera is close, so a fill is always drawn when zoomed in on it.)
                bool camNear = (bounds.center - camPos).sqrMagnitude < (radius + 60f) * (radius + 60f);
                if (!camNear && frustum != null && !GeometryUtility.TestPlanesAABB(frustum, new Bounds(bounds.center, bounds.size + new Vector3(24f, 400f, 24f))))
                    continue;

                if (rendered >= maxCount)
                    break;
                if (Time.unscaledTime < region.RetryAt)
                    continue;

                try
                {
                    bool needsBuild = region.Dirty || region.CachedData == null || !region.CachedData.IsAlive;
                    if (needsBuild && rebuilds >= MaxRebuildsPerFrame && region.CachedData != null && region.CachedData.IsAlive)
                        needsBuild = false;
                    if (needsBuild)
                    {
                        rebuilds++;
                        if (region.CachedData != null)
                            region.CachedData.Dispose();
                        region.CachedData = BuildData(region);
                        region.Dirty = false;
                        region.DirtyPropagated = false;
                        region.BuildingSig = BuildingHash(GetBounds(region));
                        region.BuildingSigValid = true;
                        if (Time.unscaledTime >= nextBuildLog)
                        {
                            // Rebuilds can happen every frame while editing; only the first one every few seconds is logged.
                            nextBuildLog = Time.unscaledTime + 3f;
                            Log.Message($"region built: {region.Points.Count} points, {region.CachedData.PieceCount} piece(s), decal='{region.Style.DecalName}', distance={DecalSpacing.Quantize(region.Style.Spacing):0.00}, source={DecalRenderer.CurrentSource}. {region.CachedData.Describe()}");
                        }
                    }

                    // No decal selected: only the decorations are drawn.
                    if (!string.IsNullOrEmpty(region.Style.DecalName))
                        region.CachedData.Render();
                    Decorations.Render(cameraInfo, region);
                    rendered++;
                }
                catch (System.Exception e)
                {
                    // Do not retry every frame: that would flood the log and stall the game.
                    Log.Error($"region {i} render failed, retrying in a few seconds.");
                    Log.Exception(e);
                    region.Dirty = true;
                    region.RetryAt = Time.unscaledTime + 5f;
                }
            }
        }

        /// <summary>Bounds of a fill's outline (cached while the fill is clean).</summary>
        private static Bounds GetBounds(FillRegion region)
        {
            if (region.BoundsValid && !region.Dirty)
                return region.Bounds;

            Vector3[] ol = region.GetOutline();
            Vector3 min = ol[0];
            Vector3 max = ol[0];
            for (int i = 1; i < ol.Length; i++)
            {
                min = Vector3.Min(min, ol[i]);
                max = Vector3.Max(max, ol[i]);
            }
            region.Bounds = new Bounds((min + max) * 0.5f, max - min);
            region.BoundsValid = true;
            return region.Bounds;
        }

        /// <summary>Creates a small test fill around a point.</summary>
        public static FillRegion CreateTestRegion(Vector3 center)
        {
            var region = new FillRegion();
            region.Points.Add(new Vector3(center.x - 10f, center.y, center.z - 10f));
            region.Points.Add(new Vector3(center.x + 10f, center.y, center.z - 10f));
            region.Points.Add(new Vector3(center.x + 10f, center.y, center.z + 10f));
            region.Points.Add(new Vector3(center.x - 10f, center.y, center.z + 10f));
            DecalStyle s = FreeFill.Tool.FreeFillUI.CurrentStyle.Clone();
            if (string.IsNullOrEmpty(s.DecalName))
            {
                List<PropInfo> assets = GetDecalAssets();
                if (assets.Count > 0)
                    s.DecalName = assets[0].name;
            }
            region.Style = s;
            region.Dirty = true;
            Regions.Add(region);
            Log.Message($"test region created at {center} (decal='{s.DecalName}').");
            return region;
        }

        // How far a corner may be pulled onto a road pavement edge (metres).
        private const float FitDistance = 1.2f;

        // How far a block corner may be from a rounded junction corner to follow it (metres).
        private const float CornerArcDistance = 4f;

        /// <summary>
        /// The outline as it is drawn: curves expanded and, with smart detection and Override, corners
        /// attracted to the closest pavement edge and following rounded junction corners.
        /// </summary>
        public static Vector3[] BuildOutline(FillRegion region)
        {
            // Without smart detection, and while the fill is routed around obstacles (which also
            // gives the exact pavement edge), the outline is used as drawn.
            if (!region.Style.SmartDetection || !region.Style.Override)
                return region.GetOutline();

            var fitted = new FillRegion();
            fitted.CurveSubdiv = region.CurveSubdiv;
            region.EnsureHandles();
            int count = region.Points.Count;
            var arc = new List<Vector3>();
            for (int i = 0; i < count; i++)
            {
                Vector3 p = region.Points[i];
                Vector3 prev = region.Points[(i + count - 1) % count];
                Vector3 next = region.Points[(i + 1) % count];
                bool straightCorner = !region.Handles[(i + count - 1) % count].HasValue && !region.Handles[i].HasValue;

                // Automatic pavement corner: a block corner next to a rounded junction corner follows the kerb curve.
                if (straightCorner && FreeFill.Tool.SnapHelper.FindJunctionCornerArc(p, prev, next, CornerArcDistance, arc))
                {
                    for (int k = 0; k < arc.Count; k++)
                    {
                        fitted.Points.Add(arc[k]);
                        fitted.Handles.Add(null);
                    }
                    continue;
                }

                // Any other corner close to a pavement edge is attracted to it.
                Vector3 q;
                fitted.Points.Add(FreeFill.Tool.SnapHelper.FitToRoadEdge(p, FitDistance, out q) ? q : p);
                fitted.Handles.Add(region.Handles[i]);
            }
            return fitted.GetOutline();
        }

        /// <summary>
        /// Builds the render data of a fill: the outline is split into convex pieces; unless the fill
        /// overrides, the pieces are routed around roads and buildings (smart detection) and trimmed
        /// against the fills that win over this one.
        /// </summary>
        public static DecalData BuildData(FillRegion region)
        {
            Vector3[] outline = BuildOutline(region);
            List<Vector3[]> pieces = Geometry.PolygonSplitter.SplitConvex(outline);

            // Smart detection routes around roads and buildings; Override (independent of it)
            // decides whether other fills are covered or cut out.
            pieces = RoutePieces(pieces, GetBounds(region), region.Style);
            pieces = ClipToGrid(pieces, outline, region.Style);

            // Network decorations along the edge are cut out so the decal does not project onto them.
            var networkCuts = new List<Vector3[]>();
            Decorations.AddNetworkCuts(region, networkCuts);
            if (networkCuts.Count > 0 && pieces.Count > 0)
                pieces = Subtract(pieces, networkCuts);
            pieces = TrimAgainstWinners(region, pieces);
            return BuildData(outline, pieces, region.Style);
        }

        /// <summary>
        /// Pieces of an outline as they will be drawn after smart detection and against the existing
        /// fills (a new fill comes last). Used for the live preview while drawing.
        /// </summary>
        public static List<Vector3[]> PreviewPieces(Vector3[] outline, DecalStyle style)
        {
            List<Vector3[]> pieces = Geometry.PolygonSplitter.SplitConvex(outline);
            if (pieces.Count == 0)
                return pieces;
            Vector3 min = outline[0];
            Vector3 max = outline[0];
            for (int i = 1; i < outline.Length; i++)
            {
                min = Vector3.Min(min, outline[i]);
                max = Vector3.Max(max, outline[i]);
            }
            Bounds mine = new Bounds((min + max) * 0.5f, max - min);
            pieces = RoutePieces(pieces, mine, style);
            if (!style.Override)
                pieces = SubtractRegions(pieces, mine, -1, Regions.Count);
            return pieces;
        }

        /// <summary>With smart detection and no Override, cuts roads and buildings out of the pieces.</summary>
        private static List<Vector3[]> RoutePieces(List<Vector3[]> pieces, Bounds bounds, DecalStyle style)
        {
            if (!style.SmartDetection || style.Override || pieces.Count == 0)
                return pieces;
            var cuts = new List<Vector3[]>();
            Obstacles.Collect(bounds, cuts);
            return Subtract(pieces, cuts);
        }

        /// <summary>
        /// Subtracts the fills that win over this one (earlier fills unless this one overrides, and
        /// later fills that override) from the pieces.
        /// </summary>
        private static List<Vector3[]> TrimAgainstWinners(FillRegion region, List<Vector3[]> pieces)
        {
            int self = Regions.IndexOf(region);
            if (self < 0 || pieces.Count == 0)
                return pieces;
            return SubtractRegions(pieces, GetBounds(region), self, Regions.Count, region.Style.Override);
        }

        private static List<Vector3[]> SubtractRegions(List<Vector3[]> pieces, Bounds mine, int self, int count)
        {
            return SubtractRegions(pieces, mine, self, count, false);
        }

        /// <summary>Subtracts every fill that wins over the one at index self (-1 = a new last fill).</summary>
        private static List<Vector3[]> SubtractRegions(List<Vector3[]> pieces, Bounds mine, int self, int count, bool selfOverride)
        {
            int ownIndex = self < 0 ? Regions.Count : self;
            for (int i = 0; i < Regions.Count && pieces.Count > 0; i++)
            {
                if (i == self)
                    continue;
                FillRegion other = Regions[i];
                if (!other.IsValid)
                    continue;
                bool wins = i < ownIndex ? !selfOverride : other.Style.Override;
                if (!wins || !BoundsTouch(mine, GetBounds(other)))
                    continue;
                if (other.PieceCache == null)
                    other.PieceCache = Geometry.PolygonSplitter.SplitConvex(BuildOutline(other));
                pieces = Subtract(pieces, other.PieceCache);
            }
            return pieces;
        }

        /// <summary>Subtracts a set of convex cuts from a set of convex pieces.</summary>
        private static List<Vector3[]> Subtract(List<Vector3[]> pieces, List<Vector3[]> cuts)
        {
            if (cuts.Count == 0)
                return pieces;
            var next = new List<Vector3[]>();
            for (int pi = 0; pi < pieces.Count; pi++)
            {
                var remaining = new List<Vector3[]> { pieces[pi] };
                for (int ci = 0; ci < cuts.Count && remaining.Count > 0; ci++)
                {
                    // Safety limit against runaway fragmentation.
                    if (remaining.Count > MaxPiecesPerCut)
                        break;
                    if (!Geometry.ConvexOps.BoundsOverlap(pieces[pi], cuts[ci]))
                        continue;
                    var after = new List<Vector3[]>();
                    for (int ri = 0; ri < remaining.Count; ri++)
                    {
                        if (Geometry.ConvexOps.BoundsOverlap(remaining[ri], cuts[ci]))
                            Geometry.ConvexOps.Subtract(remaining[ri], cuts[ci], after);
                        else
                            after.Add(remaining[ri]);
                    }
                    remaining = after;
                }
                next.AddRange(remaining);
            }
            return next;
        }

        /// <summary>Builds render data straight from points and a style (used for previews).</summary>
        public static DecalData BuildData(Vector3[] points, DecalStyle style)
        {
            return BuildData(points, Geometry.PolygonSplitter.Split(points), style);
        }

        /// <summary>The size of the decal in metres on X and Z before scaling (false when there is no decal).</summary>
        public static bool NativeDecalSize(DecalStyle style, out Vector2 size)
        {
            size = Vector2.one;
            PropInfo decal = string.IsNullOrEmpty(style.DecalName) ? null : FindDecal(style.DecalName);
            if (decal == null || decal.m_material == null)
                return false;
            Vector4 v = decal.m_material.GetVector("_DecalSize");
            size = new Vector2(Mathf.Max(v.x, 0.001f), Mathf.Max(v.z, 0.001f));
            return true;
        }

        /// <summary>
        /// Draws only the requested number of decals along X and Z: the pieces are cut to a rectangle of whole decals
        /// (cells of the decal lattice, in the texture's own axes) that starts at the corner of the fill.
        /// </summary>
        private static List<Vector3[]> ClipToGrid(List<Vector3[]> pieces, Vector3[] outline, DecalStyle style)
        {
            if (style.GridCountX <= 0 && style.GridCountZ <= 0)
                return pieces;
            Vector2 native;
            if (!NativeDecalSize(style, out native))
                return pieces;

            // One decal including its gap: the size on the ground times the distance.
            Vector2 spacing = style.EffectiveSpacing;
            float scale = Mathf.Max(style.Scale, 0.01f);
            float pitchX = native.x * Mathf.Max(style.Tiling.x, 0.01f) * scale * DecalSpacing.Quantize(spacing.x);
            float pitchZ = native.y * Mathf.Max(style.Tiling.y, 0.01f) * scale * DecalSpacing.Quantize(spacing.y);

            // The texture's frame (the mapping of the decal shader): u along X, v along Z, turned by the angle.
            float angle = style.Angle * Mathf.Deg2Rad;
            float cos = Mathf.Cos(angle);
            float sin = Mathf.Sin(angle);
            float minU = float.MaxValue;
            float minV = float.MaxValue;
            for (int i = 0; i < outline.Length; i++)
            {
                minU = Mathf.Min(minU, outline[i].x * cos - outline[i].z * sin);
                minV = Mathf.Min(minV, outline[i].x * sin + outline[i].z * cos);
            }
            float u0 = Mathf.Floor(minU / pitchX) * pitchX;
            float v0 = Mathf.Floor(minV / pitchZ) * pitchZ;
            float u1 = style.GridCountX > 0 ? u0 + style.GridCountX * pitchX : float.MaxValue;
            float v1 = style.GridCountZ > 0 ? v0 + style.GridCountZ * pitchZ : float.MaxValue;

            var result = new List<Vector3[]>();
            for (int i = 0; i < pieces.Count; i++)
            {
                Vector3[] clipped = ClipToRect(pieces[i], cos, sin, u0, u1, v0, v1);
                if (clipped != null)
                    result.Add(clipped);
            }
            return result;
        }

        /// <summary>Clips a convex piece to a rectangle given in the turned texture frame (Sutherland-Hodgman).</summary>
        private static Vector3[] ClipToRect(Vector3[] piece, float cos, float sin, float u0, float u1, float v0, float v1)
        {
            // Points as (u, height, v) in the texture frame.
            var poly = new List<Vector3>(piece.Length + 4);
            for (int i = 0; i < piece.Length; i++)
                poly.Add(new Vector3(piece[i].x * cos - piece[i].z * sin, piece[i].y, piece[i].x * sin + piece[i].z * cos));

            poly = ClipHalfPlane(poly, 0, u0, true);
            poly = ClipHalfPlane(poly, 2, v0, true);
            if (u1 != float.MaxValue)
                poly = ClipHalfPlane(poly, 0, u1, false);
            if (v1 != float.MaxValue)
                poly = ClipHalfPlane(poly, 2, v1, false);
            if (poly.Count < 3)
                return null;

            var output = new Vector3[poly.Count];
            for (int i = 0; i < poly.Count; i++)
                output[i] = new Vector3(poly[i].x * cos + poly[i].z * sin, poly[i].y, -poly[i].x * sin + poly[i].z * cos);

            float area = 0f;
            for (int i = 0; i < output.Length; i++)
            {
                Vector3 a = output[i];
                Vector3 b = output[(i + 1) % output.Length];
                area += a.x * b.z - b.x * a.z;
            }
            return Mathf.Abs(area) < 0.01f ? null : output;
        }

        /// <summary>Keeps the part of a polygon on one side of an axis-aligned line (axis 0 = first coordinate, 2 = third).</summary>
        private static List<Vector3> ClipHalfPlane(List<Vector3> poly, int axis, float limit, bool keepGreater)
        {
            var result = new List<Vector3>(poly.Count + 2);
            for (int i = 0; i < poly.Count; i++)
            {
                Vector3 a = poly[i];
                Vector3 b = poly[(i + 1) % poly.Count];
                float da = (axis == 0 ? a.x : a.z) - limit;
                float db = (axis == 0 ? b.x : b.z) - limit;
                if (!keepGreater)
                {
                    da = -da;
                    db = -db;
                }
                bool aIn = da >= 0f;
                bool bIn = db >= 0f;
                if (aIn)
                    result.Add(a);
                if (aIn != bIn)
                    result.Add(Vector3.Lerp(a, b, da / (da - db)));
            }
            return result;
        }

        /// <summary>
        /// Resolves the textures (baked tile or native) and creates the decal data for ready-made
        /// pieces.
        /// </summary>
        private static DecalData BuildData(Vector3[] points, List<Vector3[]> pieces, DecalStyle style)
        {
            Texture2D main = null;
            Texture2D alpha = null;
            Vector2 repeat = Vector2.one;
            float appliedPeriod = 1f;

            PropInfo decal = FindDecal(style.DecalName);
            if (decal != null)
            {
                main = decal.m_material.mainTexture as Texture2D;
                alpha = decal.m_material.HasProperty("_ACIMap")
                    ? decal.m_material.GetTexture("_ACIMap") as Texture2D : null;
                Vector4 size = decal.m_material.GetVector("_DecalSize");

                Vector2 spacing = style.EffectiveSpacing;
                float distX = DecalSpacing.Quantize(spacing.x);
                float distZ = DecalSpacing.Quantize(spacing.y);
                float periodX = 1f;
                float periodZ = 1f;
                Texture2D bakedMain, bakedAlpha;
                int cells;
                if (DecalSpacing.TryBake(decal, distX, distZ, style.Alpha, DecalSpacing.QuantizeRandom(style.EffectiveRandom), out bakedMain, out bakedAlpha, out cells))
                {
                    main = bakedMain;
                    alpha = bakedAlpha;
                    periodX = distX * cells;
                    periodZ = distZ * cells;
                }
                float periodScale = periodX;

                // Stretch on X and Z, then the uniform scale of the final result.
                float scale = Mathf.Max(style.Scale, 0.01f);
                appliedPeriod = periodScale;
                repeat = new Vector2(
                    1f / (Mathf.Max(style.Tiling.x, 0.01f) * scale * Mathf.Max(size.x, 0.001f) * periodX),
                    1f / (Mathf.Max(style.Tiling.y, 0.01f) * scale * Mathf.Max(size.z, 0.001f) * periodZ));
            }

            Color32 color;
            if (style.Color.HasValue)
            {
                color = style.Color.Value;
            }
            else
            {
                color = decal != null ? (Color32)decal.m_color0 : new Color32(255, 255, 255, 255);
            }

            var textureData = new DecalData.TextureData(main, alpha, repeat, style.Angle * Mathf.Deg2Rad);
            textureData.periodScale = appliedPeriod;
            return new DecalData(points, pieces, color, textureData);
        }
    }
}
