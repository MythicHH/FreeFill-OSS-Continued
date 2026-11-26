namespace FreeFill.Data
{
    /// <summary>Which road edge a fill is drawn from; smart detection keeps the fill out of the road up to that edge.</summary>
    public enum RoadEdge
    {
        // Outer edge of the pavement (the default).
        Pavement = 0,

        // Outer edge of the brown ruined ground strip around roads and road ends.
        Ruin = 1
    }
}
