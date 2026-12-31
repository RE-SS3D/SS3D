using System.Collections;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Entities;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a click with an item on someone holds it out to them and nobody else, clicking again or walking off ends it, and
    // someone offering has the item taken from their hand by an empty one (inventory-storage.md §9) · Not cheaper because: both
    // verbs come off the hand through the live interaction pipeline, and the offer ends on the two bodies' own hands and places
    [Category(TestCategories.Scenarios)]
    public class OfferItemScenarios : ScenarioFixture
    {
        private const string Offer = nameof(OfferItemInteraction);
        private const string Take = nameof(TakeOfferedInteraction);

        private Hand Hand => Body.GetComponent<Hands>().SelectedHand;

        private InteractionController Controller => Body.GetComponent<InteractionController>();

        [UnityTest]
        public IEnumerator AHeldItem_IsHeldOut_UntilTakenBack_OrOneOfThemWalksOff()
        {
            Entity other = Other();
            Hands taker = other.GetComponent<Hands>();
            EmptyHands(Body);
            Item wrench = SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(Items.Wrench, Hand.Container);
            yield return Hold(0.5f);

            Assert.AreEqual(Offer, Controller.ClickForTesting(other.gameObject, Chest(other)), "a plain click offers it");
            yield return Run(other, Offer);
            yield return WaitFor(() => Hand.IsOfferedTo(taker.NetworkObject), "it is held out to them");
            Assert.AreSame(Hand, Hand.OfferingTo(Body.GetComponent<Hands>(), taker.NetworkObject));
            Assert.IsNull(Hand.OfferingTo(Body.GetComponent<Hands>(), Body.NetworkObject), "and to nobody else");

            yield return Run(other, Offer);
            yield return WaitFor(() => !Hand.IsOfferedTo(taker.NetworkObject), "the same click takes it back");

            yield return Run(other, Offer);
            yield return WaitFor(() => Hand.IsOfferedTo(taker.NetworkObject), "offered again");
            Teleport(Body, Body.transform.position - (Body.transform.forward * (OfferRules.FarthestApart + 0.5f)));
            yield return WaitFor(() => !Hand.IsOfferedTo(taker.NetworkObject), "it ends once they are too far apart");
            Assert.AreSame(wrench, Hand.ItemInHand, "and the item never left the hand");
        }

        [UnityTest]
        public IEnumerator AnOfferedItem_IsTaken_WithAnEmptyHand()
        {
            Entity other = Other();
            Hand giving = other.GetComponent<Hands>().SelectedHand;
            EmptyHands(Body);
            Item wrench = SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(Items.Wrench, giving.Container);
            yield return Hold(0.5f);
            Assert.AreNotEqual(Take, Controller.ClickForTesting(other.gameObject, Chest(other)), "What they merely hold is theirs");

            giving.ServerOffer(Body.GetComponent<Hands>());
            yield return null;
            Assert.AreEqual(Take, Controller.ClickForTesting(other.gameObject, Chest(other)), "a plain click takes what they offer");
            yield return Run(other, Take);
            yield return WaitFor(() => Hand.ItemInHand == wrench, "it is in your hand");
            Assert.IsTrue(giving.IsEmpty(), "and out of theirs");
            Assert.IsFalse(giving.IsOfferedTo(Body.NetworkObject), "which ends the offer");
        }

        private Entity Other() => SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(
            Body.transform.position + (Body.transform.forward * 0.9f), Quaternion.LookRotation(-Body.transform.forward));

        private static Vector3 Chest(Entity body) => body.transform.position + (Vector3.up * 1.2f);

        /// <summary>Retries while the last use of the hand is still in flight.</summary>
        private IEnumerator Run(Entity on, string interaction)
        {
            string refusal = null;
            yield return WaitFor(() => (refusal = Controller.RunInteractionForTesting(on.gameObject, Chest(on), interaction, IntentType.Help)) == null,
                $"{interaction} runs", 3f);
        }
    }
}
