using NUnit.Framework;
using SS3D.Systems.Entities.Dragging;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// Dragging loose items and the Ctrl+click that starts it: the click classification, which items may be taken on a
    /// rope, the start reach, the shared rope step furniture and items both use (<see cref="RopeDrag"/>), and the item's
    /// pull on physics (reeled in to a hand's length, so the arm reaches toward it).
    /// </summary>
    public sealed class ItemDragTests
    {
        private GameObject _target;
        private GameObject _dragger;

        [TearDown]
        public void TearDown()
        {
            if (_target != null) Object.DestroyImmediate(_target);
            if (_dragger != null) Object.DestroyImmediate(_dragger);
        }

        [Test]
        public void ADragOnAnItemIsNeverWhatAPlainClickRuns()
        {
            Assert.That(new MenuOnlyDragInteraction(null), Is.InstanceOf<SS3D.Interactions.Interfaces.IMenuOnlyInteraction>(),
                "or an item out of grab reach, or too heavy to lift, is dragged by a click that meant to pick it up");
            Assert.That(new MenuOnlyDragInteraction(null), Is.InstanceOf<DragInteraction>(),
                "it is still the drag entry: Ctrl + click and the menu find it by type");
            Assert.That(new DragInteraction(null), Is.Not.InstanceOf<SS3D.Interactions.Interfaces.IMenuOnlyInteraction>(),
                "furniture keeps its click");
        }

        [TestCase(false, false, false)]
        [TestCase(false, false, true)]
        [TestCase(false, true, false)]
        [TestCase(false, true, true)]
        public void WithoutTheModifierItIsAnOrdinaryClick(bool modifier, bool dragging, bool offered)
        {
            Assert.That(DragRules.ClassifyClick(modifier, dragging, offered), Is.EqualTo(DragClick.NotADragClick));
        }

        [Test]
        public void TheModifierStartsTheDragTheTargetOffers()
        {
            Assert.That(DragRules.ClassifyClick(true, false, true), Is.EqualTo(DragClick.Start));
        }

        [Test]
        public void TheModifierOnNothingDraggableDoesNothingRatherThanFallingThrough()
        {
            Assert.That(DragRules.ClassifyClick(true, false, false), Is.EqualTo(DragClick.Nothing),
                "a click that was meant to drag must not pick the item up or open the door");
        }

        [TestCase(false, TestName = "Ctrl + click while dragging lets go, with the cursor on nothing draggable")]
        [TestCase(true, TestName = "Ctrl + click while dragging lets go, with the cursor on something draggable")]
        public void TheModifierWhileDraggingLetsGo(bool offered)
        {
            Assert.That(DragRules.ClassifyClick(true, true, offered, onDraggedPerson: true), Is.EqualTo(DragClick.Tighten),
                "On the person you drag it takes a tighter grip (main-hud.md §7)");
            Assert.That(DragRules.ClassifyClick(true, true, offered), Is.EqualTo(DragClick.Release),
                "one drag per body, so a second grab is a let-go first");
        }

        [TestCase(true, false, false, true, TestName = "A loose item nobody drags can be taken")]
        [TestCase(false, false, false, false, TestName = "An item in a hand or container cannot")]
        [TestCase(true, true, false, false, TestName = "An item fixed in place cannot (a planted charge)")]
        [TestCase(true, false, true, false, TestName = "An item someone else drags cannot")]
        public void OnlyALooseFreeItemCanBeTakenOnARope(bool loose, bool fixedInPlace, bool draggedByAnother, bool expected)
        {
            Assert.That(DragRules.MayDragItem(loose, fixedInPlace, draggedByAnother), Is.EqualTo(expected));
        }

        [TestCase(0f, 0f, 3f, 0f, true)]
        [TestCase(0f, 0f, 3.1f, 0f, false)]
        [TestCase(1f, 1f, 1f, 3.9f, true)]
        [TestCase(1f, 1f, 1f, 4.1f, false)]
        public void StartingNeedsTheBodyWithinThreeMetresOnTheDeck(float dx, float dz, float tx, float tz, bool expected)
        {
            Assert.That(DragRules.IsWithinStartDistance(new Vector3(dx, 0f, dz), new Vector3(tx, 0f, tz)), Is.EqualTo(expected));
        }

        [Test]
        public void HeightDoesNotCountTowardTheStartReach()
        {
            Assert.That(DragRules.IsWithinStartDistance(Vector3.zero, new Vector3(1f, 40f, 0f)), Is.True);
        }

        [Test]
        public void TheRopeDragsATargetPastItsLengthAndLeavesASlackOneAlone()
        {
            (Transform target, Transform dragger) = Spawn(new Vector3(2f, 0f, 0f), Vector3.zero);
            RopeDrag rope = new();
            rope.Begin(target, dragger);

            Assert.That(rope.Advance(target, dragger, 0.02f), Is.EqualTo(DragEndReason.None));
            Assert.That(target.position.x, Is.EqualTo(2f - (DragRules.FurnitureCatchUpSpeed * 0.02f)).Within(1e-3f),
                "picked up two metres off, it comes at the catch-up speed instead of jumping to the rope's end");

            float at = target.position.x;
            dragger.position = new Vector3(1f, 0f, 0f);
            rope.Advance(target, dragger, 0.02f);
            Assert.That(target.position.x, Is.EqualTo(at).Within(1e-3f), "a slack rope never pushes the target");
        }

        [Test]
        public void TheRopeReelsFurnitureInCloseBehindTheDragger()
        {
            (Transform target, Transform dragger) = Spawn(new Vector3(1.4f, 0f, 0f), Vector3.zero);
            RopeDrag rope = new();
            rope.Begin(target, dragger);

            for (int i = 0; i < 50; i++)
            {
                dragger.position += new Vector3(-1.5f * 0.02f, 0f, 0f);
                Assert.That(rope.Advance(target, dragger, 0.02f), Is.EqualTo(DragEndReason.None));
            }

            // No colliders here, so nothing reaches past the pivot: the rope ends at the hand's room alone (owner, 2026-12-14).
            Assert.That(target.position.x - dragger.position.x, Is.EqualTo(DragRules.FurnitureHoldGap).Within(1e-3f),
                "a second of walking later it follows close behind");
        }

        [Test]
        public void TheRopeTrailsOnTheDeckAndNeverLiftsTheTarget()
        {
            (Transform target, Transform dragger) = Spawn(new Vector3(1f, 0.3f, 0f), new Vector3(-3f, 1f, 0f));
            RopeDrag rope = new();
            rope.Begin(target, dragger);

            rope.Advance(target, dragger, 0.02f);

            Assert.That(target.position.y, Is.EqualTo(0.3f).Within(1e-4f));
        }

        [Test]
        public void TheRopeOfAnItemOnPhysicsLeavesItsTransformAloneAndEndsTheSameWay()
        {
            (Transform target, Transform dragger) = Spawn(new Vector3(2f, 0.05f, 0f), Vector3.zero);
            RopeDrag rope = new(onPhysics: true);
            rope.Begin(target, dragger);

            Assert.That(rope.Advance(target, dragger, 0.02f), Is.EqualTo(DragEndReason.None));
            Assert.That(target.position, Is.EqualTo(new Vector3(2f, 0.05f, 0f)), "physics moves it, not the rope");

            Object.DestroyImmediate(dragger.gameObject);
            Assert.That(rope.Advance(target, dragger, 0.02f), Is.EqualTo(DragEndReason.Despawned));
        }

        [Test]
        public void TheRopeOfAnItemReelsInToAnArmsLengthAtASetSpeed()
        {
            Assert.That(DragRules.ItemRestDistance(2f, 0.1f), Is.EqualTo(2f - (DragRules.ReelSpeed * 0.1f)).Within(1e-5f));
            Assert.That(DragRules.ItemRestDistance(DragRules.ItemHoldDistance, 1f), Is.EqualTo(DragRules.ItemHoldDistance),
                "and stops there");
            Assert.That(DragRules.ItemRestDistance(0.1f, 1f), Is.EqualTo(DragRules.ItemHoldDistance),
                "an item picked up closer than that settles at it too, the rope never pushes it");
        }

        [Test]
        public void AnItemSnaggedBehindSomethingIsLetGoAfterAShortWalk()
        {
            (Transform target, Transform dragger) = Spawn(new Vector3(0.4f, 0f, 0f), Vector3.zero);
            RopeDrag rope = new(onPhysics: true);
            rope.Begin(target, dragger);
            dragger.position = new Vector3(-2f, 0f, 0f);

            float seconds = 0f;
            DragEndReason reason = DragEndReason.None;
            while (reason == DragEndReason.None && seconds < 2f)
            {
                reason = rope.Advance(target, dragger, 0.02f);
                seconds += 0.02f;
            }

            Assert.That(reason, Is.EqualTo(DragEndReason.Snagged), "the item stayed put while the dragger walked off");
            Assert.That(seconds, Is.InRange(DragRules.ItemBreakSeconds - 0.03f, DragRules.ItemBreakSeconds + 0.1f),
                "well inside the second furniture is given");
        }

        [Test]
        public void AnItemTheRopeKeepsUpWithIsNotLetGo()
        {
            (Transform target, Transform dragger) = Spawn(new Vector3(0.4f, 0f, 0f), Vector3.zero);
            RopeDrag rope = new(onPhysics: true);
            rope.Begin(target, dragger);
            dragger.position = new Vector3(-0.2f, 0f, 0f);

            for (int i = 0; i < 150; i++)
            {
                Assert.That(rope.Advance(target, dragger, 0.02f), Is.EqualTo(DragEndReason.None));
            }
        }

        [Test]
        public void ATakenUpItemFarOffIsNotLetGoWhileTheRopeReelsItIn()
        {
            (Transform target, Transform dragger) = Spawn(new Vector3(2.8f, 0f, 0f), Vector3.zero);
            RopeDrag rope = new(onPhysics: true);
            rope.Begin(target, dragger);

            Assert.That(rope.Advance(target, dragger, 0.02f), Is.EqualTo(DragEndReason.None),
                "the rope starts as long as the item is far, so it isn't lagging");
        }

        [Test]
        public void ASlackRopePullsAnItemNotAtAll()
        {
            Assert.That(DragRules.ItemPullAcceleration(new Vector3(2f, 0f, 0f), Vector3.zero, new Vector3(1f, 0f, 0f)),
                Is.EqualTo(Vector3.zero), "friction slows it, the rope doesn't");
        }

        [Test]
        public void ATautRopePullsAnItemTowardTheTetherAndStaysOnTheFloor()
        {
            Vector3 pull = DragRules.ItemPullAcceleration(Vector3.zero, new Vector3(0.1f, 0.5f, 0f), new Vector3(0f, -3f, 0f));

            Assert.That(pull.x, Is.GreaterThan(0f), "toward the tether");
            Assert.That(pull.y, Is.EqualTo(0f), "gravity and the floor own the vertical, the item is never lifted or pushed down");
        }

        [Test]
        public void ARopeKeepsAnItemUpWithADraggerWalkingAway()
        {
            Vector3 walking = new(0f, 0f, -2f);

            Vector3 behind = DragRules.ItemPullAcceleration(walking, new Vector3(0f, 0f, -0.01f), Vector3.zero);
            Vector3 level = DragRules.ItemPullAcceleration(walking, new Vector3(0f, 0f, -0.01f), walking);

            Assert.That(behind.z, Is.LessThan(0f), "at rest it is pulled up to the dragger's speed");
            Assert.That(Mathf.Abs(level.z), Is.LessThan(Mathf.Abs(behind.z) * 0.1f), "already going their speed, it is hardly pulled");
        }

        [Test]
        public void TheRopeNeverPullsAnItemHarderThanTheLimit()
        {
            Vector3 pull = DragRules.ItemPullAcceleration(new Vector3(0f, 0f, 2.5f), new Vector3(2f, 0f, 2f), new Vector3(-5f, 0f, 0f));

            Assert.That(pull.magnitude, Is.LessThanOrEqualTo(DragRules.ItemPullMaxAcceleration + 1e-3f));
        }

        [Test]
        public void FurnitureAndBodiesAreNotReachedByHand()
        {
            Assert.That(((IDragTarget)new UnheldTarget()).ReachedByHand, Is.False, "furniture and bodies keep their own way");
        }

        [Test]
        public void ADraggerThatIsGoneEndsTheDragWithoutMovingTheTarget()
        {
            (Transform target, Transform dragger) = Spawn(new Vector3(1f, 0f, 0f), Vector3.zero);
            RopeDrag rope = new();
            rope.Begin(target, dragger);
            Object.DestroyImmediate(dragger.gameObject);

            Assert.That(rope.Advance(target, dragger, 0.02f), Is.EqualTo(DragEndReason.Despawned));
            Assert.That(target.position, Is.EqualTo(new Vector3(1f, 0f, 0f)));
        }

        private sealed class UnheldTarget : IDragTarget
        {
            public bool Dragged => false;
            public FishNet.Object.NetworkObject DraggerObject => null;
            public SS3D.Systems.Inventory.Containers.HandSide DraggerHand => SS3D.Systems.Inventory.Containers.HandSide.Right;
            public GameObject GetGameObject() => null;
            public Vector3 FootprintPosition => Vector3.zero;
            public bool CanBeDraggedBy(Transform dragger) => false;
            public bool IsInStartCone(Transform dragger) => false;
            public void ServerSetDrag(bool drag, Transform dragger, SS3D.Systems.Inventory.Containers.HandSide hand = SS3D.Systems.Inventory.Containers.HandSide.Right) { }
        }

        private (Transform target, Transform dragger) Spawn(Vector3 target, Vector3 dragger)
        {
            _target = new GameObject("DraggedItem");
            _target.transform.position = target;
            _dragger = new GameObject("Dragger");
            _dragger.transform.position = dragger;
            return (_target.transform, _dragger.transform);
        }
    }
}
