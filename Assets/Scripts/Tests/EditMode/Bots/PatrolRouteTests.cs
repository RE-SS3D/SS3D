using NUnit.Framework;
using SS3D.Systems.Bots;
using SS3D.Systems.Bots.SystemsView;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor.SystemsView;
using SS3D.Systems.Tile.SpawnPoints;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace EditorTests.Bots
{
    /// <summary>Patrol beacons (bots.md §3): editing the route, a bot following it, and the Patrol view's plan of it.</summary>
    public class PatrolRouteTests
    {
        private SpawnPointRegistry _registry;

        [SetUp]
        public void SetUp() => _registry = new SpawnPointRegistry();

        private void Place(int x, int z)
        {
            List<SpawnPointRecord> changed = new();
            PatrolBeaconRoute.Add(_registry.Records, new Vector3(x, 0f, z), Direction.North, changed);
            foreach (SpawnPointRecord record in changed)
                _registry.TryPlace(record);
        }

        private SpawnPointRecord Named(string name) => _registry.Records.Single(record => record.BeaconName == name);

        private string Order() => string.Join(", ",
            _registry.Records.OrderBy(record => record.BeaconName).Select(record => $"{record.BeaconName}>{record.NextBeacon}"));

        [Test]
        public void BeaconsPlacedInTurn_MakeALoop()
        {
            Place(0, 0);
            Place(4, 0);
            Place(4, 4);

            Assert.AreEqual("Beacon 1>Beacon 2, Beacon 2>Beacon 3, Beacon 3>Beacon 1", Order());
        }

        [Test]
        public void RemovingOne_JoinsTheRouteUpAgain()
        {
            Place(0, 0);
            Place(4, 0);
            Place(4, 4);
            SpawnPointRecord middle = Named("Beacon 2");

            List<SpawnPointRecord> changed = new();
            PatrolBeaconRoute.Remove(_registry.Records, middle, changed);
            foreach (SpawnPointRecord record in changed)
                _registry.TryPlace(record);
            _registry.TryClearAt(middle.Position, out _);

            Assert.AreEqual("Beacon 1>Beacon 3, Beacon 3>Beacon 1", Order());
        }

        [Test]
        public void Renaming_CarriesTheBeaconsThatLedThere()
        {
            Place(0, 0);
            Place(4, 0);

            List<SpawnPointRecord> changed = new();
            PatrolBeaconRoute.Edit(_registry.Records, Named("Beacon 2"), "  Medbay\n", "Beacon 1", changed);
            foreach (SpawnPointRecord record in changed)
                _registry.TryPlace(record);

            Assert.AreEqual("Beacon 1>Medbay, Medbay>Beacon 1", Order());
        }

        [Test]
        public void ABeaconIsNeverACrewSpawn()
        {
            Place(0, 0);

            Assert.IsFalse(_registry.TryGetAnyCrewSpawn(out _));
        }

        private static PatrolBeacon Beacon(string name, string next, int x, int z) => new(name, next, new Vector2Int(x, z));

        private static readonly PatrolBeacon[] Loop =
        {
            Beacon("A", "C", 2, 0), Beacon("B", "A", 10, 0), Beacon("C", "B", 20, 0),
        };

        [Test]
        public void ABotStartsAtTheNearestAndFollowsTheNames()
        {
            BotPatrolRoute route = new();

            Assert.IsTrue(route.TryGetTarget(Loop, Vector2Int.zero, out PatrolBeacon target));
            Assert.AreEqual("A", target.Name);
            Assert.IsTrue(route.TryGetTarget(Loop, new Vector2Int(1, 0), out target));
            Assert.AreEqual("A", target.Name, "kept until it gets there");

            Assert.IsTrue(route.TryGetTarget(Loop, target.Cell, out target));
            Assert.AreEqual("C", target.Name);
        }

        [Test]
        public void ASkippedBeacon_HandsOnToItsNext()
        {
            BotPatrolRoute route = new();
            route.TryGetTarget(Loop, Vector2Int.zero, out _);

            route.Skip();

            Assert.IsTrue(route.TryGetTarget(Loop, Vector2Int.zero, out PatrolBeacon target));
            Assert.AreEqual("C", target.Name);
        }

        [Test]
        public void ANextThatIsntThere_SendsItToTheNearestOtherOne()
        {
            PatrolBeacon[] broken = { Beacon("A", "Gone", 2, 0), Beacon("B", string.Empty, 10, 0) };
            BotPatrolRoute route = new();
            route.TryGetTarget(broken, Vector2Int.zero, out PatrolBeacon first);

            Assert.IsTrue(route.TryGetTarget(broken, first.Cell, out PatrolBeacon target));

            Assert.AreEqual("B", target.Name);
        }

        private static bool Straight(Vector2Int from, Vector2Int to, List<Vector2Int> path)
        {
            for (Vector2Int at = from; at != to;)
            {
                at += new Vector2Int(System.Math.Sign(to.x - at.x), System.Math.Sign(to.y - at.y));
                path.Add(at);
            }

            return true;
        }

        [Test]
        public void TheViewPlansOneRoutePerChain_AndMarksWhatIsWrong()
        {
            PatrolBeacon[] beacons =
            {
                Beacon("A", "B", 0, 0), Beacon("B", "A", 4, 0), Beacon("C", "Gone", 0, 8), Beacon("D", "E", 0, 12),
                Beacon("E", "D", 6, 12),
            };

            List<PatrolLeg> legs = PatrolPlan.Build(beacons, (from, to, path) => from.y != 12 && Straight(from, to, path));
            List<SystemsViewIssue> issues = PatrolProblemAnalyzer.Analyze(legs);

            CollectionAssert.AreEqual(new[] { 1, 1, 2, 3, 3 }, legs.Select(leg => leg.Route).ToArray());
            Assert.AreEqual(5, legs[0].Walk.Count, "its own tile and the four after");
            CollectionAssert.AreEqual(new[] { "patrol:2:0:8", "patrol:1:0:12", "patrol:1:6:12" }, issues.Select(issue => issue.Id).ToArray());
        }

        [Test]
        public void TheViewDrawsEachWalkAndABadgePerBeacon()
        {
            PatrolSystemsViewSource source = new(
                beacons =>
                {
                    beacons.Clear();
                    beacons.Add(Beacon("A", "B", 0, 0));
                    beacons.Add(Beacon("B", "A", 2, 2));
                },
                Straight, () => 0);

            SystemsViewStructure structure = source.BuildStructure();

            Assert.AreEqual(2, structure.Badges.Count);
            Assert.AreEqual(1, structure.Networks.Count);
            // A diagonal walk goes round its corners, as lines only run four ways.
            SystemsViewSegment start = structure.Segments[new SystemsViewKey(Vector2Int.zero)];
            Assert.IsTrue(SystemsViewLinks.Has(start.Links, Direction.East));
            Assert.IsTrue(structure.Segments.ContainsKey(new SystemsViewKey(new Vector2Int(1, 0))));
            Assert.IsEmpty(structure.Markers);
            Assert.IsTrue(source.ReadLive(1, out SystemsViewLiveNetwork live));
            Assert.AreEqual("4", live.ValueOf("Tiles walked"));
        }
    }
}
