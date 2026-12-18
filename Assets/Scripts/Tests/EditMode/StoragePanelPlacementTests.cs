using NUnit.Framework;
using SS3D.UI.StoragePanel;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// Where a storage panel goes and where its tether's base sits (<see cref="StoragePanelPlacement"/>), against the UI
    /// bible's storage card (gameplay/new.js: the panel places and <c>GpTether</c>). Panel space, y down.
    /// </summary>
    public sealed class StoragePanelPlacementTests
    {
        private static readonly Rect Screen = new(0f, 0f, 1200f, 675f);

        /// <summary>A HUD slot near the bottom of the screen.</summary>
        private static readonly Rect Slot = new(560f, 600f, 64f, 64f);

        private static readonly Vector2 Size = new(156f, 106f);

        [Test]
        public void UnanchoredPanelKeepsItsHeader()
        {
            StoragePanelView view = new() { Anchor = null };
            Assert.IsTrue(view.ClassListContains("storage-panel--unanchored"));
        }

        [Test]
        public void PixelRoundingIsNotAResize()
        {
            Assert.IsFalse(StoragePanelPlacement.Resized(Size, Size + new Vector2(1.07f, -1.07f)));
            Assert.IsTrue(StoragePanelPlacement.Resized(Size, Size + new Vector2(0f, 22f)), "the header showing");
            Assert.IsTrue(StoragePanelPlacement.Resized(Vector2.zero, Size), "the first size");
        }

        [Test]
        public void APanelIsCentredOverItsSlot_TheCaretsHeightAbove()
        {
            Vector2 position = StoragePanelPlacement.Place(Slot.center.x, Slot, StoragePanelPlacement.SlotGapPx, Size, Screen, null);

            Assert.AreEqual(Slot.center.x - (Size.x * 0.5f), position.x, 0.001f);
            Assert.AreEqual(Slot.yMin - StoragePanelPlacement.SlotGapPx - Size.y, position.y, 0.001f);
        }

        [Test]
        public void APanelWithNoRoomAboveItsSlotGoesBelow()
        {
            Rect high = new(560f, 40f, 64f, 64f);

            Vector2 position = StoragePanelPlacement.Place(high.center.x, high, StoragePanelPlacement.SlotGapPx, Size, Screen, null);

            Assert.AreEqual(high.yMax + StoragePanelPlacement.SlotGapPx, position.y, 0.001f);
        }

        [Test]
        public void APanelStaysOnScreen()
        {
            Rect corner = new(0f, 600f, 64f, 64f);

            Vector2 position = StoragePanelPlacement.Place(corner.center.x, corner, StoragePanelPlacement.SlotGapPx, Size, Screen, null);

            Assert.AreEqual(StoragePanelPlacement.ScreenMarginPx, position.x, 0.001f);
        }

        [Test]
        public void ANeighbourMovesApartFromAPanelAlreadyOpen()
        {
            // The first panel already over the same slot; the second, opened from a slot left of its middle, goes left.
            Vector2 first = StoragePanelPlacement.Place(Slot.center.x, Slot, StoragePanelPlacement.SlotGapPx, Size, Screen, null);
            Rect open = new(first, Size);
            Rect left = new(Slot.x - 40f, Slot.y, Slot.width, Slot.height);

            Vector2 second = StoragePanelPlacement.Place(left.center.x, left, StoragePanelPlacement.SlotGapPx, Size, Screen, new[] { open });

            Assert.AreEqual(open.xMin - StoragePanelPlacement.NeighbourGapPx - Size.x, second.x, 0.001f);
            Assert.AreEqual(first.y, second.y, 0.001f, "side by side, both over their slots");
        }

        [Test]
        public void ANeighbourWithNoRoomOnItsSideGoesTheOtherWay()
        {
            Rect open = new(StoragePanelPlacement.ScreenMarginPx, 400f, Size.x, Size.y);
            Rect slot = new(open.xMin, 520f, 64f, 64f);

            Vector2 position = StoragePanelPlacement.Place(slot.center.x, slot, StoragePanelPlacement.SlotGapPx, Size, Screen, new[] { open });

            Assert.AreEqual(open.xMax + StoragePanelPlacement.NeighbourGapPx, position.x, 0.001f);
        }

        [Test]
        public void ABoxOpenedFromACellStacksAboveThePanelItSitsIn()
        {
            Rect parent = new(400f, 480f, 256f, 106f);
            Rect cell = new(454f, 484f, 48f, 48f);

            Vector2 position = StoragePanelPlacement.Place(cell.center.x, parent, StoragePanelPlacement.NestedGapPx, Size, Screen, new[] { parent });

            Assert.AreEqual(parent.yMin - StoragePanelPlacement.NestedGapPx - Size.y, position.y, 0.001f);
            Assert.AreEqual(cell.center.x - (Size.x * 0.5f), position.x, 0.001f, "centred over the cell, clear of the parent above it");
        }

        [Test]
        public void InPlaceTheTetherIsTheOldCaret()
        {
            // The slot's top line 12 px under the panel, its middle under the panel's: a 22 px base, 2 px off the bottom edge.
            Vector2 tip = new(Size.x * 0.5f, Size.y + StoragePanelPlacement.SlotGapPx + StoragePanelPlacement.TetherReachPx);

            Assert.IsTrue(StoragePanelPlacement.TryGetTetherBase(Size, tip, out Vector2 start, out Vector2 end));

            Assert.AreEqual(new Vector2((Size.x * 0.5f) - 11f, Size.y + 2f), start);
            Assert.AreEqual(new Vector2((Size.x * 0.5f) + 11f, Size.y + 2f), end);
        }

        [Test]
        public void TheTethersBaseKeepsClearOfTheCorners()
        {
            // Further below than to the left, so the base is on the bottom edge, as far left as the corner allows.
            Vector2 farLeft = new(-300f, Size.y + 400f);

            Assert.IsTrue(StoragePanelPlacement.TryGetTetherBase(Size, farLeft, out Vector2 start, out _));

            Assert.AreEqual(StoragePanelPlacement.TetherCornerInsetPx, start.x, 0.001f);
        }

        [Test]
        public void ASlotFurtherToTheSideThanBelowTakesTheTetherOffTheSideEdge()
        {
            Vector2 right = new(Size.x + 200f, Size.y + 20f);

            Assert.IsTrue(StoragePanelPlacement.TryGetTetherBase(Size, right, out Vector2 start, out Vector2 end));

            Assert.AreEqual(Size.x + StoragePanelPlacement.TetherEdgeGapPx, start.x, 0.001f);
            Assert.AreEqual(start.x, end.x, 0.001f);
            Assert.AreEqual(StoragePanelPlacement.TetherBasePx, end.y - start.y, 0.001f);
        }

        [Test]
        public void ASlotUnderThePanelHasNoTether()
        {
            Assert.IsFalse(StoragePanelPlacement.TryGetTetherBase(Size, Size * 0.5f, out _, out _));
        }
    }
}
