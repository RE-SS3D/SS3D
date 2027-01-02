using SS3D.Systems.Tile.SpawnPoints;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.Commands
{
    /// <summary>
    /// An edit to the patrol or delivery beacons. One to the patrol may touch more than one marker, so the route stays joined
    /// (<see cref="PatrolBeaconRoute"/>). What changes is worked out when it first applies, so several in one gesture each
    /// see the ones before; undo puts every touched tile back.
    /// </summary>
    public abstract class BeaconCommand : IMapEditorCommand, IReportsChange
    {
        private List<(Vector3 Position, SpawnPointRecord? Before, SpawnPointRecord? After)> _changes;

        public bool Changed => _changes == null || _changes.Count > 0;

        public abstract MapEditorCommandDto ToDto();

        public void Apply(MapEditorCommandContext ctx)
        {
            if (ctx.SpawnPoints == null)
                return;

            if (_changes == null)
            {
                _changes = new();
                Plan(ctx.SpawnPoints, _changes);
            }

            foreach ((Vector3 position, _, SpawnPointRecord? after) in _changes)
                Set(ctx.SpawnPoints, position, after);

            if (_changes.Count > 0)
                ctx.NotifySpawnPointsChanged();
        }

        public void Revert(MapEditorCommandContext ctx)
        {
            if (ctx.SpawnPoints == null || _changes == null || _changes.Count == 0)
                return;

            for (int i = _changes.Count - 1; i >= 0; i--)
                Set(ctx.SpawnPoints, _changes[i].Position, _changes[i].Before);

            ctx.NotifySpawnPointsChanged();
        }

        /// <summary>Lists each touched tile with its marker before and after; null for none.</summary>
        protected abstract void Plan(SpawnPointRegistry registry,
            List<(Vector3 Position, SpawnPointRecord? Before, SpawnPointRecord? After)> changes);

        protected static void Replace(SpawnPointRegistry registry, List<SpawnPointRecord> records,
            List<(Vector3 Position, SpawnPointRecord? Before, SpawnPointRecord? After)> changes)
        {
            foreach (SpawnPointRecord record in records)
            {
                changes.Add((record.Position,
                    registry.TryGetAt(record.Position, out SpawnPointRecord before) ? before : null, record));
            }
        }

        /// <summary>Puts one marker down, if that changes anything.</summary>
        protected static void Change(SpawnPointRegistry registry, SpawnPointRecord record,
            List<(Vector3 Position, SpawnPointRecord? Before, SpawnPointRecord? After)> changes)
        {
            bool occupied = registry.TryGetAt(record.Position, out SpawnPointRecord before);
            if (!occupied || !before.Equals(record))
                changes.Add((record.Position, occupied ? before : null, record));
        }

        private static void Set(SpawnPointRegistry registry, Vector3 position, SpawnPointRecord? record)
        {
            if (record is { } marker)
                registry.TryPlace(marker);
            else
                registry.TryClearAt(position, out _);
        }
    }

    /// <summary>A new beacon on a tile, named and joined into the route. A tile that has one already keeps it.</summary>
    public sealed class PlacePatrolBeaconCommand : BeaconCommand
    {
        private readonly Vector3 _position;
        private readonly Direction _direction;

        public PlacePatrolBeaconCommand(Vector3 position, Direction direction)
        {
            _position = position;
            _direction = direction;
        }

        public override MapEditorCommandDto ToDto() =>
            new()
            {
                Kind = MapEditorCommandKind.PlaceSpawnPoint,
                AssetName = MapEditorSpawnCatalog.BeaconKey,
                Position = _position,
                Direction = _direction,
            };

        protected override void Plan(SpawnPointRegistry registry,
            List<(Vector3 Position, SpawnPointRecord? Before, SpawnPointRecord? After)> changes)
        {
            Vector3 snapped = TileHelper.GetClosestPosition(_position);
            if (registry.TryGetAt(snapped, out SpawnPointRecord there) && PatrolBeaconRoute.IsBeacon(there))
                return;

            List<SpawnPointRecord> records = new();
            PatrolBeaconRoute.Add(registry.Records, snapped, _direction, records);
            Replace(registry, records, changes);
        }
    }

    /// <summary>Takes a beacon off the map; the ones that led to it lead on to where it did.</summary>
    public sealed class RemovePatrolBeaconCommand : BeaconCommand
    {
        private readonly Vector3 _position;

        public RemovePatrolBeaconCommand(Vector3 position) => _position = position;

        public override MapEditorCommandDto ToDto() =>
            new() { Kind = MapEditorCommandKind.ClearSpawnPoint, Position = _position };

        protected override void Plan(SpawnPointRegistry registry,
            List<(Vector3 Position, SpawnPointRecord? Before, SpawnPointRecord? After)> changes)
        {
            if (!registry.TryGetAt(_position, out SpawnPointRecord removed) || !PatrolBeaconRoute.IsBeacon(removed))
                return;

            List<SpawnPointRecord> records = new();
            PatrolBeaconRoute.Remove(registry.Records, removed, records);
            Replace(registry, records, changes);
            changes.Add((removed.Position, removed, null));
        }
    }

    /// <summary>Renames a beacon or changes its next stop.</summary>
    public sealed class EditPatrolBeaconCommand : BeaconCommand
    {
        private readonly Vector3 _position;
        private readonly string _name;
        private readonly string _next;

        public EditPatrolBeaconCommand(Vector3 position, string name, string next)
        {
            _position = position;
            _name = name;
            _next = next;
        }

        public override MapEditorCommandDto ToDto() =>
            new()
            {
                Kind = MapEditorCommandKind.SetPatrolBeacon,
                Position = _position,
                BeaconName = _name,
                BeaconNext = _next,
            };

        protected override void Plan(SpawnPointRegistry registry,
            List<(Vector3 Position, SpawnPointRecord? Before, SpawnPointRecord? After)> changes)
        {
            if (!registry.TryGetAt(_position, out SpawnPointRecord beacon) || !PatrolBeaconRoute.IsBeacon(beacon))
                return;

            List<SpawnPointRecord> records = new();
            PatrolBeaconRoute.Edit(registry.Records, beacon, _name, _next, records);
            records.RemoveAll(record => registry.TryGetAt(record.Position, out SpawnPointRecord before) && before.Equals(record));
            Replace(registry, records, changes);
        }
    }
}
