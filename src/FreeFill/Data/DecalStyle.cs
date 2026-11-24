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

        // Which road edge smart detection uses (set by what the fill was drawn from).
        public RoadEdge EdgeLevel = RoadEdge.Pavement;

        // Border decoration: a prop, tree or network placed along the edge of the fill.
        public DecorKind DecorKind = DecorKind.None;

        // Asset name of the decoration.
        public string DecorName;

        // Distance between decorations along the edge (metres).
        public float DecorSpacing = 8f;

        // Offset from the edge (metres): positive moves outwards, negative inwards.
        public float DecorOffset;

        // Rotation of props relative to the edge direction (degrees).
        public float DecorRotation;

        // Fade: the decal dithers out into the ground beyond the edge of the fill.
        public bool Fade;

        // Width of the fade band (metres).
        public float FadeWidth = 4f;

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
            EdgeLevel = o.EdgeLevel;
            DecorKind = o.DecorKind;
            DecorName = o.DecorName;
            DecorSpacing = o.DecorSpacing;
            DecorOffset = o.DecorOffset;
            DecorRotation = o.DecorRotation;
            Fade = o.Fade;
            FadeWidth = o.FadeWidth;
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
