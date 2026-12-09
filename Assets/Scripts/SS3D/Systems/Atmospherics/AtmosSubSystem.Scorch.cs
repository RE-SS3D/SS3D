using FishNet.Object;
using SS3D.Systems.Atmospherics.Visualization;
using SS3D.Systems.Tile;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>Fire scorching the station (<see cref="AtmosScorch"/>): accumulated on the server, drawn by every client.</summary>
    public sealed partial class AtmosSubSystem
    {
        /// <summary>Atmos ticks between scorch syncs (1 s): char changes slowly, and each sync is the whole set.</summary>
        private const int ScorchSyncTicks = 5;

        private readonly AtmosScorch _scorch = new();
        private int _scorchTicks;

        /// <summary>Server: how charred the cell at a tile is, 0..1.</summary>
        public float ScorchAt(TileCoord coord) => _scorch.LevelAt(coord);

        private void TickScorch()
        {
            _scorch.Accumulate(_simulation, AtmosConstants.TickInterval);
            if (++_scorchTicks < ScorchSyncTicks)
                return;

            _scorchTicks = 0;
            _scorch.PruneMissing(_simulation);
            if (_scorch.Dirty)
                SendScorch();
        }

        /// <summary>Server: a new or cleared map starts clean.</summary>
        private void ResetScorch()
        {
            bool hadScorch = _scorch.Count > 0;
            _scorch.Clear();
            _scorchTicks = 0;
            if (hadScorch && IsServerInitialized)
                SendScorch();
        }

        private void SendScorch()
        {
            _scorch.TakeSnapshot(out int[] coords, out byte[] levels);
            RpcSyncScorch(coords, levels);
        }

        // Buffered whole set, so a client joining after the fire still sees the room it left.
        [ObserversRpc(BufferLast = true, RunLocally = true)]
        private void RpcSyncScorch(int[] packedCoords, byte[] levels) => AtmosScorchView.Apply(packedCoords, levels);
    }
}
