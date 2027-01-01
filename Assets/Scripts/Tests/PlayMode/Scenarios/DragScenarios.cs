using System.Collections;
using System.Linq;
using System.Reflection;
using FishNet.Object.Synchronizing;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Atmospherics.Canisters;
using SS3D.Systems.Assembly;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Electricity;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Grabbing;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Shoving;
using SS3D.Systems.Furniture;
using SS3D.Systems.Health;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Restraints;
using SS3D.Systems.Stamina;
using SS3D.Systems.Tile;
using SS3D.Interactions;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: dragging on a rope (Documents/archive/plans/drag-and-zero-g.plan.md, M15): a standing body nobody drives (SSD) trails
    // on its controller and walks out of it when its player moves, a Downed body trails and holds still with the hand
    // reserved and can't break free, a corpse slides whole and a skeleton too, a locker trails and slides round a wall in its way without snagging, a loose item trails and goes back to physics when let go, and a dragged corpse holds an
    // airlock open; a hold keeps someone before the holder until it is shoved loose or struggled out of, a choke stops their breath, and a throw floors them and whoever they hit (main-hud.md §7) · Not cheaper because: the interaction's server path, the movers on the body's physics authority, the
    // furniture sweep against tile colliders and the airlock's doorway check only meet on spawned, networked objects
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Drag)]
    public class DragScenarios : ScenarioFixture
    {
        private static readonly BodyZone[] CenterMass = { BodyZone.Chest, BodyZone.Groin };
        private const string WrenchAsset = "772da386eb7b01745913050fee544c32";

        private static readonly Vector3 TableStand = new(0f, 0f, -1f);

        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        [UnityTest]
        public IEnumerator DownedBody_TrailsOnTheRope_HoldsStill_AndLetsGo()
        {
            Entity dummy = SpawnDummy(new Vector3(0f, Body.transform.position.y, -2f));
            yield return Undress(dummy);
            BodyDraggable drag = dummy.GetComponent<BodyDraggable>();
            Assert.IsNotNull(drag, "Human.prefab carries BodyDraggable");
            Ragdoll ragdoll = dummy.GetComponent<Ragdoll>();
            HumanoidLivingController controller = Body.GetComponent<HumanoidLivingController>();
            Hand hand = Body.GetComponent<Hands>().SelectedHand;

            HumanHealthController health = dummy.GetComponent<HumanHealthController>();
            for (int i = 0; i < 7; i++)
            {
                RangedHitEffects.ServerApplyLivingHit(RangedWeaponProfile.M4, health, CenterMass[i % 2]);
            }

            yield return WaitFor(() => ragdoll.IsDowned && !ragdoll.IsFallingDowned, "the dummy lies Downed", 12f);
            StandBeside(drag, 1f);
            yield return Hold(0.2f);

            Assert.IsNull(Run(dummy.gameObject, "DragInteraction"), "An empty hand drags a Downed body");
            yield return WaitFor(() => drag.Dragged, "the drag starts");
            Assert.IsTrue(controller.IsDragging, "The dragger is dragging");
            Assert.IsFalse(controller.IsRunning, "No sprint while dragging");
            yield return WaitFor(() => dummy.GetComponent<HumanoidBodyStateMachine>().Snapshot.IsBeingDragged, "the body knows it's dragged");
            Item wrench = SubSystems.Get<ItemSubSystem>().SpawnItem(WrenchAsset, Body.transform.position, Quaternion.identity);
            Assert.IsFalse(hand.Container.CanContainItem(wrench), "The dragging hand stays empty");
            drag.ServerRequestBreakFree();
            yield return Hold(0.2f);
            Assert.IsTrue(drag.Dragged, "A Downed body can't walk out of the drag");

            Vector3 start = drag.BodyPosition;
            yield return WalkTo(Body.transform.position + Away(drag) * 1.6f);
            yield return Hold(1f);
            Assert.That(Planar(drag.BodyPosition - start), Is.GreaterThan(0.8f), "The body follows on the rope");
            Assert.That(Planar(drag.BodyPosition - Body.transform.position), Is.LessThan(1.4f), "It trails about a metre behind");
            Assert.IsTrue(ragdoll.IsDowned && !ragdoll.IsKnockedDown, "It is still Downed, dragged on its controller, not ragdolled");

            controller.CmdReleaseDrag();
            yield return WaitFor(() => !drag.Dragged, "Drop on the dragging hand lets go");
            Assert.IsFalse(controller.IsDragging);
            Assert.IsTrue(hand.Container.CanContainItem(wrench), "The hand is free again");
            yield return WaitFor(() => !dummy.GetComponent<HumanoidBodyStateMachine>().Snapshot.IsBeingDragged, "the body is let go");
            wrench.Delete();
        }

        [UnityTest]
        public IEnumerator ASkeleton_LacksTheArmItsPersonHadLost_AndIsDraggedLikeACorpse()
        {
            Entity dummy = SpawnDummy(new Vector3(0f, Body.transform.position.y, -2f));
            yield return Hold(0.5f);
            Assert.IsTrue(dummy.GetComponent<HumanHealthController>().TrySeverZone(BodyZone.LeftArm, force: true));
            yield return null;
            Assert.IsTrue(dummy.TryServerDust(out string refusal), refusal);
            HumanSkeleton skeleton = Object.FindObjectsByType<HumanSkeleton>(FindObjectsSortMode.None).Single();
            HumanoidRigReferences bones = skeleton.GetComponent<HumanoidRigReferences>();
            Assert.Less(bones.UpperArmLeft.lossyScale.magnitude, 0.05f, "The arm they had lost is not there");
            Assert.Greater(bones.UpperArmRight.lossyScale.magnitude, 1f, "The other is");
            foreach (Collider part in bones.UpperArmLeft.GetComponentsInChildren<Collider>(true))
            {
                Assert.IsFalse(part.enabled, $"{part.name} is not felt either");
            }

            BodyDraggable drag = skeleton.GetComponent<BodyDraggable>();
            yield return WaitFor(() => !skeleton.IsStanding, "it drops", 3f);
            yield return Hold(1.5f);
            StandBeside(drag, 1f);
            yield return Hold(0.2f);
            Assert.IsNull(Run(skeleton.gameObject, "DragInteraction"), "An empty hand drags it");
            yield return WaitFor(() => drag.Dragged, "the drag starts");
            Vector3 start = drag.BodyPosition;
            yield return WalkTo(Body.transform.position + Away(drag) * 1.6f);
            yield return Hold(1f);
            Assert.That(Planar(drag.BodyPosition - start), Is.GreaterThan(0.8f), "It follows on the rope");
            Body.GetComponent<HumanoidLivingController>().CmdReleaseDrag();
            yield return WaitFor(() => !drag.Dragged, "and is let go");
        }

        [UnityTest]
        public IEnumerator StandingBody_TrailsOnTheRope_AndBreaksFreeByMoving()
        {
            // The dummy has no owner, like an SSD body (networking.md §2): nobody moves it, so it stays dragged.
            Entity dummy = SpawnDummy(new Vector3(0f, Body.transform.position.y, -2f));
            yield return Hold(0.5f);
            BodyDraggable drag = dummy.GetComponent<BodyDraggable>();
            Ragdoll ragdoll = dummy.GetComponent<Ragdoll>();
            Assert.AreEqual(BodyPresentationState.Locomotion, ragdoll.Presentation, "The dummy stands");

            StandBeside(drag, 1f);
            yield return Hold(0.2f);
            Assert.IsNull(Run(dummy.gameObject, "DragInteraction"), "Anyone can be dragged, standing included");
            yield return WaitFor(() => drag.Dragged, "the drag starts");

            Vector3 start = drag.BodyPosition;
            yield return WalkTo(Body.transform.position + Away(drag) * 1.6f);
            yield return Hold(1f);
            Assert.That(Planar(drag.BodyPosition - start), Is.GreaterThan(0.8f), "The standing body follows on the rope");
            Assert.That(Planar(drag.BodyPosition - Body.transform.position), Is.LessThan(1.4f), "It trails about a metre behind");
            Assert.AreEqual(BodyPresentationState.Locomotion, ragdoll.Presentation, "It stays on its feet");
            Assert.IsTrue(drag.Dragged, "A body nobody drives stays dragged");

            // What the owner's move input sends (CmdBreakFree); the dummy has no owner to send it.
            drag.ServerRequestBreakFree();
            yield return WaitFor(() => !drag.Dragged, "a standing body that moves breaks free");
            Assert.IsFalse(Body.GetComponent<HumanoidLivingController>().IsDragging, "The dragger's hand is free");
        }

        [UnityTest]
        public IEnumerator AHold_KeepsSomeoneInFront_TheirHandsUseless_UntilAShoveLoosensIt()
        {
            Entity dummy = SpawnDummy(new Vector3(0f, Body.transform.position.y, -2f));
            yield return Hold(0.5f);
            BodyDraggable drag = dummy.GetComponent<BodyDraggable>();
            Hand theirs = dummy.GetComponent<Hands>().SelectedHand;
            StandBeside(drag, 1f);
            yield return Hold(0.2f);
            Assert.IsNotNull(Run(dummy.gameObject, nameof(TightenGrabInteraction)), "Nobody is held before they are dragged");
            Assert.IsNull(Run(dummy.gameObject, "DragInteraction"));
            yield return WaitFor(() => drag.Dragged, "the drag starts");
            Assert.IsTrue(theirs.CanUseHand, "Someone dragged still has their hands");

            Assert.IsNull(Run(dummy.gameObject, nameof(TightenGrabInteraction)), "In help, a second click holds");
            Assert.AreEqual(GrabStage.Drag, drag.Grab.Stage, "It takes a moment");
            yield return WaitFor(() => drag.Grab.Stage == GrabStage.Hold, "the hold");
            Assert.IsFalse(theirs.CanUseHand, "Held hands do nothing");
            Assert.IsNotNull(Run(dummy.gameObject, nameof(TightenGrabInteraction)), "In help there is nothing tighter");
            Assert.AreEqual(GrabRules.HoldPace, BodyGrab.PaceOf(Body.NetworkObject), "The holder walks slower");

            yield return Hold(1f);
            AssertInFront(drag, "They stand before the holder");
            yield return WalkTo(new Vector3(0f, 0f, 0f));
            Body.transform.rotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
            yield return Hold(1f);
            AssertInFront(drag, "and are swung round as the holder turns");
            drag.ServerRequestBreakFree();
            yield return Hold(0.3f);
            Assert.IsTrue(drag.Dragged, "Nobody walks out of a hold");

            new BodyShove(Body.GetComponent<BodyDraggable>()).ServerShove(dummy.transform, Vector3.back);
            yield return Hold(0.1f);
            Assert.IsTrue(drag.Dragged, "A shove on the holder leaves the drag");
            Assert.AreEqual(GrabStage.Drag, drag.Grab.Stage, "and no more");
            Assert.IsTrue(theirs.CanUseHand);
            drag.ServerRequestBreakFree();
            yield return WaitFor(() => !drag.Dragged, "they walk out of it");
        }

        [UnityTest]
        public IEnumerator AChoke_TakesHarmAndThreeSeconds_StopsTheirBreath_AndEasesInHelp()
        {
            Entity dummy = SpawnDummy(Body.transform.position + (Body.transform.forward * 0.9f));
            yield return Hold(0.5f);
            BodyDraggable drag = dummy.GetComponent<BodyDraggable>();
            HumanHealthController health = dummy.GetComponent<HumanHealthController>();
            InteractionController intent = Body.GetComponent<InteractionController>();
            yield return TakeHoldOf(drag, GrabStage.Hold);
            Assert.IsNull(Run(dummy.gameObject, nameof(TightenGrabInteraction), IntentType.Harm), "In harm, a third click chokes");
            yield return Hold(GrabRules.ChokeSeconds - 0.7f);
            Assert.AreEqual(GrabStage.Hold, drag.Grab.Stage, "It gives them three seconds");
            yield return WaitFor(() => drag.Grab.Stage == GrabStage.Choke, "the choke", 2f);
            Assert.AreEqual(GrabRules.ChokePace, BodyGrab.PaceOf(Body.NetworkObject));
            Assert.IsNotNull(Run(dummy.gameObject, nameof(TightenGrabInteraction), IntentType.Harm), "There is nothing tighter");
            float before = health.Snapshot.Pools.OxyDebt;
            yield return WaitFor(() => health.Snapshot.Pools.OxyDebt > before + (3.5f * HealthConstants.BaseOxygenDemand), "they run out of breath", 4f);

            intent.RequestToggleIntent();
            yield return WaitFor(() => drag.Grab.Stage == GrabStage.Hold, "going back to help eases it");
            yield return Hold(0.3f);
            float eased = health.Snapshot.Pools.OxyDebt;
            yield return WaitFor(() => health.Snapshot.Pools.OxyDebt < eased, "they breathe again", 4f);
            Assert.IsTrue(drag.Dragged, "and are held on");
            drag.ServerSetDrag(false, null);
        }

        [UnityTest]
        public IEnumerator SomeoneChoked_KeepsStrugglingAsTheGripCloses_ButHasLongerToGo_UntilItEases()
        {
            Entity dummy = SpawnDummy(Body.transform.position + (Vector3.back * 0.9f));
            yield return Hold(0.5f);
            BodyDraggable drag = Body.GetComponent<BodyDraggable>();
            drag.ServerSetDrag(true, dummy.transform);
            yield return WaitFor(() => drag.Dragged, "the dummy drags the player");
            drag.Grab.ServerTighten(GrabStage.Hold);
            yield return Hold(0.3f);
            Assert.IsTrue(Body.GetComponent<BodyRestraint>().RequestResist());
            yield return WaitFor(() => drag.Grab.IsStruggling, "the struggle");
            float began = Time.time;
            yield return Hold(1f);
            SetIntent(dummy, IntentType.Harm);
            drag.Grab.ServerTighten(GrabStage.Choke);
            Assert.IsTrue(drag.Grab.IsStruggling, "They keep at it");
            yield return Hold(began + GrabRules.ResistHoldSeconds + 1f - Time.time);
            Assert.AreEqual(GrabStage.Choke, drag.Grab.Stage, "Past the hold's time they are still held");
            Assert.IsTrue(drag.Grab.IsStruggling, "and still at it");

            SetIntent(dummy, IntentType.Help);
            yield return WaitFor(() => !drag.Dragged, "eased to a hold, the time they have put in is enough", 1f);
        }

        [UnityTest]
        public IEnumerator SomeoneThrown_LandsWhereAimed_AndFloorsWhoeverTheyHit()
        {
            BodyDraggable own = Body.GetComponent<BodyDraggable>();
            Vector3 stand = new(-1.7f, Body.transform.position.y, -1f);
            Teleport(Body, stand);
            Body.transform.rotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
            Entity dummy = SpawnDummy(stand + (Vector3.right * 0.9f));
            yield return Hold(1f);
            BodyDraggable drag = dummy.GetComponent<BodyDraggable>();
            Ragdoll ragdoll = dummy.GetComponent<Ragdoll>();
            Vector3 aim = stand + (Vector3.right * 1.5f);
            yield return TakeHoldOf(drag, GrabStage.Hold);
            yield return Hold(0.5f);
            Assert.IsFalse(BodyThrow.OwnerThrow(own, aim), "Nobody is thrown in help");
            Body.GetComponent<InteractionController>().RequestToggleIntent();
            yield return Hold(0.2f);
            foreach (float aimed in new[] { 1f, 2f, 3f })
            {
                Assert.IsTrue(BodyThrow.OwnerThrow(own, stand + (Vector3.right * aimed)));
                yield return WaitFor(() => !drag.Dragged, "they leave the holder's arms", 1f);
                Assert.IsTrue(ragdoll.IsKnockedDown, "Knocked down");
                yield return Hold(1.3f);
                Vector3 landed = drag.BodyPosition - stand;
                float carried = landed.x;
                Debug.Log($"[DragScenarios] thrown {carried:F2} m, {landed.z:F2} m to the side, aimed {aimed:F2} m");
                Assert.That(carried, Is.EqualTo(aimed).Within(0.6f), "About where it was aimed");
                Assert.That(landed.z, Is.EqualTo(0f).Within(0.4f), "and not beside it");
                yield return WaitFor(() => ragdoll.Presentation == BodyPresentationState.Locomotion, "they get up again", 5f);
                yield return Hold(0.5f);
                Teleport(dummy, stand + (Vector3.right * 0.9f));
                yield return Hold(0.3f);
                yield return TakeHoldOf(drag, GrabStage.Hold);
                yield return Hold(0.5f);
            }

            // Someone in the way.
            Entity other = SpawnDummy(stand + (Vector3.right * 2f));
            yield return Hold(1f);
            aim = stand + (Vector3.right * 2.5f);
            Assert.IsTrue(BodyThrow.OwnerThrow(own, aim));
            yield return WaitFor(() => other.GetComponent<Ragdoll>().IsKnockedDown, "both go down", 2f);
        }

        [UnityTest]
        public IEnumerator SomeoneThrownAtAWall_IsHurtByIt()
        {
            Vector3 stand = new(0.8f, Body.transform.position.y, -1f);
            Teleport(Body, stand);
            Body.transform.rotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
            Entity dummy = SpawnDummy(stand + (Vector3.right * 0.8f));
            yield return Undress(dummy);
            BodyDraggable drag = dummy.GetComponent<BodyDraggable>();
            HumanHealthController health = dummy.GetComponent<HumanHealthController>();
            yield return TakeHoldOf(drag, GrabStage.Hold);
            Body.GetComponent<InteractionController>().RequestToggleIntent();
            yield return Hold(0.5f);
            Assert.AreEqual(0f, health.Snapshot.WorstZoneBrute);
            Assert.IsTrue(BodyThrow.OwnerThrow(Body.GetComponent<BodyDraggable>(), stand + (Vector3.right * 1.9f)));
            yield return WaitFor(() => health.Snapshot.WorstZoneBrute > 0f, "the wall hurts", 2f);
            yield return Hold(1f);
            Assert.AreEqual(GrabRules.WallBrute, health.Snapshot.WorstZoneBrute, 0.01f, "once");
            Assert.Less(drag.BodyPosition.x, 2.6f, "and stops them");
        }

        [UnityTest]
        public IEnumerator SomeoneThrownAtGlass_IsHurtByIt_AndWhoeverStandsBehindItIsNot()
        {
            ChangesRoom = true;
            // The thin pane, on the tile's edge: a window keeps people half a tile off its glass.
            Assert.IsTrue(Tiles.Construction.TryPlaceTile((TileObjectSo)Tiles.GetAsset(GlassPaneRules.AssetName), new Vector3(1f, 0f, -1f),
                Direction.East, replaceExisting: false).Success, "the pane is placed");
            float glass = 1f + GlassPaneRules.EdgeOffset;

            // Right at the glass: from further off the flight meets it before the bystander is within reach.
            Vector3 stand = new(glass - 0.65f, Body.transform.position.y, -1f);
            Teleport(Body, stand);
            Body.transform.rotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
            Entity dummy = SpawnDummy(stand + (Vector3.back * 0.8f));
            Ragdoll bystander = SpawnDummy(new Vector3(glass + 0.35f, stand.y, -1f)).GetComponent<Ragdoll>();
            yield return Undress(dummy);
            HumanHealthController health = dummy.GetComponent<HumanHealthController>();
            yield return TakeHoldOf(dummy.GetComponent<BodyDraggable>(), GrabStage.Hold);
            Body.GetComponent<InteractionController>().RequestToggleIntent();
            yield return Hold(0.5f);
            Assert.IsTrue(BodyThrow.OwnerThrow(Body.GetComponent<BodyDraggable>(), stand + (Vector3.right * 3f)));
            float until = Time.time + 2f;
            while (Time.time < until)
            {
                Assert.IsFalse(bystander.IsKnockedDown, "Nobody is knocked down through glass");
                yield return null;
            }

            Assert.AreEqual(GrabRules.WallBrute, health.Snapshot.WorstZoneBrute, 0.01f, "The glass hurts");
        }

        [UnityTest]
        public IEnumerator SomeoneThrownAgainAtOnce_StillPassesTheThrower()
        {
            BodyDraggable own = Body.GetComponent<BodyDraggable>();
            Vector3 stand = new(1.7f, Body.transform.position.y, -1f);
            Teleport(Body, stand);
            Body.transform.rotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
            Entity dummy = SpawnDummy(stand + (Vector3.left * 0.8f));
            yield return Hold(1f);
            BodyDraggable drag = dummy.GetComponent<BodyDraggable>();
            yield return TakeHoldOf(drag, GrabStage.Hold);
            Body.GetComponent<InteractionController>().RequestToggleIntent();
            yield return Hold(0.5f);
            // The wall beside them stops the first throw in the thrower's reach, so its flight is not over yet.
            Assert.IsTrue(BodyThrow.OwnerThrow(own, stand + (Vector3.right * 1.5f)));
            yield return WaitFor(() => !drag.Dragged, "the first throw", 1f);
            float first = Time.time;
            yield return Hold(0.2f);
            Assert.IsTrue(PassesThrough(dummy), "The first passes the thrower");
            yield return TakeHoldOf(drag, GrabStage.Hold);
            yield return WaitFor(() => BodyThrow.OwnerThrow(own, stand + (Vector3.left * 3f)), "the hand is free again", 1f);
            yield return WaitFor(() => !drag.Dragged, "the second throw", 1f);
            Assert.Less(Time.time - first, 1.9f, "Soon enough after the first");
            Assert.IsTrue(PassesThrough(dummy), "The second does too");
            yield return Hold(2.5f);
            Assert.IsFalse(PassesThrough(dummy), "and then they are solid to each other again");
        }

        [UnityTest]
        public IEnumerator SomeoneSlammedOnATable_LiesOnIt_IsHurt_AndGetsUpOnTopOfIt()
        {
            ChangesRoom = true;
            PlacedTileObject table = PlaceTable(AssemblyNames.TableSteel);
            Vector3 top = table.transform.position + (Vector3.up * table.tileObjectSO.surfaceHeight);
            Entity dummy = SpawnDummy(TableStand + (Vector3.right * 0.4f));
            yield return Undress(dummy);
            BodyDraggable drag = dummy.GetComponent<BodyDraggable>();
            Ragdoll ragdoll = dummy.GetComponent<Ragdoll>();
            HumanHealthController health = dummy.GetComponent<HumanHealthController>();
            StaminaController stamina = dummy.GetComponent<StaminaController>();
            yield return TakeHoldOf(drag, GrabStage.Hold);
            Assert.IsNotNull(Slam(table, top, IntentType.Help), "Nobody is slammed in help");
            Assert.IsNull(Slam(table, top, IntentType.Harm));
            yield return WaitFor(() => !drag.Dragged, "they leave the holder's arms", 1f);
            Assert.IsTrue(ragdoll.IsKnockedDown);
            yield return WaitFor(() => health.Snapshot.WorstZoneBrute > 0f, "the table hurts", 1.5f);
            Assert.AreEqual(GrabRules.SlamBrute, health.Snapshot.WorstZoneBrute, 0.01f);
            Assert.Less(stamina.CurrentStamina, 0.7f, "and winds them");
            yield return Hold(2f);
            Assert.That(drag.BodyPosition.y, Is.InRange(top.y, top.y + 0.4f), "They lie on it");
            Assert.Less(Planar(drag.BodyPosition - top), 0.6f);
            yield return WaitFor(() => ragdoll.Presentation == BodyPresentationState.Locomotion && !ragdoll.IsGettingUp, "they get up again", 6f);
            yield return Hold(1f);
            Vector3 up = dummy.transform.position - top;
            Assert.Less(Mathf.Abs(up.y), 0.1f, "They stand on top of it");
            Assert.Less(Planar(up), 0.6f);
        }

        [UnityTest]
        public IEnumerator SomeoneSlammedOutOfAChoke_HitsTheirHead_AndBreaksAGlassTable()
        {
            ChangesRoom = true;
            PlacedTileObject table = PlaceTable(AssemblyNames.TableGlass);
            Vector3 top = table.transform.position + (Vector3.up * table.tileObjectSO.surfaceHeight);
            Entity dummy = SpawnDummy(TableStand + (Vector3.right * 0.4f));
            yield return Undress(dummy);
            BodyDraggable drag = dummy.GetComponent<BodyDraggable>();
            HumanHealthController health = dummy.GetComponent<HumanHealthController>();
            yield return TakeHoldOf(drag, GrabStage.Hold);
            Body.GetComponent<InteractionController>().RequestToggleIntent();
            yield return Hold(0.2f);
            drag.Grab.ServerTighten(GrabStage.Choke);
            Assert.IsNull(Slam(table, top, IntentType.Harm));
            yield return WaitFor(() => health.Snapshot.WorstZoneBrute > 0f, "the table hurts", 2.5f);
            Assert.AreEqual(GrabRules.SlamHeadBrute, health.Snapshot.WorstZoneBrute, 0.01f);
            yield return WaitFor(() => table == null, "the glass gives way", 1f);
            yield return Hold(1f);
            Assert.Less(drag.BodyPosition.y, 0.5f, "and they fall through");
        }

        [UnityTest]
        public IEnumerator SomeoneHeld_StrugglesFree_AndItCostsThem()
        {
            // The dummy holds the player, whose own body the resist key is about.
            Entity dummy = SpawnDummy(Body.transform.position + (Vector3.back * 0.9f));
            yield return Hold(0.5f);
            BodyDraggable drag = Body.GetComponent<BodyDraggable>();
            BodyRestraint resist = Body.GetComponent<BodyRestraint>();
            StaminaController stamina = Body.GetComponent<StaminaController>();
            Assert.IsFalse(resist.RequestResist(), "Nothing to get out of");
            drag.ServerSetDrag(true, dummy.transform);
            yield return WaitFor(() => drag.Dragged, "the dummy drags the player");
            Assert.IsFalse(resist.RequestResist(), "A plain drag is walked out of");

            drag.Grab.ServerTighten(GrabStage.Hold);
            yield return Hold(0.5f);
            float before = stamina.CurrentStamina;
            Assert.IsTrue(resist.RequestResist());
            Assert.IsFalse(resist.RequestResist(), "A second press waits for the first");
            yield return WaitFor(() => drag.Grab.IsStruggling, "everyone sees them struggle");
            Body.GetComponent<InteractionController>().CancelActiveDelayedInteraction();
            yield return WaitFor(() => !drag.Grab.IsStruggling, "the Cancel key stops it");
            Assert.AreEqual(GrabStage.Hold, drag.Grab.Stage);

            Assert.IsTrue(resist.RequestResist());
            yield return Hold(GrabRules.ResistHoldSeconds - 0.7f);
            Assert.AreEqual(GrabStage.Hold, drag.Grab.Stage, "It takes its time");
            yield return WaitFor(() => !drag.Dragged, "they break free", 2f);
            Assert.Less(stamina.CurrentStamina, before - 0.1f, "It took breath");
            Assert.IsTrue(Body.GetComponent<Hands>().SelectedHand.CanUseHand);
        }

        [UnityTest]
        public IEnumerator ResistKey_GetsUpFromAChair()
        {
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            Vector3 spot = Body.transform.position + (Vector3.right * 0.8f);
            GameObject placed = tiles.Construction.TryPlaceTile((TileObjectSo)tiles.GetAsset("OfficeChair"), spot, Direction.West, replaceExisting: false).Instance;
            SeatAnchor chair = placed.GetComponent<SeatAnchor>();
            chair.transform.position = new Vector3(spot.x, chair.transform.position.y, spot.z);
            yield return Hold(0.3f);
            Body.GetComponent<HumanoidBodyStateMachine>().ServerTrySit(chair);
            yield return WaitFor(() => chair.Phase == SeatPhase.Seated, "they sit down");

            Assert.IsTrue(Body.GetComponent<BodyRestraint>().RequestResist());
            yield return WaitFor(() => chair.Phase == SeatPhase.Empty, "they get up");
            Assert.AreEqual(BodyState.Locomotion, Body.GetComponent<HumanoidBodyStateMachine>().Snapshot.State);
        }

        [UnityTest]
        public IEnumerator ACorpseHeld_IsLiftedByTheChest_AndStaysWhole()
        {
            Entity dummy = SpawnDummy(new Vector3(0f, Body.transform.position.y, -2f));
            yield return Hold(2f); // killing a body the frame it spawns throws (entities Pitfalls)
            dummy.GetComponent<Human>().Kill();
            Ragdoll ragdoll = dummy.GetComponent<Ragdoll>();
            yield return WaitFor(() => ragdoll.Presentation == BodyPresentationState.Dead, "the dummy dies");
            yield return Hold(1.5f);
            BodyDraggable drag = dummy.GetComponent<BodyDraggable>();
            StandBeside(drag, 0.8f);
            yield return Hold(0.2f);
            Assert.IsNull(Run(dummy.gameObject, "DragInteraction"));
            yield return WaitFor(() => drag.Dragged, "the drag starts");
            Assert.IsNull(Run(dummy.gameObject, nameof(TightenGrabInteraction)), "A limp body can be held");
            yield return WaitFor(() => drag.Grab.Stage == GrabStage.Hold, "the hold");

            Vector3 start = drag.BodyPosition;
            yield return WalkTo(Body.transform.position + Away(drag) * 1.6f);
            yield return Hold(1.5f);
            Assert.That(Planar(drag.BodyPosition - start), Is.GreaterThan(0.8f), "It comes along");
            Transform chest = dummy.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Neck).parent;
            Assert.That(chest.position.y - Body.transform.position.y, Is.GreaterThan(0.35f), "Its chest is off the floor");
            float spread = dummy.GetComponentsInChildren<RagdollPart>().Max(part => Vector3.Distance(part.transform.position, drag.Hips.position));
            Assert.That(spread, Is.LessThan(1.2f), "No bone is stretched away from the hips");
            Body.GetComponent<HumanoidLivingController>().CmdReleaseDrag();
            yield return WaitFor(() => !drag.Dragged, "Drop lets go at any stage");
        }

        [UnityTest]
        public IEnumerator Corpse_SlidesWholeOnTheRope()
        {
            Entity dummy = SpawnDummy(new Vector3(0f, Body.transform.position.y, -2f));
            yield return Hold(2f); // killing a body the frame it spawns throws (entities Pitfalls)
            dummy.GetComponent<Human>().Kill();
            Ragdoll ragdoll = dummy.GetComponent<Ragdoll>();
            yield return WaitFor(() => ragdoll.Presentation == BodyPresentationState.Dead, "the dummy dies");
            yield return Hold(1.5f);
            BodyDraggable drag = dummy.GetComponent<BodyDraggable>();

            StandBeside(drag, 1f);
            yield return Hold(0.2f);
            Assert.IsNull(Run(dummy.gameObject, "DragInteraction"), "A corpse drags");
            yield return WaitFor(() => drag.Dragged, "the drag starts");

            Vector3 start = drag.BodyPosition;
            yield return WalkTo(Body.transform.position + Away(drag) * 1.6f);
            yield return Hold(1.5f);
            Assert.That(Planar(drag.BodyPosition - start), Is.GreaterThan(0.8f), "The corpse follows on the rope");

            Transform hips = drag.Hips;
            float spread = dummy.GetComponentsInChildren<RagdollPart>().Max(part => Vector3.Distance(part.transform.position, hips.position));
            Assert.That(spread, Is.LessThan(1.2f), "No bone is stretched away from the hips");
            Body.GetComponent<HumanoidLivingController>().CmdReleaseDrag();
            yield return WaitFor(() => !drag.Dragged, "the dragger lets go");
        }

        [UnityTest]
        public IEnumerator Furniture_TrailsOnTheRope_AndSlidesRoundAWall(
            [Values("Locker", "CanisterPlasma", "WaterTank", "OfficeChair", "JanitorialCart")] string asset)
        {
            ChangesRoom = true;
            var furnitureSo = (TileObjectSo)Tiles.GetAsset(asset);
            Assert.IsTrue(Tiles.CurrentMap.PlaceTileObject(furnitureSo, new Vector3(1f, 0f, -2f), Direction.North, true, false, false,
                out GameObject furniture), $"{asset} places in the room");
            Draggable draggable = furniture.GetComponent<Draggable>();
            Assert.IsNotNull(draggable, $"{asset} is draggable");
            yield return Hold(0.3f);

            Teleport(Body, new Vector3(1f, Body.transform.position.y, -1f));
            Face(furniture.transform.position);
            yield return Hold(0.2f);
            Assert.IsNull(Run(furniture, "DragInteraction"), "An empty hand drags it");
            yield return WaitFor(() => draggable.Dragged, "the drag starts");

            // A wall goes up on its way west: the rope pulls it into the wall at an angle, and the sweep slides it along the wall's
            // face and round its corner instead of stopping it dead there, falling behind and snagging.
            var wallSo = (TileObjectSo)Tiles.GetAsset("SteelWall");
            Assert.IsTrue(Tiles.CurrentMap.PlaceTileObject(wallSo, new Vector3(0f, 0f, -2f), Direction.North, true, true, false, out _),
                "A wall goes up in its way");
            yield return Hold(0.3f);

            bool enteredWall = false;
            yield return WalkTo(new Vector3(-1.9f, 0f, -1f), during: () =>
            {
                Vector3 at = furniture.transform.position;
                enteredWall |= Mathf.Abs(at.x) < 0.5f && Mathf.Abs(at.z + 2f) < 0.5f;
            });
            yield return Hold(0.5f);
            Assert.IsFalse(enteredWall, "It never enters the wall's tile");
            Assert.That(furniture.transform.position.x, Is.LessThan(0.5f), "It slid round the wall and followed past it");
            Assert.IsTrue(draggable.Dragged, "The drag holds: nothing held it back");
            Body.GetComponent<HumanoidLivingController>().CmdReleaseDrag();
            yield return WaitFor(() => !draggable.Dragged, "the dragger lets go");
        }

        // Guards: resting furniture sleeps (SleepingStep), so a push has to wake it, and the seat it runs into, and both have to settle.
        [UnityTest]
        public IEnumerator AShovedChair_KnocksTheNextOneOn_AndBothComeToRest()
        {
            ChangesRoom = true;
            var chairSo = (TileObjectSo)Tiles.GetAsset("OfficeChair");
            Assert.IsTrue(Tiles.CurrentMap.PlaceTileObject(chairSo, new Vector3(-1f, 0f, -2f), Direction.North, true, false, false,
                out GameObject shoved), "the first chair places");
            Assert.IsTrue(Tiles.CurrentMap.PlaceTileObject(chairSo, new Vector3(0f, 0f, -2f), Direction.North, true, false, false,
                out GameObject hit), "the second chair places");
            yield return Hold(1.5f);
            Assert.IsFalse(Awake(shoved) || Awake(hit), "chairs nobody touches sleep");

            Vector3 shovedFrom = shoved.transform.position;
            Vector3 hitFrom = hit.transform.position;
            float turnedFrom = shoved.transform.eulerAngles.y;
            Teleport(Body, new Vector3(-1.9f, Body.transform.position.y, -2f));
            Face(shoved.transform.position);
            yield return Hold(0.2f);
            Assert.IsNull(Run(shoved, "ShoveInteraction"), "an empty hand shoves it");
            yield return WaitFor(() => Planar(hit.transform.position - hitFrom) > 0.1f, "the chair it runs into slides off");
            Assert.That(Planar(shoved.transform.position - shovedFrom), Is.GreaterThan(0.1f), "the shoved chair slid");
            yield return WaitFor(() => !Awake(shoved) && !Awake(hit), "both come to rest", 20f);
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(turnedFrom, shoved.transform.eulerAngles.y)), Is.GreaterThan(1f), "the shoved chair spun");

            Vector3 restsAt = shoved.transform.position;
            yield return Hold(0.5f);
            Assert.That(Planar(shoved.transform.position - restsAt), Is.LessThan(0.001f), "it stays where it stopped");
        }

        private static bool Awake(GameObject furniture) => furniture.GetComponentsInChildren<SleepingStep>().Any(step => step.enabled);

        [UnityTest]
        public IEnumerator Canister_IsDraggedOntoAConnectorPort_AndFastens()
        {
            ChangesRoom = true;
            TileMap map = Tiles.CurrentMap;
            Assert.IsTrue(map.PlaceTileObject((TileObjectSo)Tiles.GetAsset("AtmosConnectorPort"), new Vector3(0f, 0f, -2f), Direction.North,
                true, false, false, out GameObject port), "A connector port places in the room");
            Assert.IsTrue(map.PlaceTileObject((TileObjectSo)Tiles.GetAsset("CanisterPlasma"), new Vector3(1f, 0f, -2f), Direction.North,
                true, false, false, out GameObject canister), "A canister places beside it");
            Draggable draggable = canister.GetComponent<Draggable>();
            CanisterPortFastener fastener = canister.GetComponent<CanisterPortFastener>();
            yield return Hold(0.3f);
            Assert.IsFalse(fastener.TryFindPort(map, out _), "It starts off the port");

            Teleport(Body, new Vector3(0f, Body.transform.position.y, -2f));
            Face(canister.transform.position);
            yield return Hold(0.2f);
            Assert.IsNull(Run(canister, "DragInteraction"), "An empty hand drags it");
            yield return WaitFor(() => draggable.Dragged, "the drag starts");
            yield return WalkTo(new Vector3(-1f, 0f, -2f));
            yield return WaitFor(() => fastener.TryFindPort(map, out _), "it is dragged onto the port", 3f);

            Body.GetComponent<HumanoidLivingController>().CmdReleaseDrag();
            yield return WaitFor(() => !draggable.Dragged, "the dragger lets go");
            Assert.That(canister.transform.position.y, Is.GreaterThan(0.1f), "It stands on the port, not in it");
            canister.transform.position = port.transform.position + new Vector3(0.2f, PortSeat.PlateHeight, 0.1f);
            Assert.IsTrue(fastener.ServerSetFastened(map, true), "It fastens to the port it was dragged onto");
            yield return null;
            Assert.That(Planar(canister.transform.position - port.transform.position), Is.GreaterThan(0.1f), "It slides, it doesn't jump");
            yield return Hold(1f);
            Assert.That(Vector3.Distance(canister.transform.position, port.transform.position + (Vector3.up * PortSeat.PlateHeight)),
                Is.LessThan(0.01f), "It ends on the port's middle");
            Transform collar = canister.transform.Find("PortCollar");
            Assert.IsTrue(collar.gameObject.activeSelf, "The collar round its foot shows it is fastened");
            Assert.IsTrue(fastener.ServerSetFastened(map, false), "It lets go");
            yield return Hold(0.6f);
            Assert.IsFalse(collar.gameObject.activeSelf, "The collar is gone");

            Assert.IsTrue(fastener.ServerSetFastened(map, true), "It fastens again");
            map.ClearTileObject(new Vector3(0f, 0f, -2f), ((TileObjectSo)Tiles.GetAsset("AtmosConnectorPort")).layer, Direction.North);
            yield return Hold(0.6f);
            Assert.IsFalse(fastener.Fastened, "With its port erased it is loose");
            Assert.IsFalse(canister.GetComponent<GasCanister>().Contents.Pooled, "and its gas is its own");
            Assert.AreEqual(0f, canister.transform.position.y, 0.01f, "and it stands on the floor");
        }

        [UnityTest]
        public IEnumerator Wrench_FreesAVendor_AndBoltsItDownOnANewTile()
        {
            ChangesRoom = true;
            TileMap map = Tiles.CurrentMap;
            Assert.IsTrue(map.PlaceTileObject((TileObjectSo)Tiles.GetAsset("VendorHotDrinks"), new Vector3(1f, 0f, -2f), Direction.North,
                true, false, false, out GameObject vendor), "A vendor places in the room");
            PlacedTileObject placed = vendor.GetComponent<PlacedTileObject>();
            Draggable draggable = vendor.GetComponent<Draggable>();
            MachinePowerConsumer power = vendor.GetComponent<MachinePowerConsumer>();
            yield return WaitFor(() => power.PowerStatus == PowerStatus.Powered, "the room's APC powers it");
            Assert.IsTrue(draggable.IsLocked, "Bolted, it can't be dragged");

            Hand hand = Body.GetComponent<Hands>().SelectedHand;
            Item wrench = SubSystems.Get<ItemSubSystem>().SpawnItem(WrenchAsset, Body.transform.position, Quaternion.identity);
            yield return Hold(0.3f);
            hand.Pickup(wrench);
            yield return WaitFor(() => hand.ItemInHand == wrench, "the wrench is in hand");
            Teleport(Body, new Vector3(1f, Body.transform.position.y, -1f));
            Face(vendor.transform.position);
            yield return Hold(0.3f);

            Assert.IsNull(Run(vendor, "WrenchInteraction"), "A wrench unbolts it");
            yield return WaitFor(() => !draggable.IsLocked, "two seconds later it is loose");
            yield return Hold(1f);
            Assert.AreEqual(PowerStatus.Inactive, power.PowerStatus, "Loose, it has no power");

            vendor.transform.position = new Vector3(0.2f, vendor.transform.position.y, -2.1f);
            Teleport(Body, new Vector3(0f, Body.transform.position.y, -1f));
            Face(vendor.transform.position);
            yield return Hold(0.3f);
            Assert.IsNull(Run(vendor, "WrenchInteraction"), "A wrench bolts it down where it stands");
            yield return WaitFor(() => draggable.IsLocked, "two seconds later it is bolted");
            Assert.AreEqual(new Vector2Int(0, -2), placed.WorldOrigin, "It belongs to the new tile");
            yield return WaitFor(() => power.PowerStatus == PowerStatus.Powered, "and has power again");
        }

        [UnityTest]
        public IEnumerator LooseItem_TrailsOnTheRope_AndGoesBackToPhysicsWhenLetGo()
        {
            Vector3 at = new(1f, Body.transform.position.y, -2f);
            Item wrench = SubSystems.Get<ItemSubSystem>().SpawnItem(WrenchAsset, at, Quaternion.identity);
            yield return Hold(1f);
            Rigidbody body = wrench.GetComponent<Rigidbody>();
            HumanoidLivingController controller = Body.GetComponent<HumanoidLivingController>();
            Hand hand = Body.GetComponent<Hands>().SelectedHand;

            Vector3 toCentre = new Vector3(ScenarioAtmos.MainRoom.center.x, 0f, ScenarioAtmos.MainRoom.center.y) - wrench.transform.position;
            toCentre.y = 0f;
            Vector3 away = toCentre.sqrMagnitude > 0.01f ? toCentre.normalized : Vector3.forward;
            Vector3 beside = wrench.transform.position + away;
            Teleport(Body, new Vector3(beside.x, Body.transform.position.y, beside.z));
            Face(wrench.transform.position);
            yield return Hold(0.2f);

            Assert.IsNull(Run(wrench.gameObject, "DragInteraction"), "An empty hand drags a loose item");
            yield return WaitFor(() => wrench.Dragged, "the drag starts");
            Assert.IsTrue(controller.IsDragging, "The dragger is dragging");
            Assert.IsFalse(body.isKinematic, "A dragged item stays a rigidbody: the rope pulls it, physics moves it");
            Assert.IsFalse(hand.Container.CanContainItem(wrench), "The dragging hand stays empty");

            Vector3 start = wrench.transform.position;
            yield return WalkTo(Body.transform.position + away * 2f);
            yield return Hold(0.5f);
            Assert.That(Planar(wrench.transform.position - start), Is.GreaterThan(1f), "The item follows on the rope");
            Assert.That(Planar(wrench.transform.position - Body.transform.position), Is.LessThan(0.9f),
                "It is pulled in to a hand's length from the dragger");
            Assert.That(wrench.transform.position.y - start.y, Is.LessThan(0.3f), "and stays on the floor, it is not lifted");

            controller.CmdReleaseDrag();
            yield return WaitFor(() => !wrench.Dragged, "Drop on the dragging hand lets go");
            Assert.IsFalse(controller.IsDragging);
            Assert.IsFalse(body.isKinematic, "Let go, the item is as free as ever");
            wrench.Delete();
        }

        [UnityTest]
        public IEnumerator DraggedCorpse_InTheDoorway_HoldsTheAirlockOpen()
        {
            AirLockOpener door = Object.FindObjectsByType<AirLockOpener>(FindObjectsSortMode.None).SingleOrDefault();
            Assert.IsNotNull(door, "The test room has one airlock");
            yield return WaitFor(() => door.IsPowered, "the door's APC powers it");
            Assert.IsTrue(door.ServerDebugHoldOpen(), "The door opens");

            // The door joins the main room (west) and the side room (east) along x.
            Vector3 doorway = door.transform.position;
            float east = Mathf.Sign(ScenarioAtmos.SideRoom.center.x - doorway.x);
            Entity dummy = SpawnDummy(new Vector3(doorway.x - east * 1.4f, Body.transform.position.y, doorway.z));
            yield return Hold(2f);
            dummy.GetComponent<Human>().Kill();
            Ragdoll ragdoll = dummy.GetComponent<Ragdoll>();
            yield return WaitFor(() => ragdoll.Presentation == BodyPresentationState.Dead, "the dummy dies in the main room");
            yield return Hold(1.5f);
            BodyDraggable drag = dummy.GetComponent<BodyDraggable>();

            Teleport(Body, new Vector3(drag.BodyPosition.x - east * 1f, Body.transform.position.y, doorway.z));
            Face(drag.BodyPosition);
            yield return Hold(0.2f);
            Assert.IsNull(Run(dummy.gameObject, "DragInteraction"), "The corpse drags");
            yield return WaitFor(() => drag.Dragged, "the drag starts");

            // Through the door: the corpse's hips trail 0.7 to 1.4 m behind (further when it hangs by a limb), so it ends
            // up lying in the doorway.
            yield return WalkTo(new Vector3(doorway.x + east * 1.1f, 0f, doorway.z));
            yield return Hold(1.5f);
            Assert.That(Mathf.Abs(drag.BodyPosition.x - doorway.x), Is.LessThan(0.65f), "The corpse lies in the doorway");

            door.ServerCloseFromInteraction();
            yield return Hold(1f);
            Assert.IsTrue(door.IsOpen, "The door does not close on the dragged corpse in its doorway");

            yield return WalkTo(new Vector3(doorway.x + east * 3.3f, 0f, doorway.z));
            yield return WaitFor(() => !door.IsOpen, "pulled clear of the doorway, the door closes", 4f);
            Body.GetComponent<HumanoidLivingController>().CmdReleaseDrag();
        }

        [UnityTest]
        public IEnumerator ASkeleton_InTheDoorway_HoldsTheAirlockOpen()
        {
            AirLockOpener door = Object.FindObjectsByType<AirLockOpener>(FindObjectsSortMode.None).Single();
            yield return WaitFor(() => door.IsPowered, "the door's APC powers it");
            Assert.IsTrue(door.ServerDebugHoldOpen(), "The door opens");
            Vector3 doorway = door.transform.position;
            Entity dummy = SpawnDummy(new Vector3(doorway.x, Body.transform.position.y, doorway.z));
            yield return Hold(1f);
            Assert.IsTrue(dummy.TryServerDust(out string refusal), refusal);
            HumanSkeleton skeleton = Object.FindObjectsByType<HumanSkeleton>(FindObjectsSortMode.None).Single();
            yield return WaitFor(() => !skeleton.IsStanding, "it drops", 3f);
            yield return Hold(1.5f);
            Assert.That(Mathf.Abs(skeleton.Hips.position.x - doorway.x), Is.LessThan(0.65f), "It lies in the doorway");

            door.ServerCloseFromInteraction();
            yield return Hold(1f);
            Assert.IsTrue(door.IsOpen, "The door does not close on it");
            skeleton.NetworkObject.Despawn();
            yield return WaitFor(() => !door.IsOpen, "with it gone, the door closes", 4f);
        }

        private Entity SpawnDummy(Vector3 at) => SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(at, Quaternion.identity);

        /// <summary>Takes off the dummy's security jumpsuit, which is armor (ShockScenarios does the same).</summary>
        private static IEnumerator Undress(Entity dummy)
        {
            yield return Hold(0.5f);
            foreach (Item worn in dummy.GetComponent<HumanInventory>().Containers
                .Where(container => container.ContainerType == ContainerType.Jumpsuit)
                .SelectMany(container => container.Items).ToList())
            {
                worn.Delete();
            }

            yield return Hold(0.3f);
        }

        /// <summary>The room's centre side of the target, so the walk away from it stays inside the room.</summary>
        private static Vector3 Away(BodyDraggable target)
        {
            Vector3 toCentre = new Vector3(ScenarioAtmos.MainRoom.center.x, 0f, ScenarioAtmos.MainRoom.center.y) - target.BodyPosition;
            toCentre.y = 0f;
            return toCentre.sqrMagnitude > 0.01f ? toCentre.normalized : Vector3.forward;
        }

        /// <summary>Puts the host <paramref name="distance"/> from the target on its room-centre side, facing it.</summary>
        private void StandBeside(BodyDraggable target, float distance)
        {
            Vector3 at = target.BodyPosition + Away(target) * distance;
            Teleport(Body, new Vector3(at.x, Body.transform.position.y, at.z));
            Face(target.BodyPosition);
        }

        /// <summary>A table in the middle of the room, with the host next to it, facing it.</summary>
        private PlacedTileObject PlaceTable(string asset)
        {
            PlaceResult placed = Tiles.Construction.TryPlaceTile((TileObjectSo)Tiles.GetAsset(asset), TableStand + Vector3.right, Direction.North, replaceExisting: false);
            Assert.IsTrue(placed.Success, $"{asset} is placed");
            Teleport(Body, new Vector3(TableStand.x, Body.transform.position.y, TableStand.z));
            Body.transform.rotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
            return placed.Instance.GetComponent<PlacedTileObject>();
        }

        private string Slam(PlacedTileObject table, Vector3 at, IntentType intent) =>
            Body.GetComponent<InteractionController>().RunInteractionForTesting(table.gameObject, at, nameof(SlamOnTableInteraction), intent);

        /// <summary>Whether the host's colliders ignore the dummy's.</summary>
        private bool PassesThrough(Entity dummy)
        {
            Collider host = Body.GetComponent<CharacterController>();
            Collider hips = dummy.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Hips).GetComponent<Collider>();
            return Physics.GetIgnoreCollision(host, hips);
        }

        /// <summary>Nobody plays a dummy, so nothing else changes its intent. FishNet makes the field public.</summary>
        private static void SetIntent(Entity dummy, IntentType intent)
        {
            FieldInfo field = typeof(InteractionController).GetField("_currentIntent", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            Assert.IsNotNull(field, "the synced intent");
            ((SyncVar<IntentType>)field.GetValue(dummy.GetComponent<InteractionController>())).Value = intent;
        }

        /// <summary>The host drags them and tightens it, without the clicks.</summary>
        private IEnumerator TakeHoldOf(BodyDraggable target, GrabStage stage)
        {
            target.ServerSetDrag(true, Body.transform);
            yield return WaitFor(() => target.Dragged, "the drag");
            target.Grab.ServerTighten(stage);
            yield return Hold(0.3f);
        }

        /// <summary>Held on their feet: close before the host, away from the holding arm, facing as it does.</summary>
        private void AssertInFront(BodyDraggable held, string what)
        {
            float round = held.Grip.Hand == HandSide.Left ? GrabRules.HoldAngle : -GrabRules.HoldAngle;
            Vector3 before = Body.transform.position + (Quaternion.AngleAxis(round, Vector3.up) * Body.transform.forward * GrabRules.HoldDistance);
            Assert.That(Planar(held.transform.position - before), Is.LessThan(0.15f), what);
            Assert.That(Vector3.Angle(held.transform.forward, Body.transform.forward), Is.LessThan(15f), "facing as they do");
        }

        private void Face(Vector3 point)
        {
            Vector3 look = point - Body.transform.position;
            look.y = 0f;
            Body.transform.rotation = Quaternion.LookRotation(look.normalized, Vector3.up);
        }

        /// <summary>Moves the host at walking pace with small teleports, so the rope is pulled as a walk would.</summary>
        private IEnumerator WalkTo(Vector3 to, System.Action during = null)
        {
            Vector3 from = Body.transform.position;
            to.y = from.y;
            float length = Vector3.Distance(from, to);
            for (float walked = 0f; walked < length; walked += 1.4f * Time.deltaTime)
            {
                Teleport(Body, Vector3.Lerp(from, to, walked / length));
                during?.Invoke();
                yield return null;
            }

            Teleport(Body, to);
            during?.Invoke();
        }

        private static float Planar(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        private string Run(GameObject target, string genericName, IntentType intent = IntentType.Help) =>
            Body.GetComponent<InteractionController>()
                .RunInteractionForTesting(target, target.transform.position, genericName, intent);
    }
}
