using System;

namespace SS3D.Systems.Tile.FloorVisuals
{
    /// <summary>
    /// Takes a floor's paint off its cells when the floor leaves them: pried up, broken, built over by a wall, swept away
    /// with its plenum, or deleted in the map editor. Without it a floor laid there later came back with the old paint.
    /// A door set over a floor keeps it (<see cref="FloorPaintMap.KeepPaint"/>). A tile mutation observer on the server's
    /// map; a client's mirror map holds no paint, so there it never finds any. Bulk loads and imports notify no
    /// observers and keep their saved paint.
    /// </summary>
    public sealed class FloorPaintEraser : ITileMutationObserver
    {
        private readonly TileMap _map;
        private readonly Action _erased;

        /// <param name="erased">Called after an erase, so the server can send clients the new paint.</param>
        public FloorPaintEraser(TileMap map, Action erased = null)
        {
            _map = map;
            _erased = erased;
        }

        public void OnTileCleared(ITileOccupant occupant, TileCoord coord, TileLayer layer)
        {
            if (layer == TileLayer.Turf && occupant is PlacedTileObject turf && _map.ErasePaintUnder(turf))
                _erased?.Invoke();
        }

        public void OnTilePlaced(ITileOccupant occupant, TileCoord coord)
        {
        }

        public void OnChunkCreated(TileChunkRef chunk)
        {
        }

        public void OnTileStateChanged(TileCoord coord)
        {
        }
    }
}
