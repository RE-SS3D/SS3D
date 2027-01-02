using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// Finds where a one-cell tile object can go when the cell asked for is taken: a crate loaded on the cargo shuttle, or
    /// one an older map saved as a loose item.
    /// </summary>
    public static class FreeTile
    {
        // The cell itself, then the ring around it, sides before corners.
        private static readonly Vector2Int[] Nearby =
        {
            Vector2Int.zero, Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left,
            new(1, 1), new(1, -1), new(-1, -1), new(-1, 1),
        };

        /// <summary>
        /// Whether <paramref name="tile"/> can be built on <paramref name="cell"/> as it stands, with no player on it:
        /// nothing solid may appear around a body.
        /// </summary>
        public static bool IsFree(TileMap map, TileObjectSo tile, Vector3 cell, Direction dir) =>
            map.TryGetTileLocations(cell, out _) && !map.IsBodyInCell(cell)
            && map.EvaluateBuild(tile, cell, dir, replaceExisting: false).Length == 0;

        /// <summary>The free cell nearest <paramref name="around"/>: its own, else one next to it.</summary>
        public static bool TryFindNear(TileMap map, TileObjectSo tile, Vector3 around, Direction dir, out Vector3 cell)
        {
            Vector3 middle = TileHelper.GetClosestPosition(around);
            foreach (Vector2Int offset in Nearby)
            {
                cell = middle + new Vector3(offset.x, 0f, offset.y);
                if (IsFree(map, tile, cell, dir))
                {
                    return true;
                }
            }

            cell = default;
            return false;
        }

        /// <summary>A heading as a tile object stores it: the nearest side, and the turn off it.</summary>
        public static Direction Facing(float heading, out float yaw)
        {
            int side = Mathf.RoundToInt(Mathf.Repeat(heading, 360f) / 90f) % 4;
            yaw = Mathf.DeltaAngle(side * 90f, heading);
            return (Direction)(side * 2);
        }
    }
}
