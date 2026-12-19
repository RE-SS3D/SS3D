using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Interactions.UI
{
    /// <summary>
    /// The held item menu's row, from the UI bible's <c>#held</c> specimen (owner, 2026-12-14): the radial's band unrolled into
    /// a bar of verb containers over the inventory slot that was right-clicked. Each container is at least 72 x 60 px and
    /// grows with a long name, keeping 10 % padding round it (owner, 2026-12-14: "View Backpack" ran out of its box), 4 px in
    /// from the bar's edge and 2 px from the next, as storage cells sit in their panel. The containers' widths come from the
    /// layout; this places the bar and says which container a point is on. Pure, so it is testable without a panel;
    /// <see cref="HeldItemMenuView"/> only draws.
    /// </summary>
    public static class HeldItemMenuRules
    {
        /// <summary>The narrowest a verb's container gets, px (<c>--ui-held-cell</c>); a longer name widens it.</summary>
        public const float CellWidth = 72f;

        /// <summary>A verb's container's height, px (<c>--ui-held-cell-height</c>).</summary>
        public const float CellHeight = 60f;

        /// <summary>The containers' inset from the bar's edge, px (<c>--ui-held-pad</c>): the bar's 3 px padding and a container's 1 px margin.</summary>
        public const float Pad = 4f;

        /// <summary>The bar's height, px: a container and its inset above and below.</summary>
        public const float BarHeight = CellHeight + (2f * Pad);

        /// <summary>The space between the bar and the slot under it, px, as a storage panel keeps over its slot.</summary>
        public const float SlotGap = 12f;

        /// <summary>
        /// Where the bar's top-left corner goes: centred on <paramref name="slot"/>, <see cref="SlotGap"/> over it, and pushed in
        /// from the sides to stay inside <paramref name="screenWidth"/> when that is wide enough. All in the same panel space.
        /// </summary>
        public static Vector2 Place(Rect slot, float barWidth, float screenWidth)
        {
            float left = slot.center.x - (barWidth * 0.5f);
            if (screenWidth >= barWidth)
            {
                left = Mathf.Clamp(left, 0f, screenWidth - barWidth);
            }

            return new Vector2(left, slot.yMin - SlotGap - BarHeight);
        }

        /// <summary>
        /// The verb the point <paramref name="local"/> (from the bar's top-left corner, panel space: x right, y down) is on: the
        /// container under it, or the nearest one in a gap or the bar's inset. Off the bar is none.
        /// </summary>
        /// <param name="barWidth">The bar's laid-out width.</param>
        /// <param name="cells">Each verb's container as laid out in the bar, in order.</param>
        /// <returns>The verb's index, or -1 for none.</returns>
        public static int VerbAt(Vector2 local, float barWidth, IReadOnlyList<Rect> cells)
        {
            // Written so that NaN (a point read through a bar that is still scaled to nothing, or one not laid out yet) is none too.
            if (cells == null || cells.Count == 0 || !(local.x >= 0f && local.x <= barWidth && local.y >= 0f && local.y <= BarHeight))
            {
                return -1;
            }

            int nearest = -1;
            float nearestDistance = float.PositiveInfinity;
            for (int i = 0; i < cells.Count; i++)
            {
                Rect cell = cells[i];
                float distance = local.x < cell.xMin ? cell.xMin - local.x : Mathf.Max(0f, local.x - cell.xMax);
                if (distance < nearestDistance)
                {
                    nearest = i;
                    nearestDistance = distance;
                }
            }

            return nearest;
        }

        /// <summary>
        /// Which of the navigator's nodes the row's cell <paramref name="cell"/> shows: inside a category (the wheel's Amount
        /// list, say) the first cell is Back, the wheel's hub, and is -1 here; at the root the cells are the nodes.
        /// </summary>
        public static int NodeAt(int cell, bool atRoot) => atRoot ? cell : cell - 1;

        /// <summary>How many cells the row has for <paramref name="nodes"/> nodes at most <paramref name="maxCells"/>, Back included.</summary>
        public static int CellCount(int nodes, bool atRoot, int maxCells) =>
            Mathf.Min(atRoot ? nodes : nodes + 1, maxCells);
    }
}
