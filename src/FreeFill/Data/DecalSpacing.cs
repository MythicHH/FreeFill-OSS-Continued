using System;
using System.Collections.Generic;
using UnityEngine;

namespace FreeFill.Data
{
    /// <summary>
    /// Distance (spacing) between decal repeats. A distance other than 1 is produced by baking a
    /// new tile texture; the baked tiles are cached and evicted when idle.
    /// </summary>
    public static class DecalSpacing
    {
        // Allowed range and step of the distance setting.
        public const float MinDistance = 0.25f;
        public const float MaxDistance = 3f;
        public const float Step = 0.05f;

        // Random placement: step of the amount, and the number of copies per side of the baked tile.
        public const float RandomStep = 0.05f;
        private const int RandomCells = 10;

        /// <summary>Rounds the random amount to its step and clamps it to 0..1.</summary>
        public static float QuantizeRandom(float r)
        {
            return Mathf.Clamp01(Mathf.Round(r / RandomStep) * RandomStep);
        }

        // Limits for the working size of a bake and for the finished tile.
        private const int MaxWorkSize = 1024;
        private const int MaxTileSize = 2048;

        // Soft limits of the tile cache: entry count, memory and idle frames before an entry may be
        // evicted.
        private const int SoftCacheEntries = 24;
        private const long SoftCacheBytes = 256L * 1024L * 1024L;
        private const int IdleFramesBeforeEvict = 180;

        /// <summary>Rounds a distance to the step and clamps it to the allowed range.</summary>
        public static float Quantize(float d)
        {
            d = Mathf.Round(d / Step) * Step;
            return Mathf.Clamp(d, MinDistance, MaxDistance);
        }

        /// <summary>
        /// True when the distance is 1.00, i.e. the decal's own textures can be used as they are.
        /// </summary>
        public static bool IsNative(float d)
        {
            return Mathf.Abs(d - 1f) < 0.001f;
        }

        /// <summary>The ACI map of a decal material, or null when the material has none.</summary>
        private static Texture2D GetAci(Material mat)
        {
            if (mat == null || !mat.HasProperty("_ACIMap"))
                return null;
            return mat.GetTexture("_ACIMap") as Texture2D;
        }

        /// <summary>
        /// Reads a texture into a pixel array of the requested size through a temporary render
        /// target.
        /// </summary>
        internal static Color32[] Readback(Texture src, int w, int h)
        {
            RenderTexture prev = RenderTexture.active;
            RenderTexture rt = null;
            Texture2D tmp = null;
            try
            {
                rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
                Graphics.Blit(src, rt);
                RenderTexture.active = rt;
                tmp = new Texture2D(w, h, TextureFormat.ARGB32, false);
                tmp.ReadPixels(new Rect(0f, 0f, w, h), 0, 0);
                return tmp.GetPixels32();
            }
            catch (Exception)
            {
                return null;
            }
            finally
            {
                RenderTexture.active = prev;
                if (rt != null)
                    RenderTexture.ReleaseTemporary(rt);
                if (tmp != null)
                    UnityEngine.Object.Destroy(tmp);
            }
        }

        /// <summary>
        /// True when the transparency of the ACI map is stored in its red channel (inverted), as in
        /// the base game decals.
        /// </summary>
        private static bool AciAlphaIsRed(Color32[] aci)
        {
            if (aci == null)
                return false;
            int r = 0, a = 0;
            for (int i = 0; i < aci.Length; i++)
            {
                if (aci[i].r < 250) r++;
                if (aci[i].a < 250) a++;
            }
            return r >= a;
        }

        /// <summary>
        /// Coverage of a texel (0 = transparent, 255 = solid) taken from the ACI map, or from the
        /// diffuse alpha when there is none.
        /// </summary>
        private static byte EffectiveAlpha(Color32[] main, Color32[] aci, bool aciRed, int i)
        {
            if (aci != null)
                return aciRed ? (byte)(255 - aci[i].r) : aci[i].a;
            if (main != null)
                return main[i].a;
            return 255;
        }

        /// <summary>One baked tile: its textures, last use and memory size.</summary>
        private sealed class Entry
        {
            public string key;
            public Texture2D main;
            public Texture2D alpha;
            public int lastFrame;
            public long bytes;
        }

