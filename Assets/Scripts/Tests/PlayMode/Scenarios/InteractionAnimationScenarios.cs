using System.Collections;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.StructuralDamage;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: interaction animations (humanoid animation pass Phase 4): a pickup lands in the hand at the floor bend's contact frame and faces the item, a knockdown before contact keeps the item on the floor, a busy upper body skips the clip, and a defuse kneels for its delay and stands on completion or when the body moves · Not cheaper because: the clip choice runs on the server's interaction dispatch, the RPC and the replicated kneel bit reach the live animator, and the defuse is a real delayed interaction
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Combat)]
    public class InteractionAnimationScenarios : ScenarioFixture
    {
        private const string Wrench = "772da386eb7b01745913050fee544c32";
        private const string C4 = "d5222e435d7aa2d45b959a73ebc874c9";

        /// <summary>The room's open floor, as in ThrowScenarios.</summary>
        private static readonly Vector3 Stand = new(-2f, 0f, -1f);

        [UnityTest]
        public IEnumerator FloorPickup_LandsInHandWhenTheHandReachesIt()
        {
            PlaceBody();
            Hand hand = Body.GetComponent<Hands>().SelectedHand;
            Vector3 itemPosition = Body.transform.position + new Vector3(0f, 0.05f, 0.6f);
            Item wrench = SubSystems.Get<ItemSubSystem>().SpawnItem(Wrench, itemPosition, Quaternion.identity);
            Body.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
            yield return Hold(0.5f);

            // A pickup plays the procedural reach (Eiko's character controller port), not the bend clip: the torso folds
            // toward the wrench, the legs giving only a little, and the hand gets there at the reach's contact time.
            HumanoidReachIk reach = Body.GetComponent<HumanoidReachIk>();
            Assert.IsNotNull(reach, "The human carries the reach");
            Animator animator = Body.GetComponent<Animator>();
            Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            float hipHeight = hips.position.y;
            string refusal = Interactions.RunInteractionForTesting(wrench.gameObject, wrench.transform.position, "PickupInteraction", IntentType.Help);
            Assert.IsNull(refusal, refusal);
            float clickedAt = Time.time;
            InteractionAnimation.Clip bend = InteractionAnimation.All[InteractionAnimation.FloorPickup];
            yield return WaitFor(() => reach.IsReaching, "the body reaches for the floor pickup", 0.3f);
            Assert.Less(Vector3.Distance(reach.Target, wrench.transform.position), 0.05f, "It reaches for the wrench itself");
            Assert.AreNotSame(wrench, hand.ItemInHand, "The wrench stays on the floor until the hand gets there");

            // The reach's contact comes sooner than the clip's own (InteractionAnimation.ReachPace).
            float contact = InteractionAnimation.ContactSeconds(InteractionAnimation.FloorPickup);
            // The body eases round to the item while the hand reaches out (BodyMoveStep.HeldTurnSeconds; it snapped until
            // 2026-12-08), so it faces the item by the time the hand gets there.
            yield return WaitFor(() => Mathf.Abs(Mathf.DeltaAngle(Body.transform.eulerAngles.y, 0f)) < 15f,
                "the body turns to face the item", contact - (Time.time - clickedAt));
            yield return WaitFor(() => hand.ItemInHand == wrench, "the wrench lands in the hand", contact + 0.5f);
            float inHandAfter = Time.time - clickedAt;
            Debug.Log($"[InteractionAnimationScenarios] wrench in hand {inHandAfter:F2}s after the click (contact {contact:F2}s, "
                + $"frame {Time.deltaTime * 1000f:F0} ms)");
            Assert.That(inHandAfter, Is.InRange(contact - 0.05f, contact + 0.25f),
                "It lands at the contact frame (revised Decision 15)");
            Assert.Greater(reach.Weight, 0.8f, "The hand is at the wrench when it lands");
            Assert.Less(Mathf.Abs(hips.position.y - hipHeight), 0.12f, "The torso does the reaching; the hips dip only a little");

            yield return WaitFor(() => !reach.IsReaching, "the reach ends", bend.PlaySeconds + 1f);
            wrench.Delete();
        }

        // Playtest 2026-11-16: dragging a held item from the HUD into the world played the drop animation but left the
        // item in the hand. The UI drag ends in HumanInventory.ClientPlaceItemInWorld.
        [UnityTest]
        public IEnumerator DragToWorld_PlacesTheHeldItemAtTheContactFrame()
        {
            PlaceBody();
            Hand hand = Body.GetComponent<Hands>().SelectedHand;
            HumanInventory inventory = Body.GetComponent<HumanInventory>();
            Item wrench = SubSystems.Get<ItemSubSystem>().SpawnItem(Wrench, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(hand.Container.AddItem(wrench), "The wrench goes in the active hand");
            yield return Hold(0.5f);

            Vector3 point = Body.transform.position + (Body.transform.forward * 0.6f);
            Assert.IsTrue(Physics.Raycast(point + Vector3.up, Vector3.down, out RaycastHit floor, 3f), "There is floor in front");
            inventory.ClientPlaceItemInWorld(wrench, floor.point, floor.normal);

            yield return WaitFor(() => hand.ItemInHand != wrench, "the wrench leaves the hand", 2f);
            Assert.Less(Vector3.Distance(wrench.transform.position, floor.point), 0.5f, "It lies where it was dropped");
            wrench.Delete();
        }

        // The owner (2026-11-29): the drop hotkey "should just let go", and the hand opens and goes back to normal.
        [UnityTest]
        public IEnumerator DropHotkey_LetsGoAtOnce_AndTheHandOpensAndCloses([Values(false, true)] bool procedural)
        {
            PlaceBody();
            HumanoidBodyStateMachine state = Body.GetComponent<HumanoidBodyStateMachine>();
            // The procedural body is on by default, so the Animator case takes it off.
            state.ServerSetProceduralBody(procedural);
            if (procedural)
            {
                ProceduralGameBody body = null;
                yield return WaitFor(() => Body.TryGetComponent(out body) && body.HidesAnimatorPose, "the procedural body is on", 3f);
                PosedFrames posed = new(body);
                yield return WaitFor(() => posed.Count >= PosedFrames.Drawn, "the procedural body draws the standing body", 3f);
            }
            else
            {
                yield return WaitFor(() => Body.GetComponent<ProceduralGameBody>() == null, "the procedural body comes off", 3f);
            }

            Hand hand = Body.GetComponent<Hands>().SelectedHand;
            Animator animator = Body.GetComponent<Animator>();
            yield return Hold(1f);
            // What the hand goes back to after letting go: its pose with nothing in it, which differs between the bodies.
            float empty = HowClosed(animator, hand.Side);
            Item wrench = SubSystems.Get<ItemSubSystem>().SpawnItem(Wrench, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(hand.Container.AddItem(wrench), "The wrench goes in the active hand");
            yield return Hold(0.5f);
            Assert.IsNotNull(Body.GetComponent<HumanoidHandRelease>(), "Every client's body opens its hands as they let go");

            float held = HowClosed(animator, hand.Side);
            hand.CmdDropHeldItem();
            // A network tick, not the put-down's reach to its contact frame (0.45 s).
            yield return WaitFor(() => hand.ItemInHand != wrench, "the wrench leaves the hand at once: no reach, no placing", 0.25f);

            float mostOpen = float.MaxValue;
            float start = Time.time;
            while (Time.time - start < HumanoidHandRelease.Seconds)
            {
                mostOpen = Mathf.Min(mostOpen, HowClosed(animator, hand.Side));
                yield return null;
            }

            yield return Hold(0.3f);
            float after = HowClosed(animator, hand.Side);
            Debug.Log($"[InteractionAnimationScenarios] {(procedural ? "procedural" : "Animator")} body: fingers {held:F0}° from the open hand holding, {mostOpen:F0}° at the most open, {after:F0}° after, {empty:F0}° empty");
            Assert.Less(mostOpen, held * 0.5f, "The fingers open as the hand lets go");
            Assert.That(after, Is.EqualTo(empty).Within(20f), "Then they go back to the empty hand's pose");
            wrench.Delete();
        }

        // Procedural animation review A1: the drop hotkey let a knocked-down player drop and toss what they held.
        [UnityTest]
        public IEnumerator DropHotkey_KeepsTheItem_WhileKnockedDown()
        {
            PlaceBody();
            Hand hand = Body.GetComponent<Hands>().SelectedHand;
            Item wrench = SubSystems.Get<ItemSubSystem>().SpawnItem(Wrench, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(hand.Container.AddItem(wrench), "The wrench goes in the active hand");
            yield return Hold(0.5f);

            Ragdoll ragdoll = Body.GetComponent<Ragdoll>();
            ragdoll.ServerKnockdown(1f);
            yield return WaitFor(() => ragdoll.IsKnockedDown, "the body is knocked down", 1f);
            yield return PressDropKey();
            Assert.AreSame(wrench, hand.ItemInHand, "The hotkey leaves a knocked-down body's item in its hand");
            hand.CmdDropHeldItem();
            yield return Hold(0.2f);
            Assert.AreSame(wrench, hand.ItemInHand, "The server refuses the drop as well");

            yield return WaitFor(() => ragdoll.Presentation == BodyPresentationState.Locomotion && !ragdoll.IsGettingUp, "the body gets up", 8f);
            yield return PressDropKey();
            yield return WaitFor(() => hand.ItemInHand != wrench, "standing, the same key drops it", 0.5f);
            wrench.Delete();
        }

        /// <summary>Presses and releases the drop hotkey as a player would, with the editor unfocused.</summary>
        private IEnumerator PressDropKey()
        {
            InputSettings.BackgroundBehavior background = InputSystem.settings.backgroundBehavior;
            InputSettings.EditorInputBehaviorInPlayMode editor = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Q));
                yield return Hold(0.1f);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return Hold(0.2f);
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                InputSystem.settings.backgroundBehavior = background;
                InputSystem.settings.editorInputBehaviorInPlayMode = editor;
            }
        }

        /// <summary>The fingers' summed turn from the avatar's open rest hand, degrees.</summary>
        private static float HowClosed(Animator animator, HandSide side)
        {
            float total = 0f;
            HumanBodyBones first = side == HandSide.Left ? HumanBodyBones.LeftThumbProximal : HumanBodyBones.RightThumbProximal;
            foreach (SkeletonBone rest in animator.avatar.humanDescription.skeleton)
            {
                for (int i = 0; i < 15; i++)
                {
                    Transform bone = animator.GetBoneTransform(first + i);
                    if (bone != null && bone.name == rest.name)
                    {
                        total += Quaternion.Angle(bone.localRotation, rest.rotation);
                    }
                }
            }

            return total;
        }

        // Playtest bug "Item miniatures": the height morph scales the armature the hands sit under, and
        // each pickup and drop multiplied the item by that scale, so a short holder shrank it a bit more
        // every time.
        [UnityTest]
        public IEnumerator PickupAndDrop_KeepTheItemsSize_ForAShortHolder()
        {
            PlaceBody();
            Hand hand = Body.GetComponent<Hands>().SelectedHand;
            Transform armature = Body.GetComponent<HumanoidRigReferences>().ArmatureRoot;
            Vector3 bodyScale = armature.localScale;
            Item wrench = SubSystems.Get<ItemSubSystem>().SpawnItem(Wrench, Body.transform.position, Quaternion.identity);
            Vector3 ownScale = wrench.transform.lossyScale;

            try
            {
                armature.localScale = Vector3.one * 0.88f; // the shortest the height slider makes a body
                for (int i = 0; i < 5; i++)
                {
                    Assert.IsTrue(hand.Container.AddItem(wrench), "The wrench goes in the active hand");
                    yield return null;
                    ItemLifecycle.ServerReleaseInPlace(wrench);
                    yield return null;
                }

                Assert.That(Vector3.Distance(wrench.transform.lossyScale, ownScale), Is.LessThan(1e-3f),
                    $"The dropped wrench keeps its own size ({ownScale}), not {wrench.transform.lossyScale}");
            }
            finally
            {
                armature.localScale = bodyScale;
                wrench.Delete();
            }
        }

        [UnityTest]
        public IEnumerator KnockdownBeforeContact_LeavesTheItemOnTheFloor()
        {
            PlaceBody();
            Hand hand = Body.GetComponent<Hands>().SelectedHand;
            Item wrench = SubSystems.Get<ItemSubSystem>().SpawnItem(
                Wrench, Body.transform.position + new Vector3(0f, 0.05f, 0.6f), Quaternion.identity);
            yield return Hold(0.5f);

            string refusal = Interactions.RunInteractionForTesting(wrench.gameObject, wrench.transform.position, "PickupInteraction", IntentType.Help);
            Assert.IsNull(refusal, refusal);
            Assert.IsNotNull(Interactions.RunInteractionForTesting(wrench.gameObject, wrench.transform.position, "PickupInteraction", IntentType.Help),
                "A second click while the first reaches is dropped (one pending hand action)");
            yield return Hold(0.1f);
            Ragdoll ragdoll = Body.GetComponent<Ragdoll>();
            ragdoll.ServerKnockdown(1f);
            yield return Hold(InteractionAnimation.All[InteractionAnimation.FloorPickup].ContactSeconds + 0.3f);

            Assert.AreNotSame(wrench, hand.ItemInHand, "An interrupted pickup leaves the item where it was");
            Assert.IsFalse(Interactions.HasPendingHandAction, "The cancelled pickup is cleared");
            yield return WaitFor(() => ragdoll.Presentation == BodyPresentationState.Locomotion, "the body gets up", 8f);
            wrench.Delete();
        }

        [UnityTest]
        public IEnumerator BusyUpperBody_SkipsTheClip()
        {
            PlaceBody();
            Hand hand = Body.GetComponent<Hands>().SelectedHand;
            Item wrench = SubSystems.Get<ItemSubSystem>().SpawnItem(Wrench, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(hand.Container.AddItem(wrench), "The wrench goes in the active hand");
            yield return Hold(0.3f);

            AnimationOrchestrator orchestrator = Body.GetComponent<AnimationOrchestrator>();
            Assert.IsTrue(Body.GetComponent<CombatInteractionNetwork>().TryThrowAt(Body.transform.position + new Vector3(3f, 0f, 0f)),
                "The wrench can be thrown");
            yield return Hold(0.1f);
            Assert.AreEqual(InteractionAnimation.None, orchestrator.PlayInteraction(InteractionAnimation.Reach),
                "A reach during the throw's wind-up is skipped (Decision 23)");

            yield return WaitFor(() => hand.ItemInHand != wrench, "the throw releases", 2f);
            yield return Hold(ThrowAnimation.PlaySeconds(ThrowAnimation.Overhand));
            Assert.AreEqual(InteractionAnimation.Reach, orchestrator.PlayInteraction(InteractionAnimation.Reach),
                "Once the throw is over the reach plays");
            wrench.Delete();
        }

        [UnityTest]
        public IEnumerator Defuse_KneelsForTheDelay_AndStandsWhenDone()
        {
            TimedCharge charge = PlaceArmedChargeWithCutters();
            yield return Hold(0.3f);

            HumanoidBodyStateMachine body = Body.GetComponent<HumanoidBodyStateMachine>();
            Animator animator = Body.GetComponent<Animator>();
            InteractionAnimation.Clip kneel = InteractionAnimation.All[InteractionAnimation.Kneel];
            string refusal = Interactions.RunInteractionForTesting(charge.gameObject, charge.transform.position, "DefuseInteraction", IntentType.Help);
            Assert.IsNull(refusal, refusal);

            yield return WaitFor(() => body.Snapshot.InteractKneel, "the defuse sets the kneel bit", 0.5f);
            yield return WaitFor(() => InState(animator, 0, kneel.StateName), "the body kneels", 1f);
            yield return Hold(TimedCharge.DefuseSeconds * 0.5f);
            Assert.IsTrue(InState(animator, 0, kneel.StateName), "It stays down while the defuse runs");

            yield return WaitFor(() => !charge.Armed, "the charge is defused", TimedCharge.DefuseSeconds + 1f);
            yield return WaitFor(() => !body.Snapshot.InteractKneel, "completion clears the kneel bit", 0.5f);
            yield return WaitFor(() => !InState(animator, 0, kneel.StateName), "the body stands", 1f);
            charge.GetComponent<Item>().Delete();
        }

        [UnityTest]
        public IEnumerator Defuse_StandsUpWhenTheBodyMoves()
        {
            TimedCharge charge = PlaceArmedChargeWithCutters();
            yield return Hold(0.3f);

            HumanoidBodyStateMachine body = Body.GetComponent<HumanoidBodyStateMachine>();
            Animator animator = Body.GetComponent<Animator>();
            InteractionAnimation.Clip kneel = InteractionAnimation.All[InteractionAnimation.Kneel];
            string refusal = Interactions.RunInteractionForTesting(charge.gameObject, charge.transform.position, "DefuseInteraction", IntentType.Help);
            Assert.IsNull(refusal, refusal);
            yield return WaitFor(() => InState(animator, 0, kneel.StateName), "the body kneels", 1f);

            Teleport(Body, Body.transform.position + new Vector3(0f, 0f, -0.5f));
            yield return WaitFor(() => !body.Snapshot.InteractKneel, "moving cancels the defuse and the kneel", 1f);
            yield return WaitFor(() => !InState(animator, 0, kneel.StateName), "the body stands", 1f);
            Assert.IsTrue(charge.Armed, "The cancelled defuse leaves the charge armed");
            charge.GetComponent<Item>().Delete();
        }

        // Owner request, 2026-11-30: taking an item out of storage reaches for it on the body and grows it into the hand.
        [UnityTest]
        public IEnumerator PocketTake_LandsWhenTheHandReachesThePocket_AndGrowsIn([Values] bool procedural,
            [Values(0.88f, 1.12f)] float height)
        {
            PlaceBody();
            HumanoidBodyStateMachine state = Body.GetComponent<HumanoidBodyStateMachine>();
            state.ServerSetProceduralBody(procedural);
            yield return WaitFor(() => (Body.GetComponent<ProceduralGameBody>() != null) == procedural, "the body to be drawn that way");
            Transform armature = Body.GetComponent<HumanoidRigReferences>().ArmatureRoot;
            Vector3 bodyScale = armature.localScale;
            armature.localScale = Vector3.one * height;
            HumanInventory inventory = Body.GetComponent<HumanInventory>();
            Hand hand = Body.GetComponent<Hands>().SelectedHand;
            AttachedContainer pocket = Pocket();
            Item cutters = SubSystems.Get<ItemSubSystem>().SpawnItem(Wirecutters, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(pocket.AddItem(cutters), "The wirecutters go in a pocket");
            yield return Hold(0.5f);
            HumanoidReachIk reach = Body.GetComponent<HumanoidReachIk>();
            float contact = BodyStorageSpots.Of(StorageSpot.Pocket).ContactSeconds;

            inventory.ClientInteractWithContainerSlot(pocket, pocket.PositionOf(cutters));
            float clickedAt = Time.time;
            Assert.IsTrue(inventory.Pending.IsPending(cutters), "The HUD knows the move is on its way");
            yield return WaitFor(() => reach.IsReaching, "the hand reaches for the pocket", 0.2f);
            Assert.AreEqual(StorageSpot.Pocket, reach.Spot);
            Assert.AreNotSame(cutters, hand.ItemInHand, "It stays in the pocket until the hand gets there");

            yield return WaitFor(() => hand.ItemInHand == cutters, "the wirecutters come out", contact + 0.4f);
            Assert.That(Time.time - clickedAt, Is.InRange(contact - 0.05f, contact + 0.2f), "At the reach's contact");
            Transform pivot = cutters.transform.parent;
            Assert.Less(pivot.localScale.x, 0.95f, "It comes out small");
            yield return null;
            Transform handBone = Body.GetComponent<Animator>().GetBoneTransform(hand.Side == HandSide.Left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            Assert.Less(Vector3.Distance(handBone.position, reach.Target), 0.2f, "The hand is at the pocket as it comes out");
            yield return Hold(0.3f);
            Assert.That(pivot.localScale.x, Is.EqualTo(1f).Within(1e-3f), "And grows to full size");
            Assert.IsFalse(inventory.Pending.IsPending(cutters), "The move has landed");
            armature.localScale = bodyScale;
            state.ServerSetProceduralBody(true);
            cutters.Delete();
        }

        // Each spot is somewhere the arm can get to, on either body: the hand is on it as the item moves.
        [UnityTest]
        public IEnumerator EveryStorageSpot_IsWithinTheHandsReach([Values] bool procedural)
        {
            PlaceBody();
            HumanoidBodyStateMachine state = Body.GetComponent<HumanoidBodyStateMachine>();
            state.ServerSetProceduralBody(procedural);
            yield return WaitFor(() => (Body.GetComponent<ProceduralGameBody>() != null) == procedural, "the body to be drawn that way");
            yield return Hold(0.5f);
            HumanoidReachIk reach = Body.GetComponent<HumanoidReachIk>();
            Animator animator = Body.GetComponent<Animator>();
            foreach (StorageSpot spot in new[] { StorageSpot.Pocket, StorageSpot.Belt, StorageSpot.Back, StorageSpot.Chest, StorageSpot.SuitStorage, StorageSpot.OtherHand, StorageSpot.Hip, StorageSpot.HipAcross })
            {
                bool right = spot != StorageSpot.HipAcross;
                // A long reach, so frames fall inside its contact however slow the editor runs.
                Assert.IsTrue(reach.ReachForStorage(spot, right, 0.6f), $"The {spot} reach plays");
                float nearest = float.PositiveInfinity;
                while (reach.IsReaching)
                {
                    yield return null;
                    if (reach.Weight > 0.97f)
                    {
                        Transform hand = animator.GetBoneTransform(right ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
                        nearest = Mathf.Min(nearest, Vector3.Distance(hand.position, reach.Target));
                    }
                }

                // Reaching across the body stops short: the arm only comes so far round it.
                Assert.Less(nearest, spot is StorageSpot.OtherHand or StorageSpot.HipAcross ? 0.12f : 0.05f, $"The hand gets to the {spot} spot");
                yield return Hold(0.3f);
            }

            state.ServerSetProceduralBody(true);
        }

        // Quick clicks: the next reach carries on from where the arm is instead of dropping it to rest first.
        [UnityTest]
        public IEnumerator AReachTakingOver_CarriesOnFromWhereTheArmIs()
        {
            PlaceBody();
            yield return Hold(0.5f);
            HumanoidReachIk reach = Body.GetComponent<HumanoidReachIk>();
            Assert.IsTrue(reach.ReachForStorage(StorageSpot.Back, true, 0.5f));
            yield return WaitFor(() => reach.PosedWeight > 0.9f, "the hand gets to the bag", 1f);

            Assert.IsTrue(reach.ReachForStorage(StorageSpot.Chest, true, 0.5f));
            yield return null;
            yield return null;

            Assert.Greater(reach.PosedWeight, 0.5f, "The arm stays up on its way to the next spot");
        }

        [UnityTest]
        public IEnumerator PocketStore_ShrinksTheItemAway_AtTheContact()
        {
            PlaceBody();
            HumanInventory inventory = Body.GetComponent<HumanInventory>();
            Hand hand = Body.GetComponent<Hands>().SelectedHand;
            AttachedContainer pocket = Pocket();
            Item cutters = SubSystems.Get<ItemSubSystem>().SpawnItem(Wirecutters, Body.transform.position, Quaternion.identity);
            Vector3 size = cutters.transform.lossyScale;
            Assert.IsTrue(hand.Container.AddItem(cutters), "The wirecutters go in the hand");
            yield return Hold(0.5f);
            Transform pivot = cutters.transform.parent;

            Assert.IsTrue(pocket.TryFindPositionFor(cutters, out Vector2Int position));
            inventory.ClientTransferItem(cutters, position, pocket);
            HumanoidHandRelease release = Body.GetComponent<HumanoidHandRelease>();
            float smallest = 1f;
            float start = Time.time;
            while (hand.ItemInHand == cutters)
            {
                Assert.IsFalse(release.IsTossing(hand.Side), "Putting away swings no arm");
                smallest = Mathf.Min(smallest, pivot != null ? pivot.localScale.x : smallest);
                Assert.Less(Time.time - start, 0.8f, "It goes into the pocket");
                yield return null;
            }

            Assert.Less(smallest, 0.5f, "It shrinks away before it goes");
            yield return null;
            Assert.IsFalse(release.IsTossing(hand.Side), "Nor does letting go of it into the pocket");
            yield return Hold(0.3f);
            Assert.AreEqual(pocket, cutters.Container);
            ItemLifecycle.ServerReleaseInPlace(cutters);
            yield return Hold(0.2f);
            Assert.That(Vector3.Distance(cutters.transform.lossyScale, size), Is.LessThan(1e-3f), "Its own size is unchanged");
            cutters.Delete();
        }

        [UnityTest]
        public IEnumerator KnockdownBeforeContact_LeavesTheItemInThePocket()
        {
            PlaceBody();
            HumanInventory inventory = Body.GetComponent<HumanInventory>();
            Hand hand = Body.GetComponent<Hands>().SelectedHand;
            AttachedContainer pocket = Pocket();
            Item cutters = SubSystems.Get<ItemSubSystem>().SpawnItem(Wirecutters, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(pocket.AddItem(cutters), "The wirecutters go in a pocket");
            yield return Hold(0.5f);

            inventory.ClientInteractWithContainerSlot(pocket, pocket.PositionOf(cutters));
            yield return Hold(0.05f);
            Ragdoll ragdoll = Body.GetComponent<Ragdoll>();
            ragdoll.ServerKnockdown(1f);
            yield return Hold(BodyStorageSpots.Of(StorageSpot.Pocket).ContactSeconds + 0.3f);

            Assert.AreEqual(pocket, cutters.Container, "An interrupted take leaves it in the pocket");
            Assert.AreNotSame(cutters, hand.ItemInHand);
            yield return WaitFor(() => ragdoll.Presentation == BodyPresentationState.Locomotion && !ragdoll.IsGettingUp, "the body gets up", 8f);
        }

        // Shuffling stays quick: a second move lands the first at once and builds on it.
        [UnityTest]
        public IEnumerator QuickClicks_LandTheFirstMove_AndStartTheSecond()
        {
            PlaceBody();
            HumanInventory inventory = Body.GetComponent<HumanInventory>();
            Hand hand = Body.GetComponent<Hands>().SelectedHand;
            AttachedContainer pocket = Pocket();
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            Item held = items.SpawnItem(Wirecutters, Body.transform.position, Quaternion.identity);
            Item stored = items.SpawnItem(Wirecutters, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(hand.Container.AddItem(held));
            Assert.IsTrue(pocket.AddItem(stored));
            yield return Hold(0.5f);
            Vector2Int from = pocket.PositionOf(stored);
            Assert.IsTrue(pocket.TryFindPositionFor(held, out Vector2Int free));

            inventory.ClientTransferItem(held, free, pocket);
            inventory.ClientInteractWithContainerSlot(pocket, from);

            yield return WaitFor(() => hand.ItemInHand == stored && held.Container == pocket, "both moves land", 1f);
        }

        // A take undone before the hand got there leaves the hand free for the next take.
        [UnityTest]
        public IEnumerator PuttingBackBeforeItArrives_FreesTheHandForTheNextTake()
        {
            PlaceBody();
            HumanInventory inventory = Body.GetComponent<HumanInventory>();
            Hand hand = Body.GetComponent<Hands>().SelectedHand;
            AttachedContainer pocket = Pocket();
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            Item first = items.SpawnItem(Wirecutters, Body.transform.position, Quaternion.identity);
            Item second = items.SpawnItem(Wirecutters, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(pocket.AddItem(first));
            Assert.IsTrue(pocket.AddItem(second));
            yield return Hold(0.5f);

            Vector2Int slot = pocket.PositionOf(first);
            inventory.ClientInteractWithContainerSlot(pocket, slot);
            // Clicked again before the hand has it: back into the slot it is still leaving.
            inventory.ClientInteractWithContainerSlot(pocket, slot);
            Assert.IsNull(inventory.HeldAfterPending(hand), "The hand ends up empty");
            inventory.ClientInteractWithContainerSlot(pocket, pocket.PositionOf(second));

            yield return WaitFor(() => hand.ItemInHand == second && first.Container == pocket, "all three moves land", 1.5f);
            first.Delete();
            second.Delete();
        }

        // A cancelled put-away leaves the item its own size in the hand, at once.
        [UnityTest]
        public IEnumerator SwappingHandsMidStore_GivesTheItemBack()
        {
            PlaceBody();
            HumanInventory inventory = Body.GetComponent<HumanInventory>();
            Hands hands = Body.GetComponent<Hands>();
            Hand hand = hands.SelectedHand;
            AttachedContainer pocket = Pocket();
            Item cutters = SubSystems.Get<ItemSubSystem>().SpawnItem(Wirecutters, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(hand.Container.AddItem(cutters));
            yield return Hold(0.5f);
            Transform pivot = cutters.transform.parent;
            Assert.IsTrue(pocket.TryFindPositionFor(cutters, out Vector2Int position));

            inventory.ClientTransferItem(cutters, position, pocket);
            foreach (Hand other in hands.PlayerHands)
            {
                if (other != hand)
                {
                    inventory.ActivateHand(other.Container);
                }
            }
            // The server calls it off at contact, before the owner's own wait runs out (contact + 0.5 s) and long before the
            // item would give up and grow back by itself.
            float contact = BodyStorageSpots.Of(StorageSpot.Pocket).ContactSeconds;
            yield return WaitFor(() => hands.SelectedHand != hand && !inventory.Pending.IsPending(cutters), "the move is called off", contact + 0.4f);
            yield return null;

            Assert.AreSame(cutters, hand.ItemInHand, "It stays in the hand");
            Assert.That(pivot.localScale.x, Is.EqualTo(1f).Within(1e-3f), "At its own size");
            inventory.ActivateHand(hand.Container);
            cutters.Delete();
        }

        // Nothing is predicted that the server would refuse.
        [UnityTest]
        public IEnumerator ClickingAPocket_WhileKnockedDown_ShowsNothing()
        {
            PlaceBody();
            HumanInventory inventory = Body.GetComponent<HumanInventory>();
            AttachedContainer pocket = Pocket();
            Item cutters = SubSystems.Get<ItemSubSystem>().SpawnItem(Wirecutters, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(pocket.AddItem(cutters));
            yield return Hold(0.5f);
            Ragdoll ragdoll = Body.GetComponent<Ragdoll>();
            ragdoll.ServerKnockdown(1f);
            yield return Hold(0.2f);

            inventory.ClientInteractWithContainerSlot(pocket, pocket.PositionOf(cutters));

            Assert.IsFalse(inventory.Pending.IsPending(cutters), "No move waits");
            Assert.IsFalse(Body.GetComponent<HumanoidReachIk>().IsReaching, "And no hand reaches");
            yield return WaitFor(() => ragdoll.Presentation == BodyPresentationState.Locomotion && !ragdoll.IsGettingUp, "the body gets up", 8f);
            cutters.Delete();
        }

        // As PickupAndDrop_KeepTheItemsSize_ForAShortHolder, through storage: no tween ever bakes into the item's scale.
        [UnityTest]
        public IEnumerator PocketRoundTrips_KeepTheItemsSize_ForAShortHolder()
        {
            PlaceBody();
            HumanInventory inventory = Body.GetComponent<HumanInventory>();
            Hand hand = Body.GetComponent<Hands>().SelectedHand;
            AttachedContainer pocket = Pocket();
            Transform armature = Body.GetComponent<HumanoidRigReferences>().ArmatureRoot;
            Vector3 bodyScale = armature.localScale;
            Item cutters = SubSystems.Get<ItemSubSystem>().SpawnItem(Wirecutters, Body.transform.position, Quaternion.identity);
            Vector3 ownScale = cutters.transform.lossyScale;
            Assert.IsTrue(pocket.AddItem(cutters));
            try
            {
                armature.localScale = Vector3.one * 0.88f;
                yield return Hold(0.5f);
                for (int i = 0; i < 3; i++)
                {
                    inventory.ClientInteractWithContainerSlot(pocket, pocket.PositionOf(cutters));
                    yield return WaitFor(() => hand.ItemInHand == cutters, "out of the pocket", 0.8f);
                    // Half way through growing in, straight back.
                    yield return Hold(0.05f);
                    Assert.IsTrue(pocket.TryFindPositionFor(cutters, out Vector2Int position));
                    inventory.ClientTransferItem(cutters, position, pocket);
                    yield return WaitFor(() => cutters.Container == pocket, "back in the pocket", 0.8f);
                    yield return Hold(0.3f);
                }

                hand.Container.AddItem(cutters);
                yield return Hold(0.2f);
                ItemLifecycle.ServerReleaseInPlace(cutters);
                yield return Hold(0.2f);
                Assert.That(Vector3.Distance(cutters.transform.lossyScale, ownScale), Is.LessThan(1e-3f),
                    $"The wirecutters keep their own size ({ownScale}), not {cutters.transform.lossyScale}");
            }
            finally
            {
                armature.localScale = bodyScale;
                cutters.Delete();
            }
        }

        private AttachedContainer Pocket()
        {
            Assert.IsTrue(Body.GetComponent<HumanInventory>().TryGetTypeContainer(ContainerType.Pocket, 0, out AttachedContainer pocket), "The body has a pocket");
            return pocket;
        }

        private InteractionController Interactions => Body.GetComponent<InteractionController>();

        private void PlaceBody()
        {
            EmptyHands(Body);
            // The body spawns as this machine's saved character: an Engineer's kit fills the pocket.
            Pocket().Purge();
            Teleport(Body, new Vector3(Stand.x, Body.transform.position.y, Stand.z));
        }

        /// <summary>An armed C4 on the floor in front of the body, with wirecutters in the active hand.</summary>
        private TimedCharge PlaceArmedChargeWithCutters()
        {
            PlaceBody();
            Vector3 front = Body.transform.position + Body.transform.forward * 0.7f + Vector3.up * 0.1f;
            Item item = SubSystems.Get<ItemSubSystem>().SpawnItem(C4, front, Quaternion.identity);
            TimedCharge charge = item.GetComponent<TimedCharge>();
            typeof(TimedCharge).GetMethod("Arm", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(charge, new object[] { null });
            Assert.IsTrue(charge.Armed, "The C4 is armed");

            Item cutters = SubSystems.Get<ItemSubSystem>().SpawnItem(Wirecutters, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(Body.GetComponent<Hands>().SelectedHand.Container.AddItem(cutters), "The wirecutters go in the active hand");
            return charge;
        }

        private const string Wirecutters = "41a1c8c211dc32c4d8ffca5f0892f9dc";

        private static bool InState(Animator animator, int layer, string state) =>
            animator.GetCurrentAnimatorStateInfo(layer).IsName(state)
            || (animator.IsInTransition(layer) && animator.GetNextAnimatorStateInfo(layer).IsName(state));
    }
}
