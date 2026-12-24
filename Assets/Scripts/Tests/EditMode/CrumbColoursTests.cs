using NUnit.Framework;
using SS3D.Systems.Hunger;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>Crumbs take the food's colours from its icon (hunger.md §3): not the empty space round it, nor its outline.</summary>
    public sealed class CrumbColoursTests
    {
        private static readonly Color32 Yellow = new(240, 210, 60, 255);
        private static readonly Color32 Outline = new(10, 10, 10, 255);
        private static readonly Color32 Empty = new(255, 0, 255, 0);

        [Test]
        public void OnlyTheFoodsOwnPixelsCount() =>
            CollectionAssert.AreEqual(new[] { Yellow, Yellow }, CrumbColours.Pick(new[] { Empty, Outline, Yellow, Yellow, Empty }));

        [Test]
        public void DarkFoodKeepsItsColour() =>
            CollectionAssert.AreEqual(new[] { Outline }, CrumbColours.Pick(new[] { Empty, Outline }));

        [Test]
        public void AWrapperDoesNotCrumble_ButWhiteFoodDoes()
        {
            Color32 white = new(200, 200, 204, 255);
            CollectionAssert.AreEqual(new[] { Yellow }, CrumbColours.Pick(new[] { white, white, Yellow, white }));
            CollectionAssert.AreEqual(new[] { white, white }, CrumbColours.Pick(new[] { white, white }));
        }

        [Test]
        public void ACrumbIsDrawnStrongerThanItShouldLook_AsThePictureIsGraded()
        {
            Color32 tan = new(197, 130, 92, 255);
            Color32 drawn = CrumbColours.BeforeGrading(tan);
            Assert.Greater(drawn.r, tan.r);
            Assert.Greater(drawn.r - drawn.b, tan.r - tan.b);
        }

        [Test]
        public void ThereIsAlwaysAColour()
        {
            CollectionAssert.AreEqual(new[] { CrumbColours.Plain }, CrumbColours.Pick(new[] { Empty }));
            CollectionAssert.AreEqual(new[] { CrumbColours.Plain }, CrumbColours.Of(null));
        }
    }
}
