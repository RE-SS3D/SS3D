using UnityEngine;

namespace SS3D.Systems.Interactions.UI
{
    /// <summary>
    /// The held item menu's row, from the UI bible's <c>#held</c> specimen (owner, 2026-12-14): the radial's band unrolled into
    /// a bar of verb containers over the active hand. Each container is 72 x 60 px (10 % padding round its icon and name),
    /// 4 px in from the bar's edge and 2 px from the next, as storage cells sit in their panel. Pure, so the layout and the
    /// picking are testable without a panel; <see cref="HeldItemMenuView"/> only draws.
    /// </summary>
    public static class HeldItemMenuRules
    {
        /// <summary>One verb's container, px (<c>--ui-held-cell</c>, <c>--ui-held-cell-height</c>).</summary>
        public const float CellWidth = 72f;

        public const float CellHeight = 60f;

        /// <summary>The containers' inset from the bar's edge, px (<c>--ui-held-pad</c>): the bar's 3 px padding and a container's 1 px margin.</summary>
        public const float Pad = 4f;

        /// <summary>The space between two containers, px (<c>--ui-held-gap</c>): their 1 px margins.</summary>
        public const float Gap = 2f;

        /// <summary>From one container's left edge to the next one's, px.</summary>
        public const float Pitch = CellWidth + Gap;

        /// <summary>The bar's height, px: a container and its inset above and below.</summary>
        public const float BarHeight = CellHeight + (2f * Pad);

        /// <summary>The space between the bar and the hand well under it, px, as a storage panel keeps over its slot.</summary>
        public const float HandGap = 12f;

        /// <summary>The bar's width for <paramref name="count"/> verbs, px: the containers, their gaps and the inset either side.</summary>
        public static float BarWidth(int count) => count <= 0 ? 0f : (count * Pitch) + (2f * (Pad - (Gap * 0.5f)));

        /// <summary>Verb <paramref name="index"/>'s container's left edge, from the bar's left edge, px.</summary>
        public static float CellLeft(int index) => Pad + (index * Pitch);

        /// <summary>
        /// Where the bar's top-left corner goes: centred on <paramref name="handWell"/>, <see cref="HandGap"/> over it, and pushed in
        /// from the sides to stay inside <paramref name="screenWidth"/> when that is wide enough. All in the same panel space.
        /// </summary>
        public static Vector2 Place(Rect handWell, int count, float screenWidth)
        {
            float width = BarWidth(count);
            float left = handWell.center.x - (width * 0.5f);
            if (screenWidth >= width)
            {
                left = Mathf.Clamp(left, 0f, screenWidth - width);
            }

            return new Vector2(left, handWell.yMin - HandGap - BarHeight);
        }

        /// <summary>
        /// The verb the point <paramref name="local"/> (from the bar's top-left corner, panel space: x right, y down) is on: the
        /// container under it, or the nearer one in the gap between two. Off the bar is none.
        /// </summary>
        /// <returns>The verb's index, or -1 for none.</returns>
        public static int VerbAt(Vector2 local, int count)
        {
            // Written so that NaN (a point read through a bar that is still scaled to nothing) points at none too.
            if (count <= 0 || !(local.x >= 0f && local.x <= BarWidth(count) && local.y >= 0f && local.y <= BarHeight))
            {
                return -1;
            }

            int index = Mathf.FloorToInt((local.x - (Pad - (Gap * 0.5f))) / Pitch);
            return Mathf.Clamp(index, 0, count - 1);
        }
    }
}
