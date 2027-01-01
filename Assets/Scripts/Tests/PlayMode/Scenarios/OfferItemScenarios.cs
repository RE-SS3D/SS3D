using System;
using System.Collections;
using System.Linq;
using FishNet.Object;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Health;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a click with an item (a part-empty gun too) on someone, on their feet or the floor, holds it out to them and nobody
    // else; clicking again, going to Harm or walking off ends it; and someone offering has the item taken from their hand by an
    // empty one, a stack into the one the other hand holds (inventory-storage.md §9) · Not cheaper because: both verbs come off the
    // hand through the live interaction pipeline, and the offer ends on the two bodies' own hands and places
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
            Item gun = SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(Items.M4, Hand.Container);
            yield return Hold(0.5f);
            RangedWeaponItemExtension weapon = gun.GetComponent<RangedWeaponItemExtension>();
            Assert.IsTrue(weapon.ServerTryConsumeRound() && weapon.CanStartReload(), "the gun could be reloaded");

            Assert.AreEqual(Offer, Controller.ClickForTesting(other.gameObject, Chest(other)), "a plain click offers it");
            yield return Run(other, Offer);
            yield return WaitFor(() => Hand.IsOfferedTo(taker.NetworkObject), "it is held out to them");
            Assert.AreSame(Hand, Hand.OfferingTo(Body.GetComponent<Hands>(), taker.NetworkObject));
            Assert.IsNull(Hand.OfferingTo(Body.GetComponent<Hands>(), Body.NetworkObject), "and to nobody else");
            HumanoidPointGesture arm = Body.GetComponent<HumanoidPointGesture>();
            yield return WaitFor(() => arm.Weight > 0.9f && arm.Side == Hand.Side, "the arm is out");

            yield return Run(other, Offer);
            yield return WaitFor(() => !Hand.IsOfferedTo(taker.NetworkObject), "the same click takes it back");

            yield return Run(other, Offer);
            yield return WaitFor(() => Hand.IsOfferedTo(taker.NetworkObject), "offered again");
            Controller.RequestToggleIntent();
            yield return WaitFor(() => !Hand.IsOfferedTo(taker.NetworkObject), "going to Harm ends it");
            yield return WaitFor(() => !arm.IsPointing, "and the arm comes down");

            yield return Run(other, Offer);
            yield return WaitFor(() => Hand.IsOfferedTo(taker.NetworkObject), "offered once more");
            Teleport(Body, Body.transform.position - (Body.transform.forward * (OfferRules.FarthestApart + 0.5f)));
            yield return WaitFor(() => !Hand.IsOfferedTo(taker.NetworkObject), "it ends once they are too far apart");
            Assert.AreSame(gun, Hand.ItemInHand, "and the item never left the hand");
        }

        [UnityTest]
        public IEnumerator AnOfferedItem_IsTaken_WithAnEmptyHand_AndTheLineNamesTheGiver()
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
            NetworkObject from = null;
            Action<InteractionNarration> heard = narration => from = narration.Key == OfferLines.Takes ? narration.Target : from;
            InteractionNarration.ServerNarrated += heard;
            try
            {
                // On the item itself: a click on them is how the stack below is taken.
                yield return Run(wrench.gameObject, () => wrench.transform.position, Take);
                yield return WaitFor(() => Hand.ItemInHand == wrench, "it is in your hand");
                Assert.IsTrue(giving.IsEmpty(), "and out of theirs");
                Assert.IsFalse(giving.IsOfferedTo(Body.NetworkObject), "which ends the offer");
                yield return WaitFor(() => from != null, "the line is said");
                Assert.AreSame(other.NetworkObject, from, "and says who gave it");
            }
            finally
            {
                InteractionNarration.ServerNarrated -= heard;
            }
        }

        [UnityTest]
        public IEnumerator AnOfferedStack_JoinsTheOneTheOtherHandHolds_AndTheLineNamesThat()
        {
            Entity other = Other();
            Hand giving = other.GetComponent<Hands>().SelectedHand;
            EmptyHands(Body);
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            Hand full = Body.GetComponent<Hands>().PlayerHands.First(hand => hand != Hand);
            Item held = items.SpawnItemInContainer(Items.SteelSheet, full.Container);
            Item offered = items.SpawnItemInContainer(Items.SteelSheet, giving.Container);
            held.SetStackCount(3);
            offered.SetStackCount(2);
            yield return Hold(0.5f);
            giving.ServerOffer(Body.GetComponent<Hands>());
            yield return null;

            NetworkObject named = null;
            Action<InteractionNarration> heard = narration => named = narration.Key == OfferLines.Takes ? narration.Item : named;
            InteractionNarration.ServerNarrated += heard;
            try
            {
                yield return Run(other, Take);
                yield return WaitFor(() => held.StackCount == 5, "the two stacks are one");
                Assert.IsTrue(Hand.IsEmpty() && giving.IsEmpty(), "in the hand that held some");
                yield return WaitFor(() => named != null, "the line is said");
                Assert.AreSame(held.NetworkObject, named, "and names the stack there is now");
            }
            finally
            {
                InteractionNarration.ServerNarrated -= heard;
            }
        }

        [UnityTest]
        public IEnumerator SomeoneOnTheFloor_IsOfferedTo_FromAsFarAsTheClickReaches()
        {
            Entity other = Other();
            yield return Hold(0.5f);
            HumanHealthController health = other.GetComponent<HumanHealthController>();
            health.ApplyDamage(BodyZone.LeftLeg, 80f, 0f, bruteType: BruteType.Blunt);
            health.ApplyDamage(BodyZone.RightLeg, 80f, 0f, bruteType: BruteType.Blunt);
            Ragdoll ragdoll = other.GetComponent<Ragdoll>();
            yield return WaitFor(() => ragdoll.IsDowned && !ragdoll.IsFallingDowned, "with both legs broken they crawl", 12f);
            EmptyHands(Body);
            SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(Items.Wrench, Hand.Container);

            Animator bones = other.GetComponent<Animator>();
            Vector3 middle = new(ScenarioAtmos.MainRoom.center.x - 0.5f, Body.transform.position.y, ScenarioAtmos.MainRoom.center.y - 0.5f);
            foreach (HumanBodyBones end in new[] { HumanBodyBones.Head, HumanBodyBones.LeftFoot })
            {
                Transform bone = bones.GetBoneTransform(end);
                Vector3 outward = Vector3.ProjectOnPlane(bone.position - bones.GetBoneTransform(HumanBodyBones.Hips).position, Vector3.up).normalized;
                // That end of them in the middle of the room, or whoever stands beyond it would be through the hull.
                Teleport(other, other.transform.position + Vector3.ProjectOnPlane(middle - bone.position, Vector3.up));
                yield return Hold(0.5f);
                Vector3 at = bone.position;
                // As far off as the click still reaches, in 5 cm steps.
                float metres = 1.8f;
                string refusal = Offer;
                while (refusal != null && metres > 0.8f)
                {
                    metres -= 0.05f;
                    Vector3 stand = at + (outward * metres);
                    Teleport(Body, new Vector3(stand.x, middle.y, stand.z));
                    Body.transform.rotation = Quaternion.LookRotation(-outward);
                    yield return Hold(0.2f);
                    refusal = Controller.RunInteractionForTesting(other.gameObject, at, Offer, IntentType.Help);
                }

                Assert.IsNull(refusal, $"offered to someone clicked at the {end}");
                NetworkObject taker = other.NetworkObject;
                yield return WaitFor(() => Hand.IsOfferedTo(taker), $"offered from {metres:0.00} m from the {end}");
                yield return Hold(0.5f);
                Assert.IsTrue(Hand.IsOfferedTo(taker), $"and it stands, {Vector3.Distance(Body.transform.position, other.transform.position):0.00} m from their middle");
                Hand.ServerEndOffer();
            }
        }

        private Entity Other() => SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(
            Body.transform.position + (Body.transform.forward * 0.9f), Quaternion.LookRotation(-Body.transform.forward));

        private static Vector3 Chest(Entity body) => body.transform.position + (Vector3.up * 1.2f);

        private IEnumerator Run(Entity on, string interaction) => Run(on.gameObject, () => Chest(on), interaction);

        /// <summary>Retries while the last use of the hand is still in flight.</summary>
        private IEnumerator Run(GameObject on, Func<Vector3> at, string interaction)
        {
            string refusal = null;
            yield return WaitFor(() => (refusal = Controller.RunInteractionForTesting(on, at(), interaction, IntentType.Help)) == null,
                $"{interaction} runs", 3f);
        }
    }
}
