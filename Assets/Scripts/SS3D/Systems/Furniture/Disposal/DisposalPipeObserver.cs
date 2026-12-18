using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using System;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>Reports a pipe taken up at once, so what is inside it comes out there.</summary>
    public sealed class DisposalPipeObserver : ITileMutationObserver
    {
        private readonly Action<PlacedTileObject> _onSegmentCut;

        public DisposalPipeObserver(Action<PlacedTileObject> onSegmentCut)
        {
            _onSegmentCut = onSegmentCut;
        }

        public void OnChunkCreated(TileChunkRef chunk)
        {
        }

        public void OnTilePlaced(ITileOccupant occupant, TileCoord coord)
        {
        }

        public void OnTileCleared(ITileOccupant occupant, TileCoord coord, TileLayer layer)
        {
            if (occupant is PlacedTileObject placed && placed.TryGetComponent(out DisposalPipeAdjacencyConnector _))
                _onSegmentCut?.Invoke(placed);
        }

        public void OnTileStateChanged(TileCoord coord)
        {
        }
    }
}
