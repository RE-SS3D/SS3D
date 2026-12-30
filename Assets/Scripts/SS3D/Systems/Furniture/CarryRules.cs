using System;
using System.Collections.Generic;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>Where a carried machine can be put down (construction.md, Carrying a machine).</summary>
    public static class CarryRules
    {
        /// <summary>How far, in tiles, a dropped machine looks for room.</summary>
        public const int SearchTiles = 3;

        /// <summary>A click this far above the feet still means the tile: a table's top, not a wall.</summary>
        private const float TopHeight = 1.2f;

        /// <summary>A click on a table's side is on the edge between two tiles: it means the one behind it, m.</summary>
        private const float PastTheEdge = 0.1f;

        /// <summary>How finely the line from the body to a tile is walked for walls, m.</summary>
        private const float LineStep = 0.1f;

        /// <summary>The tile a click at <paramref name="point"/> means to a body standing at <paramref name="feet"/>.</summary>
        public static bool TryGetClickedCell(Vector3 feet, Vector3 point, out Vector2Int cell)
        {
            Vector3 away = point - feet;
            float height = away.y;
            away.y = 0f;
            cell = DragPlaceRules.TileOf(point + (away.normalized * PastTheEdge));
            return height >= -DragPlaceRules.FloorTolerance && height <= TopHeight;
        }

        /// <summary>The tile in front of a body, in the coordinates its feet and heading are given in: its map's, as everything here.</summary>
        public static Vector2Int CellInFront(Vector3 feet, Vector3 forward) => DragPlaceRules.TileOf(feet + Vector3.ProjectOnPlane(forward, Vector3.up).normalized);

        /// <summary>A tile next to the body's, with nobody on it and no wall between, where the tile rules let <paramref name="machine"/> stand.</summary>
        public static bool CanPutDown(TileMap map, PlacedTileObject machine, Vector3 feet, Vector2Int cell, Direction facing)
        {
            return machine != null && CanReach(map, feet, cell) && FreeTile.IsFree(map, machine.tileObjectSO, World(cell), facing);
        }

        /// <summary>Whether <paramref name="cell"/> is next to the body, with no wall between.</summary>
        public static bool CanReach(TileMap map, Vector3 feet, Vector2Int cell)
        {
            Vector2Int own = DragPlaceRules.TileOf(feet);
            return map != null && cell != own && DragPlaceRules.IsWithinReach(own, cell) && !IsWallBetween(feet, cell, BarrierTest(map), PaneTest(map));
        }

        /// <summary>
        /// The free tile nearest <paramref name="feet"/> for a machine that falls from its carrier's hands: one this side of
        /// the walls if there is any within <see cref="SearchTiles"/>.
        /// </summary>
        public static bool TryFindNear(TileMap map, PlacedTileObject machine, Vector3 feet, Direction facing, out Vector2Int cell)
        {
            cell = default;
            if (map == null)
            {
                return false;
            }

            Vector2Int own = DragPlaceRules.TileOf(feet);
            List<Vector2Int> near = new();
            for (int x = -SearchTiles; x <= SearchTiles; x++)
            {
                for (int z = -SearchTiles; z <= SearchTiles; z++)
                {
                    near.Add(own + new Vector2Int(x, z));
                }
            }

            near.Sort((a, b) => Distance(a, feet).CompareTo(Distance(b, feet)));
            bool found = false;
            Func<Vector2Int, bool> isBarrier = BarrierTest(map);
            Func<Vector2Int, Vector2Int, bool> isSealed = PaneTest(map);
            foreach (Vector2Int candidate in near)
            {
                if (!FreeTile.IsFree(map, machine.tileObjectSO, World(candidate), facing))
                {
                    continue;
                }

                if (!IsWallBetween(feet, candidate, isBarrier, isSealed))
                {
                    cell = candidate;
                    return true;
                }

                if (!found)
                {
                    cell = candidate;
                    found = true;
                }
            }

            return found;
        }

        /// <summary>
        /// A free tile right beside a body for a new <paramref name="tile"/>: the one it faces, else the nearest round from
        /// there. Never one behind a wall or a pane, nor a doorway.
        /// </summary>
        public static bool TryFindBeside(TileMap map, TileObjectSo tile, Vector3 feet, Vector3 forward, Direction facing, out Vector2Int cell)
        {
            cell = default;
            if (map == null)
            {
                return false;
            }

            Vector2Int own = DragPlaceRules.TileOf(feet);
            Vector2 ahead = new(forward.x, forward.z);
            List<Vector2Int> beside = new();
            for (int x = -1; x <= 1; x++)
            {
                for (int z = -1; z <= 1; z++)
                {
                    if (x != 0 || z != 0)
                    {
                        beside.Add(new Vector2Int(x, z));
                    }
                }
            }

            beside.Sort((a, b) => Vector2.Angle(ahead, a).CompareTo(Vector2.Angle(ahead, b)));
            foreach (Vector2Int offset in beside)
            {
                cell = own + offset;
                if (CanReach(map, feet, cell) && !IsDoorway(map, cell) && FreeTile.IsFree(map, tile, World(cell), facing))
                {
                    return true;
                }
            }

            cell = default;
            return false;
        }

        /// <summary>Whether a door stands on the tile: an airlock on the turf layer, or a firelock on its own.</summary>
        private static bool IsDoorway(TileMap map, Vector2Int cell) =>
            (map.TryGetTileLocation(TileLayer.Turf, World(cell), out ITileLocation location)
                && location.TryGetPlacedObject(out PlacedTileObject turf) && turf != null && turf.GenericType == TileObjectGenericType.Door)
            || (map.TryGetTileLocation(TileLayer.Firelock, World(cell), out ITileLocation firelock) && !firelock.IsFullyEmpty());

        private static Vector3 World(Vector2Int cell) => new(cell.x, 0f, cell.y);

        private static float Distance(Vector2Int cell, Vector3 feet) => (new Vector2(feet.x, feet.z) - cell).sqrMagnitude;

        /// <summary>
        /// Whether a wall or a glass pane stands between <paramref name="feet"/> and <paramref name="cell"/>: a tile
        /// <paramref name="isBarrier"/> calls a barrier on the straight line between them, or a step from one tile to the next
        /// that isn't open (<see cref="TileCrossing.IsOpen"/>). The tiles at either end don't count as barriers. Asks the tile grid, as the carp's clearance does,
        /// because walls are on the Default physics layer with everything else.
        /// </summary>
        public static bool IsWallBetween(Vector3 feet, Vector2Int cell, Func<Vector2Int, bool> isBarrier,
            Func<Vector2Int, Vector2Int, bool> isSealed)
        {
            Vector2 from = new(feet.x, feet.z);
            Vector2Int previous = DragPlaceRules.TileOf(feet);
            int steps = Mathf.CeilToInt(Vector2.Distance(from, cell) / LineStep);
            for (int i = 1; i <= steps; i++)
            {
                Vector2 at = Vector2.Lerp(from, cell, (float)i / steps);
                Vector2Int tile = new(Mathf.RoundToInt(at.x), Mathf.RoundToInt(at.y));
                if (tile == previous)
                {
                    continue;
                }

                if ((tile != cell && isBarrier(tile)) || !TileCrossing.IsOpen(previous, tile, isBarrier, isSealed))
                {
                    return true;
                }

                previous = tile;
            }

            return false;
        }

        /// <summary>
        /// Whether a person couldn't pass a tile of <paramref name="map"/> (<see cref="TileOccupancy.IsBarrier"/>). A query
        /// per call rather than a cached static, which would outlive the session (SS3D0013).
        /// </summary>
        private static Func<Vector2Int, bool> BarrierTest(TileMap map)
        {
            TileQueryService query = new(map);
            return tile => query.TryGetOccupancy(new TileCoord(map.MapId, tile), out TileOccupancy occupancy) && occupancy.IsBarrier;
        }

        /// <summary>Whether a glass pane of <paramref name="map"/> stands between two tiles that share a side.</summary>
        private static Func<Vector2Int, Vector2Int, bool> PaneTest(TileMap map)
        {
            TileQueryService query = new(map);
            return (tile, beside) => TileCrossing.IsSealed(query, map.MapId, tile, beside);
        }
    }
}
