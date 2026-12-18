using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Bots;
using SS3D.Systems.Bots.SystemsView;
using SS3D.Systems.Tile.MapEditor.SystemsView;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    /// <summary>
    /// The shipped maps carry a patrol route (owner, 2026-12-17: Firststation and classic-ministation had none, so a
    /// Cleanbot with patrol on only strolled): a loop of beacons round the hallways that a bot can walk, leg by leg.
    /// </summary>
    public abstract class ShippedMapPatrolScenarios : ScenarioFixture
    {
        protected override bool ChecksRoomAir => false;

        // Guards: a shipped map starts with a patrol loop a bot can walk, so a map edit that walls off a hallway or deletes a beacon is caught · Not cheaper because: the walk is checked on the loaded map with the bots' own pathfinder
        [UnityTest]
        public IEnumerator ShippedMap_HasAPatrolLoop_ThatEveryLegOfCanBeWalked()
        {
            List<PatrolBeacon> beacons = new();
            PatrolBeacons.Collect(beacons);
            Assert.GreaterOrEqual(beacons.Count, 3, "a loop needs at least three beacons");

            PatrolSystemsViewSource source = PatrolSystemsViewSource.ForStation();
            source.BuildStructure();
            IReadOnlyList<SystemsViewIssue> issues = source.Analyze();
            Assert.IsEmpty(issues, string.Join("\n", issues.Select(issue => issue.Body)));
            yield break;
        }
    }

    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Environment)]
    public class FirststationPatrolScenarios : ShippedMapPatrolScenarios
    {
        protected override string StationFixture => "Builds/Game/Data/StationTemplates/Firststation.json";
    }

    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Environment)]
    public class ClassicMinistationPatrolScenarios : ShippedMapPatrolScenarios
    {
        protected override string StationFixture => "Builds/Game/Data/StationTemplates/classic-ministation.json";
    }
}
