using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// Bookkeeping for multi-cell tile objects (<see cref="TileObjectSo.IsMultiTile"/>), which sit in every cell
    /// of their footprint.
    /// </summary>
    public static class TileFootprint
    {
        /// <summary>
        /// Clearing a multi-cell object through one cell must empty the others too, or they keep a destroyed
        /// object and stay blocked until the end of the frame.
        /// </summary>
        public static void ForgetOtherCells(TileMap map, PlacedTileObject placed, ITileLocation clearedLocation)
        {
            if (map == null || placed == null || placed.tileObjectSO == null || !placed.tileObjectSO.IsMultiTile)
                return;

            Vector3 origin = new(placed.WorldOrigin.x, 0f, placed.WorldOrigin.y);
            foreach (Vector2Int gridOffset in placed.GridOffsetList)
            {
                Vector3 cell = origin + new Vector3(gridOffset.x, 0f, gridOffset.y);
                if (!map.TryGetTileLocation(placed.Layer, cell, out ITileLocation location) || location == clearedLocation)
                    continue;

                if (location.TryGetPlacedObject(out PlacedTileObject there, placed.Direction) && there == placed)
                    location.TryForgetPlacedObject(placed.Direction);
            }
        }
    }
}
