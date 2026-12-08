using NUnit.Framework;
using SS3D.Systems.Interactions;
using SS3D.UI.MainHud.Components;
using UnityEngine;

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
        [TestCase(HoverHand.Use, GameCursorMode.HandUse)]
        [TestCase(HoverHand.Tool, GameCursorMode.Tool)]
        [TestCase(HoverHand.None, GameCursorMode.Dot)]
        public void InARoundTheHoveredHandReplacesTheDot(HoverHand hand, GameCursorMode expected)
        {
            Assert.AreEqual(expected, GameCursorRules.Resolve(inRound: true, reticleDrawnOverWorld: false, hand));
        }

        [TestCase(HoverHand.Open)]
        [TestCase(HoverHand.Closed)]
        [TestCase(HoverHand.Use)]
        [TestCase(HoverHand.Tool)]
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

        [TestCase(false, HoverHand.None, PlaceCursor.None)]
        [TestCase(true, HoverHand.None, PlaceCursor.None)]
        [TestCase(false, HoverHand.Open, PlaceCursor.None)]
        [TestCase(true, HoverHand.Closed, PlaceCursor.Hover)]
        public void APointShowsThePointingHandOverTheReticleTheHandsAndTheHoverCross(bool reticleDrawnOverWorld, HoverHand hand, PlaceCursor place)
        {
            Assert.AreEqual(GameCursorMode.Point, GameCursorRules.Resolve(inRound: true, reticleDrawnOverWorld, hand, place, CursorConfirm.Point));
        }

        [TestCase(CursorConfirm.Grab, GameCursorMode.HandClosed)]
        [TestCase(CursorConfirm.Release, GameCursorMode.HandOpen)]
        [TestCase(CursorConfirm.Place, GameCursorMode.Place)]
        [TestCase(CursorConfirm.Point, GameCursorMode.Point)]
        [TestCase(CursorConfirm.Use, GameCursorMode.HandUse)]
        [TestCase(CursorConfirm.Tool, GameCursorMode.Tool)]
        public void AConfirmationShowsItsIconOverTheReticleAndTheHoverHands(CursorConfirm confirm, GameCursorMode expected)
        {
            Assert.AreEqual(expected, GameCursorRules.ConfirmMode(confirm));
            Assert.AreEqual(expected, GameCursorRules.Resolve(inRound: true, reticleDrawnOverWorld: true, HoverHand.Open, PlaceCursor.Hover, confirm));
            Assert.AreEqual(expected, GameCursorRules.Resolve(inRound: true, reticleDrawnOverWorld: false, HoverHand.None, PlaceCursor.None, confirm));
        }

        [TestCase(CursorConfirm.Grab)]
        [TestCase(CursorConfirm.Point)]
        public void AnAimedDropOrThrowStillShowsTheCrossOverAConfirmation(CursorConfirm confirm)
        {
            Assert.AreEqual(GameCursorMode.Place, GameCursorRules.Resolve(inRound: true, reticleDrawnOverWorld: false, HoverHand.None, PlaceCursor.Aim, confirm));
        }

        [TestCase(CursorConfirm.Grab)]
        [TestCase(CursorConfirm.Point)]
        public void OutsideARoundAConfirmationLeavesTheSystemArrow(CursorConfirm confirm)
        {
            Assert.AreEqual(GameCursorMode.System, GameCursorRules.Resolve(inRound: false, reticleDrawnOverWorld: false, confirm: confirm));
        }

        [TestCase(PlaceCursor.Hover)]
        [TestCase(PlaceCursor.Aim)]
        public void OutsideARoundTheSystemArrowStaysWhateverIsBeingPlaced(PlaceCursor place)
        {
            Assert.AreEqual(GameCursorMode.System, GameCursorRules.Resolve(inRound: false, reticleDrawnOverWorld: false, HoverHand.None, place));
        }

        private static Color32[] OnePixel(int size, int x, int y)
        {
            Color32[] pixels = new Color32[size * size];
            pixels[(y * size) + x] = new Color32(255, 255, 255, 255);
            return pixels;
        }

        private static (int X, int Y, int Opaque) OnlyOpaquePixel(Color32[] pixels, int size)
        {
            (int X, int Y, int Opaque) found = (-1, -1, 0);
            int lit = 0;
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i].a > 0)
                {
                    lit++;
                    found = (i % size, i / size, pixels[i].a);
                }
            }

            Assert.AreEqual(1, lit, "a whole-quarter turn about the hotspot moves a pixel onto a pixel");
            return found;
        }

        [Test]
        public void RotatingByNothingKeepsEveryPixel()
        {
            Color32[] source = OnePixel(8, 6, 4);
            Color32[] turned = GameCursorRules.Rotate(source, 8, 0f);
            CollectionAssert.AreEqual(source, turned);
        }

        [Test]
        public void AQuarterTurnClockwiseMovesAPixelRightOfTheMiddleToBelowIt()
        {
            // The middle of an 8 px square is the corner between pixels 3 and 4: (6,4) is right of it and just above;
            // clockwise on screen (y up in the texture) that lands at (4,1): below the middle and just right.
            (int x, int y, int opaque) = OnlyOpaquePixel(GameCursorRules.Rotate(OnePixel(8, 6, 4), 8, 90f), 8);
            Assert.AreEqual((4, 1), (x, y));
            Assert.AreEqual(255, opaque);
        }

        [Test]
        public void AHalfTurnSwingsAPixelToTheOppositeSideOfTheMiddle()
        {
            (int x, int y, int opaque) = OnlyOpaquePixel(GameCursorRules.Rotate(OnePixel(8, 6, 4), 8, 180f), 8);
            Assert.AreEqual((1, 3), (x, y));
            Assert.AreEqual(255, opaque);
        }

        [Test]
        public void AnOddTurnSpreadsAnEdgeWithoutDarkeningItsColourOrLosingItsOpacity()
        {
            const int Size = 16;
            Color32[] disc = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float dx = x + 0.5f - (Size * 0.5f);
                    float dy = y + 0.5f - (Size * 0.5f);
                    if ((dx * dx) + (dy * dy) <= 25f)
                    {
                        disc[(y * Size) + x] = new Color32(240, 200, 120, 255);
                    }
                }
            }

            Color32[] turned = GameCursorRules.Rotate(disc, Size, 20f);
            int coveredBefore = 0;
            int coveredAfter = 0;
            for (int i = 0; i < disc.Length; i++)
            {
                coveredBefore += disc[i].a;
                coveredAfter += turned[i].a;
                if (turned[i].a > 0)
                {
                    Assert.AreEqual(240, turned[i].r, 1, "premultiplied sampling keeps the colour at the edge");
                    Assert.AreEqual(200, turned[i].g, 1);
                    Assert.AreEqual(120, turned[i].b, 1);
                }
            }

            Assert.AreEqual(coveredBefore, coveredAfter, coveredBefore * 0.03f, "a disc about its own middle covers the same area");
        }

        [Test]
        public void ClosingInByNothingKeepsEveryPixel()
        {
            Color32[] source = OnePixel(8, 6, 5);
            CollectionAssert.AreEqual(source, GameCursorRules.CloseIn(source, 8, 0));
        }

        [TestCase(6, 6, 5, 5)]
        [TestCase(1, 2, 2, 3)]
        [TestCase(6, 1, 5, 2)]
        [TestCase(2, 7, 3, 6)]
        public void ClosingInMovesEachQuarterAWholePixelTowardTheMiddle(int x, int y, int expectedX, int expectedY)
        {
            (int movedX, int movedY, int opaque) = OnlyOpaquePixel(GameCursorRules.CloseIn(OnePixel(8, x, y), 8, 1), 8);
            Assert.AreEqual((expectedX, expectedY), (movedX, movedY));
            Assert.AreEqual(255, opaque, "a whole-pixel move keeps the line crisp");
        }

        [Test]
        public void MovingUpByNothingKeepsEveryPixel()
        {
            Color32[] source = OnePixel(8, 3, 5);
            CollectionAssert.AreEqual(source, GameCursorRules.MoveUp(source, 8, 0));
        }

        [TestCase(3, 1, 3, 3)]
        [TestCase(6, 5, 6, 7)]
        public void MovingUpMovesEveryRowUpTheScreenByWholePixels(int x, int y, int expectedX, int expectedY)
        {
            (int movedX, int movedY, int opaque) = OnlyOpaquePixel(GameCursorRules.MoveUp(OnePixel(8, x, y), 8, 2), 8);
            Assert.AreEqual((expectedX, expectedY), (movedX, movedY));
            Assert.AreEqual(255, opaque, "a whole-pixel move keeps the line crisp");
        }

        [Test]
        public void MovingUpPushesTheTopRowsOutAndBringsClearRowsInAtTheBottom()
        {
            Color32[] moved = GameCursorRules.MoveUp(OnePixel(8, 4, 7), 8, 1);
            foreach (Color32 pixel in moved)
            {
                Assert.AreEqual(0, pixel.a);
            }
        }

        [Test]
        public void TheUseFingerJabsUpAndEveryOtherIconClosesIn()
        {
            Color32[] source = OnePixel(8, 2, 2);
            CollectionAssert.AreEqual(GameCursorRules.MoveUp(source, 8, 2), GameCursorRules.Press(source, 8, GameCursorMode.HandUse, 2));
            CollectionAssert.AreEqual(GameCursorRules.CloseIn(source, 8, 2), GameCursorRules.Press(source, 8, GameCursorMode.Place, 2));
        }

        [Test]
        public void ClosingInLeavesTheOuterEdgeClear()
        {
            const int Size = 8;
            Color32[] solid = new Color32[Size * Size];
            for (int i = 0; i < solid.Length; i++)
            {
                solid[i] = new Color32(255, 255, 255, 255);
            }

            Color32[] pressed = GameCursorRules.CloseIn(solid, Size, 2);
            for (int i = 0; i < pressed.Length; i++)
            {
                int x = i % Size;
                int y = i / Size;
                bool edge = x < 2 || y < 2 || x >= Size - 2 || y >= Size - 2;
                Assert.AreEqual(edge ? 0 : 255, pressed[i].a, $"({x},{y})");
            }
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
