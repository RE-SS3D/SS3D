using System.Collections;
using System.Linq;
using FishNet.Object;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Botany;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Restraints;
using SS3D.Systems.Liquids;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: throw mode's server path (humanoid animation pass Phase 3): the item stays in hand until the clip's release frame, lands where it was aimed or at its weight's range, arms a minibomb at release, stays in hand when a knockdown interrupts the wind-up, and jolts and bruises a little whoever it hits without flooring them, stopping what they do or flying on past them, while a grenade only jolts, while glass breaks and bred produce pricks or bursts on them · Not cheaper because: the launch runs through the live hand container, rigidbody flight against the room's colliders, the networked trigger and the ragdoll together
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Combat)]
    public class ThrowScenarios : ScenarioFixture
    {
        private const string Wrench = "772da386eb7b01745913050fee544c32";
        private const string OxygenTank = "5479411218b869144b7d09d6db6dc58e";
        private const string Minibomb = "f811d1b8a792159e396e4b258540cd7e";

        /// <summary>The room's open floor: the body stands west of the epicenter other scenarios use and throws east.</summary>
        private static readonly Vector3 Stand = new(-2f, 0f, -1f);

        [UnityTest]
        public IEnumerator Wrench_LeavesAtTheReleaseFrame_AndLandsOnTheAimPoint()
        {
            Item wrench = GiveActiveHand(Wrench, out Hand hand);
            Vector3 target = Floor(Stand + new Vector3(3f, 0f, 0f));
            yield return Hold(0.3f);

            Assert.IsTrue(Combat.TryThrowAt(target), "The wrench can be thrown");
            float thrownAt = Time.time;
            Animator animator = Body.GetComponent<Animator>();
            yield return WaitFor(() => animator.GetCurrentAnimatorStateInfo(1).IsName(ThrowAnimation.Variants[ThrowAnimation.Overhand].StateName),
                "the upper body plays the overhand throw", 1f);
            Assert.AreSame(wrench, hand.ItemInHand, "The wrench stays in hand during the wind-up");

            yield return WaitFor(() => hand.ItemInHand != wrench, "the wrench leaves the hand", 2f);
            float releasedAfter = Time.time - thrownAt;
            // This close it is thrown underhand (the Animator plays the overhand take), released sooner than the take's frame.
            float release = ThrowAnimation.ReleaseSeconds(ThrowAnimation.Underhand);
            Assert.That(releasedAfter, Is.InRange(release - 0.05f, release + 0.2f), "It leaves at the release");

            Vector3 firstContact = default;
            yield return WaitForFirstContact(wrench, point => firstContact = point);
            float miss = Planar(firstContact - target);
            Debug.Log($"[ThrowScenarios] wrench released after {releasedAfter:F2}s, first landed {miss:F2} m from the aim point");
            Assert.Less(miss, 0.6f, "The wrench comes down on the aim point");
            Assert.IsFalse(Combat.ThrowModeActive, "Throwing ends throw mode");
            wrench.Delete();
        }

        // Several bodies jointed together: all of them must be thrown, or the rest hold the item back.
        [UnityTest]
        public IEnumerator JointedItem_FliesToTheAimPoint(
            [Values(Items.HumanIntestineSmall, Items.HumanIntestineLarge, Items.HumanArmLeft)] string id)
        {
            Item item = GiveActiveHand(id, out Hand hand);
            Vector3 target = Floor(Stand + new Vector3(3f, 0f, 0f));
            yield return Hold(0.3f);

            Assert.IsTrue(Combat.TryThrowAt(target), "It can be thrown");
            yield return WaitFor(() => hand.ItemInHand != item, "it leaves the hand", 2f);
            yield return Hold(1.5f);
            float miss = Planar(item.transform.position - target);
            Debug.Log($"[ThrowScenarios] {item.name} lies {miss:F2} m from the aim point, {Planar(item.transform.position - Stand):F2} m out");
            // A gut slides on after it lands: up to 1.2 m past the aim point over 48 throws. With only its own body thrown it stops 2 m short.
            Assert.Less(miss, 1.6f, "It lies about where it was aimed");
            item.Delete();
        }

        [UnityTest]
        public IEnumerator OxygenTank_AimedPastItsRange_FallsShortAtTheHeavyRange()
        {
            Item tank = GiveActiveHand(OxygenTank, out Hand hand);
            float range = ThrowRules.MaxRange(ThrowRules.ThrownWeight(tank));
            Assert.AreEqual(ThrowRules.HeavyRange, range, 0.01f, "A 5 kg tank flies the heavy range");
            Vector3 feet = Body.transform.position;
            yield return Hold(0.3f);

            Assert.IsTrue(Combat.TryThrowAt(Floor(Stand + new Vector3(8f, 0f, 0f))), "The tank can be thrown");
            yield return WaitFor(() => hand.ItemInHand != tank, "the tank leaves the hand", 2f);
            Vector3 firstContact = default;
            yield return WaitForFirstContact(tank, point => firstContact = point);
            float carried = Planar(firstContact - feet);
            Debug.Log($"[ThrowScenarios] tank first landed {carried:F2} m out (range {range:F1} m)");
            Assert.That(carried, Is.InRange(range - 0.7f, range + 0.5f), "It comes down at its range, not at the cursor");
            tank.Delete();
        }

        [UnityTest]
        public IEnumerator Minibomb_ArmsAsItLeavesTheHand_WithTheGrenadeLob()
        {
            Item bomb = GiveActiveHand(Minibomb, out Hand hand);
            TimedCharge charge = bomb.GetComponent<TimedCharge>();
            yield return Hold(0.3f);

            // Far enough to be lobbed: close targets are thrown underhand, whatever the item.
            float far = ThrowAnimation.UnderhandRange + 1.5f;
            Assert.IsTrue(Combat.TryThrowAt(Floor(Stand + new Vector3(far, 0f, 0f))), "The minibomb can be thrown");
            Animator animator = Body.GetComponent<Animator>();
            yield return WaitFor(() => animator.GetCurrentAnimatorStateInfo(1).IsName(ThrowAnimation.Variants[ThrowAnimation.Grenade].StateName),
                "the upper body plays the grenade lob", 1f);
            Assert.IsFalse(charge.Armed, "Not armed during the wind-up");

            yield return WaitFor(() => hand.ItemInHand != bomb, "the minibomb leaves the hand", 2f);
            Assert.IsTrue(charge.Armed, "Armed at release");
            bomb.Delete();
        }

        [UnityTest]
        public IEnumerator KnockdownBeforeRelease_KeepsTheMinibombInHand_Unarmed()
        {
            Item bomb = GiveActiveHand(Minibomb, out Hand hand);
            TimedCharge charge = bomb.GetComponent<TimedCharge>();
            Ragdoll ragdoll = Body.GetComponent<Ragdoll>();
            yield return Hold(0.3f);

            Assert.IsTrue(Combat.TryThrowAt(Floor(Stand + new Vector3(3f, 0f, 0f))), "The minibomb can be thrown");
            yield return Hold(0.1f);
            ragdoll.ServerKnockdown(1f);
            yield return Hold(ThrowAnimation.Variants[ThrowAnimation.Grenade].ReleaseSeconds + 0.3f);

            Assert.AreSame(bomb, hand.ItemInHand, "An interrupted throw keeps the item");
            Assert.IsFalse(charge.Armed, "and the minibomb stays unarmed");
            Assert.IsFalse(Combat.HasPendingThrow, "The cancelled throw is cleared");
            yield return WaitFor(() => ragdoll.Presentation == BodyPresentationState.Locomotion, "the body gets up", 8f);
            bomb.Delete();
        }

        [UnityTest]
        public IEnumerator Toolbox_HitsSomeone_WhoFlinchesAndGivesWay_HurtALittle_AndDropsAtTheirFeet()
        {
            Entity person = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(
                new Vector3(Stand.x + 2.5f, Body.transform.position.y, Stand.z), Quaternion.Euler(0f, 270f, 0f));
            TakeOffArmor(person);
            Item toolbox = GiveActiveHand(Items.ToolboxBlue, out Hand hand);
            HumanoidBodyStateMachine state = person.GetComponent<HumanoidBodyStateMachine>();
            HumanHealthController health = person.GetComponent<HumanHealthController>();
            yield return Hold(0.5f);
            Vector3 stood = person.transform.position;
            float brute = ThrownHitRules.Brute(ThrowRules.ThrownWeight(toolbox));
            Assert.AreEqual(0f, health.Snapshot.WorstZoneBrute, "They start unhurt");
            byte oneShots = state.OneShotsApplied;

            Assert.IsTrue(Combat.TryThrowAt(stood + (Vector3.up * 1.2f)), "The toolbox can be thrown");
            yield return WaitFor(() => hand.ItemInHand != toolbox, "the toolbox leaves the hand", 2f);
            yield return WaitFor(() => state.OneShotsApplied != oneShots, "they flinch", 1f);
            yield return Hold(1.5f);

            float pushed = person.transform.position.x - stood.x;
            float lies = Planar(toolbox.transform.position - person.transform.position);
            Debug.Log($"[ThrowScenarios] toolbox pushed them {pushed:F2} m and lies {lies:F2} m from them");
            Assert.That(pushed, Is.InRange(0.05f, 0.4f), "They give way a little, along the throw");
            Assert.Less(toolbox.transform.position.x, person.transform.position.x, "It bounced off rather than flying through them");
            Assert.Less(lies, 1.5f, "and lies near their feet");
            Assert.Greater(brute, 0f, "A toolbox is heavy enough to hurt");
            Assert.AreEqual(brute, health.Snapshot.WorstZoneBrute, 0.01f, "It hurts them by its weight");
            Assert.AreEqual(BodyPresentationState.Locomotion, person.GetComponent<Ragdoll>().Presentation, "nor floor them");
            toolbox.Delete();
        }

        [UnityTest]
        public IEnumerator Toolbox_HitsThePlayer_WhoFlinches_HurtALittle()
        {
            TakeOffArmor(Body);
            yield return Hold(0.5f);
            HumanoidBodyStateMachine state = Body.GetComponent<HumanoidBodyStateMachine>();
            byte oneShots = state.OneShotsApplied;
            Item toolbox = ThrowAt(Body, Items.ToolboxBlue, Vector3.left);
            yield return WaitFor(() => state.OneShotsApplied != oneShots, "the player flinches", 1f);
            yield return Hold(1f);

            Assert.Greater(toolbox.transform.position.x, Body.transform.position.x, "It bounced off rather than flying through them");
            Assert.Greater(Body.GetComponent<HumanHealthController>().Snapshot.WorstZoneBrute, 0f, "and hurt them");
            Assert.AreEqual(BodyPresentationState.Locomotion, Body.GetComponent<Ragdoll>().Presentation, "but floored nobody");
            toolbox.Delete();
        }

        // Anything else that hits a wounded leg trips a runner (health.md §5), which the last hit here shows this one is.
        [UnityTest]
        public IEnumerator AThrownItemsHit_OnAWoundedLeg_DoesNotTripARunner()
        {
            EmptyHands(Body);
            TakeOffArmor(Body);
            Teleport(Body, new Vector3(Stand.x, Body.transform.position.y, Stand.z));
            Ragdoll ragdoll = Body.GetComponent<Ragdoll>();
            HumanHealthController health = Body.GetComponent<HumanHealthController>();
            HumanoidBodyStateMachine state = Body.GetComponent<HumanoidBodyStateMachine>();
            health.ApplyDamage(BodyZone.LeftLeg, HealthConstants.WoundThreshold, 0f);
            yield return Hold(0.5f);

            InputSettings.BackgroundBehavior background = InputSystem.settings.backgroundBehavior;
            InputSettings.EditorInputBehaviorInPlayMode editor = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>("ThrowScenarioKeyboard");
            try
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.Space));
                InputSystem.Update();
                keyboard.MakeCurrent();
                yield return WaitFor(() => HitReaction.IsSprinting(state.Snapshot.MovementSpeed), "they run", 2f);

                health.ServerNoteHitFrom(Body.transform.position + Vector3.right, thrown: true);
                health.ApplyDamage(BodyZone.LeftLeg, ThrownHitRules.MostBrute, 0f);
                Assert.IsFalse(ragdoll.IsKnockedDown, "A thrown item leaves them running");
                yield return null;
                Assert.IsTrue(HitReaction.IsSprinting(state.Snapshot.MovementSpeed), "They still run");
                health.ServerNoteHitFrom(Body.transform.position + Vector3.right);
                health.ApplyDamage(BodyZone.LeftLeg, 1f, 0f);
                Assert.IsTrue(ragdoll.IsKnockedDown, "Any other hit there trips them");
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                InputSystem.settings.backgroundBehavior = background;
                InputSystem.settings.editorInputBehaviorInPlayMode = editor;
            }
        }

        [UnityTest]
        public IEnumerator AFlashbang_JoltsThePersonItHits_Unhurt()
        {
            Entity person = Bystander();
            TakeOffArmor(person);
            HumanoidBodyStateMachine state = person.GetComponent<HumanoidBodyStateMachine>();
            yield return Hold(0.5f);
            byte oneShots = state.OneShotsApplied;
            Item flashbang = ThrowAt(person, Items.Flashbang, Vector3.right);
            yield return WaitFor(() => state.OneShotsApplied != oneShots, "it hits them", 1f);
            yield return Hold(0.3f);

            Assert.AreEqual(0f, person.GetComponent<HumanHealthController>().Snapshot.WorstZoneBrute, "A grenade does its own thing, later");
            flashbang.Delete();
        }

        // One tank pushes them further than a timed action lets them move, and a second adds to it.
        [UnityTest]
        public IEnumerator HeavyThrows_PushThePlayer_WhoGoesOnWithWhatTheyDo()
        {
            EmptyHands(Body);
            Teleport(Body, new Vector3(Stand.x, Body.transform.position.y, Stand.z));
            BodyRestraint restraint = Body.GetComponent<BodyRestraint>();
            Assert.IsTrue(restraint.ServerCuff());
            yield return Hold(0.5f);
            Assert.IsTrue(restraint.RequestStruggle());
            yield return WaitFor(() => restraint.IsStruggling, "they work at their cuffs");
            Vector3 stood = Body.transform.position;
            yield return Strike(Body, Vector3.left);
            yield return Strike(Body, Vector3.left);

            float pushed = stood.x - Body.transform.position.x;
            Debug.Log($"[ThrowScenarios] two tanks pushed the player {pushed:F2} m");
            Assert.Greater(pushed, 0.15f, "The tanks push them back");
            Assert.IsTrue(restraint.IsStruggling, "and they are still at it");

            Teleport(Body, Body.transform.position + (Vector3.left * 0.3f));
            yield return WaitFor(() => !restraint.IsStruggling, "being moved any other way ends it, as ever");
            restraint.ServerRelease();
        }

        [UnityTest]
        public IEnumerator HeavyThrows_AtSomeoneBeingCuffed_DontGetThemOutOfIt()
        {
            EmptyHands(Body);
            Teleport(Body, new Vector3(Stand.x, Body.transform.position.y, Stand.z));
            Body.transform.rotation = Quaternion.LookRotation(Vector3.back, Vector3.up);
            Entity person = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(
                Body.transform.position + (Vector3.back * 0.9f), Quaternion.identity);
            yield return Hold(0.5f);
            SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(Items.Handcuffs, Body.GetComponent<Hands>().SelectedHand.Container);
            yield return Hold(0.2f);
            Assert.IsNull(Body.GetComponent<InteractionController>().RunInteractionForTesting(person.gameObject, person.transform.position,
                nameof(CuffInteraction), IntentType.Help), "The cuffs start to go on");
            Vector3 stood = person.transform.position;
            yield return Strike(person, Vector3.left);
            yield return Strike(person, Vector3.left);

            Assert.Greater(stood.x - person.transform.position.x, 0.15f, "The tanks push them aside");
            yield return WaitFor(() => person.GetComponent<BodyRestraint>().IsCuffed, "the cuffs go on all the same", CuffInteraction.Seconds + 1f);
        }

        // Its links are bodies of their own, so turning back only the first let the rest fly on past.
        [UnityTest]
        public IEnumerator AGut_BouncesOffSomeoneWhole()
        {
            Entity person = Bystander();
            HumanoidBodyStateMachine state = person.GetComponent<HumanoidBodyStateMachine>();
            byte oneShots = state.OneShotsApplied;
            yield return Hold(0.5f);
            Item gut = ThrowAt(person, Items.HumanIntestineLarge, Vector3.right);
            ThrownItem flight = gut.GetComponent<ThrownItem>();
            yield return WaitFor(() => !flight.enabled, "its flight ends", 1f);
            Debug.Log($"[ThrowScenarios] the gut's flight ended {person.transform.position.x - gut.transform.position.x:F2} m short of them");
            yield return WaitFor(() => state.OneShotsApplied != oneShots, "it hits them", 1f);
            yield return Hold(1.5f);

            float furthest = gut.GetComponentsInChildren<Rigidbody>().Max(part => part.worldCenterOfMass.x) - person.transform.position.x;
            Debug.Log($"[ThrowScenarios] the gut's furthest link lies {furthest:F2} m past them");
            Assert.Less(furthest, 0.3f, "No link of it lies past them");
            gut.Delete();
        }

        [UnityTest]
        public IEnumerator AGlass_BreaksOnThePersonItHits()
        {
            Entity person = Bystander();
            yield return Hold(0.5f);
            Item glass = ThrowAt(person, Items.DrinkingGlass, Vector3.right);
            float height = 0f;
            for (float waited = 0f; waited < 2f && glass != null; waited += Time.deltaTime)
            {
                height = glass.transform.position.y - person.transform.position.y;
                yield return null;
            }

            Assert.IsTrue(glass == null, "The glass breaks");
            Assert.Greater(height, 0.7f, "on them, not on the floor at their feet");
        }

        [UnityTest]
        public IEnumerator PricklyProduce_InjectsThePersonItHits()
        {
            Entity person = Bystander();
            IInjectable blood = person.GetComponent<IInjectable>();
            yield return Hold(0.5f);
            Produce fruit = ThrowProduce(person, PlantTrait.HypodermicPrickles);
            float held = fruit.Contents.CurrentVolumeMl;
            float room = blood.BloodRoomMl;
            Assert.Greater(held, 10f, "It holds more than one prick");
            yield return WaitFor(() => fruit.Contents.CurrentVolumeMl < held - 1f, "it pricks them", 1f);

            Assert.AreEqual(10f, held - fruit.Contents.CurrentVolumeMl, 0.1f, "one prick's worth leaves it");
            Assert.AreEqual(10f, room - blood.BloodRoomMl, 1f, "and is in their blood");
            yield return Hold(1f);
            Assert.AreEqual(10f, held - fruit.Contents.CurrentVolumeMl, 0.1f, "The floor is no second hit");
            fruit.GetComponent<Item>().Delete();
        }

        [UnityTest]
        public IEnumerator LiquidProduce_BurstsOnThePersonItHits()
        {
            Entity person = Bystander();
            yield return Hold(0.5f);
            Produce fruit = ThrowProduce(person, PlantTrait.LiquidContents);
            float height = 0f;
            for (float waited = 0f; waited < 2f && fruit != null; waited += Time.deltaTime)
            {
                height = fruit.transform.position.y - person.transform.position.y;
                yield return null;
            }

            Assert.IsTrue(fruit == null, "It bursts");
            Assert.Greater(height, 0.7f, "on them, not on the floor at their feet");
        }

        // A station wall's thin face lies inside its own tile, which has no floor to pour on; testroom's own walls fill theirs.
        [UnityTest]
        public IEnumerator LiquidProduce_ThrownAtAWall_LeavesItsPuddleAtTheFoot()
        {
            ChangesRoom = true;
            Teleport(Body, new Vector3(2f, Body.transform.position.y, 1f));
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            for (int x = -1; x <= 1; x++)
            {
                Assert.IsTrue(tiles.CurrentMap.PlaceTileObject((TileObjectSo)tiles.GetAsset("DualGridSteelWall"), new Vector3(x, 0f, -2f),
                    Direction.North, true, true, false, out _), "a wall goes up across the room");
            }

            yield return Hold(0.5f);
            Item thrown = SubSystems.Get<ItemSubSystem>().SpawnItem(Items.Banana, new Vector3(0f, 1.3f, -0.2f), Quaternion.identity);
            Produce fruit = Breed(thrown.GetComponent<Produce>(), PlantTrait.LiquidContents);
            float litres = fruit.Contents.LooseVolumeMl * 0.001f;
            Assert.Greater(litres, 0.001f, "It holds something that pours");
            yield return null;
            // Another test's spill may still lie there.
            float before = LitresBeforeTheWall();
            Assert.IsTrue(thrown.ServerLaunch(new Vector3(0f, 1.5f, -7f), Vector3.zero, continuous: true));
            ThrownItem.ServerBegin(thrown, null, null);

            yield return WaitFor(() => fruit == null, "it bursts on the wall", 2f);
            yield return Hold(0.5f);
            Assert.Greater(LitresBeforeTheWall() - before, litres * 0.5f, "and its liquid lies at the foot of the wall, on this side");
        }

        private static float LitresBeforeTheWall() => Enumerable.Range(-1, 3)
            .Sum(x => SubSystems.Get<FloorLiquidSubSystem>().ServerLitresAt(new Vector3(x, 0f, -1f)));

        [UnityTest]
        public IEnumerator ThrowMode_ReadiesTheThrow_UntilAThrow()
        {
            Item wrench = GiveActiveHand(Wrench, out _);
            // The aim is read under the cursor, and a batch run may have no mouse.
            Mouse added = Mouse.current == null ? InputSystem.AddDevice<Mouse>() : null;
            Combat.SetThrowMode(true);
            yield return Hold(0.3f);

            Assert.IsTrue(Combat.ThrowModeActive, "R's toggle holds throw mode on");
            Assert.IsTrue(Combat.TryGetThrowReady(out _, out _, out _), "The body readies a throw toward the cursor");

            Assert.IsTrue(Combat.TryThrowAt(Floor(Stand + new Vector3(2f, 0f, 0f))), "The wrench can be thrown");
            Assert.IsFalse(Combat.ThrowModeActive, "Throwing ends throw mode");
            Assert.IsFalse(Combat.TryGetThrowReady(out _, out _, out _), "and the ready");
            yield return Hold(1f);
            wrench.Delete();
            if (added != null)
            {
                InputSystem.RemoveDevice(added);
            }
        }

        [UnityTest]
        public IEnumerator ThrowMode_WithAnEmptyHand_CatchesWhatComesFromAhead_AndEnds()
        {
            EmptyHands(Body);
            Teleport(Body, new Vector3(Stand.x, Body.transform.position.y, Stand.z));
            Body.transform.rotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
            Hand hand = Body.GetComponent<Hands>().SelectedHand;
            HumanoidBodyStateMachine state = Body.GetComponent<HumanoidBodyStateMachine>();
            Combat.SetThrowMode(true);
            yield return Hold(0.5f);
            byte oneShots = state.OneShotsApplied;
            Item glass = ThrowAt(Body, Items.DrinkingGlass, Vector3.left);
            yield return WaitFor(() => hand.ItemInHand == glass, "the glass is caught in the active hand", 1f);

            Assert.IsFalse(Combat.ThrowModeActive, "Catching ends throw mode");
            yield return Hold(0.5f);
            Assert.AreSame(glass, hand.ItemInHand, "It stays in the hand, whole");
            Assert.AreEqual(oneShots, state.OneShotsApplied, "and jolts nobody");
            glass.Delete();
        }

        [UnityTest]
        public IEnumerator ACaughtStack_JoinsTheOneInTheOtherHand_AndTheLineNamesThat()
        {
            EmptyHands(Body);
            Teleport(Body, new Vector3(Stand.x, Body.transform.position.y, Stand.z));
            Body.transform.rotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
            Hands hands = Body.GetComponent<Hands>();
            Hand other = hands.PlayerHands.First(hand => hand != hands.SelectedHand);
            Item held = SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(Items.SteelSheet, other.Container);
            held.SetStackCount(5);
            Combat.SetThrowMode(true);
            yield return Hold(0.5f);

            NetworkObject named = null;
            int lines = 0;
            void Heard(InteractionNarration narration)
            {
                if (narration.Key == ActionMessageKeys.CaughtItem)
                {
                    (named, lines) = (narration.Item, lines + 1);
                }
            }

            InteractionNarration.ServerNarrated += Heard;
            try
            {
                Item thrown = ThrowAt(Body, Items.SteelSheet, Vector3.left);
                thrown.SetStackCount(3);
                yield return WaitFor(() => lines > 0, "the sheets are caught", 1f);
                yield return Hold(0.3f);
            }
            finally
            {
                InteractionNarration.ServerNarrated -= Heard;
            }

            Assert.AreEqual(8, held.StackCount, "they join the stack in the other hand");
            Assert.IsTrue(hands.SelectedHand.IsEmpty(), "and fill no second one");
            Assert.AreEqual(1, lines);
            Assert.AreSame(held.NetworkObject, named, "what is said to be caught is still there to be named");
            Assert.IsFalse(Combat.ThrowModeActive, "Catching ends throw mode");
            held.Delete();
        }

        [UnityTest]
        public IEnumerator NobodyCatches_BehindTheirBack_NorOutOfThrowMode()
        {
            EmptyHands(Body);
            // Clear of the wall behind, for the throw that comes from there.
            Teleport(Body, new Vector3(Stand.x + 2f, Body.transform.position.y, Stand.z));
            Body.transform.rotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
            Hand hand = Body.GetComponent<Hands>().SelectedHand;
            yield return Hold(0.5f);
            yield return Strike(Body, Vector3.left);
            Assert.IsTrue(hand.IsEmpty(), "Without throw mode the tank hits");

            Combat.SetThrowMode(true);
            yield return Hold(0.3f);
            yield return Strike(Body, Vector3.right);
            Assert.IsTrue(hand.IsEmpty(), "From behind it hits too");
            Combat.SetThrowMode(false);
        }

        private CombatInteractionNetwork Combat => Body.GetComponent<CombatInteractionNetwork>();

        /// <summary>Someone who just stands there, in the room's open floor east of <see cref="Stand"/>.</summary>
        private Entity Bystander() => SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(
            new Vector3(Stand.x + 2.5f, Body.transform.position.y, Stand.z), Quaternion.Euler(0f, 270f, 0f));

        /// <summary>So that a hit does its full damage: the dummy wears a security jumpsuit, and the host's job is drawn.</summary>
        private static void TakeOffArmor(Component person)
        {
            foreach (Item worn in person.GetComponent<HumanInventory>().Containers.SelectMany(container => container.Items)
                .Where(item => item.GetComponent<ArmorItemExtension>() != null).ToList())
            {
                worn.Delete();
            }
        }

        /// <summary>An item flying at a person's chest along <paramref name="way"/>, thrown by nobody.</summary>
        private static Item ThrowAt(Component person, string asset, Vector3 way)
        {
            Vector3 chest = person.transform.position + (Vector3.up * 1.25f);
            Vector3 from = chest - (way * 2f) + (Vector3.up * 0.25f);
            Item item = SubSystems.Get<ItemSubSystem>().SpawnItemAtRest(asset, from, ItemPlacement.YawOf(way));
            Assert.IsTrue(item.ServerLaunch(ThrowRules.LaunchVelocity(from, chest, Physics.gravity, 0.35f), Vector3.zero, continuous: true));
            ThrownItem.ServerBegin(item, null, null);
            return item;
        }

        /// <summary>A banana full of its reagents, with <paramref name="gene"/>, flying at a person.</summary>
        private static Produce ThrowProduce(Component person, PlantTrait gene)
        {
            return Breed(ThrowAt(person, Items.Banana, Vector3.right).GetComponent<Produce>(), gene);
        }

        /// <summary>Fills <paramref name="fruit"/> with all its reagents, and gives it <paramref name="gene"/>.</summary>
        private static Produce Breed(Produce fruit, PlantTrait gene)
        {
            SeedGenome genome = fruit.Genome;
            genome.Potency = 100;
            genome.Traits |= gene;
            fruit.ServerSet(genome);
            return fruit;
        }

        /// <summary>A heavy tank hits <paramref name="person"/>, and its push runs out.</summary>
        private IEnumerator Strike(Component person, Vector3 way)
        {
            HumanoidBodyStateMachine state = person.GetComponent<HumanoidBodyStateMachine>();
            byte oneShots = state.OneShotsApplied;
            Item tank = ThrowAt(person, OxygenTank, way);
            yield return WaitFor(() => state.OneShotsApplied != oneShots, "the tank hits them", 1f);
            yield return Hold(0.7f);
            tank.Delete();
        }

        private Item GiveActiveHand(string asset, out Hand hand)
        {
            EmptyHands(Body);
            Teleport(Body, new Vector3(Stand.x, Body.transform.position.y, Stand.z));
            Hands hands = Body.GetComponent<Hands>();
            hand = hands.SelectedHand;
            Item item = SubSystems.Get<ItemSubSystem>().SpawnItem(asset, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(hand.Container.AddItem(item), "The item goes in the active hand");
            return item;
        }

        private static Vector3 Floor(Vector3 point)
        {
            Assert.IsTrue(Physics.Raycast(point + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 4f,
                LayerMask.GetMask("Default"), QueryTriggerInteraction.Ignore), $"The room has floor at {point}");
            return hit.point;
        }

        /// <summary>Waits until the flying item first stops falling (its first touch-down), and reports where.</summary>
        private static IEnumerator WaitForFirstContact(Item item, System.Action<Vector3> landed)
        {
            Rigidbody body = item.GetComponent<Rigidbody>();
            float start = Time.time;
            while (body.linearVelocity.y > -0.5f)
            {
                Assert.Less(Time.time - start, 2f, "The item starts to fall within 2 s");
                yield return new WaitForFixedUpdate();
            }

            while (body.linearVelocity.y < -0.5f)
            {
                Assert.Less(Time.time - start, 3f, "The item lands within 3 s");
                yield return new WaitForFixedUpdate();
            }

            // Falling has just ended: the item bounced or came to rest.
            landed(item.transform.position);
        }

        private static float Planar(Vector3 delta) => new Vector2(delta.x, delta.z).magnitude;
    }
}
