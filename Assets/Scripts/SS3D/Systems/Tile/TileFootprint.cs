using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// Bookkeeping for multi-cell tile objects (<see cref="TileObjectSo.IsMultiTile"/>), which sit in every cell
    /// of their footprint.
    /// </summary>
    public static class TileFootprint
    {
        /// <summary>The world cells <paramref name="placed"/> covers, anchor first.</summary>
        public static List<Vector2Int> WorldCells(PlacedTileObject placed)
        {
            List<Vector2Int> cells = placed.GridOffsetList;
            for (int i = 0; i < cells.Count; i++)
                cells[i] += placed.WorldOrigin;

            return cells;
        }

        /// <summary>Whether <paramref name="cell"/> is where <paramref name="placed"/> is anchored (and saved).</summary>
        public static bool IsAnchor(PlacedTileObject placed, Vector3 cell) =>
            placed.WorldOrigin == new Vector2Int(Mathf.RoundToInt(cell.x), Mathf.RoundToInt(cell.z));

        /// <summary>
        /// Whether <paramref name="self"/> stands <paramref name="offset"/> away from any cell of
        /// <paramref name="other"/>: beside the far tile of a wide door counts as beside the door.
        /// </summary>
        public static bool IsBeside(PlacedTileObject self, PlacedTileObject other, Vector2Int offset)
        {
            if (other.tileObjectSO == null || !other.tileObjectSO.IsMultiTile)
                return self.WorldOrigin == other.WorldOrigin + offset;

            foreach (Vector2Int cell in WorldCells(other))
            {
                if (self.WorldOrigin == cell + offset)
                    return true;
            }

            return false;
        }

        /// <summary>
        /// The objects on <paramref name="placed"/>'s layer around any of its cells (all eight directions), without
        /// itself or duplicates. For a one-cell object this is <see cref="TileMap.GetNeighbourPlacedObjects"/>.
        /// </summary>
        public static List<PlacedTileObject> NeighbourObjects(TileMap map, PlacedTileObject placed)
        {
            List<PlacedTileObject> neighbours = new();
            foreach (Vector2Int cell in WorldCells(placed))
            {
                foreach (PlacedTileObject neighbour in map.GetNeighbourPlacedObjects(placed.Layer, new Vector3(cell.x, 0f, cell.y)))
                {
                    if (neighbour != null && neighbour != placed && !neighbours.Contains(neighbour))
                        neighbours.Add(neighbour);
                }
            }

            return neighbours;
        }

        /// <summary>Open/closed changed: every cell's passability and airtightness may have.</summary>
        public static void NotifyStateChanged(TileMap map, PlacedTileObject placed)
        {
            if (map == null || placed == null)
                return;

            foreach (Vector2Int cell in WorldCells(placed))
                map.NotifyTileStateChanged(new Vector3(cell.x, 0f, cell.y));
        }

        /// <summary>
        /// Clearing a multi-cell object through one cell must empty the others too, or they keep a destroyed
        /// object and stay blocked until the end of the frame.
        /// </summary>
        public static void ForgetOtherCells(TileMap map, PlacedTileObject placed, ITileLocation clearedLocation)
        {
            if (map == null || placed == null || placed.tileObjectSO == null || !placed.tileObjectSO.IsMultiTile)
                return;

            foreach (Vector2Int footprintCell in WorldCells(placed))
            {
                Vector3 cell = new(footprintCell.x, 0f, footprintCell.y);
                if (!map.TryGetTileLocation(placed.Layer, cell, out ITileLocation location) || location == clearedLocation)
                    continue;

                if (location.TryGetPlacedObject(out PlacedTileObject there, placed.Direction) && there == placed)
                    location.TryForgetPlacedObject(placed.Direction);
            }
        }
    }
}
