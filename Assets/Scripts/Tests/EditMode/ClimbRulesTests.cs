using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>Climbing's rules (catalog U45, <see cref="ClimbRules"/>): who may climb, where they land, and what height never gives.</summary>
    public sealed class ClimbRulesTests
    {
        private const float TableTop = 0.75f;
        private const float BodyRadius = 0.25f;

        [Test]
        public void AStandingBodyClimbs()
        {
            Assert.AreEqual(ClimbRefusal.None, ClimbRules.Check(new ClimbingBody { State = BodyState.Locomotion }));
        }

        [TestCase(BodyState.Seated)]
        [TestCase(BodyState.Crawling)]
        [TestCase(BodyState.Staggered)]
        [TestCase(BodyState.Ragdoll)]
        [TestCase(BodyState.Unconscious)]
        [TestCase(BodyState.Dead)]
        public void ABodyNotOnItsFeetDoesNot(BodyState state)
        {
            Assert.AreEqual(ClimbRefusal.NotStanding, ClimbRules.Check(new ClimbingBody { State = state }));
        }

        [Test]
        public void AFloatingOrBusyBodyDoesNot()
        {
            Assert.AreEqual(ClimbRefusal.Floating, ClimbRules.Check(new ClimbingBody { Floats = true }));
            Assert.AreEqual(ClimbRefusal.Busy, ClimbRules.Check(new ClimbingBody { Drags = true }), "drags");
            Assert.AreEqual(ClimbRefusal.Busy, ClimbRules.Check(new ClimbingBody { IsDragged = true }), "is dragged");
            Assert.AreEqual(ClimbRefusal.Busy, ClimbRules.Check(new ClimbingBody { CarriesMachine = true }), "carries a machine");
        }

        [Test]
        public void CuffedTakesTwiceAsLong()
        {
            Assert.AreEqual(2f, ClimbRules.Seconds(2f, false));
            Assert.AreEqual(4f, ClimbRules.Seconds(2f, true));
        }

        [Test]
        public void TablesCratesAndTanksAreClimbedAndTallOrLowThingsAreNot()
        {
            Assert.IsTrue(ClimbRules.IsClimbHeight(TableTop), "table");
            Assert.IsTrue(ClimbRules.IsClimbHeight(0.73f), "crate");
            Assert.IsTrue(ClimbRules.IsClimbHeight(0.65f), "fuel tank");
            Assert.IsFalse(ClimbRules.IsClimbHeight(0.17f), "a connector port is stepped over");
            Assert.IsFalse(ClimbRules.IsClimbHeight(0.99f), "disposal bin");
            Assert.IsFalse(ClimbRules.IsClimbHeight(1.72f), "locker");
        }

        [Test]
        public void OnTheFloorAStepIsAStep()
        {
            Assert.AreEqual(ClimbRules.StepHeight, ClimbRules.StepOffset(0f));
            Assert.AreEqual(ClimbRules.StepHeight, ClimbRules.StepOffset(0.17f), "on a connector port");
            Assert.AreEqual(ClimbRules.StepHeight, ClimbRules.StepOffset(-0.1f), "a little under the deck");
        }

        [Test]
        public void FromACrateOrATankATableIsAStepButABinNeverIs()
        {
            Assert.GreaterOrEqual(0.73f + ClimbRules.StepOffset(0.73f), TableTop, "crate to table");
            Assert.GreaterOrEqual(0.65f + ClimbRules.StepOffset(0.65f), TableTop, "tank to table");
            Assert.Less(TableTop + ClimbRules.StepOffset(TableTop), 0.99f, "table to disposal bin");
        }

        [Test]
        public void SteppingUpNeverPassesTheHighestStand()
        {
            for (float feet = ClimbRules.StepHeight + 0.01f; feet < 2.5f; feet += 0.01f)
            {
                float step = ClimbRules.StepOffset(feet);
                Assert.GreaterOrEqual(step, 0f, $"from {feet}");
                Assert.LessOrEqual(feet + step, Mathf.Max(feet, ClimbRules.HighestStand) + 0.0001f, $"from {feet}");
            }
        }

        [Test]
        public void FeetOnATableAreOffTheFloor()
        {
            Assert.IsTrue(ClimbRules.IsOffFloor(TableTop));
            Assert.IsFalse(ClimbRules.IsOffFloor(0f));
            Assert.IsFalse(ClimbRules.IsOffFloor(0.17f), "a low fitting still gets wet");
        }

        [Test]
        public void AShotFromATableStartsNoHigherThanFromTheFloor()
        {
            const float Eye = 1.5f;
            Vector3 origin = ClimbRules.ShotOrigin(new Vector3(3f, TableTop + Eye, -2f), Eye);
            Assert.AreEqual(new Vector3(3f, Eye, -2f), origin);

            Vector3 standing = new(0f, Eye, 0f);
            Assert.AreEqual(standing, ClimbRules.ShotOrigin(standing, Eye), "from the floor nothing changes");
            Vector3 lying = new(0f, 0.3f, 0f);
            Assert.AreEqual(lying, ClimbRules.ShotOrigin(lying, Eye), "nor lower down");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AThrowFromATableLeavesNoHigherThanAnOverhandOneFromTheFloor(bool underhand)
        {
            Vector3 floor = ThrowRules.ReleasePoint(Vector3.zero, Vector3.forward, false, underhand);
            Assert.AreEqual(floor, ClimbRules.ThrowRelease(floor, ThrowRules.ReleaseHeight), "from the floor nothing changes");

            Vector3 table = ThrowRules.ReleasePoint(Vector3.up * TableTop, Vector3.forward, false, underhand);
            Assert.LessOrEqual(ClimbRules.ThrowRelease(table, ThrowRules.ReleaseHeight).y, ThrowRules.ReleaseHeight + 0.0001f);
        }

        [Test]
        public void TheNearestSpotComesFirstAndAllStayInsideTheEdges()
        {
            Vector2 body = new(0.1f, -0.9f);
            List<Vector2> spots = Spots(body, new Vector2(0.5f, 0.5f));
            Assert.AreEqual(0.1f, spots[0].x, 0.0001f);
            Assert.AreEqual(-0.25f, spots[0].y, 0.0001f);
            Assert.AreEqual(10, spots.Count, "the nearest point and nine fixed ones");
            for (int i = 0; i < spots.Count; i++)
            {
                Assert.LessOrEqual(Mathf.Abs(spots[i].x), 0.2501f);
                Assert.LessOrEqual(Mathf.Abs(spots[i].y), 0.2501f);
                Assert.IsTrue(i == 0 || (spots[i] - body).sqrMagnitude >= (spots[i - 1] - body).sqrMagnitude, "nearest first");
            }
        }

        [Test]
        public void ANarrowTopIsStoodOnInTheMiddle()
        {
            List<Vector2> spots = Spots(new Vector2(1f, 0.4f), new Vector2(0.2f, 0.2f));
            Assert.AreEqual(1, spots.Count);
            Assert.AreEqual(Vector2.zero, spots[0]);
        }

        [Test]
        public void AskingAgainForgetsTheLastTop()
        {
            List<Vector2> spots = new() { new Vector2(9f, 9f) };
            ClimbRules.LandingSpots(Vector2.zero, new Vector2(0.5f, 0.5f), BodyRadius, spots);
            Assert.IsFalse(spots.Contains(new Vector2(9f, 9f)));
        }

        [TestCase(0.1f, -0.9f, 0.1f, -0.5f, 0f, -1f)]
        [TestCase(-1.2f, 0.3f, -0.5f, 0.28f, -1f, 0f)]
        [TestCase(0.8f, 0.7f, 0.5f, 0.28f, 1f, 0f)]
        public void TheEdgeToClimbIsTheOneInFrontAndNotItsCorner(float x, float y, float edgeX, float edgeY, float outX, float outY)
        {
            Vector2 edge = ClimbRules.NearestEdge(new Vector2(x, y), new Vector2(0.5f, 0.5f), out Vector2 outward);
            Assert.Less((edge - new Vector2(edgeX, edgeY)).magnitude, 0.001f, $"{edge}");
            Assert.AreEqual(new Vector2(outX, outY), outward);
        }

        [Test]
        public void OffACornerTheOtherSideIsTheOneThatMeetsIt()
        {
            Vector2 half = new(0.5f, 0.5f);
            Vector2 body = new(-1f, -0.8f);
            ClimbRules.NearestEdge(body, half, out Vector2 nearer);
            Assert.AreEqual(Vector2.left, nearer);
            Vector2 edge = ClimbRules.NearestEdge(body, half, out Vector2 other, otherSide: true);
            Assert.AreEqual(Vector2.down, other);
            Assert.AreEqual(-0.5f, edge.y, 0.0001f);
            Assert.AreEqual(-0.28f, edge.x, 0.0001f);
        }

        [Test]
        public void AClimbBeginsFromTheNextTileButNoFurther()
        {
            Vector2 half = new(0.5f, 0.5f);
            Assert.IsTrue(ClimbRules.IsInReach(new Vector2(0f, -1f), half), "the middle of the next tile");
            Assert.IsTrue(ClimbRules.IsInReach(new Vector2(1f, 1f), half), "the tile at the corner");
            Assert.IsFalse(ClimbRules.IsInReach(new Vector2(0f, -1.6f), half), "past the next tile");
        }

        private static List<Vector2> Spots(Vector2 body, Vector2 halfSize)
        {
            List<Vector2> spots = new();
            ClimbRules.LandingSpots(body, halfSize, BodyRadius, spots);
            return spots;
        }
    }
}
