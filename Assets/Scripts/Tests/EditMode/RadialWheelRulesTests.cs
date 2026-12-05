using NUnit.Framework;
using SS3D.Systems.Interactions.UI;
using UnityEngine;

namespace EditorTests
{
    /// <summary>The radial wheel's layout and what a click on it means (the bible's #radial specimen, ported).</summary>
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
        public void TheHubIsTheHubAndNotAVerb()
        {
            Assert.AreEqual(RadialWheelRegion.Hub, RadialWheelRules.Classify(Vector2.zero, 3, out int verb));
            Assert.AreEqual(-1, verb);
            Assert.AreEqual(RadialWheelRegion.Hub, RadialWheelRules.Classify(new Vector2(0f, -(RadialWheelRules.HubRadius - 1f)), 3, out _));
        }

        [Test]
        public void PastTheRimIsOutsideTheWheelAndNotAVerb()
        {
            Assert.AreEqual(RadialWheelRegion.Outside, RadialWheelRules.Classify(new Vector2(0f, -(RadialWheelRules.Size * 0.5f) - 1f), 3, out int verb));
            Assert.AreEqual(-1, verb);

            // The wheel's box has corners the disc does not: a click there is off the wheel.
            Assert.AreEqual(RadialWheelRegion.Outside, RadialWheelRules.Classify(new Vector2(130f, 130f), 3, out _));
        }

        [Test]
        public void ThePointerReadThroughAWheelScaledToNothingIsOutsideNotAnIndexOutOfRange()
        {
            Assert.AreEqual(RadialWheelRegion.Outside, RadialWheelRules.Classify(new Vector2(float.NaN, float.NaN), 3, out int verb));
            Assert.AreEqual(-1, verb);
            Assert.AreEqual(RadialWheelRegion.Outside, RadialWheelRules.Classify(new Vector2(float.PositiveInfinity, 0f), 3, out _));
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
        public void AVerbOwnsItsWholeSliceOfTheBand(float degrees, int expected)
        {
            Assert.AreEqual(RadialWheelRegion.Verb, RadialWheelRules.Classify(OnBand(degrees), 3, out int verb));
            Assert.AreEqual(expected, verb);
        }

        [Test]
        public void ThePointedVerbIsTheOneAtThePetalsOwnSpot()
        {
            for (int count = 1; count <= 12; count++)
            {
                for (int index = 0; index < count; index++)
                {
                    Vector2 spot = RadialWheelRules.PetalOffset(index, count);
                    Assert.AreEqual(RadialWheelRegion.Verb, RadialWheelRules.Classify(spot, count, out int verb));
                    Assert.AreEqual(index, verb, $"verb {index} of {count}");
                }
            }
        }

        [Test]
        public void AWheelWithNoVerbsHasNothingToPick()
        {
            Assert.AreEqual(RadialWheelRegion.Hub, RadialWheelRules.Classify(OnBand(0f), 0, out int verb));
            Assert.AreEqual(-1, verb);
        }

        [TestCase(350f, 10f, 370f)]
        [TestCase(10f, 350f, -10f)]
        [TestCase(0f, 90f, 90f)]
        [TestCase(90f, 90f, 90f)]
        [TestCase(720f, 30f, 750f)]
        public void TheWedgeTurnsTheShortWayRoundAndKeepsCounting(float current, float target, float expected)
        {
            Assert.AreEqual(expected, RadialWheelRules.TurnTo(current, target), 0.001f);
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
