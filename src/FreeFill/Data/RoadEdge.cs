namespace FreeFill.Data
{
    /// <summary>
    /// Which edge of a road a fill is drawn from. Smart detection then keeps the fill out of the
    /// road up to that edge and fits corners to it.
    /// </summary>
    public enum RoadEdge
    {
        // Outer edge of the pavement (the default).
        Pavement = 0,

        // Edge of the road surface itself, inside the pavement.
        Road = 1,

        // Outer edge of the brown ruined ground strip around roads and road ends.
        Ruin = 2
    }
}
