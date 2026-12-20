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

        // One reused buffer for a tile's layers: main thread only, as the tile map is.
        private static readonly ITileLocation[] Locations = new ITileLocation[TileHelper.GetTileLayers().Length];

        /// <summary>The tile a click at <paramref name="point"/> means to a body standing at <paramref name="feet"/>.</summary>
        public static bool TryGetClickedCell(Vector3 feet, Vector3 point, out Vector2Int cell)
        {
            Vector3 away = point - feet;
            float height = away.y;
            away.y = 0f;
            cell = DragPlaceRules.TileOf(point + (away.normalized * PastTheEdge));
            return height >= -DragPlaceRules.FloorTolerance && height <= TopHeight;
        }

        /// <summary>The tile in front of a body.</summary>
        public static Vector2Int CellInFront(Transform body) => DragPlaceRules.TileOf(body.position + Vector3.ProjectOnPlane(body.forward, Vector3.up).normalized);

        /// <summary>A tile next to the body's, with nobody on it and no wall between, where the tile rules let <paramref name="machine"/> stand.</summary>
        public static bool CanPutDown(TileMap map, PlacedTileObject machine, Vector3 feet, Vector2Int cell, Direction facing)
        {
            Vector2Int own = DragPlaceRules.TileOf(feet);
            return map != null && machine != null && cell != own && DragPlaceRules.IsWithinReach(own, cell)
                && FreeTile.IsFree(map, machine.tileObjectSO, World(cell), facing) && !IsWallBetween(feet, cell, tile => IsSolid(map, tile));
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
            Func<Vector2Int, bool> isSolid = tile => IsSolid(map, tile);
            foreach (Vector2Int candidate in near)
            {
                if (!FreeTile.IsFree(map, machine.tileObjectSO, World(candidate), facing))
                {
                    continue;
                }

                if (!IsWallBetween(feet, candidate, isSolid))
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

        private static Vector3 World(Vector2Int cell) => new(cell.x, 0f, cell.y);

        private static float Distance(Vector2Int cell, Vector3 feet) => (new Vector2(feet.x, feet.z) - cell).sqrMagnitude;

        /// <summary>
        /// Whether a wall stands between <paramref name="feet"/> and <paramref name="cell"/>: a tile <paramref name="isSolid"/>
        /// calls solid on the straight line between them, or a diagonal step squeezed between two solid tiles, as /tg/'s
        /// <c>Adjacent</c> refuses. The tiles at either end don't count. Asks the tile grid, as the carp's clearance does,
        /// because walls are on the Default physics layer with everything else.
        /// </summary>
        public static bool IsWallBetween(Vector3 feet, Vector2Int cell, Func<Vector2Int, bool> isSolid)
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

                if (tile != cell && isSolid(tile))
                {
                    return true;
                }

                if (tile.x != previous.x && tile.y != previous.y
                    && isSolid(new Vector2Int(tile.x, previous.y)) && isSolid(new Vector2Int(previous.x, tile.y)))
                {
                    return true;
                }

                previous = tile;
            }

            return false;
        }

        /// <summary>Whether a person couldn't pass <paramref name="cell"/>: a wall, girder, window or frame, or a shut door.</summary>
        private static bool IsSolid(TileMap map, Vector2Int cell)
        {
            if (!map.TryFillTileLocations(World(cell), Locations))
            {
                return false;
            }

            TileOccupancy occupancy = default;
            TileOccupancyEvaluator.Evaluate(map, Locations, ref occupancy);
            return occupancy.HasWall || (occupancy.IsDoor && occupancy.BlockedEdges != 0);
        }
    }
}
