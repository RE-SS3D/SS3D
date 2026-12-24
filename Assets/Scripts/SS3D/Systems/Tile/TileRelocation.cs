using SS3D.Core;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// Moves a placed one-cell object's registration to another tile, also one of another map (a crate dragged aboard a
    /// shuttle), without respawning it, so a machine keeps its stock and its state. Dragging alone leaves an object registered where it was placed; securing it calls this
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

            if (IsOn(map, placed, cell))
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
            if (here == cell && (map == null || placed.MapId == map.MapId))
            {
                return true;
            }

            cell = here;
            return CanStandOn(map, placed, here);
        }

        /// <summary>Server: <see cref="TryGetWorkCell"/>, then registers <paramref name="placed"/> there without moving it.</summary>
        public static bool TryRegisterAtWorkCell(TileMap map, PlacedTileObject placed, bool anchored, Vector3 position) =>
            TryGetWorkCell(map, placed, anchored, position, out Vector2Int cell)
            && (anchored || IsOn(map, placed, cell) || TryRegister(map, placed, cell));

        /// <summary>Server: registers <paramref name="placed"/> on <paramref name="cell"/> and stands it on that tile's centre.</summary>
        public static bool TryMove(TileMap map, PlacedTileObject placed, Vector2Int cell)
        {
            if (!TryRegister(map, placed, cell))
            {
                return false;
            }

            placed.transform.position = map.Frame.ToWorld(StandingPosition(map, placed));
            if (!map.Frame.IsWorld)
            {
                // Dragged there at the angle the shuttle had to the world.
                Face(map, placed);
                placed.transform.rotation = map.Frame.ToWorld(Quaternion.Euler(0f, TileHelper.GetRotationAngle(placed.Direction), 0f));
            }

            return true;
        }

        /// <summary>Hangs a moved part under the root of the map it is on now; one that stays on the station is left as it hangs.</summary>
        public static void HangUnder(Transform part, int mapId)
        {
            if (!SubSystems.TryGet(out TileSubSystem tiles) || !tiles.Maps.TryGet(mapId, out TileMap map))
            {
                return;
            }

            bool aboard = tiles.Maps.TryGetHolding(part, out TileMap holding);
            if (aboard ? holding != map : !map.Frame.IsWorld)
            {
                map.Frame.Take(part);
            }
        }

        /// <summary>
        /// Every peer, before <paramref name="map"/> goes: the loose furniture aboard that is registered elsewhere stays where it
        /// is, or it would be destroyed with the root it hangs under.
        /// </summary>
        public static void LetGo(TileMap map)
        {
            Transform root = map.Frame.Root;
            for (int i = root != null ? root.childCount - 1 : -1; i >= 0; i--)
            {
                if (root.GetChild(i).TryGetComponent(out PlacedTileObject placed) && placed.MapId != map.MapId)
                {
                    HangUnder(placed.transform, TileMapRegistry.StationId);
                }
            }
        }

        /// <summary>Server: takes <paramref name="placed"/> off its tile, which is free again, and leaves the object alone: a body carries it.</summary>
        public static bool TryLift(TileMap map, PlacedTileObject placed)
        {
            if (map == null || placed == null || placed.tileObjectSO == null || placed.tileObjectSO.IsMultiTile || placed.IsLifted)
            {
                return false;
            }

            map.RemoveClientPlacedObject(placed);
            placed.ServerSetLifted(map.MapId);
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
            placed.transform.rotation = map.Frame.ToWorld(Quaternion.Euler(0f, TileHelper.GetRotationAngle(facing), 0f));
            TryMove(map, placed, cell);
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

            if (!IsOn(map, placed, cell))
            {
                // The map's "client" pair is plain registration: in or out of the tile, with the observers told.
                TileMap from = placed.MapId == map.MapId ? map : TileMaps.MapOf(placed);
                if (!placed.IsLifted && from != null)
                {
                    from.RemoveClientPlacedObject(placed);
                }

                placed.ServerSetTile(new TileCoord(map.MapId, cell));
                if (from != map)
                {
                    Face(map, placed);
                }

                map.AddClientPlacedObject(placed);
            }

            return true;
        }

        private static bool IsOn(TileMap map, PlacedTileObject placed, Vector2Int cell) =>
            !placed.IsLifted && placed.MapId == map.MapId && cell == placed.WorldOrigin;

        /// <summary>Server: its side on <paramref name="map"/>, from the way it is turned now.</summary>
        private static void Face(TileMap map, PlacedTileObject placed) =>
            placed.SetDirection(FreeTile.Facing(map.Frame.HeadingToMap(placed.transform.eulerAngles.y), out _));
    }
}
