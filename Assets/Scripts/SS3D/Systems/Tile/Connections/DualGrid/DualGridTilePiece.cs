namespace SS3D.Systems.Tile.Connections.DualGrid
{
    /// <summary>
    /// A whole-tile frame (<see cref="DualGridWallKit.TileFrameOf"/>): a kit that has them draws one per tile, picked by
    /// the sides its quarters join and turned 90° clockwise per step (<see cref="DualGridWallMeshes.TileFrameOf"/>),
    /// instead of its quarters' frames. The glass panel's grille is drawn so (owner, 2026-12-04): the artist's pieces have
    /// a post in the middle of the corner, junction and cross but none in the straight piece's, which quarters can't
    /// share. Each is authored with the arms below, pivot at the tile centre, and exported as <c>Tile_I</c>,
    /// <c>Tile_L</c>, <c>Tile_T</c> and <c>Tile_X</c>. The values index <see cref="DualGridWallKit"/> and are serialized:
    /// append only.
    /// </summary>
    public enum DualGridTilePiece : byte
    {
        /// <summary>Runs east–west: a straight run, a run's end, a lone wall.</summary>
        Straight = 0,
        /// <summary>Joins north and east.</summary>
        Corner = 1,
        /// <summary>Joins west, north and east.</summary>
        Junction = 2,
        /// <summary>Joins all four sides.</summary>
        Cross = 3,
    }
}
