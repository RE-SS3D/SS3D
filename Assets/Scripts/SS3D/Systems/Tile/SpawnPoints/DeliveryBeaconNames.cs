using System.Collections.Generic;
using System.Linq;

namespace SS3D.Systems.Tile.SpawnPoints
{
    /// <summary>
    /// How a map's delivery beacons are named (bots.md, /tg/ <c>navbeacon</c>'s <c>location</c>): a MULEbot is sent to a
    /// name, so no two share one. Pure.
    /// </summary>
    public static class DeliveryBeaconNames
    {
        public const string NamePrefix = "Delivery ";

        public static bool IsBeacon(SpawnPointRecord record) => record.Kind == SpawnPointKind.DeliveryBeacon;

        /// <summary>"Delivery N", the first such name no beacon has.</summary>
        public static string NextName(IReadOnlyList<SpawnPointRecord> records)
        {
            int number = 1;
            while (IsTaken(records, NamePrefix + number))
            {
                number++;
            }

            return NamePrefix + number;
        }

        /// <summary><paramref name="beacon"/> renamed; it keeps its name when the new one is empty or another beacon's.</summary>
        public static SpawnPointRecord Renamed(IReadOnlyList<SpawnPointRecord> records, SpawnPointRecord beacon, string name)
        {
            string clean = PatrolBeaconRoute.Clean(name);
            if (clean.Length > 0 && !records.Any(other => IsBeacon(other) && other.Position != beacon.Position && other.BeaconName == clean))
            {
                beacon.BeaconName = clean;
            }

            return beacon;
        }

        private static bool IsTaken(IReadOnlyList<SpawnPointRecord> records, string name) =>
            records.Any(record => IsBeacon(record) && record.BeaconName == name);
    }
}
