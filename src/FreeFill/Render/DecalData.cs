using System.Collections.Generic;
using ColossalFramework;
using FreeFill.Data;
using FreeFill.Geometry;
using UnityEngine;

namespace FreeFill.Render
{
    /// <summary>
    /// Render data of one fill: the outline is cut into convex pieces and every piece is one decal
    /// cube drawn with the IMT filler shader.
    /// </summary>
    public class DecalData
    {
        /// <summary>Textures and mapping parameters shared by all pieces of a fill.</summary>
        public struct TextureData
        {
            // Diffuse texture and the ACI map (its red channel is inverted transparency).
            public Texture2D mainTexture;
            public Texture2D alphaTexture;

            // World-to-texture repeat, texture rotation in radians and the scale of the baked tile
            // period.
            public Vector2 repeat;
            public float angleRad;

            public float periodScale;
            public TextureData(Texture2D main, Texture2D alpha, Vector2 repeat, float angleRad)
            {
                mainTexture = main;
                alphaTexture = alpha;
                this.repeat = repeat;
                this.angleRad = angleRad;
                periodScale = 1f;
            }
        }

        /// <summary>
        /// One convex piece: cube position, cube size and the outline points normalised to the
        /// cube.
        /// </summary>
        private sealed class Piece
        {
            // Cube centre, cube size (x, y, z) and the points sent to the shader.
            public Vector3 position;
            public Vector4 size;
            public Vector4[] points;
            public int vertexCount;

            // Height ranges of the vertices and of the terrain below the piece, and whether the
            // terrain samples were plausible.
            public float vertMinY, vertMaxY, terrMinY, terrMaxY;
            public bool terrValid;
        }

        // Immutable inputs of this fill.
        private readonly TextureData textureData;
        private readonly Color color;
        private readonly bool hadMain;
        private readonly Vector3[] polygon;

        // Pieces drawn with the shared mesh and filler materials.
        private readonly List<Piece> pieces = new List<Piece>();

        // Flat meshes used only when the shared filler materials are unavailable.
        private List<Mesh> fallbackChunks;
        private Vector3 fallbackPosition;

        // Shader property ids.
        private static readonly int mainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int alphaTexId = Shader.PropertyToID("_Alpha");
        private static readonly int colorId = Shader.PropertyToID("_Color");

        public DecalData(Vector3[] polygon, Color32 color, TextureData textureData)
            : this(polygon, PolygonSplitter.Split(polygon), color, textureData)
        {
        }

        public DecalData(Vector3[] polygon, List<Vector3[]> parts, Color32 color, TextureData textureData)
        {
            this.textureData = textureData;
            this.color = (Color)color;
            this.polygon = polygon;
            hadMain = textureData.mainTexture != null;

            for (int i = 0; i < parts.Count; i++)
            {
                Piece p = BuildPiece(parts[i]);
                if (p != null)
                    pieces.Add(p);
            }
        }

        public bool IsAlive
        {
            get { return !hadMain || textureData.mainTexture != null; }
        }

        public int PieceCount
        {
            get { return pieces.Count; }
        }

        // The first draw of every fill is logged once for diagnostics.
        private bool loggedFirstRender;

        /// <summary>Multi-line description of the pieces and textures for the log.</summary>
        public string Describe()
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("main=").Append(textureData.mainTexture != null ? textureData.mainTexture.width + "x" + textureData.mainTexture.height : "NULL");
            sb.Append(" alpha=").Append(textureData.alphaTexture != null ? textureData.alphaTexture.width + "x" + textureData.alphaTexture.height : "null");
            sb.Append(" color=").Append(color);
            sb.Append(" repeat=(").Append(textureData.repeat.x.ToString("0.0000")).Append(", ").Append(textureData.repeat.y.ToString("0.0000")).Append(") period=").Append(textureData.periodScale.ToString("0.00")).Append(" angle=").Append(textureData.angleRad.ToString("0.000"));
            for (int i = 0; i < pieces.Count && i < 3; i++)
            {
                Piece p = pieces[i];
                sb.Append(" | piece").Append(i).Append(": verts=").Append(p.vertexCount);
                sb.Append(" pos=").Append(p.position);
                sb.Append(" size=").Append(p.size);
                sb.Append(" vertY=[").Append(p.vertMinY.ToString("0.0")).Append(',').Append(p.vertMaxY.ToString("0.0")).Append(']');
                sb.Append(" terrY=[").Append(p.terrMinY.ToString("0.0")).Append(',').Append(p.terrMaxY.ToString("0.0")).Append(']');
                sb.Append(" terrValid=").Append(p.terrValid);
            }
            return sb.ToString();
        }

