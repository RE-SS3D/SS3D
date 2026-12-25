using NUnit.Framework;
using SS3D.Systems.Interactions.UI;
using UnityEngine;

namespace EditorTests
{
    /// <summary>The radial wheel's layout and which verb a pointer means, by angle alone (the bible's #radial specimen, ported).</summary>
    public class RadialWheelRulesTests
    {
        private const float Band = (RadialWheelRules.HubRadius + (RadialWheelRules.Size * 0.5f)) * 0.5f;

        /// <summary>A point on the band at <paramref name="degrees"/> clockwise from straight up (panel space: y points down).</summary>
        private static Vector2 OnBand(float degrees)
        {
            float radians = degrees * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(radians), -Mathf.Cos(radians)) * Band;
        }

        [TestCase(1, 60f)]
        [TestCase(3, 60f)]
        [TestCase(6, 60f)]
        [TestCase(8, 45f)]
        [TestCase(12, 30f)]
        public void TheWedgeIsAnEvenShareOfTheWheelAndNeverWiderThanSixty(int count, float expected)
        {
            Assert.AreEqual(expected, RadialWheelRules.Spread(count), 0.001f);
        }

        [Test]
        public void NoVerbsStillGivesAUsableWedge()
        {
            Assert.AreEqual(RadialWheelRules.MaxSpread, RadialWheelRules.Spread(0));
        }

        [Test]
        public void VerbsAreSpreadEvenlyRoundTheWholeWheelFromStraightUp()
        {
            Assert.AreEqual(0f, RadialWheelRules.AngleOf(0, 4), 0.001f);
            Assert.AreEqual(90f, RadialWheelRules.AngleOf(1, 4), 0.001f);
            Assert.AreEqual(240f, RadialWheelRules.AngleOf(2, 3), 0.001f);
        }

        [Test]
        public void TheFirstVerbSitsAtTheTopOfTheBandAndTheNextOneClockwiseOfIt()
        {
            Vector2 first = RadialWheelRules.PetalOffset(0, 4);
            Assert.AreEqual(0f, first.x, 0.001f);
            Assert.AreEqual(-RadialWheelRules.OrbitRadius, first.y, 0.001f, "Straight up is negative y in panel space");

            Vector2 second = RadialWheelRules.PetalOffset(1, 4);
            Assert.AreEqual(RadialWheelRules.OrbitRadius, second.x, 0.001f);
            Assert.AreEqual(0f, second.y, 0.001f);
        }

        [Test]
        public void VerbsSitInTheMiddleOfTheBand()
        {
            Assert.That(RadialWheelRules.OrbitRadius, Is.GreaterThan(RadialWheelRules.HubRadius));
            Assert.That(RadialWheelRules.OrbitRadius, Is.LessThan(RadialWheelRules.Size * 0.5f));
            Assert.AreEqual(Band, RadialWheelRules.OrbitRadius, 0.5f);
        }

        [Test]
        public void TheHubPointsAtNoVerb()
        {
            Assert.AreEqual(-1, RadialWheelRules.VerbAt(Vector2.zero, 3));
            Assert.AreEqual(-1, RadialWheelRules.VerbAt(new Vector2(0f, -(RadialWheelRules.HubRadius - 1f)), 3));
            Assert.AreEqual(0, RadialWheelRules.VerbAt(new Vector2(0f, -(RadialWheelRules.HubRadius + 1f)), 3), "Just past the hub is a verb");
        }

        [TestCase(70f)]
        [TestCase(145f)]
        [TestCase(300f)]
        [TestCase(2000f)]
        [TestCase(100000f)]
        public void TheDirectionPicksTheVerbHoweverFarOutThePointerIs(float distance)
        {
            // Three verbs sit at 0, 120 and 240 degrees: straight up, down to the right and down to the left.
            Assert.AreEqual(0, RadialWheelRules.VerbAt(new Vector2(0f, -distance), 3));
            Assert.AreEqual(1, RadialWheelRules.VerbAt(new Vector2(distance * 0.866f, distance * 0.5f), 3));
            Assert.AreEqual(2, RadialWheelRules.VerbAt(new Vector2(-distance * 0.866f, distance * 0.5f), 3));
        }

