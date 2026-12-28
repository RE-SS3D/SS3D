using System.Collections.Generic;
using SS3D.Logging;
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
        /// Where <paramref name="placed"/> is anchored, in <paramref name="map"/>'s coordinates. A turned map answers with the
        /// cell itself: its transform converts back a hair off, which could fall in the next chunk.
        /// </summary>
        public static Vector3 Position(TileMap map, PlacedTileObject placed) =>
            map.Frame.IsWorld ? placed.transform.position : new Vector3(placed.WorldOrigin.x, 0f, placed.WorldOrigin.y);

        /// <summary>
        /// A world position in <paramref name="map"/>'s coordinates. On a turned map it is the middle of the cell it falls in,
        /// for the same reason as <see cref="Position"/>.
        /// </summary>
        public static Vector3 MapPosition(TileMap map, Vector3 world)
        {
            if (map.Frame.IsWorld)
                return world;

            Vector2Int cell = TileCoord.At(map.Frame.ToMap(world), map.MapId).Grid;
            return new Vector3(cell.x, 0f, cell.y);
        }

        /// <summary>The cells of its map <paramref name="placed"/> covers, anchor first.</summary>
        public static List<Vector2Int> WorldCells(PlacedTileObject placed)
        {
            List<Vector2Int> cells = placed.GridOffsetList;
            for (int i = 0; i < cells.Count; i++)
                cells[i] += placed.WorldOrigin;

            return cells;
        }

        /// <summary>
        /// On load: whether placing <paramref name="tile"/> would take a cell another object already holds, with a
        /// multi-cell object on either side. A save has one object per cell, so this only happens when a footprint
        /// grew after the save (the Cryotube went 2 × 2); the object loaded second is skipped and reported.
        /// </summary>
        public static bool OverlapsOnLoad(TileMap map, TileObjectSo tile, Vector3 anchor, Direction direction)
        {
            foreach (Vector2Int offset in tile.GetGridOffsetList(direction))
            {
                Vector3 cell = new(anchor.x + offset.x, 0f, anchor.z + offset.y);
                if (map.TryGetTileLocation(tile.layer, cell, out ITileLocation location)
                    && location is SingleTileLocation { PlacedObject: { } there }
                    && there != null
                    && (tile.IsMultiTile || there.tileObjectSO is { IsMultiTile: true }))
                {
                    Log.Warning(typeof(TileFootprint),
                        "Skipping {asset} at {cell} while loading: {other} already holds that cell; save the map to drop it",
                        Logs.Generic, tile.NameString, cell, there.NameString);
                    return true;
                }
            }

            return false;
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

        /// <summary>
        /// Every cell's passability and airtightness may have changed: opened or closed, or placed or cleared through
        /// one cell (whose own place/clear notify covers only that cell). State changes, not extra places, so a
        /// powered machine still registers once.
        /// </summary>
        /// <param name="onlyMultiTile">Do nothing for a one-cell object (its place or clear notify was enough).</param>
        public static void NotifyStateChanged(TileMap map, PlacedTileObject placed, bool onlyMultiTile = false)
        {
            // ReferenceEquals: a cleared object is despawned, but its footprint is still readable.
            if (map == null || ReferenceEquals(placed, null) || placed.tileObjectSO == null)
                return;

            if (onlyMultiTile && !placed.tileObjectSO.IsMultiTile)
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
