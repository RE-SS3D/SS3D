using NUnit.Framework;
using SS3D.Systems.Interactions;

namespace EditorTests
{
    public class PlaceCursorRulesTests
    {
        [TestCase(true, false, false)]
        [TestCase(true, false, true)]
        [TestCase(false, true, false)]
        [TestCase(false, true, true)]
        [TestCase(true, true, false)]
        public void ThrowModeOrAnAimedDropIsAlwaysTheAimCross(bool throwMode, bool aimingDrop, bool canPlaceHere)
        {
            Assert.AreEqual(PlaceCursor.Aim, PlaceCursorRules.Resolve(throwMode, aimingDrop, canPlaceHere));
        }

        [Test]
        public void WhereAClickWouldPutTheItemDownTheCrossIsOnlyAHoverCross()
        {
            Assert.AreEqual(PlaceCursor.Hover, PlaceCursorRules.Resolve(throwMode: false, aimingDrop: false, canPlaceHere: true));
        }

        [Test]
        public void NothingToPlaceShowsNoCross()
        {
            Assert.AreEqual(PlaceCursor.None, PlaceCursorRules.Resolve(throwMode: false, aimingDrop: false, canPlaceHere: false));
        }
    }
}
