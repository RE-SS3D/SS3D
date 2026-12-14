using NUnit.Framework;
using SS3D.Systems.Interactions.UI;
using UnityEngine;

namespace EditorTests
{
    /// <summary>The held item menu's row: its size, where it opens over the hand, and which verb a pointer means (the bible's #held specimen, ported).</summary>
    public class HeldItemMenuRulesTests
    {
        /// <summary>A hand well 110 x 80 px with its centre at x 960 and its top at y 900, as the HUD's hands sit on a 1080 p screen.</summary>
        private static readonly Rect HandWell = new(905f, 900f, 110f, 80f);

        [TestCase(1, 80f)]
        [TestCase(2, 154f)]
        [TestCase(4, 302f)]
        public void TheBarIsItsContainersTheirGapsAndTheInsetEitherSide(int count, float width)
        {
            Assert.AreEqual(width, HeldItemMenuRules.BarWidth(count), 0.001f);
            Assert.AreEqual(68f, HeldItemMenuRules.BarHeight, 0.001f);
        }

        [Test]
        public void NoVerbsIsNoBar()
        {
            Assert.AreEqual(0f, HeldItemMenuRules.BarWidth(0));
        }

        [Test]
        public void EachContainerIsFourPixelsInAndTwoFromTheNext()
        {
            Assert.AreEqual(4f, HeldItemMenuRules.CellLeft(0), 0.001f);
            Assert.AreEqual(78f, HeldItemMenuRules.CellLeft(1), 0.001f);
            Assert.AreEqual(HeldItemMenuRules.BarWidth(3) - 4f - HeldItemMenuRules.CellWidth, HeldItemMenuRules.CellLeft(2), 0.001f);
        }

        [Test]
        public void TheBarOpensCentredOnTheHandTwelvePixelsAboveIt()
        {
            Vector2 origin = HeldItemMenuRules.Place(HandWell, 4, 1920f);

            Assert.AreEqual(HandWell.center.x, origin.x + (HeldItemMenuRules.BarWidth(4) * 0.5f), 0.001f);
            Assert.AreEqual(HandWell.yMin - 12f, origin.y + HeldItemMenuRules.BarHeight, 0.001f);
        }

        [Test]
        public void ANearScreenEdgePushesTheBarBackOnScreen()
        {
            Rect atLeftEdge = new(0f, 900f, 110f, 80f);
            Assert.AreEqual(0f, HeldItemMenuRules.Place(atLeftEdge, 6, 1920f).x, 0.001f);

            Rect atRightEdge = new(1810f, 900f, 110f, 80f);
            Assert.AreEqual(1920f - HeldItemMenuRules.BarWidth(6), HeldItemMenuRules.Place(atRightEdge, 6, 1920f).x, 0.001f);
        }

        [Test]
        public void AScreenNarrowerThanTheBarLeavesItCentredOnTheHand()
        {
            Vector2 origin = HeldItemMenuRules.Place(HandWell, 12, 400f);
            Assert.AreEqual(HandWell.center.x, origin.x + (HeldItemMenuRules.BarWidth(12) * 0.5f), 0.001f);
        }

        [TestCase(40f, 0)]
        [TestCase(110f, 1)]
        [TestCase(76.5f, 0)]
        [TestCase(77.5f, 1)]
        [TestCase(300f, 3)]
        public void APointOnTheBarIsTheContainerUnderItOrTheNearerInAGap(float x, int verb)
        {
            Assert.AreEqual(verb, HeldItemMenuRules.VerbAt(new Vector2(x, 34f), 4));
        }

        [Test]
        public void TheBarsOwnInsetStillCountsAsItsEndContainers()
        {
            Assert.AreEqual(0, HeldItemMenuRules.VerbAt(new Vector2(1f, 1f), 4));
            Assert.AreEqual(3, HeldItemMenuRules.VerbAt(new Vector2(HeldItemMenuRules.BarWidth(4) - 1f, 67f), 4));
        }

        [TestCase(-1f, 34f)]
        [TestCase(303f, 34f)]
        [TestCase(150f, -1f)]
        [TestCase(150f, 69f)]
        public void OffTheBarIsNone(float x, float y)
        {
            Assert.AreEqual(-1, HeldItemMenuRules.VerbAt(new Vector2(x, y), 4));
        }

        [Test]
        public void NoVerbsAndAPointThatIsNotANumberAreNone()
        {
            Assert.AreEqual(-1, HeldItemMenuRules.VerbAt(new Vector2(10f, 10f), 0));
            Assert.AreEqual(-1, HeldItemMenuRules.VerbAt(new Vector2(float.NaN, 10f), 4));
        }
    }
}
