using System.Collections.Generic;
using UnityEngine;

namespace SS3D.UI.StoragePanel
{
    /// <summary>
    /// Where a storage panel goes and the tether that ties it to the slot it came from: the sums of the UI bible's
    /// storage card (Documents/plans/assets/ui-bible/gameplay/new.js, <c>GpTether</c> and the panel places). All px are
    /// panel space, y down. Pure, so EditMode tests reach it (<c>StoragePanelPlacementTests</c>).
    /// </summary>
    public static class StoragePanelPlacement
    {
        /// <summary>From the top of the slot to the bottom of the panel opened from it: the old 22 × 12 caret's height.</summary>
        public const float SlotGapPx = 12f;

        /// <summary>From the top of a panel to the bottom of a box opened from one of its cells, which stacks above it.</summary>
        public const float NestedGapPx = 18f;

        /// <summary>Between two panels side by side.</summary>
        public const float NeighbourGapPx = 6f;

        /// <summary>A panel keeps this far inside the screen.</summary>
        public const float ScreenMarginPx = 6f;

        /// <summary>The tether's base, along the panel's edge.</summary>
        public const float TetherBasePx = 22f;

        /// <summary>The tether's base stands this far off the panel's edge.</summary>
        public const float TetherEdgeGapPx = 2f;

        /// <summary>The base keeps this far from the panel's corners.</summary>
        public const float TetherCornerInsetPx = 12f;

        /// <summary>The tether's point reaches this far into the slot's top line.</summary>
        public const float TetherReachPx = 2f;

        /// <summary>
        /// A size change smaller than this is pixel-grid rounding: at a fractional UI scale a panel's size shifts by a
        /// device pixel as it moves. Real changes (the header, a grid row) are far bigger.
        /// </summary>
        public const float SizeJitterPx = 4f;

        /// <summary>
        /// Whether a panel placed at <paramref name="placed"/> needs placing again at <paramref name="now"/>. Placing on
        /// rounding jitter moves the panel, which rounds it back: a layout that never settles.
        /// </summary>
        public static bool Resized(Vector2 placed, Vector2 now) =>
            Mathf.Abs(now.x - placed.x) > SizeJitterPx || Mathf.Abs(now.y - placed.y) > SizeJitterPx;

        /// <summary>
        /// The top-left of a panel of <paramref name="size"/> centred on <paramref name="centreX"/> (the slot's centre),
        /// its bottom <paramref name="gap"/> above <paramref name="over"/> (the slot, or the whole panel the slot sits in),
        /// or as far below it when there is no room above; moved sideways clear of the <paramref name="others"/> already
        /// open, and kept on <paramref name="screen"/>.
        /// </summary>
        public static Vector2 Place(float centreX, Rect over, float gap, Vector2 size, Rect screen, IReadOnlyList<Rect> others)
        {
            float top = over.yMin - gap - size.y;
            if (top < screen.yMin + ScreenMarginPx)
            {
                top = over.yMax + gap;
            }

            Rect rect = new(centreX - (size.x * 0.5f), top, size.x, size.y);
            rect.x = ClearOfOthers(rect, centreX, screen, others);
            return KeepOnScreen(rect.position, size, screen);
        }

        /// <summary>A top-left that keeps a panel of <paramref name="size"/> inside the screen's margin; its top-left wins.</summary>
        public static Vector2 KeepOnScreen(Vector2 position, Vector2 size, Rect screen) => new(
            KeepInside(position.x, size.x, screen.xMin, screen.xMax),
            KeepInside(position.y, size.y, screen.yMin, screen.yMax));

        /// <summary>
        /// The tether's base in a panel of <paramref name="size"/> (its border box), pointing at <paramref name="point"/>
        /// in the same box: on the edge facing the point, <see cref="TetherEdgeGapPx"/> off it and clear of the corners.
        /// False while the point is on or inside the panel, when there is no tether.
        /// </summary>
        public static bool TryGetTetherBase(Vector2 size, Vector2 point, out Vector2 start, out Vector2 end)
        {
            float dx = Outside(point.x, size.x);
            float dy = Outside(point.y, size.y);
            start = default;
            end = default;
            if (dx <= 0f && dy <= 0f)
            {
                return false;
            }

            const float half = TetherBasePx * 0.5f;
            if (dy >= dx)
            {
                float y = point.y > size.y ? size.y + TetherEdgeGapPx : -TetherEdgeGapPx;
                float x = Along(point.x, size.x);
                start = new Vector2(x - half, y);
                end = new Vector2(x + half, y);
            }
            else
            {
                float x = point.x > size.x ? size.x + TetherEdgeGapPx : -TetherEdgeGapPx;
                float y = Along(point.y, size.y);
                start = new Vector2(x, y - half);
                end = new Vector2(x, y + half);
            }

            return true;
        }

        /// <summary>How far past a box's span [0, length] a value lies; 0 inside it.</summary>
        private static float Outside(float value, float length) => Mathf.Max(0f, Mathf.Max(-value, value - length));

        /// <summary>The base's middle along an edge of <paramref name="length"/>: under the point, clear of the corners.</summary>
        private static float Along(float value, float length)
        {
            const float clear = TetherCornerInsetPx + (TetherBasePx * 0.5f);
            return Mathf.Max(clear, Mathf.Min(length - clear, value));
        }

        /// <summary>
        /// The panel's left once it no longer covers a panel already open: pushed past each one it overlaps, first away
        /// from that panel's middle, then the other way if that leaves the screen. Unchanged when it overlaps nothing, or
        /// when neither way works.
        /// </summary>
        private static float ClearOfOthers(Rect rect, float centreX, Rect screen, IReadOnlyList<Rect> others)
        {
            int overlapped = others == null ? -1 : FirstOverlap(rect, others);
            if (overlapped < 0)
            {
                return rect.x;
            }

            float away = centreX <= others[overlapped].center.x ? -1f : 1f;
            foreach (float direction in new float[] { away, -away })
            {
                Rect moved = rect;
                for (int pass = 0; pass <= others.Count; pass++)
                {
                    int hit = FirstOverlap(moved, others);
                    if (hit < 0)
                    {
                        break;
                    }

                    Rect other = others[hit];
                    moved.x = direction < 0f ? other.xMin - NeighbourGapPx - moved.width : other.xMax + NeighbourGapPx;
                }

                bool onScreen = moved.xMin >= screen.xMin + ScreenMarginPx && moved.xMax <= screen.xMax - ScreenMarginPx;
                if (onScreen && FirstOverlap(moved, others) < 0)
                {
                    return moved.x;
                }
            }

            return rect.x;
        }

        /// <summary>The first panel the rect covers, counting the gap kept between neighbours; -1 for none.</summary>
        private static int FirstOverlap(Rect rect, IReadOnlyList<Rect> others)
        {
            for (int i = 0; i < others.Count; i++)
            {
                Rect other = others[i];
                bool across = rect.xMin < other.xMax + NeighbourGapPx && rect.xMax > other.xMin - NeighbourGapPx;
                bool down = rect.yMin < other.yMax && rect.yMax > other.yMin;
                if (across && down)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>A start that keeps a span of <paramref name="length"/> inside [min, max], less the margin; the start wins.</summary>
        private static float KeepInside(float start, float length, float min, float max) =>
            Mathf.Max(min + ScreenMarginPx, Mathf.Min(start, max - ScreenMarginPx - length));
    }
}
