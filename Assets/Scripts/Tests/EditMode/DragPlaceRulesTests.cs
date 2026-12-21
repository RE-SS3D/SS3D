using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using NUnit.Framework;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests
{
    /// <summary>
    /// Placing what a body drags (after /tg/'s <c>Move_Pulled</c>, <see cref="DragPlaceRules"/>): which click places, the way
    /// the dragged thing takes to the clicked tile (round the dragger when it is on the other side), the slide onto the tile's
    /// middle, and the rope that then leaves it there (<see cref="RopeDrag.Place"/>).
    /// </summary>
    public sealed class DragPlaceRulesTests
    {
        private const float Step = 0.02f;

        private static readonly Func<Vector2Int, bool> AllOpen = _ => true;

        private GameObject _target;
        private GameObject _dragger;

        [TearDown]
        public void TearDown()
        {
            if (_target != null) Object.DestroyImmediate(_target);
            if (_dragger != null) Object.DestroyImmediate(_dragger);
        }

        [Test]
        public void ATileIsTheNearestWholeNumberOnTheDeck()
        {
            Assert.That(DragPlaceRules.TileOf(new Vector3(2.4f, 5f, -0.6f)), Is.EqualTo(new Vector2Int(2, -1)));
            Assert.That(DragPlaceRules.TileMiddle(new Vector2Int(2, -1), 0.3f), Is.EqualTo(new Vector3(2f, 0.3f, -1f)));
        }

        [Test]
        public void TheClickedTileIsTheDraggersOrOneNextToIt()
        {
            Vector2Int dragger = new(4, 4);
            Assert.That(DragPlaceRules.IsWithinReach(dragger, new Vector2Int(5, 3)), Is.True, "diagonally next to it");
            Assert.That(DragPlaceRules.IsWithinReach(dragger, dragger), Is.True);
            Assert.That(DragPlaceRules.IsWithinReach(dragger, new Vector2Int(6, 4)), Is.False, "two tiles off");
        }

        [Test]
        public void OnlyAClickOnTheFloorUnderfootPlaces()
        {
            Assert.That(DragPlaceRules.IsOnFloor(0.05f, 0f), Is.True);
            Assert.That(DragPlaceRules.IsOnFloor(0.9f, 0f), Is.False, "a table top, or a wall");
        }

        [Test]
        public void SomethingDenseIsNeverPutOnTheDraggersTileButAnItemMayBe()
        {
            Vector2Int dragger = new(0, 0);
            Vector3 from = new(1f, 0f, 0f);
            Assert.That(DragPlaceRules.MayPlace(dragger, dragger, true, from, Vector3.zero), Is.False, "a body or furniture");
            Assert.That(DragPlaceRules.MayPlace(dragger, dragger, false, from, Vector3.zero), Is.True, "an item, at their feet");
        }

        [Test]
        public void SomethingAlreadyInTheTilesMiddleHasNowhereToGo()
        {
            Vector2Int tile = new(1, 0);
            Vector3 middle = new(1f, 0f, 0f);
            Assert.That(DragPlaceRules.MayPlace(tile, Vector2Int.zero, true, new Vector3(1.02f, 0.4f, 0f), middle), Is.False);
            Assert.That(DragPlaceRules.MayPlace(tile, Vector2Int.zero, true, new Vector3(1.3f, 0f, 0f), middle), Is.True);
        }

        [Test]
        public void ItGoesStraightToTheClickedTileWhenTheDraggerIsntInTheWay()
        {
            List<Vector3> route = new();
            Vector3 destination = new(-1f, 0f, 1f);
            Assert.That(DragPlaceRules.TryRoute(new Vector3(-1f, 0f, 0.2f), Vector3.zero, destination, AllOpen, route), Is.True);
            Assert.That(route, Is.EqualTo(new[] { destination }));

            Assert.That(DragPlaceRules.TryRoute(new Vector3(-2f, 0f, -0.3f), Vector3.zero, destination, AllOpen, route), Is.True);
            Assert.That(route, Is.EqualTo(new[] { destination }), "the clicked tile itself, not a tile toward it");
        }

        [Test]
        public void SomethingOnTheFarSideGoesRoundTheDragger()
        {
            List<Vector3> route = new();
            Vector3 from = new(-1f, 0f, 0f);
            Vector3 behind = new(1f, 0f, 0f);
            Assert.That(DragPlaceRules.TryRoute(from, Vector3.zero, behind, AllOpen, route), Is.True);

            Assert.That(route.Count, Is.GreaterThan(1), "not straight through the dragger");
            Assert.That(route[route.Count - 1], Is.EqualTo(behind));
            Assert.That(ClosestApproach(from, route, Vector3.zero), Is.GreaterThanOrEqualTo(DragPlaceRules.DraggerClearance - 0.001f));
            Assert.That(DragPlaceRules.RouteLength(from, route), Is.LessThan(3f), "round the near corners, not the whole ring");
        }

        [Test]
        public void ItGoesRoundTheSideThatIsFree()
        {
            List<Vector3> route = new();
            Func<Vector2Int, bool> wallToTheNorth = Taken(new Vector2Int(-1, 1), new Vector2Int(0, 1), new Vector2Int(1, 1));
            Assert.That(DragPlaceRules.TryRoute(new Vector3(-1f, 0f, 0f), Vector3.zero, new Vector3(1f, 0f, 0f), wallToTheNorth, route),
                Is.True);
            foreach (Vector3 corner in route)
            {
                Assert.That(corner.z, Is.LessThanOrEqualTo(0f), "south, away from the wall");
            }
        }

        [Test]
        public void ACornerNextToAWallIsNotCut()
        {
            List<Vector3> route = new();
            Vector3 north = new(0f, 0f, 1f);
            Func<Vector2Int, bool> wallNorthWest = Taken(new Vector2Int(-1, 1));
            Assert.That(DragPlaceRules.TryRoute(new Vector3(-1f, 0f, 0f), Vector3.zero, north, wallNorthWest, route), Is.True);
            Assert.That(route.Count, Is.GreaterThan(1), "straight from west to north would scrape the wall's corner");
            Assert.That(route[route.Count - 1], Is.EqualTo(north));
        }

        [Test]
        public void ThereIsNoPlacingOntoATakenTileOrWithNoWayRound()
        {
            List<Vector3> route = new();
            Vector3 from = new(-1f, 0f, 0f);
            Assert.That(DragPlaceRules.TryRoute(from, Vector3.zero, new Vector3(-1f, 0f, 1f), Taken(new Vector2Int(-1, 1)), route),
                Is.False, "a wall, a closed door or furniture in the clicked tile");

            Func<Vector2Int, bool> corridor = Taken(new Vector2Int(-1, 1), new Vector2Int(0, 1), new Vector2Int(1, 1),
                new Vector2Int(-1, -1), new Vector2Int(0, -1), new Vector2Int(1, -1));
            Assert.That(DragPlaceRules.TryRoute(from, Vector3.zero, new Vector3(1f, 0f, 0f), corridor, route), Is.False,
                "it can't pass the dragger in a corridor a tile wide");
            Assert.That(route, Is.Empty);
        }

        [Test]
        public void AnItemAtTheDraggersFeetMovesOffBeforeGoingRound()
        {
            List<Vector3> route = new();
            Vector3 from = new(0.3f, 0f, 0f);
            Vector3 west = new(-1f, 0f, 0f);
            Assert.That(DragPlaceRules.TryRoute(from, Vector3.zero, west, AllOpen, route), Is.True);
            Assert.That(ClosestApproach(from, route, Vector3.zero), Is.GreaterThanOrEqualTo(0.299f), "never nearer than it was");

            Assert.That(DragPlaceRules.TryRoute(new Vector3(1f, 0f, 0f), Vector3.zero, Vector3.zero, AllOpen, route), Is.True,
                "and an item may go onto the dragger's own tile");
        }

        [Test]
        public void APlacingSlidesOnTheDeckAtMostItsSpeedAndNeverPastTheMiddle()
        {
            Vector3 step = DragPlaceRules.Step(Vector3.zero, new Vector3(2f, 1f, 0f), 0.1f);
            Assert.That(step.magnitude, Is.EqualTo(DragPlaceRules.Speed * 0.1f).Within(1e-4f));
            Assert.That(step.y, Is.EqualTo(0f), "planar");
            Assert.That(DragPlaceRules.Step(Vector3.zero, new Vector3(0.01f, 0f, 0f), 1f), Is.EqualTo(new Vector3(0.01f, 0f, 0f)),
                "it stops in the middle");
            Assert.That(DragPlaceRules.Step(Vector3.zero, new Vector3(0.05f, 0f, 0f), 0.01f, eases: false).magnitude,
                Is.EqualTo(DragPlaceRules.Speed * 0.01f).Within(1e-4f), "and doesn't slow for a corner on the way");
        }

        [Test]
        public void EvenTheLongestPlacingsArriveBeforeTheyRunOutOfTime()
        {
            // A diagonal from the far corner of a tile, and round the dragger to its other side.
            Assert.That(Slide(new Vector3(-0.5f, 0f, -0.5f), new List<Vector3> { new(1f, 0f, 1f) }), Is.True);

            List<Vector3> round = new();
            DragPlaceRules.TryRoute(new Vector3(-1.4f, 0f, -0.4f), Vector3.zero, new Vector3(1f, 0f, 1f), AllOpen, round);
            Assert.That(Slide(new Vector3(-1.4f, 0f, -0.4f), round), Is.True);
        }

        [Test]
        public void TheRopeStretchesToLeaveAPlacingThereButNeverShortens()
        {
            Assert.That(DragPlaceRules.RopeAfter(0.8f, Vector3.zero, new Vector3(1.5f, 0f, 0f)), Is.EqualTo(1.5f).Within(1e-5f));
            Assert.That(DragPlaceRules.RopeAfter(0.8f, Vector3.zero, new Vector3(0.5f, 0f, 0f)), Is.EqualTo(0.8f),
                "a placing nearer the dragger leaves the rope slack");
            Assert.That(DragPlaceRules.RopeAfter(0.8f, Vector3.zero, new Vector3(3f, 0f, 0f)), Is.EqualTo(DragPlaceRules.MaxPlacedRope));
        }

        [Test]
        public void APlacingStopsWhenItArrivesOrRunsOutOfTime()
        {
            DragPlacing placing = new();
            List<Vector3> route = new() { new Vector3(1f, 0f, 0f) };
            placing.Begin(Vector3.zero, route, 0f);
            placing.Tick(new Vector3(0.5f, 0f, 0f), 0.1f);
            Assert.That(placing.Active, Is.True);
            placing.Tick(new Vector3(1f, 0.3f, 0.005f), 0.1f);
            Assert.That(placing.Active, Is.False, "there, whatever its height");

            placing.Begin(Vector3.zero, route, 0f);
            placing.Tick(Vector3.zero, DragPlaceRules.TimeLimit(1f));
            Assert.That(placing.Active, Is.False, "held back by something, it stops where it is");
        }

        [Test]
        public void APlacingTurnsForEachCornerOfItsWay()
        {
            DragPlacing placing = new();
            placing.Begin(new Vector3(-1f, 0f, 0f), new List<Vector3> { new(0f, 0f, 1f), new(1f, 0f, 0f) }, 0.4f);
            Assert.That(placing.Waypoint, Is.EqualTo(new Vector3(0f, 0.4f, 1f)), "the corner first, at its own height");

            placing.Tick(new Vector3(-0.2f, 0.4f, 0.85f), Step);
            Assert.That(placing.Waypoint, Is.EqualTo(new Vector3(1f, 0.4f, 0f)), "near the corner, it heads for the destination");
            Assert.That(placing.Active, Is.True);
        }

        [Test]
        public void PlacedFurnitureSlidesOntoTheTileAndStaysUntilTheDraggerWalksOff()
        {
            (Transform target, Transform dragger) = Spawn(new Vector3(-0.8f, 0f, 0f), Vector3.zero);
            RopeDrag rope = new();
            rope.Begin(target, dragger);
            Vector3 middle = new(-1f, 0f, -1f);

            rope.Place(target, dragger, new List<Vector3> { middle });
            Run(rope, target, dragger, DragPlaceRules.TimeLimit(1.5f));
            Assert.That(Vector3.Distance(target.position, middle), Is.LessThan(0.02f), "slid onto the diagonal tile");

            Run(rope, target, dragger, 1f);
            Assert.That(Vector3.Distance(target.position, middle), Is.LessThan(0.02f), "the rope doesn't pull it back");

            // Walking off, the stretched rope reels in again (owner, 2026-12-14: it stayed long and the locker trailed two tiles back).
            for (float t = 0f; t < 1.5f; t += Step)
            {
                dragger.position += new Vector3(1.5f * Step, 0f, 0f);
                rope.Advance(target, dragger, Step);
            }

            Vector3 apart = target.position - dragger.position;
            apart.y = 0f;
            Assert.That(apart.magnitude, Is.EqualTo(DragRules.FurnitureHoldGap).Within(0.02f),
                "and follows close behind once they walk off");
        }

        [Test]
        public void PlacedFurnitureGoesRoundTheDraggerToTheTileBehindThem()
        {
            (Transform target, Transform dragger) = Spawn(new Vector3(-1f, 0f, 0f), Vector3.zero);
            RopeDrag rope = new();
            rope.Begin(target, dragger);
            Vector3 behind = new(1f, 0f, 0f);
            List<Vector3> route = new();
            DragPlaceRules.TryRoute(target.position, dragger.position, behind, AllOpen, route);

            rope.Place(target, dragger, route);
            float closest = float.MaxValue;
            for (float t = 0f; t < DragPlaceRules.TimeLimit(DragPlaceRules.RouteLength(target.position, route)); t += Step)
            {
                rope.Advance(target, dragger, Step);
                closest = Mathf.Min(closest, Vector3.Distance(target.position, dragger.position));
            }

            Assert.That(Vector3.Distance(target.position, behind), Is.LessThan(0.02f), "on the tile behind the dragger");
            Assert.That(closest, Is.GreaterThan(0.5f), "having gone round them, not through them");
        }

        [Test]
        public void APlacedItemKeepsItsRopeUntilTheDraggerWalksOff()
        {
            (Transform target, Transform dragger) = Spawn(new Vector3(0.4f, 0.05f, 0f), Vector3.zero);
            RopeDrag rope = new(onPhysics: true);
            rope.Begin(target, dragger);
            rope.Place(target, dragger, new List<Vector3> { new(1f, 0f, 1f) });
            target.position = new Vector3(1f, 0.05f, 1f); // where physics pulls it

            Assert.That(Run(rope, target, dragger, 2f), Is.EqualTo(DragEndReason.None),
                "reeled in to a hand's length, the item would lag the rope and be let go");

            DragEndReason reason = DragEndReason.None;
            for (float seconds = 0f; reason == DragEndReason.None && seconds < 2f; seconds += Step)
            {
                dragger.position += new Vector3(-0.05f, 0f, 0f);
                reason = rope.Advance(target, dragger, Step);
            }

            Assert.That(reason, Is.EqualTo(DragEndReason.Snagged), "walking off, the rope reels in again (the item here never moves)");
        }

        [Test]
        public void PlacingPushesWithTheShovesReach()
        {
            InteractionClip placing = ((IInteraction)FormatterServices.GetUninitializedObject(typeof(DragPlaceInteraction))).Clip;
            Assert.That(InteractionAnimation.ChooseClip(placing, 0.2f), Is.EqualTo(InteractionAnimation.FloorPickup),
                "down to a body or an item on the floor");
            Assert.That(InteractionAnimation.ChooseClip(placing, 1f), Is.EqualTo(InteractionAnimation.Reach),
                "a locker at chest height");
            Assert.That(InteractionAnimation.ChooseClip(placing, 0.2f), Is.EqualTo(InteractionAnimation.ChooseClip(InteractionClip.Shove, 0.2f)));
        }

        private static Func<Vector2Int, bool> Taken(params Vector2Int[] tiles) => tile => Array.IndexOf(tiles, tile) < 0;

        /// <summary>The nearest a placing from <paramref name="from"/> along <paramref name="route"/> passes <paramref name="dragger"/>, planar.</summary>
        private static float ClosestApproach(Vector3 from, IReadOnlyList<Vector3> route, Vector3 dragger)
        {
            float closest = float.MaxValue;
            Vector3 at = from;
            foreach (Vector3 corner in route)
            {
                for (int i = 0; i <= 100; i++)
                {
                    Vector3 point = Vector3.Lerp(at, corner, i / 100f);
                    closest = Mathf.Min(closest, new Vector2(point.x - dragger.x, point.z - dragger.z).magnitude);
                }

                at = corner;
            }

            return closest;
        }

        /// <summary>Slides a point along <paramref name="route"/> as a placing moves furniture; true when it arrived before its time ran out.</summary>
        private static bool Slide(Vector3 from, IReadOnlyList<Vector3> route)
        {
            DragPlacing placing = new();
            placing.Begin(from, route, from.y);
            Vector3 position = from;
            while (placing.Active)
            {
                position += placing.Step(position, Step);
                placing.Tick(position, Step);
            }

            return DragPlaceRules.HasArrived(position, route[route.Count - 1]);
        }

        private static DragEndReason Run(RopeDrag rope, Transform target, Transform dragger, float seconds)
        {
            for (float t = 0f; t < seconds; t += Step)
            {
                DragEndReason reason = rope.Advance(target, dragger, Step);
                if (reason != DragEndReason.None)
                {
                    return reason;
                }
            }

            return DragEndReason.None;
        }

        private (Transform target, Transform dragger) Spawn(Vector3 target, Vector3 dragger)
        {
            _target = new GameObject("PlacedTarget");
            _target.transform.position = target;
            _dragger = new GameObject("Dragger");
            _dragger.transform.position = dragger;
            return (_target.transform, _dragger.transform);
        }
    }
}
