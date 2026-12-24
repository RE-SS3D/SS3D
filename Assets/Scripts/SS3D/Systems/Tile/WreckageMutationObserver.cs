namespace SS3D.Systems.Tile
{
    /// <summary>Server: placing on wreckage clears it, on every map, outside a <see cref="TileSubSystem.KeepWreckage"/> scope.</summary>
    internal sealed class WreckageMutationObserver : ITileMutationObserver
    {
        private readonly TileSubSystem _owner;

        public WreckageMutationObserver(TileSubSystem owner) => _owner = owner;

        public void OnTilePlaced(ITileOccupant occupant, TileCoord coord)
        {
            if (_owner.IsServerInitialized && _owner.KeepWreckageDepth == 0 && occupant is PlacedTileObject placed)
                _owner.RemoveWreckage(coord, placed.Layer);
        }

        public void OnTileCleared(ITileOccupant occupant, TileCoord coord, TileLayer layer) { }

        public void OnChunkCreated(TileChunkRef chunk) { }

        public void OnTileStateChanged(TileCoord coord) { }
    }
}
