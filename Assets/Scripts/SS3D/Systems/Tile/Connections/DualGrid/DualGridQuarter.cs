namespace SS3D.Systems.Tile.Connections.DualGrid
{
    /// <summary>
    /// The pieces a dual-grid wall tile is drawn from. A tile draws four, one per corner, each picked by
    /// <see cref="DualGridQuarterPicker"/>; every piece is authored in the tile's north-east quadrant (pivot at the tile
    /// centre) and turned 90° clockwise per corner. Cut by <c>Tools/split_wall_quarters.py</c>, exported by
    /// <c>Tools/export_dual_grid_walls.py</c>. The values index <see cref="DualGridWallKit"/> and are serialized: append only.
    /// </summary>
    public enum DualGridQuarter : byte
    {
        /// <summary>Neither side neighbour is a wall: a lone wall or the outside of a corner.</summary>
        Outer = 0,
        /// <summary>The end of a straight run going east: west is a wall, north, east and south aren't.</summary>
        EndE = 1,
        /// <summary>The end of a straight run going north: south is a wall, north, east and west aren't.</summary>
        EndN = 2,
        /// <summary>East is a wall, north isn't.</summary>
        EdgeE = 3,
        /// <summary>North is a wall, east isn't.</summary>
        EdgeN = 4,
        /// <summary>As <see cref="EdgeE"/>, against a wall of another kind: the glass stops at a post.</summary>
        PostE = 5,
        /// <summary>As <see cref="EdgeN"/>, against a wall of another kind.</summary>
        PostN = 6,
        /// <summary>North and east are walls, the diagonal between them isn't.</summary>
        Inner = 7,
        /// <summary>As <see cref="Inner"/>, with the east neighbour of another kind.</summary>
        InnerPostE = 8,
        /// <summary>As <see cref="Inner"/>, with the north neighbour of another kind.</summary>
        InnerPostN = 9,
        /// <summary>As <see cref="Inner"/>, with both side neighbours of another kind.</summary>
        InnerPostNE = 10,
        /// <summary>North, east and the diagonal are walls: a flat top.</summary>
        Fill = 11,
        /// <summary>Wall End alone, drawn on top of a quarter whose east side is an airlock: the wall closes itself there.</summary>
        CapE = 12,
        /// <summary>As <see cref="CapE"/>, for a north side.</summary>
        CapN = 13,
    }
}
