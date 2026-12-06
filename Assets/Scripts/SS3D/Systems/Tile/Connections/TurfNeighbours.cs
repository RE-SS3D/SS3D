using UnityEngine;

namespace SS3D.Systems.Tile.Connections
{
    /// <summary>
    /// What a Turf object coming or going reshapes beside it: the airlock floors that copy its floor
    /// (<see cref="AirlockFloorSides"/>), and the objects on other layers that join it, such as the dual-grid grille
    /// (<see cref="IFollowsTurfNeighbours"/>). <see cref="TileMap"/> calls it after a place and a clear.
    /// </summary>
    public static class TurfNeighbours
    {
        /// <summary>After <paramref name="placed"/> went up on Turf.</summary>
        public static void RefreshBeside(TileMap map, PlacedTileObject placed)
        {
            AirlockFloorSides.RefreshDoorsBeside(map, placed);
            foreach (Vector2Int cell in TileFootprint.WorldCells(placed))
                map.AdjacencyEngine.QueueTurfFollowers(new Vector3(cell.x, 0f, cell.y));

            map.AdjacencyEngine.ProcessQueue();
        }

        /// <summary>After a clear on <paramref name="cell"/>; <paramref name="turf"/> when it was a Turf object that went.</summary>
        public static void RefreshAt(TileMap map, Vector3 cell, bool turf)
        {
            AirlockFloorSides.RefreshDoorsBeside(map, cell);
            if (!turf)
                return;

            map.AdjacencyEngine.QueueTurfFollowers(cell);
            map.AdjacencyEngine.ProcessQueue();
        }
    }
}
