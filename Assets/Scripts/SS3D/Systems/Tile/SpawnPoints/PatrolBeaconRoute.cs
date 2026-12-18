using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Tile.SpawnPoints
{
    /// <summary>
    /// What an edit to a map's patrol beacons does to the route (bots.md §3, /tg/ <c>next_patrol</c>): how a new beacon is
    /// named and joins it, and which others change when one is renamed or removed. Pure; each call fills <c>changed</c>
    /// with the records as they must become.
    /// </summary>
    public static class PatrolBeaconRoute
    {
        public const string NamePrefix = "Beacon ";
        public const int MaxNameLength = 24;

        /// <summary>A name as it is kept: one line, trimmed, no longer than <see cref="MaxNameLength"/>.</summary>
        public static string Clean(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return string.Empty;
            }

            string line = new string(name.Where(c => !char.IsControl(c)).ToArray()).Trim();
            return line.Length <= MaxNameLength ? line : line.Substring(0, MaxNameLength).TrimEnd();
        }

        public static bool IsBeacon(SpawnPointRecord record) => record.Kind == SpawnPointKind.PatrolBeacon;

        /// <summary>"Beacon N", one past the highest such number on the map.</summary>
        public static string NextName(IReadOnlyList<SpawnPointRecord> records)
        {
            int highest = 0;
            foreach (SpawnPointRecord record in records)
            {
                if (IsBeacon(record))
                {
                    highest = Mathf.Max(highest, NumberOf(record.BeaconName));
                }
            }

            return NamePrefix + (highest + 1);
        }

        /// <summary>
        /// A new beacon joins the route after the highest-numbered one (else the last placed), so beacons placed in walking
        /// order make a loop with nothing typed.
        /// </summary>
        public static void Add(IReadOnlyList<SpawnPointRecord> records, Vector3 position, Direction direction,
            List<SpawnPointRecord> changed)
        {
            string name = NextName(records);
            bool hasTail = false;
            SpawnPointRecord tail = default;
            foreach (SpawnPointRecord record in records)
            {
                if (IsBeacon(record) && (!hasTail || NumberOf(record.BeaconName) >= NumberOf(tail.BeaconName)))
                {
                    tail = record;
                    hasTail = true;
                }
            }

            string next = string.Empty;
            if (hasTail)
            {
                next = string.IsNullOrEmpty(tail.NextBeacon) ? tail.BeaconName : tail.NextBeacon;
                tail.NextBeacon = name;
                changed.Add(tail);
            }

            changed.Add(SpawnPointRecord.ForPatrolBeacon(name, next, position, direction));
        }

        /// <summary>Beacons that led to <paramref name="removed"/> now lead where it did.</summary>
        public static void Remove(IReadOnlyList<SpawnPointRecord> records, SpawnPointRecord removed, List<SpawnPointRecord> changed)
        {
            if (string.IsNullOrEmpty(removed.BeaconName))
            {
                return;
            }

            foreach (SpawnPointRecord record in records)
            {
                if (!IsBeacon(record) || record.Position == removed.Position || record.NextBeacon != removed.BeaconName)
                {
                    continue;
                }

                SpawnPointRecord relinked = record;
                relinked.NextBeacon = removed.NextBeacon == record.BeaconName || removed.NextBeacon == removed.BeaconName
                    ? string.Empty
                    : removed.NextBeacon;
                changed.Add(relinked);
            }
        }

        /// <summary>
        /// Gives <paramref name="beacon"/> a name and a next stop. An empty name keeps the old one; a rename carries the
        /// beacons that led to it along.
        /// </summary>
        public static void Edit(IReadOnlyList<SpawnPointRecord> records, SpawnPointRecord beacon, string name, string next,
            List<SpawnPointRecord> changed)
        {
            string old = beacon.BeaconName ?? string.Empty;
            string renamed = Clean(name);
            if (renamed.Length == 0)
            {
                renamed = old;
            }

            SpawnPointRecord edited = beacon;
            edited.BeaconName = renamed;
            edited.NextBeacon = Clean(next) == old ? renamed : Clean(next);
            changed.Add(edited);
            if (renamed == old || old.Length == 0)
            {
                return;
            }

            foreach (SpawnPointRecord record in records)
            {
                if (IsBeacon(record) && record.Position != beacon.Position && record.NextBeacon == old)
                {
                    SpawnPointRecord relinked = record;
                    relinked.NextBeacon = renamed;
                    changed.Add(relinked);
                }
            }
        }

        /// <summary>The N of "Beacon N"; 0 for any other name.</summary>
        private static int NumberOf(string name) =>
            name != null && name.StartsWith(NamePrefix, StringComparison.Ordinal)
            && int.TryParse(name.Substring(NamePrefix.Length), out int number) ? number : 0;
    }
}
