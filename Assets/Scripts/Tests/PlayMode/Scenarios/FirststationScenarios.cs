using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Area;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Roles;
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
    public partial class FirststationScenarios : ScenarioFixture
    {
        protected override string StationFixture => "Builds/Game/Data/StationTemplates/Firststation.json";

        protected override bool ChecksRoomAir => false;

        protected override bool FreshBodyPerScenario => false;

        protected override string Job => "Janitor";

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

        // Guards: the round start gives the Janitor their own room on the map and /tg/'s clothes.
        [UnityTest]
        public IEnumerator Janitor_StartsInTheCustodialCloset_Dressed()
        {
            Assert.IsTrue(SubSystems.Get<RoleSubSystem>().TryGetRole(Host, out RoleData role));
            Assert.AreEqual("Janitor", role.Name);

            TileCoord tile = SubSystems.Get<TileSubSystem>().QueryService.WorldToTile(Body.transform.position);
            Assert.IsTrue(SubSystems.Get<AreaSubSystem>().TryGetAreaForTile(tile, out AreaRecord area), $"an area at {tile}");
            Assert.AreEqual("Custodial Closet", area.DisplayName);

            Assert.AreEqual("JumpsuitJanitor", Worn(ContainerType.Jumpsuit));
            Assert.AreEqual("ShoeSneakersBlack", Worn(ContainerType.ShoeLeft));
            Assert.AreEqual("Headset", Worn(ContainerType.EarLeft));
            Assert.AreEqual("Backpack", Worn(ContainerType.Bag));
            yield break;
        }

        private string Worn(ContainerType slot)
        {
            Assert.IsTrue(Body.GetComponentInParent<HumanInventory>().TryGetTypeContainer(slot, 0, out AttachedContainer worn), $"a {slot} slot");
            return worn.Items.FirstOrDefault()?.name.Replace("(Clone)", string.Empty);
        }
    }
}