        // Baked tiles by key, by texture, and the keys whose bake failed.
        private static readonly Dictionary<string, Entry> cache = new Dictionary<string, Entry>();
        private static readonly Dictionary<Texture2D, Entry> byTexture = new Dictionary<Texture2D, Entry>();
        private static readonly HashSet<string> failed = new HashSet<string>();

        /// <summary>Marks a baked tile as used this frame so it is not evicted.</summary>
        public static void Touch(Texture2D tex)
        {
            if (tex == null)
                return;
            Entry e;
            if (byTexture.TryGetValue(tex, out e))
                e.lastFrame = Time.frameCount;
        }

        /// <summary>
        /// Returns the baked tile for a decal, distance and alpha (0..255), baking it when needed.
        /// False means the decal's own textures should be used. The alpha is baked into the
        /// coverage in steps of 5 %; 255 makes the decal fully opaque.
        /// </summary>
        public static bool TryBake(PropInfo decal, float distX, float distZ, byte alpha, float random, out Texture2D outMain, out Texture2D outAlpha, out int cells)
        {
            outMain = null;
            outAlpha = null;
            cells = 1;
            if (decal == null || decal.m_material == null)
                return false;

            int level = Mathf.Clamp(Mathf.RoundToInt(alpha / 255f * AlphaLevels), 0, AlphaLevels);
            int rlevel = Mathf.Clamp(Mathf.RoundToInt(random / RandomStep), 0, 20);
            if (IsNative(distX) && IsNative(distZ) && level == AlphaLevels && rlevel == 0 && GetAci(decal.m_material) == null)
                return false;
            int copies = rlevel > 0 ? RandomCells : 1;

            int mask = GapMask;
            string key = decal.name + "|" + Mathf.RoundToInt(distX * 1000f) + "x" + Mathf.RoundToInt(distZ * 1000f) + "|a" + level + "|r" + rlevel;
            Entry e;
            if (cache.TryGetValue(key, out e))
            {
                if (e.main != null)
                {
                    e.lastFrame = Time.frameCount;
                    outMain = e.main;
                    outAlpha = e.alpha;
                    cells = copies;
                    return true;
                }
                RemoveEntry(e);
            }
            if (failed.Contains(key))
                return false;

            try
            {
                e = BakeInternal(decal, distX, distZ, key, mask, level / (float)AlphaLevels, rlevel * RandomStep, copies);
            }
            catch (Exception ex)
            {
                Log.Warning("distance bake failed for '" + decal.name + "': " + ex.Message);
                e = null;
            }

            if (e == null)
            {
                failed.Add(key);
                Log.Warning("could not bake distance for '" + decal.name + "'; keeping native distance (size unchanged).");
                return false;
            }

            e.lastFrame = Time.frameCount;
            cache[key] = e;
            byTexture[e.main] = e;
            if (e.alpha != null)
                byTexture[e.alpha] = e;
            Trim(e);

            outMain = e.main;
            outAlpha = e.alpha;
            cells = copies;
            return true;
        }

        // Number of opacity steps that are baked separately.
        private const int AlphaLevels = 20;

        // ACI transparency value of the gaps that appear when the distance is larger than 1.
        private const int GapMask = 1;

        /// <summary>Next value of a xorshift generator in 0..1.</summary>
        private static float NextRand(ref uint state)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return (state & 0xFFFFFF) / 16777216f;
        }

        /// <summary>Positive modulo (wraps negative values).</summary>
        private static int Mod(int v, int m)
        {
            int r = v % m;
            return r < 0 ? r + m : r;
        }

        /// <summary>
        /// Sets the coverage of the tile: ACI maps first become solid (full-bleed decals fully
        /// opaque, decals with transparent margins keep the margins but their translucent interior
        /// turns solid), then everything is scaled by the opacity factor. Without an ACI map the
        /// diffuse alpha is scaled.
        /// </summary>
        private static void ApplyCoverage(Color32[] mp, Color32[] ap, bool aciRed, float factor)
        {
            if (ap == null)
            {
                if (factor >= 0.999f)
                    return;
                for (int j = 0; j < mp.Length; j++)
                {
                    Color32 mc = mp[j];
                    mc.a = (byte)Mathf.Clamp(Mathf.RoundToInt(mc.a * factor), 0, 255);
                    mp[j] = mc;
                }
                return;
            }

            int n = ap.Length;
            int transparent = 0;
            for (int i = 0; i < n; i++)
            {
                int al = aciRed ? 255 - ap[i].r : ap[i].a;
                if (al < 13)
                    transparent++;
            }
            bool fullBleed = transparent < n / 20;
            for (int i = 0; i < n; i++)
            {
                Color32 c = ap[i];
                int al = aciRed ? 255 - c.r : c.a;
                int solid = fullBleed ? 255 : Mathf.Clamp((al - 13) * 255 / 87, 0, 255);
                int na = Mathf.Clamp(Mathf.RoundToInt(solid * factor), 0, 255);
                if (aciRed)
                    c.r = (byte)(255 - na);
                else
                    c.a = (byte)na;
                ap[i] = c;
            }
        }

