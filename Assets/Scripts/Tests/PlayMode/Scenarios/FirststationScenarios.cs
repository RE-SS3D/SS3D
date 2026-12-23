using System.Collections;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Validation;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    /// <summary>
    /// Firststation, the second shipped map (the game server's default), next to classic-ministation's own check in
    /// <see cref="ClassicMinistationPatrolScenarios"/>.
    /// </summary>
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Environment)]
    public class FirststationScenarios : ScenarioFixture
    {
        protected override string StationFixture => "Builds/Game/Data/StationTemplates/Firststation.json";

        protected override bool ChecksRoomAir => false;

        // Guards: a shipped map must start in every mode; a round refuses one that fails Map Check with no recovery.
        [UnityTest]
        public IEnumerator Firststation_PassesMapCheckInEveryMode()
        {
            foreach (string mode in new[] { "Secret", "Extended", "Nuclear Emergency" })
            {
                MapValidationReport report = MapValidationService.Validate(SubSystems.Get<TileSubSystem>(), mode);
                Assert.IsTrue(report.CanStart, report.Describe("Firststation", mode, saved: false));
            }

            yield break;
        }
    }
}
