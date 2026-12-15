using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Systems.Entities;
using SS3D.Systems.Examine;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Interactions;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a click on another character's Search slot takes what is there into an empty hand, and an empty slot takes
    // the held item onto them after the same windup (inventory-storage.md §9; CharacterSlotInteractions,
    // PutOnCharacterInteraction) · Not cheaper because: the delayed interaction runs on a spawned hand against a second
    // spawned body's networked containers
    [Category(TestCategories.Scenarios)]
    public class PutOnCharacterScenarios : ScenarioFixture
    {
        private const string TruckerCap = "1ef3c21a685ec2d4e9f0876719839d5f";

        [UnityTest]
        public IEnumerator AnEmptySlot_TakesTheHeldItem_AndAFilledOneGivesItBack()
        {
            Entity dummy = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(
                Body.transform.position + Body.transform.forward * 0.8f, Quaternion.identity);
            yield return Hold(0.5f);
            HumanInventory victim = dummy.GetComponent<HumanInventory>();
            Assert.IsTrue(victim.TryGetTypeContainer(ContainerType.Head, 0, out AttachedContainer head), "the dummy has a head slot");
            foreach (Item worn in new List<Item>(head.Items))
                worn.Delete();

            EmptyHands(Body);
            Hand hand = Body.GetComponent<Hands>().SelectedHand;
            Item cap = SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(TruckerCap, hand.Container);
            yield return Hold(0.2f);

            Assert.IsTrue(CharacterSlotInteractions.TryCreate(hand, victim, CharacterExamineSlot.Head, out CharacterSlotInteractions.Request put));
            Assert.IsTrue(put.IsPut, "An empty slot with a full hand is a put");
            Assert.IsInstanceOf<PutOnCharacterInteraction>(put.Interaction);
            Run(hand, put);
            yield return WaitFor(() => cap.Container == head, "the cap goes on the dummy's head", put.Interaction.ClientDelay + 3f);
            Assert.IsTrue(hand.IsEmpty(), "and leaves the hand");

            Assert.IsTrue(CharacterSlotInteractions.TryCreate(hand, victim, CharacterExamineSlot.Head, out CharacterSlotInteractions.Request take));
            Assert.IsFalse(take.IsPut, "A filled slot is a take");
            Run(hand, take);
            yield return WaitFor(() => cap.Container == hand.Container, "the cap comes back into the hand", take.Interaction.ClientDelay + 3f);
        }

        private static void Run(Hand hand, CharacterSlotInteractions.Request request)
        {
            InteractionEvent interactionEvent = new(hand, request.Item, request.Item.transform.position, Vector3.up);
            Assert.IsTrue(request.Interaction.CanInteract(interactionEvent), "the dummy is in reach");
            hand.Interact(interactionEvent, request.Interaction);
        }
    }
}