        /// <summary>
        /// Builds the tile: smaller distances overlap neighbouring copies, larger distances add
        /// transparent gaps around the motif.
        /// </summary>
        private static Entry BakeInternal(PropInfo decal, float dx, float dz, string key, int mask, float factor, float randomAmount, int cells)
        {
            Material mat = decal.m_material;
            Texture2D main = mat.mainTexture as Texture2D;
            Texture2D aci = GetAci(mat);
            if (main == null)
                return null;

            int w = Mathf.Max(main.width, 1);
            int h = Mathf.Max(main.height, 1);

            float s = Mathf.Min(1f, (float)MaxWorkSize / Mathf.Max(w, h));
            int wk = Mathf.Max(8, Mathf.RoundToInt(w * s));
            int hk = Mathf.Max(8, Mathf.RoundToInt(h * s));
            int nw = Mathf.Max(4, Mathf.RoundToInt(wk * dx));
            int nh = Mathf.Max(4, Mathf.RoundToInt(hk * dz));
            int big = Mathf.Max(nw, nh) * cells;
            if (big > MaxTileSize)
            {
                float k = (float)MaxTileSize / big;
                wk = Mathf.Max(8, Mathf.RoundToInt(wk * k));
                hk = Mathf.Max(8, Mathf.RoundToInt(hk * k));
                nw = Mathf.Max(4, Mathf.RoundToInt(wk * dx));
                nh = Mathf.Max(4, Mathf.RoundToInt(hk * dz));
            }

            Color32[] mp = Readback(main, wk, hk);
            if (mp == null)
                return null;
            Color32[] ap = null;
            if (aci != null)
            {
                ap = Readback(aci, wk, hk);
                if (ap == null)
                    return null;
            }
            bool aciRed = AciAlphaIsRed(ap);
            ApplyCoverage(mp, ap, aciRed, factor);

            long sr = 0, sg = 0, sb = 0;
            int cnt = 0;
            for (int i = 0; i < mp.Length; i++)
            {
                if (EffectiveAlpha(mp, ap, aciRed, i) > 128)
                {
                    sr += mp[i].r;
                    sg += mp[i].g;
                    sb += mp[i].b;
                    cnt++;
                }
            }
            bool padHasAci = ap != null;
            byte padMainA = (byte)(padHasAci && (mask & 4) == 0 ? 255 : 0);
            Color32 pad = cnt > 0
                ? new Color32((byte)(sr / cnt), (byte)(sg / cnt), (byte)(sb / cnt), padMainA)
                : new Color32(0, 0, 0, padMainA);
            byte padAciA = (byte)((mask & 2) == 0 ? 255 : 0);
            Color32 padAci = new Color32(0, 0, 0, padAciA);
            if (padHasAci)
            {
                int bestIdx = 0;
                int bestVal = -1;
                for (int i = 0; i < ap.Length; i++)
                {
                    int v = aciRed ? ap[i].r : 255 - ap[i].a;
                    if (v > bestVal)
                    {
                        bestVal = v;
                        bestIdx = i;
                    }
                }
                Color32 m = ap[bestIdx];
                byte pg = (byte)((mask & 1) != 0 ? 255 : m.g);
                padAci = aciRed ? new Color32(255, pg, m.b, padAciA) : new Color32(m.r, pg, m.b, 0);
            }

            int tw = nw * cells;
            int th = nh * cells;
            int total = tw * th;
            var outM = new Color32[total];
            for (int i = 0; i < total; i++)
                outM[i] = pad;
            Color32[] outA = null;
            if (ap != null)
            {
                outA = new Color32[total];
                for (int i = 0; i < total; i++)
                    outA[i] = padAci;
            }
            var outAlphaMap = new byte[total];

            // Placement of the copies: with several cells they are spread by best-candidate sampling
            // on a torus (no visible lattice, even far away) and blended with the regular lattice
            // by the random amount. Deterministic per key, so the look is stable.
            uint seed = 2166136261u;
            for (int ki = 0; ki < key.Length; ki++)
                seed = (seed ^ key[ki]) * 16777619u;
            if (seed == 0u)
                seed = 1u;
            int ncopy = cells * cells;
            var posX = new float[ncopy];
            var posZ = new float[ncopy];
            var flips = new bool[ncopy];
            var flipsZ = new bool[ncopy];
            if (cells > 1)
            {
                for (int ci = 0; ci < ncopy; ci++)
                {
                    float bestMin = -1f;
                    float bx = 0f;
                    float bz = 0f;
                    for (int tryIdx = 0; tryIdx < 16; tryIdx++)
                    {
                        float cx0 = NextRand(ref seed);
                        float cz0 = NextRand(ref seed);
                        float minD = float.MaxValue;
                        for (int cj = 0; cj < ci; cj++)
                        {
                            float ddx = Mathf.Abs(cx0 - posX[cj]);
                            float ddz = Mathf.Abs(cz0 - posZ[cj]);
                            if (ddx > 0.5f) ddx = 1f - ddx;
                            if (ddz > 0.5f) ddz = 1f - ddz;
                            float dd = ddx * ddx + ddz * ddz;
                            if (dd < minD)
                                minD = dd;
                        }
                        if (minD > bestMin)
                        {
                            bestMin = minD;
                            bx = cx0;
                            bz = cz0;
                        }
                    }
                    posX[ci] = bx;
                    posZ[ci] = bz;
                    flips[ci] = NextRand(ref seed) < 0.5f;
                    flipsZ[ci] = NextRand(ref seed) < 0.5f;
                }
            }

            var tx = new int[wk];
            for (int cyi = 0; cyi < cells; cyi++)
            {
                for (int cxi = 0; cxi < cells; cxi++)
                {
                    int copy = cyi * cells + cxi;
                    float fx = ((cxi + 0.5f) / cells);
                    float fz = ((cyi + 0.5f) / cells);
                    bool flip = false;
                    bool flipZ = false;
                    if (cells > 1)
                    {
                        // The lattice fades out quickly: half the slider is already (nearly) fully random.
                        float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(randomAmount / 0.6f));
                        fx = Mathf.Lerp(fx, posX[copy], t);
                        fz = Mathf.Lerp(fz, posZ[copy], t);
                        flip = randomAmount > 0.01f && flips[copy];
                        flipZ = randomAmount > 0.01f && flipsZ[copy];
                    }
                    int ox = Mathf.RoundToInt(fx * tw) - wk / 2;
                    int oy = Mathf.RoundToInt(fz * th) - hk / 2;
                    for (int sx = 0; sx < wk; sx++)
                        tx[sx] = Mod(ox + sx, tw);

                    for (int sy = 0; sy < hk; sy++)
                    {
                        int rowDst = Mod(oy + sy, th) * tw;
                        int rowSrc = (flipZ ? hk - 1 - sy : sy) * wk;
                        for (int sx = 0; sx < wk; sx++)
                        {
                            int si = rowSrc + (flip ? wk - 1 - sx : sx);
                            byte a = EffectiveAlpha(mp, ap, aciRed, si);
                            if (a == 0)
                                continue;
                            int di = rowDst + tx[sx];
                            byte da = outAlphaMap[di];

                            if (da == 0 || a == 255)
                            {
                                outM[di] = mp[si];
                                if (ap != null)
                                    outA[di] = ap[si];
                                outAlphaMap[di] = a;
                            }
                            else
                            {
                                float sa = a / 255f;
                                float dal = da / 255f;
                                float oa = sa + dal * (1f - sa);
                                float inv = 1f / oa;
                                float ws = sa * inv;
                                float wd = dal * (1f - sa) * inv;
                                byte oaB = (byte)Mathf.Min(255, (int)(oa * 255f + 0.5f));

                                Color32 s0 = mp[si];
                                Color32 d0 = outM[di];
                                outM[di] = new Color32(
                                    (byte)(s0.r * ws + d0.r * wd + 0.5f),
                                    (byte)(s0.g * ws + d0.g * wd + 0.5f),
                                    (byte)(s0.b * ws + d0.b * wd + 0.5f),
                                    ap != null ? (byte)255 : oaB);

                                if (ap != null)
                                {
                                    Color32 sA = ap[si];
                                    Color32 dA = outA[di];
                                    byte r = aciRed ? (byte)(255 - oaB) : (byte)(sA.r * ws + dA.r * wd + 0.5f);
                                    byte g = (byte)(sA.g * ws + dA.g * wd + 0.5f);
                                    byte b = (byte)(sA.b * ws + dA.b * wd + 0.5f);
                                    byte aa = aciRed ? (byte)Mathf.Max(sA.a, dA.a) : oaB;
                                    outA[di] = new Color32(r, g, b, aa);
                                }
                                outAlphaMap[di] = oaB;
                            }
                        }
                    }
                }
            }

