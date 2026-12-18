using SS3D.Systems.Tile.MapEditor;
using SS3D.Systems.Tile.MapEditor.SystemsView;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Bots.SystemsView
{
    /// <summary>What is wrong with the patrol routes, for the view's markers and Map Check. Pure.</summary>
    public static class PatrolProblemAnalyzer
    {
        public const byte NoWay = 1;
        public const byte MissingNext = 2;
        public const byte NoNext = 3;
        public const byte SameName = 4;

        public static readonly SystemsViewProblemKind[] Kinds =
        {
            new(NoWay, "No way there", "a bot can't walk from this beacon to its next one, so it skips it"),
            new(MissingNext, "Next beacon missing", "it leads to a beacon that isn't on the map"),
            new(NoNext, "Leads nowhere", "it has no next beacon, so a bot picks the nearest"),
            new(SameName, "Name used twice", "bots only ever find one of the beacons with this name"),
        };

        public static List<SystemsViewIssue> Analyze(IReadOnlyList<PatrolLeg> legs)
        {
            List<SystemsViewIssue> issues = new();
            foreach (PatrolLeg leg in legs)
            {
                PatrolBeacon beacon = leg.Beacon;
                if (beacon.Next.Length == 0)
                {
                    if (legs.Count > 1)
                        issues.Add(Issue(NoNext, beacon, $"{beacon.Name} has no next beacon."));
                }
                else if (leg.Next < 0)
                {
                    issues.Add(Issue(MissingNext, beacon, $"{beacon.Name} leads to \"{beacon.Next}\", which isn't on the map."));
                }
                else if (leg.Walk == null && legs[leg.Next] != leg)
                {
                    issues.Add(Issue(NoWay, beacon, $"A bot can't walk from {beacon.Name} to {beacon.Next}."));
                }
            }

            foreach (IGrouping<string, PatrolLeg> named in legs.GroupBy(leg => leg.Beacon.Name).Where(group => group.Count() > 1))
            {
                SystemsViewIssue issue = Issue(SameName, named.First().Beacon, $"{named.Count()} beacons are called \"{named.Key}\".");
                issue.Markers = named.Select(leg => MarkerAt(SameName, leg.Beacon)).ToArray();
                issues.Add(issue);
            }

            return issues;
        }

        private static SystemsViewKey MarkerAt(byte code, PatrolBeacon beacon) =>
            new(beacon.Cell, SystemsViewProblems.MarkerSlot(code));

        private static SystemsViewIssue Issue(byte code, PatrolBeacon beacon, string body)
        {
            SystemsViewProblems.TryGetKind(Kinds, code, out SystemsViewProblemKind kind);
            return new SystemsViewIssue
            {
                Id = $"patrol:{code}:{beacon.Cell.x}:{beacon.Cell.y}",
                Category = "Patrol",
                Title = $"{kind.Name}: {beacon.Name}",
                Body = body,
                EntryKey = MapEditorSpawnCatalog.BeaconKey,
                Position = new Vector3(beacon.Cell.x, 0f, beacon.Cell.y),
                Markers = new[] { MarkerAt(code, beacon) },
            };
        }
    }
}
