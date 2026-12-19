using SS3D.Core;
using SS3D.Systems.Navigation;
using SS3D.Systems.Npc;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor.SystemsView;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Bots.SystemsView
{
    /// <summary>
    /// Server: the Patrol view (Documents/architecture/systems/bots.md, Patrol view). One network per route, its line the
    /// walk a bot takes from each beacon to the next, and a badge per beacon pointing along it. Plans again when a beacon
    /// or the map changes.
    /// </summary>
    public sealed class PatrolSystemsViewSource : ISystemsViewSource
    {
        public const byte KindBeacon = 1;

        /// <summary>Badge state: it has a way on, and the badge's facing is its first step.</summary>
        public const byte Leads = 1;

        /// <summary>Lines that share a tile sit side by side; past this many routes they overlap again.</summary>
        public const int Slots = 4;

        private readonly Action<List<PatrolBeacon>> _beacons;
        private readonly PatrolPlan.Pathfinder _pathfinder;
        private readonly Func<int> _mapVersion;
        private readonly List<PatrolBeacon> _current = new();
        private List<PatrolLeg> _legs;
        private List<SystemsViewIssue> _issues;
        private int _signature;
        private int _version = 1;

        public PatrolSystemsViewSource(Action<List<PatrolBeacon>> beacons, PatrolPlan.Pathfinder pathfinder, Func<int> mapVersion)
        {
            _beacons = beacons;
            _pathfinder = pathfinder;
            _mapVersion = mapVersion;
        }

        public SystemsViewKind View => SystemsViewKind.Patrol;

        public bool SimulationPaused => false;

        public bool AnalysisCurrent => true;

        public int StructureVersion
        {
            get
            {
                Poll();
                return _version;
            }
        }

        /// <summary>The station's own: its beacons, its walkers' paths, its tile map.</summary>
        public static PatrolSystemsViewSource ForStation()
        {
            // Its own navigator, so drawing the routes never takes a bot's search.
            NpcNavigator navigator = new();
            return new PatrolSystemsViewSource(PatrolBeacons.Collect,
                (from, to, path) =>
                {
                    navigator.BeginTick();
                    return navigator.TryFindPath(NavMode.Walker, from, to, path, out NavResult result, opensDoor: BotAccess.OpensDoor)
                        && result == NavResult.Found;
                },
                () => SubSystems.TryGet(out TileSubSystem tiles) && tiles.CurrentMap != null
                    ? HashCode.Combine(tiles.CurrentMap, tiles.CurrentMap.StructureVersion)
                    : 0);
        }

        public SystemsViewStructure BuildStructure()
        {
            Plan();
            SystemsViewStructure structure = new(SystemsViewKind.Patrol);
            Dictionary<SystemsViewKey, (int Route, byte Links)> lines = new();
            foreach (PatrolLeg leg in _legs)
            {
                if (!structure.Networks.ContainsKey(leg.Route))
                {
                    structure.Set(new SystemsViewNetwork
                    {
                        ViewId = leg.Route,
                        Label = $"Route from {leg.Beacon.Name}",
                        Family = SystemsViewPalette.AnyHue,
                    });
                }

                Direction facing = Direction.North;
                if (leg.Walk is { Count: > 1 })
                {
                    byte slot = (byte)((leg.Route - 1) % Slots);
                    for (int i = 1; i < leg.Walk.Count; i++)
                        Join(lines, slot, leg.Route, leg.Walk[i - 1], leg.Walk[i]);
                    facing = Toward(leg.Walk[1] - leg.Walk[0]);
                }

                structure.Set(new SystemsViewBadge
                {
                    Key = new SystemsViewKey(leg.Beacon.Cell),
                    Kind = KindBeacon,
                    State = leg.Walk is { Count: > 1 } ? Leads : (byte)0,
                    Facing = facing,
                    ViewId = leg.Route,
                });
            }

            foreach (KeyValuePair<SystemsViewKey, (int Route, byte Links)> line in lines)
                structure.Set(new SystemsViewSegment { Key = line.Key, ViewId = line.Value.Route, Links = line.Value.Links });

            SystemsViewProblems.AddMarkers(structure, _issues);
            return structure;
        }

        public IReadOnlyList<SystemsViewIssue> Analyze()
        {
            Poll();
            Plan();
            return _issues;
        }

        public bool ReadLive(int viewId, out SystemsViewLiveNetwork live)
        {
            Plan();
            List<PatrolLeg> route = _legs.Where(leg => leg.Route == viewId).ToList();
            live = new SystemsViewLiveNetwork
            {
                ViewId = viewId,
                Rows = new[]
                {
                    new SystemsViewLiveRow("Beacons", route.Count.ToString()),
                    new SystemsViewLiveRow("Tiles walked", route.Sum(leg => leg.Walk != null ? leg.Walk.Count - 1 : 0).ToString()),
                },
                Devices = route.Select(leg => new SystemsViewLiveDevice
                {
                    Key = new SystemsViewKey(leg.Beacon.Cell),
                    Label = leg.Beacon.Name,
                    Detail = leg.Beacon.Next.Length == 0 ? "leads nowhere"
                        : leg.Walk != null ? $"then {leg.Beacon.Next}, {leg.Walk.Count - 1} tiles"
                        : $"can't reach {leg.Beacon.Next}",
                }).ToArray(),
            };
            return route.Count > 0;
        }

        private static void Join(Dictionary<SystemsViewKey, (int Route, byte Links)> lines, byte slot, int route,
            Vector2Int from, Vector2Int to)
        {
            Vector2Int step = to - from;
            if (step.x != 0 && step.y != 0)
            {
                // Lines only run north, south, east and west: a diagonal step goes round its corner, open on both sides.
                Vector2Int corner = new(to.x, from.y);
                Join(lines, slot, route, from, corner);
                Join(lines, slot, route, corner, to);
                return;
            }

            Link(lines, new SystemsViewKey(from, slot), route, SystemsViewLinks.Bit(Toward(step)));
            Link(lines, new SystemsViewKey(to, slot), route, SystemsViewLinks.Bit(Toward(-step)));
        }

        private static void Link(Dictionary<SystemsViewKey, (int Route, byte Links)> lines, SystemsViewKey key, int route, byte bit) =>
            lines[key] = (route, (byte)(bit | (lines.TryGetValue(key, out (int Route, byte Links) there) ? there.Links : 0)));

        // The nearest of the four to a step; a diagonal reads as its east or west half.
        private static Direction Toward(Vector2Int step) =>
            step.x > 0 ? Direction.East : step.x < 0 ? Direction.West : step.y < 0 ? Direction.South : Direction.North;

        private void Poll()
        {
            _beacons(_current);
            HashCode hash = new();
            hash.Add(_mapVersion());
            hash.Add(_current.Count);
            foreach (PatrolBeacon beacon in _current)
            {
                hash.Add(beacon.Name);
                hash.Add(beacon.Next);
                hash.Add(beacon.Cell);
            }

            int signature = hash.ToHashCode();
            if (signature == _signature)
                return;

            _signature = signature;
            _version++;
            _legs = null;
        }

        private void Plan()
        {
            if (_legs != null)
                return;

            _beacons(_current);
            _legs = PatrolPlan.Build(_current, _pathfinder);
            _issues = PatrolProblemAnalyzer.Analyze(_legs);
        }
    }
}
