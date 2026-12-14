using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Interactions;
using SS3D.Systems.Health;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a bleeding wound can be bandaged by the wounded player (health §treatment, BandageInteraction), and a brute patch
    // heals brute and is used up (DressingInteraction) · Not cheaper because: crosses console spawn, inventory, the interaction RPC and the health tick in one host
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Medical)]
    public class MedicalScenarios : ScenarioFixture
    {
        [UnityTest]
        public IEnumerator BandageOnSelf_StopsBleeding([Values(BodyZone.Chest, BodyZone.LeftLeg)] BodyZone zone)
        {
            HumanHealthController health = Body.GetComponent<HumanHealthController>();
            yield return Console.Expect("spawn MedicalPatch hand", "spawned in hand");
            yield return Console.Expect($"hurt {ServerHelpers.LocalCkey} {zone} 30 0", "Player hurt");
            yield return WaitFor(() => health.Snapshot.IsZoneBleeding(zone), $"the {zone} wound bleeds");

            InteractionController interactions = Body.GetComponent<InteractionController>();
            string refusal = interactions.RunInteractionForTesting(Body.gameObject, ZoneCentre(zone), "Bandage", IntentType.Help);
            Assert.IsNull(refusal, refusal);

            yield return WaitFor(() => !health.Snapshot.IsZoneBleeding(zone), $"the bandage stops the {zone} bleeding");
        }

        [UnityTest]
        public IEnumerator BrutePatch_HealsTheZone_AndIsUsedUp()
        {
            const BodyZone zone = BodyZone.LeftArm;
            HumanHealthController health = Body.GetComponent<HumanHealthController>();
            HumanInventory inventory = Body.GetComponent<HumanInventory>();
            InteractionController interactions = Body.GetComponent<InteractionController>();
            yield return Console.Expect("spawn BrutePatch hand", "spawned in hand");
            Assert.IsNotNull(inventory.Hands.SelectedHand.ItemInHand, "The patch is in hand");

            Assert.IsNotNull(interactions.RunInteractionForTesting(Body.gameObject, ZoneCentre(zone), "Apply brute patch", IntentType.Help),
                "An unhurt body has nothing for it to heal, so it isn't offered");

            yield return Console.Expect($"hurt {ServerHelpers.LocalCkey} {zone} 30 0", "Player hurt");
            yield return WaitFor(() => health.DebugDetail.GetZone(zone).Brute > 0f, $"the {zone} takes brute");
            float hurt = health.DebugDetail.GetZone(zone).Brute;

            string refusal = interactions.RunInteractionForTesting(Body.gameObject, ZoneCentre(zone), "Apply brute patch", IntentType.Help);
            Assert.IsNull(refusal, refusal);

            float healed = Mathf.Max(0f, hurt - HealthConstants.BrutePatchHealAmount);
            yield return WaitFor(() => health.DebugDetail.GetZone(zone).Brute <= healed + 0.5f,
                $"the patch takes {HealthConstants.BrutePatchHealAmount} brute off the {zone}");
            yield return WaitFor(() => inventory.Hands.SelectedHand.ItemInHand == null, "the patch is used up");
        }

        private Vector3 ZoneCentre(BodyZone zone)
        {
            ZoneTargetCollider target = Body.GetComponentsInChildren<ZoneTargetCollider>(true).FirstOrDefault(c => c.Zone == zone);
            Assert.IsNotNull(target, $"The body has a {zone} zone collider");
            return target.GetComponent<Collider>().bounds.center;
        }
    }
}
