using SS3D.Systems.Tile.SpawnPoints;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.Commands
{
    /// <summary>A new delivery beacon on a tile, with a name of its own. A tile that has one keeps it, and it turns to face the new way.</summary>
    public sealed class PlaceDeliveryBeaconCommand : BeaconCommand
    {
        private readonly Vector3 _position;
        private readonly Direction _side;

        public PlaceDeliveryBeaconCommand(Vector3 position, Direction side)
        {
            _position = position;
            _side = side;
        }

        public override MapEditorCommandDto ToDto() =>
            new()
            {
                Kind = MapEditorCommandKind.PlaceSpawnPoint,
                AssetName = MapEditorSpawnCatalog.DeliveryKey,
                Position = _position,
                Direction = _side,
            };

        protected override void Plan(SpawnPointRegistry registry,
            List<(Vector3 Position, SpawnPointRecord? Before, SpawnPointRecord? After)> changes)
        {
            Vector3 snapped = TileHelper.GetClosestPosition(_position);
            string name = registry.TryGetAt(snapped, out SpawnPointRecord there) && DeliveryBeaconNames.IsBeacon(there)
                ? there.BeaconName
                : DeliveryBeaconNames.NextName(registry.Records);
            Change(registry, SpawnPointRecord.ForDeliveryBeacon(name, snapped, _side), changes);
        }
    }

    /// <summary>Renames a delivery beacon or turns it to another side.</summary>
    public sealed class EditDeliveryBeaconCommand : BeaconCommand
    {
        private readonly Vector3 _position;
        private readonly string _name;
        private readonly Direction _side;

        public EditDeliveryBeaconCommand(Vector3 position, string name, Direction side)
        {
            _position = position;
            _name = name;
            _side = side;
        }

        public override MapEditorCommandDto ToDto() =>
            new()
            {
                Kind = MapEditorCommandKind.SetDeliveryBeacon,
                Position = _position,
                BeaconName = _name,
                Direction = _side,
            };

        protected override void Plan(SpawnPointRegistry registry,
            List<(Vector3 Position, SpawnPointRecord? Before, SpawnPointRecord? After)> changes)
        {
            if (!registry.TryGetAt(_position, out SpawnPointRecord beacon) || !DeliveryBeaconNames.IsBeacon(beacon))
                return;

            SpawnPointRecord edited = DeliveryBeaconNames.Renamed(registry.Records, beacon, _name);
            edited.Direction = _side;
            Change(registry, edited, changes);
        }
    }
}