        // Limits the terrain diagnostic log to the first few pieces.
        private static int terrainProbeLogs;

        /// <summary>
        /// Builds one piece: bounds, cube height from vertex and terrain heights, normalised shader
        /// points.
        /// </summary>
        private static Piece BuildPiece(Vector3[] poly)
        {
            if (poly == null || poly.Length < 3)
                return null;

            Vector3 min = poly[0], max = poly[0];
            for (int i = 1; i < poly.Length; i++)
            {
                min = Vector3.Min(min, poly[i]);
                max = Vector3.Max(max, poly[i]);
            }

            float vMinY = min.y, vMaxY = max.y;
            float minY = vMinY, maxY = vMaxY;
            float tMin = float.MaxValue, tMax = float.MinValue;
            bool terrValid = true;
            if (Singleton<TerrainManager>.exists)
            {
                TerrainManager tm = Singleton<TerrainManager>.instance;
                float sx = max.x - min.x;
                float sz = max.z - min.z;
                int nx = Mathf.Clamp(Mathf.CeilToInt(sx / 4f) + 1, 2, 13);
                int nz = Mathf.Clamp(Mathf.CeilToInt(sz / 4f) + 1, 2, 13);
                float rawMin = float.MaxValue, rawMax = float.MinValue;
                float detMin = float.MaxValue, detMax = float.MinValue;
                for (int iz = 0; iz < nz; iz++)
                {
                    for (int ix = 0; ix < nx; ix++)
                    {
                        float x = min.x + sx * ix / (nx - 1);
                        float z = min.z + sz * iz / (nz - 1);
                        float hr = tm.SampleRawHeightSmooth(x, z);
                        if (hr < rawMin) rawMin = hr;
                        if (hr > rawMax) rawMax = hr;
                        float hd = tm.SampleDetailHeight(new Vector3(x, 0f, z));
                        if (hd < detMin) detMin = hd;
                        if (hd > detMax) detMax = hd;
                    }
                }

                bool detOk = detMax >= detMin && detMin > vMinY - 60f && detMax < vMaxY + 60f;
                bool rawOk = rawMax >= rawMin && rawMin > vMinY - 60f && rawMax < vMaxY + 60f;
                string used = detOk ? "detail" : (rawOk ? "raw" : "none");
                if (detOk) { tMin = detMin; tMax = detMax; }
                else if (rawOk) { tMin = rawMin; tMax = rawMax; }
                else { tMin = detMin; tMax = detMax; }
                terrValid = detOk || rawOk;
                if (terrValid)
                {
                    minY = Mathf.Min(minY, tMin);
                    maxY = Mathf.Max(maxY, tMax);
                }
                if (terrainProbeLogs < 8)
                {
                    terrainProbeLogs++;
                    Log.Message("terrain probe: raw=[" + rawMin.ToString("0.0") + "," + rawMax.ToString("0.0") + "] detail=["
                        + detMin.ToString("0.0") + "," + detMax.ToString("0.0") + "] vert=[" + vMinY.ToString("0.0") + ","
                        + vMaxY.ToString("0.0") + "] using=" + used);
                }
            }

            var piece = new Piece();
            piece.vertexCount = poly.Length;
            piece.vertMinY = vMinY; piece.vertMaxY = vMaxY;
            piece.terrMinY = tMin; piece.terrMaxY = tMax;
            piece.terrValid = terrValid;
            piece.position = new Vector3((min.x + max.x) * 0.5f, (minY + maxY) * 0.5f, (min.z + max.z) * 0.5f);
            piece.size = new Vector4(
                Mathf.Max(max.x - min.x, 0.01f),
                (maxY - minY) * 2f + 2f,
                Mathf.Max(max.z - min.z, 0.01f),
                0f);
            piece.points = BuildPoints(poly, min, piece.size);
            return piece;
        }

