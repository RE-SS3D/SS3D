using SS3D.Systems.Atmospherics.Visualization;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>
    /// Keeps the turf gas grid aligned with tilemap structure and door state.
    /// </summary>
    public sealed class AtmosTileObserver : ITileMutationObserver
    {
        private readonly AtmosSimulation _simulation;
        private readonly AtmosScorch _scorch;
        private readonly AtmosPatchBroadcaster _patches;

        public AtmosTileObserver(AtmosSimulation simulation, AtmosScorch scorch = null, AtmosPatchBroadcaster patches = null)
        {
            _patches = patches;
            _simulation = simulation;
            _scorch = scorch;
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

        /// <summary>The map's cells stay, as space, and at once: a map that takes the id before the next tick would keep their air.</summary>
        public void OnMapRemoved(int mapId)
        {
            for (int index = 0; index < _simulation.Chunks.Count; index++)
            {
                TileChunkRef chunk = _simulation.Chunks[index];
                if (chunk.MapId != mapId)
                    continue;

                _patches?.Forget(index);
                for (int i = 0; i < AtmosConstants.ChunkSize * AtmosConstants.ChunkSize; i++)
                {
                    var local = new Vector2Int(i % AtmosConstants.ChunkSize, i / AtmosConstants.ChunkSize);
                    _simulation.UpdateCell(new TileCoord(mapId, (chunk.ChunkKey * AtmosConstants.ChunkSize) + local));
                }
            }

            _scorch?.RemoveMap(mapId);
        }

        /// <summary>A dock joined or cut: both its cells have other neighbours, and start from rest.</summary>
        public void OnSeamChanged(TileSeam seam)
        {
            _simulation.UpdateCell(seam.A.Tile);
            _simulation.UpdateCell(seam.B.Tile);
        }
    }
}
