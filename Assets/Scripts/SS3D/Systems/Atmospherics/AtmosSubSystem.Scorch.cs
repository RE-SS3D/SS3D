using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using SS3D.Systems.Atmospherics.Visualization;
using SS3D.Systems.Tile;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>Fire scorching the station (<see cref="AtmosScorch"/>): accumulated on the server, drawn by every client.</summary>
    public sealed partial class AtmosSubSystem
    {
        /// <summary>Atmos ticks between scorch syncs (1 s): char changes slowly.</summary>
        private const int ScorchSyncTicks = 5;

        private readonly AtmosScorch _scorch = new();
        private readonly HashSet<int> _scorchKept = new();
        private readonly List<int> _scorchGone = new();
        private int _scorchTicks;

        /// <summary>
        /// Char level (byte) per packed tile (<see cref="AtmosScorch.Pack"/>). FishNet sends only the cells that changed, at
        /// most once a second, and the whole set to a client that joins after the fire. Whole-set resends every second
        /// came to 8 KB/s per client for one burning room and up to 40 KB/s at the cell cap.
        /// </summary>
        private readonly SyncDictionary<int, byte> _scorchCells = new(new SyncTypeSettings(1f));

        /// <summary>Server: chars a cell further from a fire atmos doesn't run (burning liquid); it syncs with the rest.</summary>
        public void ServerChar(TileCoord coord, float amount) => _scorch.Char(coord, amount);

        /// <summary>Server: chars the cell at <paramref name="coord"/> to <paramref name="level"/> and syncs it now (automation).</summary>
        public void ServerScorch(TileCoord coord, float level)
        {
            _scorch.Set(coord, level);
            SyncScorchCells();
        }

        private void TickScorch()
        {
            _scorch.Accumulate(_simulation, AtmosConstants.TickInterval);
            if (++_scorchTicks < ScorchSyncTicks)
                return;

            _scorchTicks = 0;
            _scorch.PruneMissing(_simulation);
            if (_scorch.Dirty)
                SyncScorchCells();
        }

        /// <summary>Server: a new or cleared map starts clean.</summary>
        private void ResetScorch()
        {
            _scorch.Clear();
            _scorch.MarkSent();
            _scorchTicks = 0;
            if (IsServerInitialized && _scorchCells.Count > 0)
                _scorchCells.Clear();
        }

        /// <summary>Server: writes only the cells whose byte level changed, and drops cells that are gone.</summary>
        private void SyncScorchCells()
        {
            _scorchKept.Clear();
            foreach (KeyValuePair<TileCoord, float> pair in _scorch.Levels)
            {
                int key = AtmosScorch.Pack(pair.Key.Grid.x, pair.Key.Grid.y);
                byte level = AtmosScorch.ToByte(pair.Value);
                _scorchKept.Add(key);
                if (!_scorchCells.TryGetValue(key, out byte sent) || sent != level)
                    _scorchCells[key] = level;
            }

            if (_scorchCells.Count > _scorchKept.Count)
            {
                _scorchGone.Clear();
                foreach (KeyValuePair<int, byte> pair in _scorchCells)
                {
                    if (!_scorchKept.Contains(pair.Key))
                        _scorchGone.Add(pair.Key);
                }

                foreach (int key in _scorchGone)
                    _scorchCells.Remove(key);
            }

            _scorch.MarkSent();
        }

        // A late joiner's cells can arrive before this runs: draw what is already there.
        private void StartScorchClient()
        {
            _scorchCells.OnChange += HandleScorchCellsChanged;
            if (_scorchCells.Count > 0)
                AtmosScorchView.Apply(_scorchCells, _scorchCells.Count);
        }

        public override void OnStopClient()
        {
            base.OnStopClient();
            _scorchCells.OnChange -= HandleScorchCellsChanged;
            AtmosScorchView.Clear();
        }

        // Clients (the host's included) rebuild the texture once per received batch, not once per cell.
        private void HandleScorchCellsChanged(SyncDictionaryOperation op, int key, byte level, bool asServer)
        {
            if (asServer || op != SyncDictionaryOperation.Complete && op != SyncDictionaryOperation.Clear)
                return;

            AtmosScorchView.Apply(_scorchCells, _scorchCells.Count);
        }
    }
}
