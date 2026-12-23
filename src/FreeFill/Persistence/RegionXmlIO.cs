using System.Collections.Generic;
using System.Globalization;
using FreeFill.Data;
using UnityEngine;

namespace FreeFill.Persistence
{
    /// <summary>XML reading and writing of fills and styles (savegame and recovery files).</summary>
    public static class RegionXmlIO
    {
        /// <summary>Writes every fill (points, curve handles, style) below the given element.</summary>
        public static void Save(System.Xml.XmlElement root, List<FillRegion> regions)
        {
            var doc = root.OwnerDocument;

            foreach (FillRegion region in regions)
            {
                var regionEl = doc.CreateElement("Region");
                regionEl.SetAttribute("curves", "0");
                regionEl.SetAttribute("subdiv", region.CurveSubdiv.ToString());

                foreach (Vector3 p in region.Points)
                {
                    var pEl = doc.CreateElement("P");
                    pEl.SetAttribute("x", Float(p.x));
                    pEl.SetAttribute("y", Float(p.y));
                    pEl.SetAttribute("z", Float(p.z));
                    regionEl.AppendChild(pEl);
                }

                region.EnsureHandles();
                for (int hi = 0; hi < region.Handles.Count; hi++)
                {
                    if (!region.Handles[hi].HasValue)
                        continue;
                    Vector3 hv = region.Handles[hi].Value;
                    var hEl = doc.CreateElement("H");
                    hEl.SetAttribute("e", hi.ToString(CultureInfo.InvariantCulture));
                    hEl.SetAttribute("x", Float(hv.x));
                    hEl.SetAttribute("y", Float(hv.y));
                    hEl.SetAttribute("z", Float(hv.z));
                    regionEl.AppendChild(hEl);
                }

                DecalStyle s = region.Style;
                var styleEl = doc.CreateElement("Style");
                WriteStyle(styleEl, s);

                regionEl.AppendChild(styleEl);
                root.AppendChild(regionEl);
            }
        }

        /// <summary>
        /// Reads fills below the given element into the list and returns how many were loaded. Old
        /// saves with whole-polygon smoothing are converted to plain vertices.
        /// </summary>
        public static int Load(System.Xml.XmlElement root, List<FillRegion> into)
        {
            int count = 0;
            foreach (System.Xml.XmlNode node in root.ChildNodes)
            {
                var regionEl = node as System.Xml.XmlElement;
                if (regionEl == null || regionEl.Name != "Region")
                    continue;

                FillRegion region = new FillRegion();
                bool legacyCurves = ParseInt(regionEl.GetAttribute("curves")) != 0;
                region.CurveSubdiv = ParseInt(regionEl.GetAttribute("subdiv"), 4);
                if (region.CurveSubdiv < 1) region.CurveSubdiv = 1;
                if (region.CurveSubdiv > 32) region.CurveSubdiv = 32;

                foreach (System.Xml.XmlNode pNode in regionEl.ChildNodes)
                {
                    var pEl = pNode as System.Xml.XmlElement;
                    if (pEl == null || pEl.Name != "P")
                        continue;
                    region.Points.Add(new Vector3(
                        ParseFloat(pEl.GetAttribute("x")),
                        ParseFloat(pEl.GetAttribute("y")),
                        ParseFloat(pEl.GetAttribute("z"))));
                }

                region.EnsureHandles();
                foreach (System.Xml.XmlNode hNode in regionEl.ChildNodes)
                {
                    var hEl = hNode as System.Xml.XmlElement;
                    if (hEl == null || hEl.Name != "H")
                        continue;
                    int he = ParseInt(hEl.GetAttribute("e"), -1);
                    if (he < 0 || he >= region.Handles.Count)
                        continue;
                    region.Handles[he] = new Vector3(
                        ParseFloat(hEl.GetAttribute("x")),
                        ParseFloat(hEl.GetAttribute("y")),
                        ParseFloat(hEl.GetAttribute("z")));
                }

                if (legacyCurves && region.Points.Count >= 3 && region.CurveSubdiv > 1)
                {
                    region.Points = Geometry.CurveUtil.SubdivideClosed(new List<Vector3>(region.Points), region.CurveSubdiv);
                    region.Handles = new List<Vector3?>();
                    region.EnsureHandles();
                }

                var styleEl = regionEl["Style"];
                if (styleEl != null)
                    region.Style = ReadStyle(styleEl);

                if (region.IsValid)
                {
                    region.Dirty = true;
                    into.Add(region);
                    count++;
                }
            }
            return count;
        }

        /// <summary>Writes a style as attributes.</summary>
        public static void WriteStyle(System.Xml.XmlElement styleEl, DecalStyle s)
        {
            styleEl.SetAttribute("type", "0");
            styleEl.SetAttribute("decal", s.DecalName ?? string.Empty);
            styleEl.SetAttribute("tilingX", Float(s.Tiling.x));
            styleEl.SetAttribute("tilingY", Float(s.Tiling.y));
            styleEl.SetAttribute("spacingZ", Float(s.SpacingZ));
            styleEl.SetAttribute("randomOn", s.RandomOn ? "1" : "0");
            styleEl.SetAttribute("scale", Float(s.Scale));
            styleEl.SetAttribute("random", Float(s.RandomSpread));
            styleEl.SetAttribute("angle", Float(s.Angle));
            styleEl.SetAttribute("spacing", Float(s.Spacing));
            styleEl.SetAttribute("alpha", s.Alpha.ToString(CultureInfo.InvariantCulture));
            styleEl.SetAttribute("smart", s.SmartDetection ? "1" : "0");
            styleEl.SetAttribute("override", s.Override ? "1" : "0");
            styleEl.SetAttribute("gridX", s.GridCountX.ToString(CultureInfo.InvariantCulture));
            styleEl.SetAttribute("gridZ", s.GridCountZ.ToString(CultureInfo.InvariantCulture));
            for (int di = 0; di < s.Decors.Count; di++)
            {
                DecorEntry d = s.Decors[di];
                var de = styleEl.OwnerDocument.CreateElement("Decor");
                de.SetAttribute("zone", ((int)d.Zone).ToString(CultureInfo.InvariantCulture));
                de.SetAttribute("kind", ((int)d.Kind).ToString(CultureInfo.InvariantCulture));
                de.SetAttribute("name", d.Name ?? string.Empty);
                de.SetAttribute("spacing", Float(d.Spacing));
                de.SetAttribute("offset", Float(d.Offset));
                de.SetAttribute("jitter", Float(d.Jitter));
                de.SetAttribute("rotation", Float(d.Rotation));
                de.SetAttribute("invert", d.Invert ? "1" : "0");
                styleEl.AppendChild(de);
            }

            if (s.Color.HasValue)
            {
                Color32 c = s.Color.Value;
                styleEl.SetAttribute("colorR", c.r.ToString());
                styleEl.SetAttribute("colorG", c.g.ToString());
                styleEl.SetAttribute("colorB", c.b.ToString());
            }
        }

