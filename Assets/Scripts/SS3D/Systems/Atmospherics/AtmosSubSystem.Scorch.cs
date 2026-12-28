using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Systems.Atmospherics.Visualization;
using SS3D.Systems.Tile;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>Fire scorching the station (<see cref="AtmosScorch"/>): accumulated on the server, drawn by every client.</summary>
    public sealed partial class AtmosSubSystem
    {
        private readonly AtmosScorchSync _scorch = new();

        /// <summary>
        /// Char level (byte) per tile (<see cref="AtmosScorch.KeyOf"/>). FishNet sends only the cells that changed, at
        /// most once a second, and the whole set to a client that joins after the fire. Whole-set resends every second
        /// came to 8 KB/s per client for one burning room and up to 40 KB/s at the cell cap.
        /// </summary>
        private readonly SyncDictionary<long, byte> _scorchCells = new(new SyncTypeSettings(1f));

        private int _scorchLayout;

        /// <summary>Server: how charred the cell at a tile is, 0..1.</summary>
        public float ScorchAt(TileCoord coord) => _scorch.Scorch.LevelAt(coord);

        /// <summary>Server: chars a cell further from a fire atmos doesn't run (burning liquid); it syncs with the rest.</summary>
        public void ServerChar(TileCoord coord, float amount) => _scorch.Scorch.Char(coord, amount);

        /// <summary>Server: chars the cell at <paramref name="coord"/> to <paramref name="level"/> and syncs it now (automation).</summary>
        public void ServerScorch(TileCoord coord, float level) => _scorch.Set(coord, level, _scorchCells);

        private void TickScorch() => _scorch.Tick(_simulation, _scorchCells);

        /// <summary>Server: a new or cleared map starts clean.</summary>
        private void ResetScorch() => _scorch.Reset(_scorchCells, IsServerInitialized);

        // A late joiner's cells can arrive before this runs: draw what is already there.
        private void StartScorchClient()
        {
            _scorchCells.OnChange += HandleScorchCellsChanged;
            if (_scorchCells.Count > 0)
                DrawScorch();
        }

        // A shuttle's cells may come before its map, and move when the chart is laid out anew.
        private void Update()
        {
            if (IsClientStarted && _scorchCells.Count > 0 && SubSystems.TryGet(out TileSubSystem tiles) && tiles.Maps.Chart.Version != _scorchLayout)
                DrawScorch();
        }

        private void DrawScorch()
        {
            TileChart chart = SubSystems.TryGet(out TileSubSystem tiles) ? tiles.Maps.Chart : null;
            _scorchLayout = chart?.Version ?? 0;
            AtmosScorchView.Apply(_scorchCells, _scorchCells.Count, chart);
        }

        public override void OnStopClient()
        {
            base.OnStopClient();
            _scorchCells.OnChange -= HandleScorchCellsChanged;
            AtmosScorchView.Clear();
        }

        // Clients (the host's included) rebuild the texture once per received batch, not once per cell.
        private void HandleScorchCellsChanged(SyncDictionaryOperation op, long key, byte level, bool asServer)
        {
            if (asServer || op != SyncDictionaryOperation.Complete && op != SyncDictionaryOperation.Clear)
                return;

            DrawScorch();
        }
    }
}