            int visible = 0;
            for (int i = 0; i < total; i++)
            {
                if (outAlphaMap[i] > 12)
                    visible++;
            }
            if (visible < total / 200 + 1)
            {
                Log.Warning("baked tile for '" + decal.name + "' is empty; using native distance.");
                return null;
            }

            Log.Message("baked distance tile '" + decal.name + "' d=" + dx.ToString("0.00") + "x" + dz.ToString("0.00") + " opacity=" + factor.ToString("0.00")
                + " native=" + w + "x" + h + " motif=" + wk + "x" + hk + " tile=" + tw + "x" + th + " cells=" + cells
                + " aci=" + (aci != null ? (aciRed ? "alpha-in-R" : "alpha-in-A") : "none")
                + " visible=" + (100f * visible / total).ToString("0.0") + "%");

            var entry = new Entry { key = key };
            entry.main = MakeTexture(tw, th, outM, decal.name + "_dist" + key);
            if (outA != null)
                entry.alpha = MakeTexture(tw, th, outA, decal.name + "_distA" + key);
            entry.bytes = (long)tw * th * 4L * 4L / 3L * (outA != null ? 2L : 1L);
            return entry;
        }

        /// <summary>Creates a texture from pixels with repeat wrapping and bilinear filtering.</summary>
        private static Texture2D MakeTexture(int w, int h, Color32[] px, string name)
        {
            var t = new Texture2D(w, h, TextureFormat.ARGB32, true);
            t.SetPixels32(px);
            t.wrapMode = TextureWrapMode.Repeat;
            t.filterMode = FilterMode.Trilinear;
            t.anisoLevel = 4;
            t.name = name;
            t.Apply(true, true);
            return t;
        }

        /// <summary>Destroys the textures of a tile and removes it from the cache.</summary>
        private static void RemoveEntry(Entry e)
        {
            cache.Remove(e.key);
            if (e.main != null) byTexture.Remove(e.main);
            if (e.alpha != null) byTexture.Remove(e.alpha);
            if (e.main != null) UnityEngine.Object.Destroy(e.main);
            if (e.alpha != null) UnityEngine.Object.Destroy(e.alpha);
        }

        /// <summary>
        /// Evicts the least recently used tiles while the cache is over its limits (never the tile
        /// in use).
        /// </summary>
        private static void Trim(Entry keep)
        {
            while (true)
            {
                long bytes = 0;
                foreach (KeyValuePair<string, Entry> kv in cache)
                    bytes += kv.Value.bytes;
                if (cache.Count <= SoftCacheEntries && bytes <= SoftCacheBytes)
                    return;

                // Over the limits (for example while a slider is dragged and every step bakes a new
                // tile): everything that was not drawn in the last few frames goes at once.
                int idleNeeded = bytes > SoftCacheBytes || cache.Count > SoftCacheEntries * 2 ? 3 : IdleFramesBeforeEvict;
                Entry oldest = null;
                foreach (KeyValuePair<string, Entry> kv in cache)
                {
                    Entry c = kv.Value;
                    if (c == keep || Time.frameCount - c.lastFrame < idleNeeded)
                        continue;
                    if (oldest == null || c.lastFrame < oldest.lastFrame)
                        oldest = c;
                }
                if (oldest == null)
                    return;
                RemoveEntry(oldest);
            }
        }

        /// <summary>Destroys every baked tile.</summary>
        public static void Clear()
        {
            var all = new List<Entry>(cache.Values);
            foreach (Entry e in all)
                RemoveEntry(e);
            cache.Clear();
            byTexture.Clear();
            failed.Clear();
        }
    }
}