        /// <summary>
        /// Converts the polygon to the cube's 0..1 space, which is the range the shader expects.
        /// </summary>
        private static Vector4[] BuildPoints(Vector3[] polygon, Vector3 min, Vector4 size)
        {
            int num4 = ((polygon.Length + 3) / 4) * 4;
            int vecCount = num4 / 2;
            var pts = new Vector4[vecCount];

            for (int i = 0; i < num4; i++)
            {
                Vector3 p = polygon[i < polygon.Length ? i : polygon.Length - 1];
                float nx = (p.x - min.x) / Mathf.Max(size.x, 0.001f);
                float nz = (p.z - min.z) / Mathf.Max(size.z, 0.001f);

                Vector4 v = pts[i / 2];
                if (i % 2 == 0)
                {
                    v.x = nx;
                    v.y = nz;
                }
                else
                {
                    v.z = nx;
                    v.w = nz;
                }
                pts[i / 2] = v;
            }
            return pts;
        }

        /// <summary>Draws every piece with the shared mesh and filler materials, or the flat fallback.</summary>
        public void Render(float alphaScale = 1f)
        {
            DecalSpacing.Touch(textureData.mainTexture);
            DecalSpacing.Touch(textureData.alphaTexture);

            MaterialPropertyBlock block = DecalRenderer.MaterialBlock;
            Color c = color;
            c.a *= Mathf.Clamp01(alphaScale);

            if (DecalRenderer.UseSharedMaterial && pieces.Count > 0)
            {
                Mesh mesh = DecalRenderer.SharedMesh;
                if (mesh == null)
                    return;

                for (int i = 0; i < pieces.Count; i++)
                {
                    Piece p = pieces[i];
                    Material m = DecalRenderer.GetFillerMaterial(p.vertexCount);
                    if (m == null)
                        continue;

                    block.Clear();
                    if (textureData.mainTexture != null)
                        block.SetTexture(mainTexId, textureData.mainTexture);
                    if (textureData.alphaTexture != null)
                        block.SetTexture(alphaTexId, textureData.alphaTexture);
                    block.SetVectorArray(DecalRenderer.PointsId, p.points);
                    block.SetVector(colorId, c);
                    block.SetVector(DecalRenderer.SizeId, p.size);
                    block.SetVector(DecalRenderer.TilingId, new Vector4(
                        textureData.repeat.x, Mathf.Sin(textureData.angleRad),
                        textureData.repeat.y, Mathf.Cos(textureData.angleRad)));
                    block.SetFloat(DecalRenderer.CracksDensityId, 0f);
                    block.SetVector(DecalRenderer.CracksTilingId, new Vector4(1f, 0f, 1f, 0f));
                    block.SetFloat(DecalRenderer.VoidDensityId, 0f);
                    block.SetVector(DecalRenderer.VoidTilingId, new Vector4(1f, 0f, 1f, 0f));
                    block.SetFloat(DecalRenderer.TextureDensityId, 0f);

                    Graphics.DrawMesh(mesh, p.position, Quaternion.identity, m, DecalRenderer.RoadLayer, null, 0, block);

                    if (!loggedFirstRender && i == 0)
                    {
                        loggedFirstRender = true;
                        Log.Message("first draw: material='" + m.name + "' shader='" + (m.shader != null ? m.shader.name : "null")
                            + "' supported=" + (m.shader != null && m.shader.isSupported)
                            + " meshBounds=" + mesh.bounds.size + " layer=" + DecalRenderer.RoadLayer + " " + Describe());
                    }
                }
                return;
            }

            block.Clear();
            if (textureData.mainTexture != null)
                block.SetTexture(mainTexId, textureData.mainTexture);
            block.SetColor(colorId, c);
            RenderFallback(block);
        }

