using System.Collections;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Validation;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    /// <summary>
    /// RuntimeStation, the dev test station (Ellipse's, grown from the scenario test room), checked as
    /// <see cref="FirststationScenarios"/> checks Firststation.
    /// </summary>
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Environment)]
    public class RuntimeStationScenarios : ScenarioFixture
    {
        protected override string StationFixture => "Builds/Game/Data/StationTemplates/RuntimeStation.json";

        protected override bool ChecksRoomAir => false;

        // Guards: a shipped map must start in every mode; a round refuses one that fails Map Check with no recovery.
        [UnityTest]
        public IEnumerator RuntimeStation_PassesMapCheckInEveryMode()
        {
            foreach (string mode in new[] { "Secret", "Extended", "Nuclear Emergency" })
            {
                MapValidationReport report = MapValidationService.Validate(SubSystems.Get<TileSubSystem>(), mode);
                Assert.IsTrue(report.CanStart, report.Describe("RuntimeStation", mode, saved: false));
            }

            yield break;
        }
    }
}
