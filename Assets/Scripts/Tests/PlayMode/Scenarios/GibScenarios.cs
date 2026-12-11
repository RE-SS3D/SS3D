using System.Collections;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Liquids;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: gibbing a player hands them to a ghost, throws the body out as parts and takes it away; a body whose player can't be handed over stays a corpse, visible and whole (health.md §4, HumanGibbing) · Not cheaper because: needs a live round, the ghost swap and the spawn path on a networked host
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Respawn)]
    public class GibScenarios : ScenarioFixture
    {
        [UnityTearDown]
        public IEnumerator DryTheFloor()
        {
            if (SubSystems.TryGet(out FloorLiquidSubSystem liquids))
                liquids.ServerClear();
            yield break;
        }

        [UnityTest]
        public IEnumerator GibbedPlayer_IsAGhost_AndTheBodyIsGone()
        {
            Entity body = HostEntity;
            Mind mind = body.Mind;
            yield return Console.Expect($"gib {ServerHelpers.LocalCkey}", "Gibbed");

            yield return WaitFor(() => HostEntity != null && HostEntity.GetComponent<HumanoidGhostController>() != null,
                "the gibbed player becomes a ghost");
            Assert.AreEqual(mind, HostEntity.Mind, "The ghost has the player's mind");
            Assert.GreaterOrEqual(LooseParts(), 6, "The head, the torso and four limbs lie loose");
            yield return WaitFor(() => body == null, "the burst body is taken away", 3f);
            Assert.IsTrue(HostEntity != null && HostEntity.IsSpawned, "The ghost outlives the body");
        }

        // PR review, 2026-12-10: a body no ghost could take the player out of was burst all the same, which hid it on every
        // screen and left the player in it.
        [UnityTest]
        public IEnumerator BodyItsPlayerCantLeave_IsNotBurst()
        {
            Entity body = HostEntity;
            MindSubSystem minds = SubSystems.Get<MindSubSystem>();

            // A player swapped into a dummy: the spawned-player list doesn't know that body, so it gets no ghost.
            Entity dummy = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(
                body.transform.position + (body.transform.forward * 1.5f), Quaternion.identity);
            yield return WaitFor(() => dummy.NetworkObject.IsClientInitialized, "the host's client has the dummy");
            minds.SwapMinds(body, dummy);
            yield return null;
            int parts = LooseParts();

            bool burst = HumanGibbing.TryServerGib(dummy.GetComponent<HumanHealthController>(), out string refusal);
            Assert.IsFalse(burst, "A body with a player still in it is not burst");
            StringAssert.Contains("ghost", refusal);
            yield return Hold(2f);
            Assert.IsTrue(dummy != null && dummy.IsSpawned, "The corpse is still there");
            Assert.AreEqual(parts, LooseParts(), "Nothing was thrown out of it");
            bool isShown = false;
            foreach (SkinnedMeshRenderer skin in dummy.GetComponentsInChildren<SkinnedMeshRenderer>())
                isShown |= skin.enabled;
            Assert.IsTrue(isShown, "The corpse is still drawn");

            // Back into their own body, for the next scenario.
            minds.SwapMinds(dummy, body);
            yield return WaitFor(() => HostEntity == body && body.IsOwner, "the host has its own body again");
        }

        private static int LooseParts()
        {
            int parts = 0;
            foreach (Item item in Object.FindObjectsByType<Item>(FindObjectsSortMode.None))
            {
                if (item.TryGetComponent(out BodyPartLook _))
                    parts++;
            }

            return parts;
        }
    }
}
