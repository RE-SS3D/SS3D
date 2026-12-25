namespace SS3D.Systems.Tile
{
    /// <summary>A glass pane's cut: square at both ends, or fitted to the pane it meets at a corner (<see cref="GlassPaneRules.PieceFor"/>).</summary>
    public enum GlassPanePiece
    {
        Alone,
        CornerRight,
        CornerLeft,
        CornerBoth,
    }
}
