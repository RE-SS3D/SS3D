using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using SS3D.Systems.Tile;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>
    /// Server: accumulates <see cref="AtmosScorch"/> each atmos tick and, once a second, writes the cells whose byte level
    /// changed into the subsystem's scorch <see cref="SyncDictionary{TKey,TValue}"/>, which stays a field of
    /// <see cref="AtmosSubSystem"/> for FishNet's codegen.
    /// </summary>
    internal sealed class AtmosScorchSync
    {
        /// <summary>Atmos ticks between scorch syncs (1 s): char changes slowly.</summary>
        private const int SyncTicks = 5;

        private readonly HashSet<long> _kept = new();
        private readonly List<long> _gone = new();
        private int _ticks;

        public AtmosScorch Scorch { get; } = new();

        /// <summary>Chars the cell at <paramref name="coord"/> to <paramref name="level"/> and syncs it now (automation).</summary>
        public void Set(TileCoord coord, float level, SyncDictionary<long, byte> cells)
        {
            Scorch.Set(coord, level);
            Sync(cells);
        }

        public void Tick(AtmosSimulation simulation, SyncDictionary<long, byte> cells)
        {
            Scorch.Accumulate(simulation, AtmosConstants.TickInterval);
            if (++_ticks < SyncTicks)
                return;

            _ticks = 0;
            Scorch.PruneMissing(simulation);
            if (Scorch.Dirty)
                Sync(cells);
        }

        /// <summary>A new or cleared map starts clean.</summary>
        public void Reset(SyncDictionary<long, byte> cells, bool isServer)
        {
            Scorch.Clear();
            Scorch.MarkSent();
            _ticks = 0;
            if (isServer && cells.Count > 0)
                cells.Clear();
        }

        /// <summary>Writes only the cells whose byte level changed, and drops cells that are gone.</summary>
        private void Sync(SyncDictionary<long, byte> cells)
        {
            _kept.Clear();
            foreach (KeyValuePair<TileCoord, float> pair in Scorch.Levels)
            {
                long key = AtmosScorch.KeyOf(pair.Key);
                byte level = AtmosScorch.ToByte(pair.Value);
                _kept.Add(key);
                if (!cells.TryGetValue(key, out byte sent) || sent != level)
                    cells[key] = level;
            }

            if (cells.Count > _kept.Count)
            {
                _gone.Clear();
                foreach (KeyValuePair<long, byte> pair in cells)
                {
                    if (!_kept.Contains(pair.Key))
                        _gone.Add(pair.Key);
                }

                foreach (long key in _gone)
                    cells.Remove(key);
            }

            Scorch.MarkSent();
        }
    }
}
