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

        /// <summary>The height walls are looked for at between the body and the tile, above the tables, m.</summary>
        private const float LineHeight = 1f;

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
                && FreeTile.IsFree(map, machine.tileObjectSO, World(cell), facing) && !IsWallBetween(feet, cell);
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
            foreach (Vector2Int candidate in near)
            {
                if (!FreeTile.IsFree(map, machine.tileObjectSO, World(candidate), facing))
                {
                    continue;
                }

                if (!IsWallBetween(feet, candidate))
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

        private static bool IsWallBetween(Vector3 feet, Vector2Int cell) => Physics.Linecast(
            feet + (Vector3.up * LineHeight), new Vector3(cell.x, feet.y + LineHeight, cell.y), LayerMask.GetMask("Walls"), QueryTriggerInteraction.Ignore);
    }
}
