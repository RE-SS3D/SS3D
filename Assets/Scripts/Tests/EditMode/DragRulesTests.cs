using NUnit.Framework;
using SS3D.Interactions;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Furniture;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Selection;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The rope, break and eligibility rules for dragging bodies and furniture
    /// (Documents/archive/plans/drag-and-zero-g.plan.md, Decisions 9, 12, 13, 26, 86; owner question 4).
    /// </summary>
    public sealed class DragRulesTests
    {
        [Test]
        public void Rope_TautPullsTheTargetToRestDistanceAlongTheLine()
        {
            Vector3 dragger = Vector3.zero;
            Vector3 target = new(3f, 0f, 0f);

            Vector3 point = DragRules.TetherPoint(dragger, target, 1f);

            Assert.AreEqual(1f, point.x, 1e-4f);
            Assert.AreEqual(0f, point.z, 1e-4f);
        }

        [Test]
        public void Rope_IsIndependentOfFacing_TheTargetTrailsWhereverItLies()
        {
            Vector3 dragger = new(5f, 0f, 5f);
            Vector3 target = new(5f, 0f, 8f);

            Vector3 point = DragRules.TetherPoint(dragger, target, 1f);

            Assert.AreEqual(5f, point.x, 1e-4f);
            Assert.AreEqual(6f, point.z, 1e-4f);
        }

        [Test]
        public void Rope_SlackLeavesTheTargetWhereItIs()
        {
            Vector3 dragger = Vector3.zero;
            Vector3 target = new(0.4f, 0f, 0.3f);

            Assert.AreEqual(target, DragRules.TetherPoint(dragger, target, 1f));
        }

        [Test]
        public void Rope_KeepsTheTargetsHeight()
        {
            Vector3 dragger = new(0f, 1f, 0f);
            Vector3 target = new(4f, 0.1f, 0f);

            Assert.AreEqual(0.1f, DragRules.TetherPoint(dragger, target, 1f).y, 1e-4f);
        }

        [Test]
        public void RestDistance_BodiesTrailJustClearOfTheDragger()
        {
            // Owner hand tests: a metre plus the pull's lag left too wide a gap (2026-11-20), and so did 0.8 m (2026-12-14).
            Assert.AreEqual(0.65f, DragRules.RestDistance(isBody: true, startDistance: 2.2f), 1e-4f);
            Assert.AreEqual(0.65f, DragRules.RestDistance(isBody: true, startDistance: 0.3f), 1e-4f);
        }

        [Test]
        public void RestDistance_FurnitureKeepsItsStartDistanceUpToOneAndAHalfMetres()
        {
            Assert.AreEqual(0.8f, DragRules.RestDistance(isBody: false, startDistance: 0.8f), 1e-4f);
            Assert.AreEqual(1.5f, DragRules.RestDistance(isBody: false, startDistance: 2.6f), 1e-4f);
        }

        [Test]
        public void Break_SnagsOnlyAfterOneSecondPastTwoAndAHalfMetres()
        {
            float over = 0f;
            Assert.IsFalse(DragRules.TickBreak(ref over, 2.6f, 0.5f));
            Assert.IsFalse(DragRules.TickBreak(ref over, 2.6f, 0.4f));
            Assert.IsTrue(DragRules.TickBreak(ref over, 2.6f, 0.2f));
        }

        [Test]
        public void Break_ComingBackWithinRangeResetsTheTimer()
        {
            float over = 0f;
            DragRules.TickBreak(ref over, 3f, 0.9f);
            DragRules.TickBreak(ref over, 2f, 0.1f);

            Assert.IsFalse(DragRules.TickBreak(ref over, 3f, 0.9f));
        }

        [Test]
        public void Break_AtExactlyTheLimitDoesNotCount()
        {
            float over = 0f;
            Assert.IsFalse(DragRules.TickBreak(ref over, DragRules.BreakDistance, 5f));
        }

        [TestCase(BodyPresentationState.Locomotion, BodyPresentationState.Locomotion, false, true, true)] // standing, walks off
        [TestCase(BodyPresentationState.Locomotion, BodyPresentationState.Locomotion, false, false, false)] // standing, still (SSD)
        [TestCase(BodyPresentationState.Locomotion, BodyPresentationState.Locomotion, true, true, false)] // still getting up (#2098)
        [TestCase(BodyPresentationState.Downed, BodyPresentationState.Downed, false, true, false)] // Downed holds still (Decision 14)
        [TestCase(BodyPresentationState.Collapsed, BodyPresentationState.Collapsed, false, true, false)] // Critical
        [TestCase(BodyPresentationState.Dead, BodyPresentationState.Dead, false, true, false)]
        [TestCase(BodyPresentationState.Collapsed, BodyPresentationState.Locomotion, false, true, false)] // a timed knockdown
        [TestCase(BodyPresentationState.Locomotion, BodyPresentationState.Downed, false, true, false)] // health says Downed, body still up
        public void BreakFree_OnlyAStandingBodyThatMoves(
            BodyPresentationState presentation, BodyPresentationState healthIntent, bool gettingUp, bool moving, bool expected)
        {
            // Anyone can be dragged (owner, 2026-11-30); a conscious player walks out of it (SS14: pullee move input
            // ends the pull). A body nobody drives (SSD, networking.md §2) never moves, so it stays dragged.
            Assert.AreEqual(expected, DragRules.MayBreakFree(presentation, healthIntent, gettingUp, moving));
        }

        [Test]
        public void Cone_SixtyDegreesEitherSideOfFacing()
        {
            Vector3 forward = Vector3.forward;
            Assert.IsTrue(DragRules.IsInDragCone(Vector3.zero, forward, new Vector3(0f, 0f, 2f)));
            Assert.IsTrue(DragRules.IsInDragCone(Vector3.zero, forward, Quaternion.Euler(0f, 55f, 0f) * Vector3.forward * 2f));
            Assert.IsFalse(DragRules.IsInDragCone(Vector3.zero, forward, Quaternion.Euler(0f, 70f, 0f) * Vector3.forward * 2f));
            Assert.IsFalse(DragRules.IsInDragCone(Vector3.zero, forward, new Vector3(0f, 0f, -2f)));
        }

        [TestCase(0f)]
        [TestCase(90f)]
        [TestCase(180f)]
        public void Cone_NothingCloserThanAnArmAndABitIsOutOfIt(float degreesOff)
        {
            // Beside a locker, a few degrees of turn must not make Drag come and go.
            Vector3 beside = Quaternion.Euler(0f, degreesOff, 0f) * Vector3.forward * (DragRules.StartConeFreeDistance - 0.05f);

            Assert.IsTrue(DragRules.IsInDragCone(Vector3.zero, Vector3.forward, beside));
        }

        [Test]
        public void Cone_JustPastTheFreeDistanceBehindStillNeedsTheCone()
        {
            Vector3 behind = Vector3.back * (DragRules.StartConeFreeDistance + 0.05f);

            Assert.IsFalse(DragRules.IsInDragCone(Vector3.zero, Vector3.forward, behind));
        }

        [Test]
        public void Cone_IgnoresHeight_HipsOnTheFloorStillCount()
        {
            // Hips lie well below eye level: a 3D angle would leave a body at your feet outside a 60° cone.
            Assert.IsTrue(DragRules.IsInDragCone(new Vector3(0f, 1f, 0f), Vector3.forward, new Vector3(0f, 0.1f, 2f)));
        }

        [Test]
        public void Cone_TargetUnderfootCounts()
        {
            Assert.IsTrue(DragRules.IsInDragCone(Vector3.zero, Vector3.forward, new Vector3(0f, -0.5f, 0f)));
        }

        [Test]
        public void End_NothingWrongKeepsDragging()
        {
            Assert.AreEqual(DragEndReason.None, DragRules.EvaluateEnd(Healthy()));
        }

        [Test]
        public void End_EachRuleEndsTheDrag()
        {
            DragEndInputs s = Healthy();
            s.Released = true;
            Assert.AreEqual(DragEndReason.Released, DragRules.EvaluateEnd(s));

            s = Healthy();
            s.TargetGone = true;
            Assert.AreEqual(DragEndReason.Despawned, DragRules.EvaluateEnd(s));

            s = Healthy();
            s.DraggerGone = true;
            Assert.AreEqual(DragEndReason.Despawned, DragRules.EvaluateEnd(s));

            s = Healthy();
            s.DraggerCanAct = false;
            Assert.AreEqual(DragEndReason.DraggerDown, DragRules.EvaluateEnd(s));

            s = Healthy();
            s.Snagged = true;
            Assert.AreEqual(DragEndReason.Snagged, DragRules.EvaluateEnd(s));

            s = Healthy();
            s.TargetBrokeFree = true;
            Assert.AreEqual(DragEndReason.BrokeFree, DragRules.EvaluateEnd(s));

            s = Healthy();
            s.DraggerFloating = true;
            Assert.AreEqual(DragEndReason.Floating, DragRules.EvaluateEnd(s));

            s = Healthy();
            s.TargetFloating = true;
            Assert.AreEqual(DragEndReason.Floating, DragRules.EvaluateEnd(s));
        }

        [Test]
        public void Mover_StepsTowardTheTetherAtMostMaxSpeed()
        {
            Vector3 step = DragRules.MoverStep(Vector3.zero, new Vector3(3f, 0f, 0f), 2f, 0.1f);

            Assert.AreEqual(0.2f, step.x, 1e-4f);
            Assert.AreEqual(0f, step.y);
        }

        [Test]
        public void Mover_DoesNotOvershoot()
        {
            Vector3 step = DragRules.MoverStep(Vector3.zero, new Vector3(0.05f, 0f, 0f), 2f, 0.1f);

            Assert.AreEqual(0.05f, step.x, 1e-4f);
        }

        [Test]
        public void Mover_StaysOnTheDeckPlane()
        {
            Assert.AreEqual(0f, DragRules.MoverStep(Vector3.zero, new Vector3(1f, 2f, 0f), 2f, 0.1f).y);
        }

        [Test]
        public void RagdollPull_SlackRopeLeavesTheBodyAlone()
        {
            Vector3 hips = new(1f, 0.2f, 0f);

            Assert.IsFalse(DragRules.TryGetRagdollPullVelocity(hips, hips, 2f, out _));
        }

        [Test]
        public void RagdollPull_AQuarterMetreOffPullsAtTwoMetresPerSecond()
        {
            // Gain 8 /s: at walking pace (1.5 m/s) a body trails under 0.2 m past the rope's length.
            Assert.IsTrue(DragRules.TryGetRagdollPullVelocity(new Vector3(1.25f, 0.2f, 0f), new Vector3(1f, 0.2f, 0f), 2.5f,
                out Vector3 velocity));

            Assert.AreEqual(-2f, velocity.x, 1e-4f);
        }

        [Test]
        public void DragInteraction_NamesItsOwnTarget_EvenWhenTheEventsTargetHasNoObject()
        {
            // The radial menu passes one event for every petal, aimed at the object's first target (a locker's Locker,
            // which isn't an IGameObjectProvider), so the interaction must not dig its target out of the event.
            StubTarget target = new();
            DragInteraction drag = new(target);
            InteractionEvent menuEvent = new(null, null);

            Assert.AreEqual("Drag", drag.GetName(menuEvent));
            target.Dragged = true;
            Assert.AreEqual("Drop", drag.GetName(menuEvent));
        }

        [Test]
        public void RagdollPull_TautRopePullsAlongTheDeckCappedAtMaxSpeed()
        {
            Assert.IsTrue(DragRules.TryGetRagdollPullVelocity(new Vector3(3f, 0.2f, 0f), new Vector3(1f, 0.2f, 0f), 2f,
                out Vector3 velocity));

            Assert.AreEqual(-2f, velocity.x, 1e-4f);
            Assert.AreEqual(0f, velocity.y);
        }

        [Test]
        public void Registry_TracksWhoDragsWhat()
        {
            object dragger = new(), target = new(), other = new();
            DragRegistry.Clear();

            DragRegistry.OnDraggerChanged(target, null, dragger);
            Assert.IsTrue(DragRegistry.TryGetTarget(dragger, out object found));
            Assert.AreSame(target, found);
            Assert.IsFalse(DragRegistry.TryGetTarget(other, out _));

            DragRegistry.OnDraggerChanged(target, dragger, null);
            Assert.IsFalse(DragRegistry.TryGetTarget(dragger, out _));
        }

        [Test]
        public void Registry_RepeatedChangesAreIdempotent()
        {
            // A host gets every SyncVar change twice, as server and as client.
            object dragger = new(), target = new();
            DragRegistry.Clear();

            DragRegistry.OnDraggerChanged(target, null, dragger);
            DragRegistry.OnDraggerChanged(target, null, dragger);
            DragRegistry.OnDraggerChanged(target, dragger, null);
            DragRegistry.OnDraggerChanged(target, dragger, null);

            Assert.IsFalse(DragRegistry.TryGetTarget(dragger, out _));
        }

        [Test]
        public void Registry_ALateClearFromAnOldTargetDoesNotDropANewerDrag()
        {
            object dragger = new(), first = new(), second = new();
            DragRegistry.Clear();

            DragRegistry.OnDraggerChanged(second, null, dragger);
            DragRegistry.OnDraggerChanged(first, dragger, null);

            Assert.IsTrue(DragRegistry.TryGetTarget(dragger, out object found));
            Assert.AreSame(second, found);
        }

        [Test]
        public void Registry_ForgettingATargetDropsItsDrag()
        {
            object dragger = new(), target = new();
            DragRegistry.Clear();
            DragRegistry.OnDraggerChanged(target, null, dragger);

            DragRegistry.Forget(target);

            Assert.IsFalse(DragRegistry.TryGetTarget(dragger, out _));
        }

        [Test]
        public void Offer_AnUndraggableTargetOffersNothing_NotAGreyedEntry()
        {
            Assert.AreEqual(DragOffer.None, DragRules.Offer(dragged: false, draggedBySource: false, targetDraggable: false));
        }

        [Test]
        public void Offer_ADraggableBodyOffersDrag()
        {
            Assert.AreEqual(DragOffer.Start, DragRules.Offer(dragged: false, draggedBySource: false, targetDraggable: true));
        }

        [Test]
        public void Offer_YourOwnDragOffersLettingGo_EvenWhenTheTargetCouldNotStartOne()
        {
            Assert.AreEqual(DragOffer.Release, DragRules.Offer(dragged: true, draggedBySource: true, targetDraggable: false));
        }

        [Test]
        public void Offer_SomeoneElsesDragOffersNothing()
        {
            Assert.AreEqual(DragOffer.None, DragRules.Offer(dragged: true, draggedBySource: false, targetDraggable: true));
        }

        [Test]
        public void HandReserve_OnlyTheDraggingHand()
        {
            Assert.IsTrue(DragRules.IsHandReservedByDrag(dragging: true, dragHand: HandSide.Left, hand: HandSide.Left));
            Assert.IsFalse(DragRules.IsHandReservedByDrag(dragging: true, dragHand: HandSide.Left, hand: HandSide.Right));
        }

        [Test]
        public void HandReserve_NothingWithoutADrag()
        {
            Assert.IsFalse(DragRules.IsHandReservedByDrag(dragging: false, dragHand: HandSide.Left, hand: HandSide.Left));
        }

        [Test]
        public void Sweep_NothingInTheWayTakesTheWholeStep()
        {
            Vector3 step = DragRules.SweptStep(new Vector3(0.3f, 0f, 0.4f), hit: false, hitDistance: 0f);

            Assert.AreEqual(new Vector3(0.3f, 0f, 0.4f), step);
        }

        [Test]
        public void Sweep_StopsJustShortOfTheHit()
        {
            Vector3 step = DragRules.SweptStep(new Vector3(0.5f, 0f, 0f), hit: true, hitDistance: 0.2f);

            Assert.AreEqual(0.2f - DragRules.SweepSkin, step.x, 1e-4f);
        }

        [Test]
        public void Sweep_AlreadyTouchingDoesNotMoveOrBackUp()
        {
            Assert.AreEqual(Vector3.zero, DragRules.SweptStep(new Vector3(0.5f, 0f, 0f), hit: true, hitDistance: 0f));
        }

        [Test]
        public void ReelIn_ShortensTheRopeAtItsSpeedDownToTheHoldAndNeverLengthensIt()
        {
            Assert.AreEqual(2f - (DragRules.ReelSpeed * 0.1f), DragRules.ReelIn(2f, 0.5f, 0.1f), 1e-5f);
            Assert.AreEqual(0.5f, DragRules.ReelIn(0.6f, 0.5f, 1f), 1e-5f, "and stops at the hold");
            Assert.AreEqual(0.3f, DragRules.ReelIn(0.3f, 0.5f, 1f), 1e-5f, "a rope already shorter stays slack");
        }

        [Test]
        public void BoxReach_IsHowFarTheBoxGoesFromItsPivotTowardTheDragger()
        {
            Vector3 extents = new(0.4f, 1f, 0.3f);

            Assert.AreEqual(0.4f, DragRules.BoxReach(Vector3.zero, extents, Vector3.right), 1e-5f, "its half width to the side");
            Assert.AreEqual(0.3f, DragRules.BoxReach(Vector3.zero, extents, Vector3.back), 1e-5f, "its half depth behind");
            Assert.AreEqual(0.5f, DragRules.BoxReach(new Vector3(0f, 0f, -0.2f), extents, Vector3.back), 1e-5f,
                "a box off its pivot reaches further on that side");
            Assert.AreEqual(0.7f / Mathf.Sqrt(2f), DragRules.BoxReach(Vector3.zero, extents, new Vector3(1f, 5f, 1f)), 1e-5f,
                "to a corner, on the deck plane");
        }

        [Test]
        public void FurnitureIsHeldWithItsNearSideAHandsRoomFromTheDragger()
        {
            Assert.AreEqual(0.4f + DragRules.FurnitureHoldGap, DragRules.FurnitureHoldDistance(0.4f), 1e-5f);
            Assert.That(DragRules.FurnitureHoldGap, Is.GreaterThan(0.25f), "clear of the dragger's 0.25 m capsule");
        }

        [Test]
        public void Slide_TurnsWhatIsLeftAlongTheWall()
        {
            Vector3 delta = new(-0.4f, 0f, 0.3f);
            Vector3 moved = new(-0.1f, 0f, 0.075f);

            Vector3 rest = DragRules.SlideRemainder(delta, moved, Vector3.right);

            Assert.AreEqual(0f, rest.x, 1e-4f, "nothing more goes into the wall");
            Assert.AreEqual(0.225f, rest.z, 1e-4f, "the part along the wall carries on");
        }

        [Test]
        public void Slide_HeadOnIntoAWallLeavesNothing()
        {
            Assert.AreEqual(Vector3.zero, DragRules.SlideRemainder(new Vector3(-0.5f, 0f, 0f), Vector3.zero, Vector3.right));
        }

        [Test]
        public void Slide_StaysOnTheDeckPlane()
        {
            Vector3 rest = DragRules.SlideRemainder(new Vector3(-0.4f, 0.2f, 0.3f), Vector3.zero, new Vector3(1f, 0.5f, 0f));

            Assert.AreEqual(0f, rest.y);
            Assert.AreEqual(0f, rest.x, 1e-4f);
        }

        [Test]
        public void Sweep_StaysOnTheDeckPlane()
        {
            Assert.AreEqual(0f, DragRules.SweptStep(new Vector3(0.5f, 0.3f, 0f), hit: false, hitDistance: 0f).y);
        }

        [Test]
        public void Overlap_AMoveFurtherInStops_OutOrAlongIsFree()
        {
            Vector3 away = new(0.05f, 0.02f, 0f);

            Assert.IsTrue(DragRules.OverlapStopsMove(new Vector3(-0.2f, 0f, 0.1f), away, out Vector3 normal), "further in");
            Assert.AreEqual(Vector3.right, normal);
            Assert.IsFalse(DragRules.OverlapStopsMove(new Vector3(0.2f, 0f, 0f), away, out _), "out");
            Assert.IsFalse(DragRules.OverlapStopsMove(new Vector3(0f, 0f, 0.2f), away, out _), "along");
        }

        [Test]
        public void Overlap_SomethingUnderOrOverTheBoxNeverStopsIt()
        {
            Assert.IsFalse(DragRules.OverlapStopsMove(new Vector3(-0.2f, 0f, 0f), new Vector3(0.05f, 0.3f, 0f), out _));
        }

        [Test]
        public void Sweep_AChairStartingInsideATableMovesOutOrAlongButNotUnderIt()
        {
            Vector3 far = new(700f, 0f, 700f);
            GameObject table = new("table", typeof(BoxCollider));
            GameObject chair = new("chair", typeof(BoxCollider));
            try
            {
                table.transform.position = far;
                BoxCollider top = table.GetComponent<BoxCollider>();
                top.size = new Vector3(1f, 0.75f, 1f);
                top.center = new Vector3(0f, 0.375f, 0f);
                BoxCollider seat = chair.GetComponent<BoxCollider>();
                seat.size = new Vector3(0.5f, 0.9f, 0.5f);
                seat.center = new Vector3(0f, 0.45f, 0f);

                // 5 cm into the table's side, as a sitter leaves a chair they rolled into it.
                chair.transform.position = far + new Vector3(0.7f, 0f, 0f);
                Physics.SyncTransforms();
                DeckSweep sweep = new();
                sweep.Capture(chair.transform);

                Vector3 start = chair.transform.position;
                Assert.IsTrue(sweep.Slide(chair.transform, new Vector3(-0.3f, 0f, 0f)));
                Assert.AreEqual(start, chair.transform.position, "not further under");

                sweep.Slide(chair.transform, new Vector3(-0.3f, 0f, 0.3f));
                Assert.AreEqual(start.x, chair.transform.position.x, 1e-4f, "only along the side");
                Assert.AreEqual(start.z + 0.3f, chair.transform.position.z, 1e-4f, "along the side");

                sweep.Slide(chair.transform, new Vector3(0.3f, 0f, 0f));
                Assert.AreEqual(start.x + 0.3f, chair.transform.position.x, 1e-4f, "out");
            }
            finally
            {
                Object.DestroyImmediate(table);
                Object.DestroyImmediate(chair);
            }
        }

        // A connector port is a solid plate 0.17 m high: a canister dragged to it stopped at its edge.
        // Standing on a port, it still passes over no more than a step above the deck. A loose machine stops it, however low.
        [TestCase(0.17f, 0f, false, false)]
        [TestCase(0.55f, 0f, false, true)]
        [TestCase(0.4f, 0.172f, false, true)]
        [TestCase(0.19f, 0f, true, true)]
        public void Sweep_PassesOverALowFittingButNotATallOrLooseOne(float height, float stands, bool loose, bool stops)
        {
            Vector3 far = new(700f, 0f, 700f);
            GameObject fitting = new("fitting", typeof(BoxCollider));
            GameObject canister = new("canister", typeof(BoxCollider));
            try
            {
                fitting.transform.position = far;
                BoxCollider plate = fitting.GetComponent<BoxCollider>();
                plate.size = new Vector3(0.78f, height, 0.78f);
                plate.center = new Vector3(0f, height / 2f, 0f);
                if (loose)
                    fitting.AddComponent<LooseMachine>();

                BoxCollider shell = canister.GetComponent<BoxCollider>();
                shell.size = new Vector3(0.6f, 1.09f, 0.6f);
                shell.center = new Vector3(0f, 0.545f, 0f);
                canister.transform.position = far + new Vector3(1f, stands, 0f);
                Physics.SyncTransforms();
                DeckSweep sweep = new();
                sweep.Capture(canister.transform);

                Assert.AreEqual(stops, sweep.Slide(canister.transform, new Vector3(-1f, 0f, 0f)));
                Assert.AreEqual(stops ? 0.71f : 0f, canister.transform.position.x - far.x, 0.01f);
            }
            finally
            {
                Object.DestroyImmediate(fitting);
                Object.DestroyImmediate(canister);
            }
        }

        [TestCase(0f, 20f, 20f)]
        [TestCase(0f, 160f, -20f)]
        [TestCase(90f, 180f, 180f)]
        [TestCase(10f, -100f, 80f)]
        public void LongPiece_SwingsItsNearerEndTowardThePull(float yaw, float pull, float settled)
        {
            Vector3 toward = Quaternion.Euler(0f, pull, 0f) * Vector3.forward;
            DragSwing swing = new();
            swing.Begin(yaw, toward);
            float rate = 0f;
            for (int i = 0; i < 200; i++)
            {
                swing.Pull(yaw, toward);
                float next = swing.Step(yaw, 0.01f);
                float rateNow = Mathf.DeltaAngle(yaw, next) / 0.01f;
                Assert.LessOrEqual(Mathf.Abs(rateNow - rate), DragSwing.MaxRate * 0.25f, "It gathers and loses speed, it doesn't jump");
                (yaw, rate) = (next, rateNow);
            }

            Assert.Less(Mathf.Abs(Mathf.DeltaAngle(yaw, settled)), 0.5f);
        }

        [Test]
        public void LongPiece_PulledToAndFro_TurnsSmoothly()
        {
            // As by a wall, where what it heads for changes from frame to frame, and square to it, where its two ends are as near.
            DragSwing swing = new();
            swing.Begin(0f, Vector3.forward);
            float yaw = 0f, turned = 0f;
            for (int i = 0; i < 120; i++)
            {
                swing.Pull(yaw, Quaternion.Euler(0f, 90f + (i % 2 == 0 ? 15f : -15f), 0f) * Vector3.forward);
                float next = swing.Step(yaw, 1f / 60f);
                Assert.Greater(next, yaw - 0.7f, "It doesn't shake back and forth");
                turned += Mathf.Abs(next - yaw);
                yaw = next;
            }

            Assert.AreEqual(90f, yaw, 6f);
            Assert.Less(turned, 150f);
        }

        [Test]
        public void Registry_ListsWhatIsBeingDragged()
        {
            object dragger = new(), target = new();
            DragRegistry.Clear();
            DragRegistry.OnDraggerChanged(target, null, dragger);

            CollectionAssert.AreEquivalent(new[] { target }, DragRegistry.Targets);

            DragRegistry.OnDraggerChanged(target, dragger, null);
            CollectionAssert.IsEmpty(DragRegistry.Targets);
        }

        private sealed class StubTarget : IDragTarget
        {
            public bool Dragged { get; set; }
            public FishNet.Object.NetworkObject DraggerObject => null;
            public HandSide DraggerHand => HandSide.Right;
            public GameObject GetGameObject() => null;
            public Vector3 FootprintPosition => Vector3.zero;
            public bool CanBeDraggedBy(Transform dragger) => true;
            public bool IsInStartCone(Transform dragger) => true;
            public void ServerSetDrag(bool drag, Transform dragger, HandSide hand = HandSide.Right) => Dragged = drag;
        }

        /// <summary>A machine that can be carried off, with no rope to drag it by.</summary>
        private sealed class LooseMachine : MonoBehaviour, IMovableTileObject
        {
        }

        private static DragEndInputs Healthy() => new()
        {
            DraggerCanAct = true,
        };
    }
}
