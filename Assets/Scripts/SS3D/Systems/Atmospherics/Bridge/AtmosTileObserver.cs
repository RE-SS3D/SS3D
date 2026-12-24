using SS3D.Systems.Tile;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>
    /// Keeps the turf gas grid aligned with tilemap structure and door state.
    /// </summary>
    public sealed class AtmosTileObserver : ITileMutationObserver
    {
        private readonly AtmosSimulation _simulation;

        public AtmosTileObserver(AtmosSimulation simulation)
        {
            _simulation = simulation;
        }

        public void OnChunkCreated(TileChunkRef chunk)
        {
            _simulation.CreateChunk(chunk);
        }

        public void OnTilePlaced(ITileOccupant occupant, TileCoord coord)
        {
            _simulation.UpdateCell(coord);
        }

        public void OnTileCleared(ITileOccupant occupant, TileCoord coord, TileLayer layer)
        {
            // The tilemap notifies before the occupant is actually removed, so re-reading
            // occupancy now would still see the old tile. Defer to the next tick, by which
            // point the clear has been applied.
            _simulation.QueueCellRefresh(coord);
        }

        public void OnTileStateChanged(TileCoord coord)
        {
            _simulation.UpdateCell(coord);
            _simulation.ActivateRegion(coord, 1);
        }

        /// <summary>A dock joined or cut: both its cells have other neighbours, and start from rest.</summary>
        public void OnSeamChanged(TileSeam seam)
        {
            _simulation.UpdateCell(seam.A.Tile);
            _simulation.UpdateCell(seam.B.Tile);
        }
    }
}
