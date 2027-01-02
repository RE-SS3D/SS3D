using System.Collections;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Area;
using SS3D.Systems.Roles;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    /// <summary>A role forced on a player, as the toolbar's Quickplay Role does, on the map that has a room for that role.</summary>
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Environment)]
    public sealed class ForcedRoleScenarios : ScenarioFixture
    {
        protected override string StationFixture => "Builds/Game/Data/StationTemplates/disposaltest.json";

        protected override bool ChecksRoomAir => false;

        protected override bool FreshBodyPerScenario => false;

        // What the player prefers, and must not get. No other fixture on this map asks for it, so the round is this one's own.
        protected override string Job => "Janitor";

        protected override void BeforeRoundStart()
        {
            RoleSubSystem roles = SubSystems.Get<RoleSubSystem>();
            Assert.IsFalse(roles.ForceRole(ServerHelpers.LocalCkey, "No such role"), "An unregistered role is refused");
            Assert.IsTrue(roles.ForceRole(ServerHelpers.LocalCkey, "Quartermaster"));
        }

        [OneTimeTearDown]
        public void ReleaseRole()
        {
            if (SubSystems.TryGet(out RoleSubSystem roles))
            {
                roles.ForceRole(ServerHelpers.LocalCkey, null);
            }
        }

        // Guards: a forced role beats the job preferences, fills its slot, and starts on that role's spawn.
        [UnityTest]
        public IEnumerator ForcedQuartermaster_StartsInTheirOffice_WhateverTheyPrefer()
        {
            RoleSubSystem roles = SubSystems.Get<RoleSubSystem>();
            Assert.IsTrue(roles.TryGetRole(Host, out RoleData role));
            Assert.AreEqual("Quartermaster", role.Name);
            TileCoord tile = SubSystems.Get<TileSubSystem>().QueryService.WorldToTile(Body.transform.position);
            Assert.IsTrue(SubSystems.Get<AreaSubSystem>().TryGetAreaForTile(tile, out AreaRecord area));
            Assert.AreEqual("Quartermaster's Office", area.DisplayName);

            foreach (JobSlotInfo job in roles.Jobs)
            {
                Assert.AreEqual(job.Name == "Quartermaster" ? 1 : 0, job.Assigned, job.Name);
            }

            yield break;
        }
    }
}
