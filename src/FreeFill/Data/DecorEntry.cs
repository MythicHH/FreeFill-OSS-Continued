namespace FreeFill.Data
{
    /// <summary>Where a decoration goes: along the edge of the fill or spread over its inside.</summary>
    public enum DecorZone
    {
        Edge = 0,
        Fill = 1
    }

    /// <summary>One decoration of a fill: an asset and how it is placed.</summary>
    public sealed class DecorEntry
    {
        public DecorZone Zone;
        public DecorKind Kind = DecorKind.None;
        public string Name;

        // Distance between objects (metres): along the edge, or between the rows and columns inside the fill.
        public float Spacing = 8f;

        // Edge only: offset from the edge (metres), positive = outwards.
        public float Offset;

        // How far objects wander from their regular position (0..1 of the spacing); not used for networks.
        public float Jitter;

        // Rotation of props (degrees): relative to the edge direction on the edge, absolute inside.
        public float Rotation;

        // Networks: draw them the other way round (a network with a front side faces the other way).
        public bool Invert;

        /// <summary>True when an asset has been chosen.</summary>
        public bool HasAsset
        {
            get { return Kind != DecorKind.None && !string.IsNullOrEmpty(Name); }
        }

        public DecorEntry Clone()
        {
            var c = new DecorEntry();
            c.Zone = Zone;
            c.Kind = Kind;
            c.Name = Name;
            c.Spacing = Spacing;
            c.Offset = Offset;
            c.Jitter = Jitter;
            c.Rotation = Rotation;
            c.Invert = Invert;
            return c;
        }
    }
}
