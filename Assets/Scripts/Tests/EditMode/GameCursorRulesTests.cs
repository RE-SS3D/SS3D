using NUnit.Framework;
using SS3D.Systems.Interactions;
using SS3D.UI.MainHud.Components;

namespace EditorTests
{
    public class GameCursorRulesTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void OutsideARoundTheSystemArrowStays(bool reticleDrawnOverWorld)
        {
            Assert.AreEqual(GameCursorMode.System, GameCursorRules.Resolve(inRound: false, reticleDrawnOverWorld));
        }

        [Test]
        public void InARoundTheDotReplacesTheArrow()
        {
            Assert.AreEqual(GameCursorMode.Dot, GameCursorRules.Resolve(inRound: true, reticleDrawnOverWorld: false));
        }

        [Test]
        public void TheReticleIsTheCursorWhereItIsDrawnOverTheWorld()
        {
            Assert.AreEqual(GameCursorMode.Hidden, GameCursorRules.Resolve(inRound: true, reticleDrawnOverWorld: true));
        }

        [TestCase(HoverHand.Open, GameCursorMode.HandOpen)]
        [TestCase(HoverHand.Closed, GameCursorMode.HandClosed)]
        [TestCase(HoverHand.None, GameCursorMode.Dot)]
        public void InARoundTheHoveredHandReplacesTheDot(HoverHand hand, GameCursorMode expected)
        {
            Assert.AreEqual(expected, GameCursorRules.Resolve(inRound: true, reticleDrawnOverWorld: false, hand));
        }

        [TestCase(HoverHand.Open)]
        [TestCase(HoverHand.Closed)]
        public void TheReticleStaysTheCursorEvenOverAGrabbableItem(HoverHand hand)
        {
            Assert.AreEqual(GameCursorMode.Hidden, GameCursorRules.Resolve(inRound: true, reticleDrawnOverWorld: true, hand));
        }

        [TestCase(HoverHand.Open)]
        [TestCase(HoverHand.Closed)]
        public void OutsideARoundTheSystemArrowStaysWhateverTheHand(HoverHand hand)
        {
            Assert.AreEqual(GameCursorMode.System, GameCursorRules.Resolve(inRound: false, reticleDrawnOverWorld: false, hand));
        }

