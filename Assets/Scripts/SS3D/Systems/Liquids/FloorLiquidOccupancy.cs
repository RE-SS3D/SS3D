using SS3D.Systems.Tile;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// What a tile's occupancy is to liquid on the floor, by atmos's rules: a wall or window closes a tile, a tile with no
    /// plenum is space, and an edge is shut where either tile blocks it (a closed door blocks all four of its own). The
    /// station's terrain (<see cref="TileFloorLiquidTerrain"/>) reads the tilemap through these, and a test reads its own.
    /// </summary>
    public static class FloorLiquidOccupancy
    {
        /// <param name="found">Whether the tilemap has the tile: one it hasn't is space.</param>
        public static FloorLiquidTileKind KindOf(bool found, in TileOccupancy occupancy)
        {
            if (!found)
            {
                return FloorLiquidTileKind.Space;
            }

            if (occupancy.HasWall && !occupancy.IsDoor)
            {
                return FloorLiquidTileKind.Wall;
            }

            return occupancy.HasPlenum ? FloorLiquidTileKind.Floor : FloorLiquidTileKind.Space;
        }

        /// <summary>Whether liquid can pass from a tile out at <paramref name="side"/> into the next: neither blocks that edge.</summary>
        public static bool IsOpen(bool ownFound, in TileOccupancy own, bool nextFound, in TileOccupancy next, int side)
        {
            // Edge bits run N, E, S, W: the same order as the sides here.
            return !(ownFound && (own.BlockedEdges & (1 << side)) != 0)
                   && !(nextFound && (next.BlockedEdges & (1 << ((side + 2) % 4))) != 0);
        }
    }
}
