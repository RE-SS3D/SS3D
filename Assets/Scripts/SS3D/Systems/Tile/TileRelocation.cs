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
        /// <summary>The cell of <paramref name="map"/> (the station without one) a world position falls in.</summary>
        public static Vector2Int CellAt(TileMap map, Vector3 position) => map != null
            ? TileCoord.At(map.Frame.ToMap(position), map.MapId).Grid
            : TileCoord.At(position, TileMapRegistry.StationId).Grid;

        /// <summary>Whether <paramref name="placed"/> may be registered on <paramref name="cell"/>: its own tile, or one it could be built on (its own tile too, once it is lifted).</summary>
        public static bool CanStandOn(TileMap map, PlacedTileObject placed, Vector2Int cell)
        {
            if (map == null || placed == null || placed.tileObjectSO == null || placed.tileObjectSO.IsMultiTile)
            {
                return false;
            }

            if (cell == placed.WorldOrigin && !placed.IsLifted)
            {
                return true;
            }

            // Without a chunk there is no floor, and the build check has nothing to fail on.
            Vector3 world = new(cell.x, 0f, cell.y);
            return map.TryGetTileLocations(world, out _)
                && map.EvaluateBuild(placed.tileObjectSO, world, placed.Direction, replaceExisting: false).Length == 0;
        }

        /// <summary>
        /// The tile a building step on <paramref name="placed"/> works on. A bolted object is on its own tile; a loose one stays
        /// registered where it was put down until it is bolted, so after a drag it is the tile under it now, if it could be
        /// registered there. False when it couldn't.
        /// </summary>
        public static bool TryGetWorkCell(TileMap map, PlacedTileObject placed, bool anchored, Vector3 position, out Vector2Int cell)
        {
            cell = placed.WorldOrigin;
            if (anchored)
            {
                return true;
            }

            Vector2Int here = CellAt(map, position);
            if (here == cell)
            {
                return true;
            }

            cell = here;
            return CanStandOn(map, placed, here);
        }

        /// <summary>Server: <see cref="TryGetWorkCell"/>, then registers <paramref name="placed"/> there without moving it.</summary>
        public static bool TryRegisterAtWorkCell(TileMap map, PlacedTileObject placed, bool anchored, Vector3 position) =>
            TryGetWorkCell(map, placed, anchored, position, out Vector2Int cell)
            && (cell == placed.WorldOrigin || TryRegister(map, placed, cell));

        /// <summary>Server: registers <paramref name="placed"/> on <paramref name="cell"/> and stands it on that tile's centre.</summary>
        public static bool TryMove(TileMap map, PlacedTileObject placed, Vector2Int cell)
        {
            if (!TryRegister(map, placed, cell))
            {
                return false;
            }

            placed.transform.position = map.Frame.ToWorld(StandingPosition(map, placed));
            return true;
        }

        /// <summary>Server: takes <paramref name="placed"/> off its tile, which is free again, and leaves the object alone: a body carries it.</summary>
        public static bool TryLift(TileMap map, PlacedTileObject placed)
        {
            if (map == null || placed == null || placed.tileObjectSO == null || placed.tileObjectSO.IsMultiTile || placed.IsLifted)
            {
                return false;
            }

            map.RemoveClientPlacedObject(placed);
            placed.ServerSetLifted();
            return true;
        }

        /// <summary>Server: stands a lifted <paramref name="placed"/> on <paramref name="cell"/>, on the table there if it goes on one, facing <paramref name="facing"/>.</summary>
        public static bool TrySetDown(TileMap map, PlacedTileObject placed, Vector2Int cell, Direction facing)
        {
            if (placed == null || !placed.IsLifted || !CanStandOn(map, placed, cell))
            {
                return false;
            }

            placed.SetDirection(facing);
            TryMove(map, placed, cell);
            placed.transform.rotation = map.Frame.ToWorld(Quaternion.Euler(0f, TileHelper.GetRotationAngle(facing), 0f));
            return true;
        }

        /// <summary>Where <paramref name="placed"/> stands on the tile it is registered on.</summary>
        private static Vector3 StandingPosition(TileMap map, PlacedTileObject placed) =>
            placed.tileObjectSO.GetPlacedWorldPosition(
                FurnitureStacking.StandingPosition(map, placed.tileObjectSO, new Vector3(placed.WorldOrigin.x, 0f, placed.WorldOrigin.y)));

        /// <summary>Server: registers <paramref name="placed"/> on <paramref name="cell"/> without moving it (<see cref="SS3D.Systems.Furniture.DragTileFollower"/>).</summary>
        public static bool TryRegister(TileMap map, PlacedTileObject placed, Vector2Int cell)
        {
            if (!CanStandOn(map, placed, cell))
            {
                return false;
            }

            if (cell != placed.WorldOrigin || placed.IsLifted)
            {
                // The map's "client" pair is plain registration: in or out of the tile, with the observers told.
                if (!placed.IsLifted)
                {
                    map.RemoveClientPlacedObject(placed);
                }

                placed.ServerSetWorldOrigin(cell);
                map.AddClientPlacedObject(placed);
            }

            return true;
        }
    }
}
