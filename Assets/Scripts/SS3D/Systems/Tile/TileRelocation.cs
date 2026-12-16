using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// Moves a placed one-cell object's registration to another tile without respawning it, so a machine keeps its stock and
    /// its state. Dragging alone leaves an object registered where it was placed; securing it calls this
    /// (Documents/architecture/systems/dragging.md).
    /// </summary>
    public static class TileRelocation
    {
        public static Vector2Int CellAt(Vector3 position) => TileCoord.At(position).Grid;

        /// <summary>Whether <paramref name="placed"/> may be registered on <paramref name="cell"/>: its own tile, or one it could be built on.</summary>
        public static bool CanStandOn(TileMap map, PlacedTileObject placed, Vector2Int cell)
        {
            if (map == null || placed == null || placed.tileObjectSO == null || placed.tileObjectSO.IsMultiTile)
            {
                return false;
            }

            if (cell == placed.WorldOrigin)
            {
                return true;
            }

            // Without a chunk there is no floor, and the build check has nothing to fail on.
            Vector3 world = new(cell.x, 0f, cell.y);
            return map.TryGetTileLocations(world, out _)
                && map.EvaluateBuild(placed.tileObjectSO, world, placed.Direction, replaceExisting: false).Length == 0;
        }

        /// <summary>Server: registers <paramref name="placed"/> on <paramref name="cell"/> and stands it on that tile's centre.</summary>
        public static bool TryMove(TileMap map, PlacedTileObject placed, Vector2Int cell)
        {
            if (!TryRegister(map, placed, cell))
            {
                return false;
            }

            placed.transform.position = placed.tileObjectSO.GetPlacedWorldPosition(new Vector3(cell.x, 0f, cell.y));
            return true;
        }

        /// <summary>Server: registers <paramref name="placed"/> on <paramref name="cell"/> without moving it (<see cref="SS3D.Systems.Furniture.DragTileFollower"/>).</summary>
        public static bool TryRegister(TileMap map, PlacedTileObject placed, Vector2Int cell)
        {
            if (!CanStandOn(map, placed, cell))
            {
                return false;
            }

            if (cell != placed.WorldOrigin)
            {
                // The map's "client" pair is plain registration: in or out of the tile, with the observers told.
                map.RemoveClientPlacedObject(placed);
                placed.ServerSetWorldOrigin(cell);
                map.AddClientPlacedObject(placed);
            }

            return true;
        }
    }
}
