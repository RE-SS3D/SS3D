using FishNet.Object;
using SS3D.Systems.Tile.GasMarkers;
using SS3D.Systems.Tile.SpawnPoints;
using System.Linq;
using System.Linq;

namespace SS3D.Systems.Tile
{
    public partial class TileSubSystem
    {
        private readonly GasMarkerRegistry _gasMarkers = new();

        public GasMarkerRegistry GasMarkers => _gasMarkers;

        public override void OnStartServer()
        {
            base.OnStartServer();
            _gasMarkers.Changed += SyncMarkersToClients;
            _spawnPoints.Changed += SyncMarkersToClients;
            SyncMarkersToClients();
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            _gasMarkers.Changed -= SyncMarkersToClients;
            _spawnPoints.Changed -= SyncMarkersToClients;
        }

        // Of the spawn markers only patrol beacons go out, for a remote editor: the rest would give antagonists away.
        private void SyncMarkersToClients() =>
            RpcSyncMarkers(_gasMarkers.Records.ToArray(), _spawnPoints.Records.Where(PatrolBeaconRoute.IsBeacon).ToArray());

        [ObserversRpc(BufferLast = true)]
        private void RpcSyncMarkers(GasMarkerRecord[] gas, SpawnPointRecord[] beacons)
        {
            if (IsServerInitialized)
                return;

            _gasMarkers.ReplaceAll(gas);
            _spawnPoints.ReplaceAll(beacons);
        }
    }
}
