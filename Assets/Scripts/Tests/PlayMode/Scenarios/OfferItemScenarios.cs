using System;
using System.Collections;
using System.Linq;
using FishNet.Object;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Comms;
using SS3D.Systems.Comms.Emotes;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Health;
using SS3D.Systems.Hunger;
using SS3D.Systems.Inputs;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Items.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a click with an item (a part-empty gun too) on someone, on their feet or the floor, holds it out to them and nobody
    // else; clicking again (not at once), going to Harm or walking off ends it; food is offered from the menu; the other arm still
    // waves and aims its flashlight; and someone offering has the item taken from their hand by an empty one, a stack into the one
    // the other hand holds (inventory-storage.md §9) · Not cheaper because: both verbs come off the hand through the live
    // interaction pipeline, the offer ends on the two bodies' own hands and places, and the gestures share the live body's arms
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
            yield return Run(other, Offer);
            yield return Hold(0.2f);
            Assert.IsTrue(MeleeRecoveryTracker.On(Hand).IsBusy && Hand.IsOfferedTo(taker.NetworkObject), "a second click right after does nothing");
            Assert.AreEqual(Offer, Controller.ClickForTesting(other.gameObject, Chest(other)), "rather than reload the gun");
            Assert.AreSame(Hand, Hand.OfferingTo(Body.GetComponent<Hands>(), taker.NetworkObject));
            Assert.IsNull(Hand.OfferingTo(Body.GetComponent<Hands>(), Body.NetworkObject), "and to nobody else");
            HumanoidPointGesture arm = Body.GetComponent<HumanoidPointGesture>();
            yield return WaitFor(() => arm.Weight > 0.9f && arm.Side == Hand.Side, "the arm is out");

            yield return Recovered();
            yield return Run(other, Offer);
            yield return WaitFor(() => !Hand.IsOfferedTo(taker.NetworkObject), "the same click takes it back");

            yield return Recovered();
            yield return Run(other, Offer);
            yield return WaitFor(() => Hand.IsOfferedTo(taker.NetworkObject), "offered again");
            Controller.RequestToggleIntent();
            yield return WaitFor(() => !Hand.IsOfferedTo(taker.NetworkObject), "going to Harm ends it");
            yield return WaitFor(() => !arm.IsPointing, "and the arm comes down");

            yield return Recovered();
            yield return Run(other, Offer);
            yield return WaitFor(() => Hand.IsOfferedTo(taker.NetworkObject), "offered once more");
            Teleport(Body, Body.transform.position - (Body.transform.forward * (OfferRules.FarthestApart + 0.5f)));
            yield return WaitFor(() => !Hand.IsOfferedTo(taker.NetworkObject), "it ends once they are too far apart");
            Assert.AreSame(gun, Hand.ItemInHand, "and the item never left the hand");
        }

        [UnityTest]
        public IEnumerator Food_IsOfferedAndTakenBack_FromTheMenu_WhileAClickFeedsThem()
        {
            Entity other = Other();
            NetworkObject taker = other.NetworkObject;
            EmptyHands(Body);
            SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(Items.Banana, Hand.Container);
            yield return Hold(0.5f);
            Assert.AreEqual(nameof(FeedInteraction), Controller.ClickForTesting(other.gameObject, Chest(other)), "a plain click feeds them");
            yield return Run(other, Offer);
            yield return WaitFor(() => Hand.IsOfferedTo(taker), "the menu's Offer holds it out");
            Assert.AreEqual(nameof(FeedInteraction), Controller.ClickForTesting(other.gameObject, Chest(other)), "a click still feeds them");
            yield return Recovered();
            yield return Run(other, Offer);
            yield return WaitFor(() => !Hand.IsOfferedTo(taker), "and the menu takes it back");
        }

        // Both hands full and the offering one selected: the arm the server would pick for the wave is the one that is taken.
        [UnityTest]
        public IEnumerator WhileAnItemIsHeldOut_TheOtherArmWaves()
        {
            yield return HoldOutAWrench();
            Body.GetComponent<LocalSpeechEmitter>().CmdEmote(EmoteId.Wave);
            HumanoidEmoteGesture wave = null;
            yield return WaitFor(() => Body.TryGetComponent(out wave) && wave.ArmWeight > 0.95f, "an arm waves");
            Assert.AreEqual(Free.Side, wave.Side, "the free one");
            Assert.IsTrue(IsWrenchOut, "and the wrench stays out");
        }

        [UnityTest]
        public IEnumerator WhileAnItemIsHeldOut_TheFlashlightInTheOtherHand_FollowsTheCursor()
        {
            yield return HoldOutAWrench();
            HumanoidLightAim aim = Body.GetComponent<HumanoidLightAim>();
            Assert.AreEqual(0f, aim.Weight, "nobody looks anywhere yet");
            InputSettings.BackgroundBehavior background = InputSystem.settings.backgroundBehavior;
            InputSettings.EditorInputBehaviorInPlayMode editor = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            Mouse mouse = InputSystem.AddDevice<Mouse>("OfferItemScenarioMouse");
            try
            {
                float bearing = 0f;
                void look(bool held)
                {
                    Vector3 spot = Body.transform.position + (Quaternion.Euler(0f, bearing, 0f) * Body.transform.forward * 1.5f);
                    MouseState state = new() { position = Camera.main.WorldToScreenPoint(spot) };
                    InputSystem.QueueStateEvent(mouse, state.WithButton(MouseButton.Right, held));
                    mouse.MakeCurrent();
                }

                // A press over a panel is the panel's, and the small screen of a batch run may have one over any part of the floor.
                yield return WaitFor(() =>
                {
                    bearing += 15f;
                    look(false);
                    InputSystem.Update();
                    return !InputInterface.IsPointerOverInterface();
                }, "there is floor round the body with no panel over it");
                yield return WaitFor(() =>
                {
                    look(true);
                    return aim.Weight > 0.9f;
                }, "the flashlight turns to the cursor");
                Assert.IsTrue(aim.Target.transform.IsChildOf(Free.ItemInHand.transform), "the one in the free hand");
                Assert.IsTrue(IsWrenchOut, "and the wrench stays out");
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
                InputSystem.settings.backgroundBehavior = background;
                InputSystem.settings.editorInputBehaviorInPlayMode = editor;
            }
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
            bool isMade = false;
            Action<InteractionNarration> heard = narration => isMade |= narration.Key == OfferLines.Offers;
            InteractionNarration.ServerNarrated += heard;
            try
            {
                foreach (HumanBodyBones end in new[] { HumanBodyBones.Head, HumanBodyBones.LeftFoot })
                {
                    Transform bone = bones.GetBoneTransform(end);
                    Vector3 outward = Vector3.ProjectOnPlane(bone.position - bones.GetBoneTransform(HumanBodyBones.Hips).position, Vector3.up).normalized;
                    // That end of them in the middle of the room, or whoever stands beyond it would be through the hull.
                    Teleport(other, other.transform.position + Vector3.ProjectOnPlane(middle - bone.position, Vector3.up));
                    yield return Hold(0.5f);
                    Vector3 at = bone.position;
                    // As far off as the click still reaches, in 5 cm steps. Right on the edge the server may refuse what the click
                    // allowed a moment before, which is a step too far as well. An offer it did make has to stand from there.
                    isMade = false;
                    float metres = 1.8f;
                    string refusal = Offer;
                    while (!isMade && metres > 0.8f)
                    {
                        metres -= 0.05f;
                        Vector3 stand = at + (outward * metres);
                        Teleport(Body, new Vector3(stand.x, middle.y, stand.z));
                        Body.transform.rotation = Quaternion.LookRotation(-outward);
                        yield return Hold(0.2f);
                        refusal = Controller.RunInteractionForTesting(other.gameObject, at, Offer, IntentType.Help);
                        float heardBy = Time.time + 1f;
                        while (refusal == null && !isMade && Time.time < heardBy)
                        {
                            yield return null;
                        }
                    }

                    Assert.IsTrue(isMade, $"offered to someone clicked at the {end}, at last from {metres:0.00} m ({refusal ?? "the server refused"})");
                    yield return Hold(0.5f);
                    Assert.IsTrue(Hand.IsOfferedTo(other.NetworkObject), $"an offer made {metres:0.00} m from the {end} stands, "
                        + $"{Vector3.Distance(Body.transform.position, other.transform.position):0.00} m from their middle");
                    Hand.ServerEndOffer();
                }
            }
            finally
            {
                InteractionNarration.ServerNarrated -= heard;
            }

            EmptyHands(Body);
            TestHelpers.StandBeside(Body, other, 0.8f);
            Hand giving = other.GetComponent<Hands>().SelectedHand;
            SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(Items.Wrench, giving.Container);
            yield return Hold(0.5f);
            giving.ServerOffer(Body.GetComponent<Hands>());
            yield return Hold(0.3f);
            Assert.IsTrue(ragdoll.IsDowned && giving.IsOfferedTo(Body.NetworkObject), $"someone crawling can offer too (able to act: {giving.CanActNow()}, "
                + $"{Vector3.Distance(Body.transform.position, other.transform.position):0.00} m apart)");
            Assert.AreEqual(Take, Controller.ClickForTesting(other.gameObject, bones.GetBoneTransform(HumanBodyBones.Hips).position), "and it is taken from them");
        }

        private IEnumerator Recovered() => WaitFor(() => !MeleeRecoveryTracker.On(Hand).IsBusy, "the hand can offer again");

        private Hand Free => Body.GetComponent<Hands>().PlayerHands.First(hand => hand != Hand);

        private bool IsWrenchOut
        {
            get
            {
                HumanoidPointGesture arm = Body.GetComponent<HumanoidPointGesture>();
                return Hand.IsOffering && arm.Weight > 0.9f && arm.Side == Hand.Side;
            }
        }

        /// <summary>Held out to someone ahead with the selected hand, and a lit flashlight in the other.</summary>
        private IEnumerator HoldOutAWrench()
        {
            Entity other = Other();
            EmptyHands(Body);
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            items.SpawnItemInContainer(Items.Wrench, Hand.Container);
            Item flashlight = items.SpawnItemInContainer(Items.FlashlightBlue, Free.Container);
            yield return Hold(0.5f);
            flashlight.GetComponent<HandheldLight>().Toggle();
            Hand.ServerOffer(other.GetComponent<Hands>());
            yield return WaitFor(() => IsWrenchOut, "the wrench is held out");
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