        [Test]
        public void WhereAClickWouldPutTheHeldItemDownTheDotBecomesTheCross()
        {
            Assert.AreEqual(GameCursorMode.Place, GameCursorRules.Resolve(inRound: true, reticleDrawnOverWorld: false, HoverHand.None, PlaceCursor.Hover));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ThrowingOrAimingADropShowsTheCrossWhetherOrNotTheReticleWouldBeDrawn(bool reticleDrawnOverWorld)
        {
            Assert.AreEqual(GameCursorMode.Place, GameCursorRules.Resolve(inRound: true, reticleDrawnOverWorld, HoverHand.None, PlaceCursor.Aim));
        }

        [Test]
        public void TheReticleStillBeatsTheHoverCross()
        {
            Assert.AreEqual(GameCursorMode.Hidden, GameCursorRules.Resolve(inRound: true, reticleDrawnOverWorld: true, HoverHand.None, PlaceCursor.Hover));
        }

        [Test]
        public void AHandBeatsTheHoverCrossShouldBothEverBeAsked()
        {
            Assert.AreEqual(GameCursorMode.HandClosed, GameCursorRules.Resolve(inRound: true, reticleDrawnOverWorld: false, HoverHand.Closed, PlaceCursor.Hover));
        }

        [TestCase(PlaceCursor.Hover)]
        [TestCase(PlaceCursor.Aim)]
        public void OutsideARoundTheSystemArrowStaysWhateverIsBeingPlaced(PlaceCursor place)
        {
            Assert.AreEqual(GameCursorMode.System, GameCursorRules.Resolve(inRound: false, reticleDrawnOverWorld: false, HoverHand.None, place));
        }

        [TestCase(1f)]
        [TestCase(1.6f)]
        [TestCase(3.2f)]
        public void DotIsACentredOpaqueLightDiscWithADarkRimAndNothingAtTheCorners(float scale)
        {
            int size = GameCursorRules.TexturePx;
            UnityEngine.Color32[] pixels = GameCursorRules.BuildPixels(size, scale);

            int middle = size / 2;
            UnityEngine.Color32 centre = pixels[(middle * size) + middle];
            Assert.AreEqual(255, centre.a);
            Assert.Greater(centre.r, 200, "Centre is the light fill");

            UnityEngine.Color32 corner = pixels[0];
            Assert.AreEqual(0, corner.a, "Corners are transparent");

            // Walking out from the centre along a row: opaque light, then a darker rim, then clear.
            int row = middle * size;
            bool sawRim = false;
            for (int x = middle; x < size; x++)
            {
                UnityEngine.Color32 p = pixels[row + x];
                if (p.a > 200 && p.r < 80)
                {
                    sawRim = true;
                }
            }

            Assert.IsTrue(sawRim, "A dark outline sits outside the light fill so the dot reads on bright floors");
            Assert.AreEqual(0, pixels[row + size - 1].a, "The disc stays inside the texture");
        }

        [TestCase(1f)]
        [TestCase(1.6f)]
        [TestCase(3.2f)]
        public void DotIsSymmetricSoTheHotspotAtTheCentreIsTheVisualCentre(float scale)
        {
            int size = GameCursorRules.TexturePx;
            UnityEngine.Color32[] pixels = GameCursorRules.BuildPixels(size, scale);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Assert.AreEqual(pixels[(y * size) + x].a, pixels[((size - 1 - y) * size) + (size - 1 - x)].a);
                }
            }
        }

        [TestCase(1f)]
        [TestCase(1.6f)]
        [TestCase(3.2f)]
        public void DotIsTheSizeOfTheReticleCentreDotAtTheSameScale(float scale)
        {
            int size = GameCursorRules.TexturePx;
            UnityEngine.Color32[] pixels = GameCursorRules.BuildPixels(size, scale);

            // The row next to the centre: coverage across it is the dot's width, to within a pixel.
            int row = (size / 2) * size;
            float covered = 0f;
            for (int x = 0; x < size; x++)
            {
                covered += pixels[row + x].a / 255f;
            }

            Assert.AreEqual(GameCursorRules.DotDiameterPanelPx * scale, covered, 1f);
        }

        [Test]
        public void TextureIsTheOsCursorSizeSoUnityDoesNotStretchTheDot()
        {
            // Windows cursors are 32 px and Unity stretches any other texture to that, which made an 11 px dot draw at
            // about 25 px. The texture must already be that size, even so the centre is a pixel boundary.
            Assert.AreEqual(32, GameCursorRules.TexturePx);
        }

        [Test]
        public void TheBiggestDotStillFitsWithAClearMargin()
        {
            float biggest = GameCursorRules.ScaleFromKey(GameCursorRules.ScaleKey(float.MaxValue));
            Assert.LessOrEqual((GameCursorRules.DotDiameterPanelPx * biggest) + 2f, GameCursorRules.TexturePx);
        }

        [Test]
        public void ScaleKeyFollowsTheScaleInSmallSteps()
        {
            Assert.AreEqual(20, GameCursorRules.ScaleKey(1f));
            Assert.AreEqual(32, GameCursorRules.ScaleKey(1.6f));
            Assert.AreEqual(1.6f, GameCursorRules.ScaleFromKey(GameCursorRules.ScaleKey(1.6f)), 0.0001f);
            Assert.AreEqual(GameCursorRules.ScaleKey(1.6f), GameCursorRules.ScaleKey(1.61f), "A tiny change keeps the texture");
        }

        [TestCase(0f)]
        [TestCase(-2f)]
        [TestCase(float.NaN)]
        public void ANonsenseScaleFallsBackToOne(float scale)
        {
            Assert.AreEqual(GameCursorRules.ScaleKey(1f), GameCursorRules.ScaleKey(scale));
        }

        [Test]
        public void ExtremeScalesAreClamped()
        {
            Assert.AreEqual(GameCursorRules.ScaleKey(0.5f), GameCursorRules.ScaleKey(0.01f));
            Assert.AreEqual(GameCursorRules.ScaleKey(4f), GameCursorRules.ScaleKey(50f));
        }
    }
}
