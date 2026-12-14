using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Interactions.UI;
using UnityEngine;

namespace EditorTests
{
    /// <summary>The held item menu's row: where it opens over its slot, and which verb a pointer means (the bible's #held specimen, ported).</summary>
    public class HeldItemMenuRulesTests
    {
        /// <summary>A hand well 110 x 80 px with its centre at x 960 and its top at y 900, as the HUD's hands sit on a 1080 p screen.</summary>
        private static readonly Rect Slot = new(905f, 900f, 110f, 80f);

        /// <summary>
        /// Three containers as the bar lays them out: two at the narrowest 72 px and a wider one for a long name, 4 px in from the
        /// bar's edge and 2 px apart. The bar is 4 + 72 + 2 + 100 + 2 + 72 + 4 = 256 px wide.
        /// </summary>
        private static readonly List<Rect> Cells = new()
        {
            new Rect(4f, 4f, 72f, 60f),
            new Rect(78f, 4f, 100f, 60f),
            new Rect(180f, 4f, 72f, 60f),
        };

        private const float BarWidth = 256f;

        [Test]
        public void TheBarIsAContainerAndItsInsetHigh()
        {
            Assert.AreEqual(68f, HeldItemMenuRules.BarHeight, 0.001f);
        }

        [Test]
        public void TheBarOpensCentredOnTheSlotTwelvePixelsAboveIt()
        {
            Vector2 origin = HeldItemMenuRules.Place(Slot, BarWidth, 1920f);

            Assert.AreEqual(Slot.center.x, origin.x + (BarWidth * 0.5f), 0.001f);
            Assert.AreEqual(Slot.yMin - 12f, origin.y + HeldItemMenuRules.BarHeight, 0.001f);
        }

        [Test]
        public void ANearScreenEdgePushesTheBarBackOnScreen()
        {
            Rect atLeftEdge = new(0f, 900f, 64f, 64f);
            Assert.AreEqual(0f, HeldItemMenuRules.Place(atLeftEdge, 450f, 1920f).x, 0.001f);

            Rect atRightEdge = new(1856f, 900f, 64f, 64f);
            Assert.AreEqual(1920f - 450f, HeldItemMenuRules.Place(atRightEdge, 450f, 1920f).x, 0.001f);
        }

        [Test]
        public void AScreenNarrowerThanTheBarLeavesItCentredOnTheSlot()
        {
            Vector2 origin = HeldItemMenuRules.Place(Slot, 900f, 400f);
            Assert.AreEqual(Slot.center.x, origin.x + 450f, 0.001f);
        }

        [TestCase(40f, 0)]
        [TestCase(100f, 1)]
        [TestCase(170f, 1)]
        [TestCase(200f, 2)]
        public void APointOnAContainerIsThatVerbWhateverItsWidth(float x, int verb)
        {
            Assert.AreEqual(verb, HeldItemMenuRules.VerbAt(new Vector2(x, 34f), BarWidth, Cells));
        }

        [TestCase(76.5f, 0)]
        [TestCase(77.5f, 1)]
        [TestCase(178.5f, 1)]
        [TestCase(179.5f, 2)]
        public void APointInAGapIsTheNearerContainer(float x, int verb)
        {
            Assert.AreEqual(verb, HeldItemMenuRules.VerbAt(new Vector2(x, 34f), BarWidth, Cells));
        }

        [Test]
        public void TheBarsOwnInsetStillCountsAsItsEndContainers()
        {
            Assert.AreEqual(0, HeldItemMenuRules.VerbAt(new Vector2(1f, 1f), BarWidth, Cells));
            Assert.AreEqual(2, HeldItemMenuRules.VerbAt(new Vector2(BarWidth - 1f, 67f), BarWidth, Cells));
        }

        [TestCase(-1f, 34f)]
        [TestCase(257f, 34f)]
        [TestCase(150f, -1f)]
        [TestCase(150f, 69f)]
        public void OffTheBarIsNone(float x, float y)
        {
            Assert.AreEqual(-1, HeldItemMenuRules.VerbAt(new Vector2(x, y), BarWidth, Cells));
        }

        [Test]
        public void NoVerbsABarNotLaidOutAndAPointThatIsNotANumberAreNone()
        {
            Assert.AreEqual(-1, HeldItemMenuRules.VerbAt(new Vector2(10f, 10f), BarWidth, new List<Rect>()));
            Assert.AreEqual(-1, HeldItemMenuRules.VerbAt(new Vector2(10f, 10f), float.NaN, Cells));
            Assert.AreEqual(-1, HeldItemMenuRules.VerbAt(new Vector2(float.NaN, 10f), BarWidth, Cells));
        }
    }
}
