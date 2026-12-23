using UnityEngine;

namespace FreeFill.Data
{
    /// <summary>
    /// How a fill looks and how it treats what is underneath: decal, colour, alpha, size, texture
    /// angle, distance, smart detection and override.
    /// </summary>
    public class DecalStyle
    {
        // Kind of fill (only decals are supported).
        public FillStyleType Type = FillStyleType.Decal;

        // Name of the decal asset.
        public string DecalName;

        // Custom colour (red, green, blue), or null to keep the decal's own colour.
        public Color32? Color;

        // Opacity of the decal, 255 = fully opaque. It is baked into the tile coverage.
        public byte Alpha = 255;

        // Independent stretch of the texture along its two axes (X and Z); 1 = unchanged. Old saves
        // stored their single size here, which still works as an equal stretch.
        public Vector2 Tiling = Vector2.one;

        // Uniform scale applied on top of the X and Z stretch (the final result is scaled by it).
        public float Scale = 1f;

        // Amount of random placement (0..1) of the repeats, so decals such as flowers look natural.
        public float RandomSpread;

        // Texture rotation in degrees; it is changed with the rotate circle in the centre of the
        // fill.
        public float Angle;

        // Distance between repeats: below 1 the copies overlap, above 1 transparent gaps appear.
        public float Spacing = 1f;

        // Spacing along the texture's Z axis (Spacing is the X one); the panel's master slider sets both.
        public float SpacingZ = 1f;

        // Random placement is on: X and Z spacing are kept (and shown) but not used, the repeats
        // are placed randomly by RandomSpread instead.
        public bool RandomOn;

        /// <summary>Spacing that is actually applied (X, Z).</summary>
        public Vector2 EffectiveSpacing
        {
            get { return RandomOn ? Vector2.one : new Vector2(Spacing, SpacingZ); }
        }

        /// <summary>Random amount that is actually applied (0..1).</summary>
        public float EffectiveRandom
        {
            get { return RandomOn ? RandomSpread : 0f; }
        }

        // Smart detection: with it on the fill is routed around roads, buildings and earlier fills
        // (or, with Override, corners are fitted to the pavement). With it off the fill is simply
        // drawn where it was placed and nothing is detected or changed.
        public bool SmartDetection = true;

        // Override textures: the fill is drawn over everything underneath (other fills, and with
        // smart detection roads and buildings). When off it does not cover anything already there.
        public bool Override = false;

        // How many decals are drawn along X and Z (counted in the decal's own axes from the corner of the fill; 0 = as many as fit).
        public int GridCountX;
        public int GridCountZ;

        // Decorations along the edge and inside of the fill (any number).
        public readonly System.Collections.Generic.List<DecorEntry> Decors = new System.Collections.Generic.List<DecorEntry>();

        public DecalStyle()
        {
        }

        /// <summary>
        /// Copies every field from another style (CurrentStyle is a shared instance, so it is
        /// updated in place).
        /// </summary>
        public void CopyFrom(DecalStyle o)
        {
            if (o == null)
                return;
            Type = FillStyleType.Decal;
            DecalName = o.DecalName;
            Color = o.Color;
            Alpha = o.Alpha;
            Tiling = o.Tiling;
            Scale = o.Scale;
            RandomSpread = o.RandomSpread;
            Angle = o.Angle;
            Spacing = o.Spacing;
            SpacingZ = o.SpacingZ;
            RandomOn = o.RandomOn;
            SmartDetection = o.SmartDetection;
            Override = o.Override;
            GridCountX = o.GridCountX;
            GridCountZ = o.GridCountZ;
            Decors.Clear();
            for (int i = 0; i < o.Decors.Count; i++)
                Decors.Add(o.Decors[i].Clone());
        }

        /// <summary>Independent copy of this style.</summary>
        public DecalStyle Clone()
        {
            var c = new DecalStyle();
            c.CopyFrom(this);
            return c;
        }
    }
}