        [Test]
        public void ThePointerReadThroughAWheelScaledToNothingPointsAtNoVerbNotAnIndexOutOfRange()
        {
            Assert.AreEqual(-1, RadialWheelRules.VerbAt(new Vector2(float.NaN, float.NaN), 3));
            Assert.AreEqual(-1, RadialWheelRules.VerbAt(new Vector2(float.PositiveInfinity, 0f), 3));
            Assert.AreEqual(-1, RadialWheelRules.VerbAt(new Vector2(float.NegativeInfinity, float.PositiveInfinity), 3));
        }

        [TestCase(0f, 0)]
        [TestCase(50f, 0)]
        [TestCase(70f, 1)]
        [TestCase(120f, 1)]
        [TestCase(190f, 2)]
        [TestCase(240f, 2)]
        [TestCase(290f, 2)]
        [TestCase(310f, 0)]
        [TestCase(350f, 0)]
        public void AVerbOwnsItsWholeSliceOfTheCircle(float degrees, int expected)
        {
            Assert.AreEqual(expected, RadialWheelRules.VerbAt(OnBand(degrees), 3));
        }

        // Owner report, 2026-12-25: a wheel with one verb had it lit with the pointer below the wheel.
        [TestCase(1, 0f, 0)]
        [TestCase(1, 55f, 0)]
        [TestCase(1, 305f, 0)]
        [TestCase(1, 65f, -1)]
        [TestCase(1, 180f, -1)]
        [TestCase(1, 295f, -1)]
        [TestCase(2, 55f, 0)]
        [TestCase(2, 90f, -1)]
        [TestCase(2, 125f, 1)]
        [TestCase(2, 270f, -1)]
        public void ADirectionNowhereNearAVerbPicksNone(int count, float degrees, int expected)
        {
            Assert.AreEqual(expected, RadialWheelRules.VerbAt(OnBand(degrees), count));
        }

        [Test]
        public void ThreeVerbsOrMoreLeaveNoDirectionEmpty()
        {
            for (int count = 3; count <= 12; count++)
            {
                for (float degrees = 0f; degrees < 360f; degrees += 1f)
                {
                    Assert.That(RadialWheelRules.VerbAt(OnBand(degrees), count), Is.InRange(0, count - 1), $"{degrees} degrees of {count}");
                }
            }
        }

        [Test]
        public void LettingGoPicksOnlyOnTheRingAndOnlyAfterThePointerMoved()
        {
            Vector2 up = OnBand(0f);
            Assert.AreEqual(0, RadialWheelRules.VerbReleasedOn(up, Vector2.zero, 3));
            Assert.AreEqual(-1, RadialWheelRules.VerbReleasedOn(Vector2.zero, up, 3), "The hub");
            Assert.AreEqual(-1, RadialWheelRules.VerbReleasedOn(up * 4f, Vector2.zero, 3), "Far off the ring it was a look");
            Assert.AreEqual(-1, RadialWheelRules.VerbReleasedOn(up, up, 3), "A wheel pushed in at an edge opens under a still pointer");
            Assert.AreEqual(-1, RadialWheelRules.VerbReleasedOn(up, up + new Vector2(30f, 0f), 3), "and a small look there picks nothing");
        }

        [Test]
        public void ThePointedVerbIsTheOneAtThePetalsOwnSpot()
        {
            for (int count = 1; count <= 12; count++)
            {
                for (int index = 0; index < count; index++)
                {
                    Vector2 spot = RadialWheelRules.PetalOffset(index, count);
                    Assert.AreEqual(index, RadialWheelRules.VerbAt(spot, count), $"verb {index} of {count}");
                    Assert.AreEqual(index, RadialWheelRules.VerbAt(spot * 20f, count), $"verb {index} of {count}, far out");
                }
            }
        }

        [Test]
        public void AWheelWithNoVerbsHasNothingToPick()
        {
            Assert.AreEqual(-1, RadialWheelRules.VerbAt(OnBand(0f), 0));
        }

        [Test]
        public void AQuickRightClickLeavesTheMenuUpAndALongHoldTakesItDown()
        {
            Assert.IsTrue(RadialWheelRules.StaysOpenOnRelease(0.05f));
            Assert.IsTrue(RadialWheelRules.StaysOpenOnRelease(RadialWheelRules.ClickSeconds - 0.01f));
            Assert.IsFalse(RadialWheelRules.StaysOpenOnRelease(RadialWheelRules.ClickSeconds));
            Assert.IsFalse(RadialWheelRules.StaysOpenOnRelease(2f));
        }
    }
}
