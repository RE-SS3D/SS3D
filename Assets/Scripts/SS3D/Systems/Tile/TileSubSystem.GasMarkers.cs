using FishNet.Object;
using SS3D.Systems.Tile.GasMarkers;
using SS3D.Systems.Tile.SpawnPoints;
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
            _gasMarkers.Changed += SyncGasMarkersToClients;
            _spawnPoints.Changed += SyncBeaconsToClients;
            SyncGasMarkersToClients();
            SyncBeaconsToClients();
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            _gasMarkers.Changed -= SyncGasMarkersToClients;
            _spawnPoints.Changed -= SyncBeaconsToClients;
        }

        private void SyncGasMarkersToClients() => RpcSyncGasMarkers(_gasMarkers.Records.ToArray());

        // Of the spawn markers only the beacons and docks go out, for a remote editor: the rest would give antagonists away. Apart
        // from the gas markers, so a spawn-marker edit doesn't resend those.
        private void SyncBeaconsToClients() => RpcSyncBeacons(_spawnPoints.Records.Where(IsSentToClients).ToArray());

        private static bool IsSentToClients(SpawnPointRecord record) =>
            record.Kind is SpawnPointKind.PatrolBeacon or SpawnPointKind.DeliveryBeacon or SpawnPointKind.EvacDock
                or SpawnPointKind.CargoDock;

        [ObserversRpc(BufferLast = true)]
        private void RpcSyncGasMarkers(GasMarkerRecord[] records)
        {
            if (!IsServerInitialized)
                _gasMarkers.ReplaceAll(records);
        }

        [ObserversRpc(BufferLast = true)]
        private void RpcSyncBeacons(SpawnPointRecord[] beacons)
        {
            if (!IsServerInitialized)
                _spawnPoints.ReplaceAll(beacons);
        }
    }
}
