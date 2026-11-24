using System.Collections.Generic;
using ColossalFramework;
using FreeFill.Render;
using UnityEngine;

namespace FreeFill.Data
{
    /// <summary>
    /// The fade of a fill: beyond its edge the decal dissolves into the ground as an ordered dither
    /// (like the natural resources painted on grass). The colours come from the decal downscaled
    /// once to 8x8 pixels; the dots are small quads draped on the terrain.
    /// </summary>
    public static class EdgeFade
    {
        private const int PaletteSize = 8;
        private const int MaxCells = 30000;
        private const int QuadsPerMesh = 15000;
        private const float Lift = 0.08f;

        /// <summary>The meshes of one fade band.</summary>
        public sealed class Built
        {
            public readonly List<UnityEngine.Mesh> Meshes = new List<UnityEngine.Mesh>();

            public void Dispose()
            {
                for (int i = 0; i < Meshes.Count; i++)
                {
                    if (Meshes[i] != null)
                        Object.Destroy(Meshes[i]);
                }
                Meshes.Clear();
            }
        }

        // Downscaled decal colours, made once per decal.
        private static readonly Dictionary<string, Color[]> palettes = new Dictionary<string, Color[]>();
        private static Material material;

        /// <summary>Forgets the cached palettes.</summary>
        public static void Reset()
        {
            palettes.Clear();
        }