        /// <summary>Draws the flat fallback meshes.</summary>
        private void RenderFallback(MaterialPropertyBlock block)
        {
            Material fb = DecalRenderer.Material;
            if (fb == null)
                return;

            if (fallbackChunks == null)
                BuildFallbackChunks();

            for (int i = 0; i < fallbackChunks.Count; i++)
            {
                if (fallbackChunks[i] != null)
                    Graphics.DrawMesh(fallbackChunks[i], fallbackPosition, Quaternion.identity, fb, DecalRenderer.RoadLayer, null, 0, block);
            }
        }

        /// <summary>
        /// Triangulates the outline into meshes of limited size (used when no filler material
        /// exists).
        /// </summary>
        private void BuildFallbackChunks()
        {
            fallbackChunks = new List<Mesh>();
            if (polygon == null || polygon.Length < 3)
                return;

            Vector3 min = polygon[0], max = polygon[0];
            for (int i = 1; i < polygon.Length; i++)
            {
                min = Vector3.Min(min, polygon[i]);
                max = Vector3.Max(max, polygon[i]);
            }
            fallbackPosition = (min + max) * 0.5f;

            var local = new Vector3[polygon.Length];
            for (int i = 0; i < polygon.Length; i++)
                local[i] = polygon[i] - fallbackPosition;

            List<int> tri = Triangulator.Triangulate(new List<Vector3>(polygon));
            if (tri.Count == 0)
            {
                for (int i = 1; i < polygon.Length - 1; i++)
                {
                    tri.Add(0);
                    tri.Add(i);
                    tri.Add(i + 1);
                }
            }

            Vector2 tile = new Vector2(
                1f / Mathf.Max(textureData.repeat.x, 0.001f),
                1f / Mathf.Max(textureData.repeat.y, 0.001f));
            float cosA = Mathf.Cos(textureData.angleRad);
            float sinA = Mathf.Sin(textureData.angleRad);

            const int maxTrisPerChunk = 20000;
            int totalTris = tri.Count / 3;
            for (int c = 0; c < totalTris; c += maxTrisPerChunk)
            {
                int take = System.Math.Min(maxTrisPerChunk, totalTris - c);
                var verts = new List<Vector3>(take * 3);
                var tris = new List<int>(take * 3);
                var uvs = new List<Vector2>(take * 3);
                for (int t = 0; t < take; t++)
                {
                    int b = (c + t) * 3;
                    for (int k = 0; k < 3; k++)
                    {
                        Vector3 v = local[tri[b + k]];
                        verts.Add(v);
                        tris.Add(verts.Count - 1);
                        float wx = v.x + fallbackPosition.x;
                        float wz = v.z + fallbackPosition.z;
                        uvs.Add(new Vector2(
                            (wx * cosA - wz * sinA) / tile.x,
                            (wx * sinA + wz * cosA) / tile.y));
                    }
                }

                var m = new Mesh();
                m.name = "FreeFillDecal";
                m.SetVertices(verts);
                m.SetTriangles(tris, 0);
                m.SetUVs(0, uvs);
                m.RecalculateNormals();
                m.RecalculateBounds();
                fallbackChunks.Add(m);
            }
        }

        /// <summary>Releases the fallback meshes.</summary>
        public void Dispose()
        {
            if (fallbackChunks != null)
            {
                for (int i = 0; i < fallbackChunks.Count; i++)
                {
                    if (fallbackChunks[i] != null)
                        Object.Destroy(fallbackChunks[i]);
                }
                fallbackChunks = null;
            }
            pieces.Clear();
        }
    }
}
