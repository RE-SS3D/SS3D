using SS3D.Systems.Tile;

namespace SS3D.Systems.Navigation
{
    /// <summary>Whether a mover can be in a tile, from the tile's occupancy (npcs.md §4).</summary>
    public static class NavWalkability
    {
        /// <param name="hasCell">False where the map has no chunk: open space.</param>
        public static bool IsPassable(bool hasCell, in TileOccupancy occupancy, NavMode mode)
        {
            if (!hasCell)
            {
                return mode == NavMode.Flyer;
            }

            // A wall, window or girder fills its tile; BlockedEdges is the airflow mask, so it can't say this alone.
            if (occupancy.HasWall)
            {
                return false;
            }

            // TileOccupancyEvaluator blocks all four edges of a closed door and none of an open one.
            if (occupancy.IsDoor && occupancy.BlockedEdges != 0)
            {
                return false;
            }

            return mode == NavMode.Flyer || occupancy.HasPlenum;
        }
    }
}
