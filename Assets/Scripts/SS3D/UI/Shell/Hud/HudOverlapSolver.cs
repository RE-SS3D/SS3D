using System.Collections.Generic;
using UnityEngine;

namespace SS3D.UI.Shell.Hud
{
    /// <summary>
    /// The sums behind <see cref="HudLayout"/>: where each static HUD element goes so none overlaps another. Boxes are
    /// placed in order: an anchored one stays put, and a pushed one that overlaps anything already placed moves along its
    /// push direction until it is clear, <c>gap</c> away from what it passed. When that would take its leading edge off
    /// the screen it tries the opposite direction, and when neither fits it stays where it is. A moved box is in the way
    /// of the boxes after it, unless it doesn't block (a storage panel, which only clears the HUD). Rects are panel space,
    /// y down.
    /// </summary>
    public static class HudOverlapSolver
    {
        /// <summary>
        /// One element to place: its own rect, unmoved, how it may move, and whether the boxes after it move off it. An
        /// empty rect takes no part.
        /// </summary>
        public readonly struct Box
        {
            public readonly Rect Rect;
            public readonly HudPush Push;
            public readonly bool Blocks;

            public Box(Rect rect, HudPush push, bool blocks = true)
            {
                Rect = rect;
                Push = push;
                Blocks = blocks;
            }
        }

        private const float Epsilon = 0.5f;

        /// <summary>
        /// Fills <paramref name="offsets"/> (at least as long as <paramref name="boxes"/>) with each box's move;
        /// <paramref name="placed"/> is scratch, cleared first.
        /// </summary>
        public static void Solve(IReadOnlyList<Box> boxes, Rect screen, float gap, Vector2[] offsets, List<Rect> placed)
        {
            placed.Clear();
            for (int i = 0; i < boxes.Count; i++)
            {
                Box box = boxes[i];
                offsets[i] = Vector2.zero;
                if (box.Push == HudPush.None || !(box.Rect.width > 0f) || !(box.Rect.height > 0f))
                {
                    continue;
                }

                Rect rect = box.Rect;
                if (box.Push != HudPush.Anchored)
                {
                    Vector2 direction = DirectionOf(box.Push);
                    if (TrySweep(box.Rect, direction, screen, gap, placed, out Rect moved)
                        || TrySweep(box.Rect, -direction, screen, gap, placed, out moved))
                    {
                        rect = moved;
                    }

                    offsets[i] = rect.position - box.Rect.position;
                }

                if (box.Blocks)
                {
                    placed.Add(rect);
                }
            }
        }

        /// <summary>Moves <paramref name="rect"/> along <paramref name="direction"/> past everything it meets.</summary>
        private static bool TrySweep(Rect rect, Vector2 direction, Rect screen, float gap, List<Rect> placed, out Rect moved)
        {
            moved = rect;

            // Each step passes one placed box for good (the sweep only goes one way), so this many always ends it.
            for (int step = 0; step <= placed.Count; step++)
            {
                int hit = FirstOverlap(moved, placed);
                if (hit < 0)
                {
                    return step == 0 || LeadingEdgeOnScreen(moved, direction, screen);
                }

                Rect obstacle = placed[hit];
                if (direction.y < 0f)
                {
                    moved.y = obstacle.yMin - gap - moved.height;
                }
                else if (direction.y > 0f)
                {
                    moved.y = obstacle.yMax + gap;
                }
                else if (direction.x < 0f)
                {
                    moved.x = obstacle.xMin - gap - moved.width;
                }
                else
                {
                    moved.x = obstacle.xMax + gap;
                }

                if (!LeadingEdgeOnScreen(moved, direction, screen))
                {
                    return false;
                }
            }

            return false;
        }

        private static int FirstOverlap(Rect rect, List<Rect> placed)
        {
            for (int i = 0; i < placed.Count; i++)
            {
                Rect other = placed[i];
                if (rect.xMin < other.xMax - Epsilon && rect.xMax > other.xMin + Epsilon
                    && rect.yMin < other.yMax - Epsilon && rect.yMax > other.yMin + Epsilon)
                {
                    return i;
                }
            }

            return -1;
        }

        private static bool LeadingEdgeOnScreen(Rect rect, Vector2 direction, Rect screen)
        {
            if (direction.y < 0f)
            {
                return rect.yMin >= screen.yMin - Epsilon;
            }

            if (direction.y > 0f)
            {
                return rect.yMax <= screen.yMax + Epsilon;
            }

            return direction.x < 0f ? rect.xMin >= screen.xMin - Epsilon : rect.xMax <= screen.xMax + Epsilon;
        }

        /// <summary>The push as a panel-space step: y grows downward, so up is negative.</summary>
        private static Vector2 DirectionOf(HudPush push)
        {
            return push switch
            {
                HudPush.Up => new Vector2(0f, -1f),
                HudPush.Down => new Vector2(0f, 1f),
                HudPush.Left => new Vector2(-1f, 0f),
                _ => new Vector2(1f, 0f),
            };
        }
    }
}
