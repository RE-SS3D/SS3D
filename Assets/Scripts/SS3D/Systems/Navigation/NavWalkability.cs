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

            // A carp swims through a window frame whose glass is gone, as the air does (owner, 2026-12-12); a person can't.
            if (occupancy.IsEmptyWindowFrame)
            {
                return mode == NavMode.Flyer;
            }

            // A wall, window, girder or shut door; BlockedEdges is the airflow mask, so it can't say this alone.
            if (occupancy.IsBarrier)
            {
                return false;
            }

            // A walker goes round solid furniture and under tables (npcs.md §8), a roller round both (bots.md §3a); a flyer goes over both.
            return mode == NavMode.Flyer
                || (occupancy.HasPlenum && !(mode == NavMode.Roller ? occupancy.BlocksRoller : occupancy.BlocksWalker));
        }

        /// <summary>
        /// A tile a creature can bite its way through (npcs.md §5, /tg/ carp <c>allowed_obstacle_targets</c>): a closed door or a
        /// glazed window. Never a wall or a girder.
        /// </summary>
        public static bool IsBreakable(bool hasCell, in TileOccupancy occupancy)
        {
            return hasCell && (occupancy.IsWindow || occupancy.IsShutDoor);
        }
    }
}
