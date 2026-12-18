using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Bots.SystemsView
{
    /// <summary>One beacon and the walk from it to its next one.</summary>
    public sealed class PatrolLeg
    {
        public PatrolBeacon Beacon;

        /// <summary>The index of the leg its next beacon starts; -1 for no next, or one that isn't there.</summary>
        public int Next = -1;

        /// <summary>The tiles walked, this beacon's own first; null when there is no next or no way to it.</summary>
        public List<Vector2Int> Walk;

        /// <summary>Which route it belongs to, from 1: beacons joined by their next links share one.</summary>
        public int Route;
    }

    /// <summary>The station's patrol routes, worked out from its beacons. Pure; the walk itself is asked for.</summary>
    public static class PatrolPlan
    {
        /// <summary>Fills <paramref name="path"/> with the tiles after <paramref name="from"/> up to <paramref name="to"/>; false with no way.</summary>
        public delegate bool Pathfinder(Vector2Int from, Vector2Int to, List<Vector2Int> path);

        /// <summary>A leg per beacon, in name order ("Beacon 2" before "Beacon 10").</summary>
        public static List<PatrolLeg> Build(IEnumerable<PatrolBeacon> beacons, Pathfinder pathfinder)
        {
            List<PatrolLeg> legs = beacons
                .OrderBy(beacon => beacon.Name.Length).ThenBy(beacon => beacon.Name, System.StringComparer.Ordinal)
                .ThenBy(beacon => beacon.Cell.x).ThenBy(beacon => beacon.Cell.y)
                .Select(beacon => new PatrolLeg { Beacon = beacon })
                .ToList();

            List<Vector2Int> path = new();
            foreach (PatrolLeg leg in legs)
            {
                leg.Next = legs.FindIndex(other => other.Beacon.Name.Length > 0 && other.Beacon.Name == leg.Beacon.Next);
                if (leg.Next < 0 || legs[leg.Next] == leg)
                {
                    continue;
                }

                Vector2Int to = legs[leg.Next].Beacon.Cell;
                path.Clear();
                if (pathfinder(leg.Beacon.Cell, to, path))
                {
                    leg.Walk = new List<Vector2Int>(path.Count + 1) { leg.Beacon.Cell };
                    leg.Walk.AddRange(path);
                }
            }

            NumberRoutes(legs);
            return legs;
        }

        private static void NumberRoutes(List<PatrolLeg> legs)
        {
            // Union-find over the next links: a chain, a loop and anything feeding into them are one route.
            int[] root = Enumerable.Range(0, legs.Count).ToArray();
            int Find(int i) => root[i] == i ? i : root[i] = Find(root[i]);
            for (int i = 0; i < legs.Count; i++)
            {
                if (legs[i].Next >= 0)
                {
                    root[Find(i)] = Find(legs[i].Next);
                }
            }

            Dictionary<int, int> numbers = new();
            for (int i = 0; i < legs.Count; i++)
            {
                int top = Find(i);
                if (!numbers.TryGetValue(top, out int number))
                {
                    number = numbers.Count + 1;
                    numbers.Add(top, number);
                }

                legs[i].Route = number;
            }
        }
    }
}
