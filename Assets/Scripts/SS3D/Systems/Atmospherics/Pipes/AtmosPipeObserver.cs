using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using System.Collections.Generic;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// Rebuilds gas pipe network topology when pipe segments are placed or removed.
    /// </summary>
    public sealed class AtmosPipeObserver : ITileMutationObserver
    {
        private readonly TileMap _map;
        private readonly GasPipeNetworkRegistry _registry;
        /// <summary>
        /// Ticks a removal rebuild waits after the last one. A blast's demolition clears pipes over seconds, and each
        /// rebuild re-floods every network it touched (~15 ms on Firststation's distro loop), so the cuts of one blast
        /// gather into a rebuild a second instead of one per tick. A lone cut still rebuilds on the next tick.
        /// </summary>
        internal const int RemovalRebuildIntervalTicks = 5;

        private readonly HashSet<TileCoord> _pendingRebuild = new();
        private int _ticksSinceRemovalRebuild = RemovalRebuildIntervalTicks;

        public AtmosPipeObserver(TileMap map, GasPipeNetworkRegistry registry)
        {
            _map = map;
            _registry = registry;
        }

        public void OnChunkCreated(TileChunkRef chunk)
        {
        }

        public void OnTilePlaced(ITileOccupant occupant, TileCoord coord)
        {
            if (occupant is PlacedTileObject placed && PipeConnectionRule.ParticipatesInGasNetwork(placed))
                _registry.RebuildAround(_map, coord);
        }

        public void OnTileCleared(ITileOccupant occupant, TileCoord coord, TileLayer layer)
        {
            if (AtmosPipeConnectivity.IsGasPipeLayer(layer))
                _pendingRebuild.Add(coord);
        }

        public void OnTileStateChanged(TileCoord coord)
        {
        }

        public void OnMapRemoved(int mapId)
        {
            _pendingRebuild.RemoveWhere(coord => coord.MapId == mapId);
            _registry.RemoveMap(mapId);
        }

        /// <summary>
        /// Rebuilds around cleared pipes. A pipe tick passes <paramref name="force"/> false and rebuilds at most every
        /// <see cref="RemovalRebuildIntervalTicks"/>; the map editor forces it, so its views see an edit at once.
        /// </summary>
        public void FlushPendingRebuilds(bool force = true)
        {
            if (!force && _ticksSinceRemovalRebuild < RemovalRebuildIntervalTicks)
                _ticksSinceRemovalRebuild++;

            if (_pendingRebuild.Count == 0 || (!force && _ticksSinceRemovalRebuild < RemovalRebuildIntervalTicks))
                return;

            _registry.RebuildAround(_map, _pendingRebuild);
            _pendingRebuild.Clear();
            _ticksSinceRemovalRebuild = 0;
        }
    }
}