        private static Color[] GetPalette(PropInfo decal)
        {
            Color[] pal;
            if (palettes.TryGetValue(decal.name, out pal))
                return pal;
            pal = new Color[PaletteSize * PaletteSize];
            Texture tex = decal.m_material != null ? decal.m_material.mainTexture : null;
            Color32[] px = tex != null ? DecalSpacing.Readback(tex, PaletteSize, PaletteSize) : null;
            for (int i = 0; i < pal.Length; i++)
                pal[i] = px != null && i < px.Length ? (Color)px[i] : new Color(0.5f, 0.5f, 0.5f, 1f);
            for (int i = 0; i < pal.Length; i++)
                pal[i].a = 1f;
            palettes[decal.name] = pal;
            return pal;
        }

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
                h = h * 31 + (s.DecalName != null ? s.DecalName.GetHashCode() : 0);
                h = h * 31 + Mathf.RoundToInt(s.FadeWidth * 10f);
                h = h * 31 + Mathf.RoundToInt(s.Angle * 10f);
                h = h * 31 + Mathf.RoundToInt(s.Scale * 100f);
                h = h * 31 + Mathf.RoundToInt(s.Tiling.x * 100f);
                h = h * 31 + Mathf.RoundToInt(s.Tiling.y * 100f);
                h = h * 31 + (s.Color.HasValue ? s.Color.Value.r * 65536 + s.Color.Value.g * 256 + s.Color.Value.b : -1);
                h = h * 31 + (s.SmartDetection && !s.Override ? 1 + (int)s.EdgeLevel : 0);
                return h;
            }
        }

        /// <summary>Draws the fade of a fill, building it first when needed (at most a few times a second).</summary>
        public static void Draw(FillRegion r)
        {
            if (!r.Style.Fade)
            {
                if (r.FadeMesh != null)
                {
                    r.FadeMesh.Dispose();
                    r.FadeMesh = null;
                }
                return;
            }

            int sig = Signature(r);
            if ((r.FadeMesh == null || sig != r.FadeSig) && Time.unscaledTime - r.FadeBuiltAt > 0.2f)
            {
                r.FadeBuiltAt = Time.unscaledTime;
                r.FadeSig = sig;
                if (r.FadeMesh != null)
                    r.FadeMesh.Dispose();
                r.FadeMesh = null;
                try
                {
                    r.FadeMesh = Build(r);
                }
                catch (System.Exception e)
                {
                    Log.Exception(e);
                }
            }

            if (r.FadeMesh == null)
                return;
            if (material == null)
            {
                Shader sh = Shader.Find("Sprites/Default");
                if (sh == null)
                    return;
                material = new Material(sh);
            }
            for (int i = 0; i < r.FadeMesh.Meshes.Count; i++)
                Graphics.DrawMesh(r.FadeMesh.Meshes[i], Matrix4x4.identity, material, DecalRenderer.RoadLayer);
        }

        private static int Bayer8(int x, int y)
        {
            x &= 7;
            y &= 7;
            int v = 0;
            for (int b = 2; b >= 0; b--)
            {
                int xb = (x >> b) & 1;
                int yb = ((y >> b) & 1) ^ xb;
                v = (v << 2) | (yb << 1) | xb;
            }
            return v;
        }

        private static Built Build(FillRegion r)
        {
            DecalStyle s = r.Style;
            PropInfo decal = RegionManager.FindDecal(s.DecalName);
            if (decal == null)
                return null;
            Vector3[] outline = r.GetOutline();
            int n = outline.Length;
            if (n < 3)
                return null;

            float w = Mathf.Max(s.FadeWidth, 0.5f);
            float perimeter = 0f;
            for (int i = 0; i < n; i++)
            {
                Vector3 a = outline[i];
                Vector3 b = outline[(i + 1) % n];
                perimeter += Mathf.Sqrt((b.x - a.x) * (b.x - a.x) + (b.z - a.z) * (b.z - a.z));
            }
            float c = Mathf.Clamp(w / 8f, 0.3f, 1f);
            while (perimeter * w / (c * c) > MaxCells)
                c *= 1.25f;

            // Cells near the outline with their distance to it.
            var dist = new Dictionary<long, float>();
            float step = c * 0.7f;
            int reach = Mathf.CeilToInt(w / c);
            for (int i = 0; i < n; i++)
            {
                Vector3 a = outline[i];
                Vector3 b = outline[(i + 1) % n];
                float dx = b.x - a.x;
                float dz = b.z - a.z;
                float len = Mathf.Sqrt(dx * dx + dz * dz);
                int count = Mathf.Max(1, Mathf.CeilToInt(len / step));
                for (int k = 0; k <= count; k++)
                {
                    float t = (float)k / count;
                    float sx = a.x + dx * t;
                    float sz = a.z + dz * t;
                    int cx = Mathf.FloorToInt(sx / c);
                    int cz = Mathf.FloorToInt(sz / c);
                    for (int ix = cx - reach; ix <= cx + reach; ix++)
                    {
                        for (int iz = cz - reach; iz <= cz + reach; iz++)
                        {
                            float ex = (ix + 0.5f) * c - sx;
                            float ez = (iz + 0.5f) * c - sz;
                            float d = Mathf.Sqrt(ex * ex + ez * ez);
                            if (d > w)
                                continue;
                            long key = ((long)ix << 32) ^ (uint)iz;
                            float old;
                            if (!dist.TryGetValue(key, out old) || d < old)
                                dist[key] = d;
                        }
                    }
                }
            }

            List<Vector3[]> obstacles = null;
            if (s.SmartDetection && !s.Override)
            {
                obstacles = new List<Vector3[]>();
                Vector3 min = outline[0];
                Vector3 max = outline[0];
                for (int i = 1; i < n; i++)
                {
                    min = Vector3.Min(min, outline[i]);
                    max = Vector3.Max(max, outline[i]);
                }
                Obstacles.Collect(new Bounds((min + max) * 0.5f, max - min + new Vector3(2f * w, 0f, 2f * w)), obstacles, s.EdgeLevel);
            }

            Color[] pal = GetPalette(decal);
            Color tint = s.Color.HasValue ? (Color)s.Color.Value : (Color)(Color32)decal.m_color0;
            tint.a = 1f;
            Vector4 size = decal.m_material.GetVector("_DecalSize");
            float scale = Mathf.Max(s.Scale, 0.01f);
            float invX = 1f / (Mathf.Max(s.Tiling.x, 0.01f) * scale * Mathf.Max(size.x, 0.001f));
            float invZ = 1f / (Mathf.Max(s.Tiling.y, 0.01f) * scale * Mathf.Max(size.z, 0.001f));
            float ang = s.Angle * Mathf.Deg2Rad;
            float ca = Mathf.Cos(ang);
            float sa = Mathf.Sin(ang);

            TerrainManager tm = Singleton<TerrainManager>.instance;
            var built = new Built();
            var verts = new List<Vector3>();
            var cols = new List<Color32>();
            var tris = new List<int>();

            foreach (KeyValuePair<long, float> kv in dist)
            {
                int ix = (int)(kv.Key >> 32);
                int iz = (int)(kv.Key & 0xFFFFFFFFL);
                float x0 = ix * c;
                float z0 = iz * c;
                float mx = x0 + c * 0.5f;
                float mz = z0 + c * 0.5f;
                if (InsidePolygon(outline, mx, mz))
                    continue;
                float density = Mathf.Pow(1f - kv.Value / w, 1.5f);
                if ((Bayer8(ix, iz) + 0.5f) / 64f >= density)
                    continue;
                if (obstacles != null && Decorations.InsideAnyPublic(obstacles, mx, mz))
                    continue;

                float u = (ca * mx + sa * mz) * invX;
                float v = (-sa * mx + ca * mz) * invZ;
                int pu = Mathf.FloorToInt((u - Mathf.Floor(u)) * PaletteSize) & (PaletteSize - 1);
                int pv = Mathf.FloorToInt((v - Mathf.Floor(v)) * PaletteSize) & (PaletteSize - 1);
                Color pc = pal[pv * PaletteSize + pu];
                Color32 col = new Color(pc.r * tint.r, pc.g * tint.g, pc.b * tint.b, 1f);

                int bi = verts.Count;
                verts.Add(Corner(tm, x0, z0));
                verts.Add(Corner(tm, x0 + c, z0));
                verts.Add(Corner(tm, x0 + c, z0 + c));
                verts.Add(Corner(tm, x0, z0 + c));
                for (int q = 0; q < 4; q++)
                    cols.Add(col);
                tris.Add(bi); tris.Add(bi + 2); tris.Add(bi + 1);
                tris.Add(bi); tris.Add(bi + 3); tris.Add(bi + 2);
                if (verts.Count >= QuadsPerMesh * 4)
                {
                    Flush(built, verts, cols, tris);
                }
            }
            Flush(built, verts, cols, tris);
            return built;
        }

        private static Vector3 Corner(TerrainManager tm, float x, float z)
        {
            var p = new Vector3(x, 0f, z);
            p.y = tm.SampleDetailHeight(p) + Lift;
            return p;
        }

        private static void Flush(Built built, List<Vector3> verts, List<Color32> cols, List<int> tris)
        {
            if (verts.Count == 0)
                return;
            var mesh = new UnityEngine.Mesh();
            mesh.vertices = verts.ToArray();
            mesh.colors32 = cols.ToArray();
            mesh.triangles = tris.ToArray();
            mesh.RecalculateBounds();
            built.Meshes.Add(mesh);
            verts.Clear();
            cols.Clear();
            tris.Clear();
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
