using System;
using System.Collections;
using System.Linq;
using FishNet.Object;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Entities.Shoving;
using SS3D.Systems.Health;
using SS3D.Systems.Hunger;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Smoking;
using SS3D.Systems.Substances;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: food clicked on someone else is a bite for them after three seconds, one who steps away gets none, a full one
    // leaves it whole, food that leaves the hand gives none, a plant gives what is in it, the line names whoever is fed, an open
    // can gives them a gulp, and a shove with food in hand is no meal (hunger.md §3, chemistry §9) · Not cheaper because: the wait runs on
    // the server's interaction updates with both bodies' places, and the food and can are their real prefabs
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Hunger)]
    public class FeedOtherScenarios : ScenarioFixture
    {
        private Hand Hand => Body.GetComponent<Hands>().SelectedHand;

        private InteractionController Controller => Body.GetComponent<InteractionController>();

        [UnityTest]
        public IEnumerator SomeoneElse_IsFedABite_UnlessTheyStepAway_OrAreFull()
        {
            Entity other = Other();
            HungerController hunger = other.GetComponent<HungerController>();
            EdibleItemExtension pocket = HoldItem(Items.DonkPocket).GetComponent<EdibleItemExtension>();
            yield return Hold(0.5f);
            hunger.ServerSet(12);
            int bites = pocket.BitesLeft;

            Assert.AreEqual(nameof(FeedInteraction), Controller.ClickForTesting(other.gameObject, Mouth(other)), "a plain click feeds");
            yield return Run(other, nameof(FeedInteraction));
            yield return Hold(1f);
            Assert.AreEqual(bites, pocket.BitesLeft, "it takes a while");
            Teleport(other, other.transform.position + (Body.transform.right * 0.5f));
            yield return Hold(FeedOtherInteraction.Seconds);
            Assert.AreEqual(bites, pocket.BitesLeft, "and none once they step away");
            Assert.IsNull(Hand.FeedingTo, "nor does the arm stay out");

            yield return Run(other, nameof(FeedInteraction));
            yield return Hold(FeedOtherInteraction.Seconds * 0.6f);
            Assert.Less(FromMouth(pocket, other), 0.15f, "the food is still at their mouth late in the wait");
            yield return WaitFor(() => pocket.BitesLeft == bites - 1, "a bite is gone", FeedOtherInteraction.Seconds + 2f);
            Assert.IsNull(Hand.FeedingTo, "the hand lets go");
            yield return Hold(1.2f);
            Assert.Greater(FromMouth(pocket, other), 0.4f, "and comes down");
            Assert.AreEqual(7, hunger.ServerValue, "and theirs");

            hunger.ServerSet(HungerState.Full);
            yield return Run(other, nameof(FeedInteraction));
            yield return Hold(FeedOtherInteraction.Seconds + 1f);
            Assert.AreEqual(bites - 1, pocket.BitesLeft, "a full body takes no more");
        }

        [UnityTest]
        public IEnumerator SomeoneElse_GetsWhatIsInAPlant_AndTheLineNamesThem_NotWhatTheyWear()
        {
            Entity other = Other();
            Item plant = HoldItem(Items.Deathweed);
            yield return Hold(0.5f);
            Assert.IsTrue(other.GetComponent<HumanInventory>().TryGetTypeContainer(ContainerType.EarLeft, 0, out AttachedContainer ear), "they have an ear");
            Item worn = ear.Empty ? SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(Items.Headset, ear) : ear.Items.First();
            yield return Hold(0.3f);
            other.GetComponent<HungerController>().ServerSet(12);
            BodyReagents theirs = other.GetComponent<BodyReagents>();
            float stomach = MixtureOperations.TotalVolumeMl(theirs.Stomach);
            float share = plant.GetComponent<SubstanceContainer>().CurrentVolumeMl / plant.GetComponent<EdibleItemExtension>().BitesLeft;
            Assert.Greater(share, 1f, "there is something in it");
            NetworkObject named = null;
            Action<InteractionNarration> heard = narration => named = narration.Key == ActionMessageKeys.FeedTrying ? narration.Target : named;
            InteractionNarration.ServerNarrated += heard;
            try
            {
                yield return Run(worn.gameObject, () => worn.transform.position, nameof(FeedInteraction));
                yield return WaitFor(() => named != null, "everyone near is told");
                Assert.AreSame(other.NetworkObject, named, "who is fed, though the click hit their headset");
                yield return WaitFor(() => MixtureOperations.TotalVolumeMl(theirs.Stomach) > stomach + (share * 0.8f), "a bite's share of it is in their stomach",
                    FeedOtherInteraction.Seconds + 2f);
            }
            finally
            {
                InteractionNarration.ServerNarrated -= heard;
            }
        }

        [UnityTest]
        public IEnumerator FoodThatLeavesTheHand_IsNoBite_AndTheArmComesBack()
        {
            Entity other = Other();
            Hands hands = Body.GetComponent<Hands>();
            Hand hand = Hand;
            EdibleItemExtension pocket = HoldItem(Items.DonkPocket).GetComponent<EdibleItemExtension>();
            yield return Hold(0.5f);
            other.GetComponent<HungerController>().ServerSet(12);
            int bites = pocket.BitesLeft;

            yield return Run(other, nameof(FeedInteraction));
            yield return Hold(1f);
            Assert.AreSame(other.NetworkObject, hand.FeedingTo);
            hands.ServerSelectHand(hands.PlayerHands.First(free => free != hand));
            yield return WaitFor(() => hand.FeedingTo == null, "the other hand in use ends it");
            yield return Hold(FeedOtherInteraction.Seconds);
            Assert.AreEqual(bites, pocket.BitesLeft, "with no bite");
            hands.ServerSelectHand(hand);
            yield return Hold(0.3f);

            yield return Run(other, nameof(FeedInteraction));
            yield return Hold(1f);
            hand.CmdDropHeldItem();
            yield return WaitFor(() => hand.IsEmpty() && hand.FeedingTo == null, "so does dropping it");
            yield return Hold(FeedOtherInteraction.Seconds);
            Assert.AreEqual(bites, pocket.BitesLeft, "nobody is fed from the floor");

            Item last = HoldItem(Items.DonkPocket);
            yield return Hold(0.5f);
            yield return Run(other, nameof(FeedInteraction));
            yield return Hold(1f);
            Assert.AreSame(other.NetworkObject, hand.FeedingTo);
            last.Delete();
            yield return WaitFor(() => hand.FeedingTo == null, "and food that is gone, whose interaction went with it");
        }

        [UnityTest]
        public IEnumerator SomeoneElse_IsGivenAGulp_FromAnOpenCan()
        {
            Entity other = Other();
            SubstanceContainer can = HoldItem(Items.SodaCanCola).GetComponent<SubstanceContainer>();
            yield return Hold(0.5f);
            Assert.AreNotEqual(nameof(GiveDrinkInteraction), Controller.ClickForTesting(other.gameObject, Mouth(other)), "not from a sealed can");
            can.ServerOpen();
            yield return null;
            float full = can.CurrentVolumeMl;
            BodyReagents theirs = other.GetComponent<BodyReagents>();
            float stomach = MixtureOperations.TotalVolumeMl(theirs.Stomach);
            yield return Run(other, nameof(GiveDrinkInteraction));
            yield return WaitFor(() => can.CurrentVolumeMl < full - 1f, "a gulp leaves the can", FeedOtherInteraction.Seconds + 2f);
            Assert.AreEqual(full - can.DrinkGulpMl, can.CurrentVolumeMl, 0.5f, "one gulp");
            Assert.Greater(MixtureOperations.TotalVolumeMl(theirs.Stomach), stomach + can.DrinkGulpMl - 1f, "into their stomach");
        }

        [UnityTest]
        public IEnumerator SomeoneUnconscious_IsFedWhereTheyLie()
        {
            Entity other = Other();
            EdibleItemExtension pocket = HoldItem(Items.DonkPocket).GetComponent<EdibleItemExtension>();
            yield return Hold(0.3f);
            other.GetComponent<HumanHealthController>().TickHealth(toxinIntake: HealthConstants.CriticalToxinConcentration + 5f);
            other.GetComponent<HungerController>().ServerSet(12);
            yield return Hold(3f);
            TestHelpers.StandBeside(Body, other, 0.8f);
            yield return Hold(0.5f);
            int bites = pocket.BitesLeft;
            Vector3 mouth = SS3D.Systems.Entities.Humanoid.Mouth.Of(other.GetComponent<HumanoidRigReferences>());
            Assert.IsTrue(MouthPresenter.TryGetLips(other, out Vector3 lips, out _));
            Assert.Less(Vector3.Distance(mouth, lips), 0.06f, "their mouth is where a cigarette would be, whichever way they fell");
            Assert.IsNull(Controller.RunInteractionForTesting(other.gameObject, mouth, nameof(FeedInteraction), IntentType.Help));
            yield return Hold(FeedOtherInteraction.Seconds * 0.7f);
            Assert.Less(FromMouth(pocket, other), 0.15f, "the food is still at their mouth late in the wait");
            yield return WaitFor(() => pocket.BitesLeft == bites - 1, "a bite is gone", FeedOtherInteraction.Seconds + 2f);
            yield return Hold(1.2f);
            Assert.Greater(FromMouth(pocket, other), 0.4f, "and the hand comes back up");

            mouth = SS3D.Systems.Entities.Humanoid.Mouth.Of(other.GetComponent<HumanoidRigReferences>());
            Assert.IsNull(Controller.RunInteractionForTesting(other.gameObject, mouth, nameof(ShoveInteraction), IntentType.Help));
            ProceduralHumanoidAnimator body = Body.GetComponent<ProceduralHumanoidAnimator>();
            for (float until = Time.time + 1f; Time.time < until;)
            {
                yield return null;
                Assert.IsFalse(body.Combat.BendsTo, "a shove with food in hand is no meal");
            }
        }

        private Entity Other() => SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(
            Body.transform.position + (Body.transform.forward * 0.8f), Quaternion.LookRotation(-Body.transform.forward));

        private static float FromMouth(Component food, Entity body) =>
            Vector3.Distance(food.transform.position, SS3D.Systems.Entities.Humanoid.Mouth.Of(body.GetComponent<HumanoidRigReferences>()));

        private static Vector3 Mouth(Entity body) => body.transform.position + (Vector3.up * 1.6f);

        private Item HoldItem(string id)
        {
            EmptyHands(Body);
            return SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(id, Hand.Container);
        }

        private IEnumerator Run(Entity on, string interaction) => Run(on.gameObject, () => Mouth(on), interaction);

        /// <summary>Retries while the last use of the hand is still in flight.</summary>
        private IEnumerator Run(GameObject on, Func<Vector3> at, string interaction)
        {
            string refusal = null;
            yield return WaitFor(() => (refusal = Controller.RunInteractionForTesting(on, at(), interaction, IntentType.Help)) == null,
                $"{interaction} runs", 3f);
        }
    }
}