        /// <summary>Reads a style; missing attributes fall back to defaults so old files keep loading.</summary>
        public static DecalStyle ReadStyle(System.Xml.XmlElement styleEl)
        {
            var s = new DecalStyle();
            s.Type = FillStyleType.Decal;
            s.DecalName = styleEl.GetAttribute("decal");
            s.Tiling = new Vector2(
                ParseFloat(styleEl.GetAttribute("tilingX"), 1f),
                ParseFloat(styleEl.GetAttribute("tilingY"), 1f));
            s.Scale = Mathf.Clamp(ParseFloat(styleEl.GetAttribute("scale"), 1f), 0.05f, 10f);
            s.RandomSpread = Mathf.Clamp01(ParseFloat(styleEl.GetAttribute("random"), 0f));
            s.Angle = ParseFloat(styleEl.GetAttribute("angle"));
            s.Spacing = ParseFloat(styleEl.GetAttribute("spacing"), 1f);
            if (s.Spacing <= 0f) s.Spacing = 1f;
            s.SpacingZ = ParseFloat(styleEl.GetAttribute("spacingZ"), s.Spacing);
            if (s.SpacingZ <= 0f) s.SpacingZ = s.Spacing;
            s.RandomOn = ParseInt(styleEl.GetAttribute("randomOn"), 0) != 0;
            s.Alpha = (byte)Mathf.Clamp(ParseInt(styleEl.GetAttribute("alpha"), 255), 0, 255);

            // Older files stored the pavement fit as "pavementFit"; saves from before smart detection
            // keep working.
            bool legacyGrow = ParseFloat(styleEl.GetAttribute("edgeGrow"), 0.1f) > 0.001f;
            int legacyFit = ParseInt(styleEl.GetAttribute("pavementFit"), legacyGrow ? 1 : 0);
            s.SmartDetection = ParseInt(styleEl.GetAttribute("smart"), legacyFit) != 0;
            s.Override = ParseInt(styleEl.GetAttribute("override"), 0) != 0;
            s.GridCountX = Mathf.Clamp(ParseInt(styleEl.GetAttribute("gridX"), 0), 0, 200);
            s.GridCountZ = Mathf.Clamp(ParseInt(styleEl.GetAttribute("gridZ"), 0), 0, 200);
            s.Decors.Clear();
            foreach (System.Xml.XmlNode node in styleEl.ChildNodes)
            {
                System.Xml.XmlElement de = node as System.Xml.XmlElement;
                if (de == null || de.Name != "Decor")
                    continue;
                var d = new DecorEntry();
                d.Zone = ParseInt(de.GetAttribute("zone"), 0) == 1 ? DecorZone.Fill : DecorZone.Edge;
                int dk = ParseInt(de.GetAttribute("kind"), 0);
                d.Kind = dk >= 1 && dk <= 3 ? (DecorKind)dk : DecorKind.None;
                d.Name = de.GetAttribute("name");
                d.Spacing = Mathf.Clamp(ParseFloat(de.GetAttribute("spacing"), 8f), 1f, 64f);
                d.Offset = Mathf.Clamp(ParseFloat(de.GetAttribute("offset"), 0f), -10f, 10f);
                d.Jitter = Mathf.Clamp01(ParseFloat(de.GetAttribute("jitter"), d.Zone == DecorZone.Fill ? 0.5f : 0f));
                d.Rotation = ParseFloat(de.GetAttribute("rotation"), 0f);
                d.Invert = ParseInt(de.GetAttribute("invert"), 0) != 0;
                s.Decors.Add(d);
            }

            string cr = styleEl.GetAttribute("colorR");
            if (!string.IsNullOrEmpty(cr))
            {
                s.Color = new Color32(
                    (byte)ParseInt(styleEl.GetAttribute("colorR")),
                    (byte)ParseInt(styleEl.GetAttribute("colorG")),
                    (byte)ParseInt(styleEl.GetAttribute("colorB")),
                    (byte)255);
            }
            return s;
        }

        /// <summary>Culture-independent float formatting.</summary>
        private static string Float(float v)
        {
            return v.ToString("R", CultureInfo.InvariantCulture);
        }

        /// <summary>Culture-independent float parsing with a default for bad input.</summary>
        public static float ParseFloat(string s, float def = 0f)
        {
            float v;
            if (float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                return v;
            return def;
        }

        /// <summary>Integer parsing with a default for bad input.</summary>
        public static int ParseInt(string s, int def = 0)
        {
            int v;
            if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v))
                return v;
            return def;
        }
    }
}
