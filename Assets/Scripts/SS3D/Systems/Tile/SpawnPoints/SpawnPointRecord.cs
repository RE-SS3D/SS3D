using System;
using UnityEngine;

namespace SS3D.Systems.Tile.SpawnPoints
{
    /// <summary>
    /// One authored spawn marker on a station map. At most one marker per tile
    /// (see <see cref="SpawnPointRegistry"/>).
    /// </summary>
    [Serializable]
    public struct SpawnPointRecord : IEquatable<SpawnPointRecord>
    {
        public SpawnPointKind Kind;
        public string JobName;
        public AntagonistSpawnCategory AntagonistCategory;
        /// <summary>Which creature, by its NPC catalog id; creature markers only.</summary>
        public string CreatureId;
        /// <summary>This stop's name; patrol and delivery beacons only.</summary>
        public string BeaconName;
        /// <summary>The name of the stop a bot walks to next, empty for none; patrol beacons only.</summary>
        public string NextBeacon;
        public Vector3 Position;
        public Direction Direction;

        public static SpawnPointRecord ForJob(string jobName, Vector3 position, Direction direction) =>
            new()
            {
                Kind = SpawnPointKind.Job,
                JobName = jobName ?? string.Empty,
                Position = position,
                Direction = direction,
            };

        public static SpawnPointRecord ForAntagonist(
            AntagonistSpawnCategory category, Vector3 position, Direction direction) =>
            new()
            {
                Kind = SpawnPointKind.Antagonist,
                JobName = string.Empty,
                AntagonistCategory = category,
                Position = position,
                Direction = direction,
            };

        public static SpawnPointRecord ForCreature(string creatureId, Vector3 position, Direction direction) =>
            new()
            {
                Kind = SpawnPointKind.Creature,
                JobName = string.Empty,
                CreatureId = creatureId ?? string.Empty,
                Position = position,
                Direction = direction,
            };

        public static SpawnPointRecord ForPatrolBeacon(string name, string next, Vector3 position, Direction direction) =>
            new()
            {
                Kind = SpawnPointKind.PatrolBeacon,
                JobName = string.Empty,
                BeaconName = name ?? string.Empty,
                NextBeacon = next ?? string.Empty,
                Position = position,
                Direction = direction,
            };

        public static SpawnPointRecord ForDeliveryBeacon(string name, Vector3 position, Direction side) =>
            new()
            {
                Kind = SpawnPointKind.DeliveryBeacon,
                JobName = string.Empty,
                BeaconName = name ?? string.Empty,
                Position = position,
                Direction = side,
            };

        public static SpawnPointRecord ForEvacDock(Vector3 position, Direction outward) => ForDock(SpawnPointKind.EvacDock, position, outward);

        public static SpawnPointRecord ForCargoDock(Vector3 position, Direction outward) => ForDock(SpawnPointKind.CargoDock, position, outward);

        private static SpawnPointRecord ForDock(SpawnPointKind kind, Vector3 position, Direction outward) =>
            new()
            {
                Kind = kind,
                JobName = string.Empty,
                Position = position,
                Direction = outward,
            };

        // A text a record never set is null, and one loaded from a save is empty: they are the same record.
        public bool Equals(SpawnPointRecord other) =>
            Kind == other.Kind
            && AntagonistCategory == other.AntagonistCategory
            && Direction == other.Direction
            && Position == other.Position
            && Same(JobName, other.JobName)
            && Same(CreatureId, other.CreatureId)
            && Same(BeaconName, other.BeaconName)
            && Same(NextBeacon, other.NextBeacon);

        private static bool Same(string a, string b) => string.Equals(a ?? string.Empty, b ?? string.Empty, StringComparison.Ordinal);

        public override bool Equals(object obj) => obj is SpawnPointRecord other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = (int)Kind;
                hash = (hash * 397) ^ (JobName ?? string.Empty).GetHashCode();
                hash = (hash * 397) ^ (int)AntagonistCategory;
                hash = (hash * 397) ^ (CreatureId ?? string.Empty).GetHashCode();
                hash = (hash * 397) ^ (BeaconName ?? string.Empty).GetHashCode();
                hash = (hash * 397) ^ (NextBeacon ?? string.Empty).GetHashCode();
                hash = (hash * 397) ^ Position.GetHashCode();
                hash = (hash * 397) ^ (int)Direction;
                return hash;
            }
        }
    }
}
