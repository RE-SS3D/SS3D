#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.Shell.Hud
{
    /// <summary>
    /// Keeps the static HUD elements from overlapping, and the open storage panels off them
    /// (<see cref="HudSettings.PushApartOverlaps"/>). Once a frame it measures every attached <see cref="HudMover"/>'s
    /// footprint (the union of what it draws, without the move it already has), places them with
    /// <see cref="HudOverlapSolver"/> (anchored ones first, then in <see cref="HudElement"/> order) and hands each its move,
    /// which it eases toward. Movers on different panels are solved apart, since their pixels don't compare. A hidden
    /// element takes no part, and keeps its move for when it shows again.
    /// </summary>
    public static class HudLayout
    {
        private static readonly List<HudMover> Movers = new();
        private static readonly List<HudMover> PanelMovers = new();
        private static readonly List<HudOverlapSolver.Box> Boxes = new();
        private static readonly List<Rect> Placed = new();
        private static readonly HashSet<IPanel> SolvedPanels = new();
        private static readonly List<VisualElement> Screens = new();
        private static readonly Dictionary<IPanel, float> Gaps = new();
        private static Vector2[] Offsets = new Vector2[16];
        private static int LastSolvedFrame = -1;
        private static bool OrderDirty;
        private static bool PlacesChanged;

        /// <summary>
        /// Raised after a solve that placed an element somewhere new: one showed, hid or moved. A surface sized by
        /// <see cref="TopLimit"/> fits itself again.
        /// </summary>
        public static event Action Changed;

        /// <summary>The movers on a panel now; for automation.</summary>
        public static IReadOnlyList<HudMover> Attached => Movers;

        /// <summary>
        /// Marks where the HUD's screen is on a panel that holds more than the HUD (a preview window): pushes stop at its
        /// edges and the gap scales with it. A panel without one is all screen.
        /// </summary>
        public static void SetScreen(VisualElement screen, bool on)
        {
            Screens.Remove(screen);
            if (on)
            {
                Screens.Add(screen);
            }
        }

        internal static void Register(HudMover mover)
        {
            if (!Movers.Contains(mover))
            {
                Movers.Add(mover);
                OrderDirty = true;
            }
        }

        internal static void Unregister(HudMover mover)
        {
            Movers.Remove(mover);
            mover.TargetOffset = Vector2.zero;
            mover.WasShown = false;
        }

        /// <summary>A mover's place in the order changed.</summary>
        internal static void Reorder() => OrderDirty = true;

        /// <summary>
        /// Solves every panel once a frame; each mover's tick calls it, and only the first one in a frame works. In edit
        /// mode the frame count can stand still (a preview window), so a mover ticking a second time also starts a new one.
        /// </summary>
        internal static void SolveThisFrame(HudMover caller)
        {
            if (LastSolvedFrame == Time.frameCount && !caller.TickedSinceSolve)
            {
                caller.TickedSinceSolve = true;
                return;
            }

            LastSolvedFrame = Time.frameCount;
            for (int i = 0; i < Movers.Count; i++)
            {
                Movers[i].TickedSinceSolve = false;
            }

            caller.TickedSinceSolve = true;
            bool push = HudSettings.Current.PushApartOverlaps;
            if (OrderDirty)
            {
                OrderDirty = false;
                Movers.Sort(CompareOrder);
            }

            SolvedPanels.Clear();
            for (int i = 0; i < Movers.Count; i++)
            {
                IPanel panel = Movers[i].Target.panel;
                if (panel != null && SolvedPanels.Add(panel))
                {
                    Solve(panel, push);
                }
            }

            if (PlacesChanged)
            {
                PlacesChanged = false;
                Changed?.Invoke();
            }
        }

        /// <summary>
        /// How far down from the top the static HUD elements on <paramref name="self"/>'s panel reach above
        /// <paramref name="belowY"/>, within <paramref name="xMin"/>..<paramref name="xMax"/> (panel pixels), the HUD's gap
        /// included: the lowest such bottom edge, or negative infinity when nothing is there. A surface that grows toward
        /// the top edge stops at it (the OOC column's open panel under the alert chips). <paramref name="self"/>, storage
        /// panels (they come and go) and elements left out (radio cards) don't count.
        /// </summary>
        public static float TopLimit(VisualElement self, float xMin, float xMax, float belowY)
        {
            float limit = float.NegativeInfinity;
            IPanel panel = self?.panel;
            if (panel == null)
            {
                return limit;
            }

            Gaps.TryGetValue(panel, out float gap);
            foreach (HudMover mover in Movers)
            {
                Rect placed = mover.PlacedRect;
                if (mover.Target == self || mover.Target.panel != panel || mover.Element == HudElement.StoragePanels || placed.width <= 0f
                    || placed.height <= 0f || placed.xMax <= xMin || placed.xMin >= xMax || placed.yMax > belowY)
                {
                    continue;
                }

                limit = Mathf.Max(limit, placed.yMax + gap);
            }

            return limit;
        }

        private static void Solve(IPanel panel, bool push)
        {
            PanelMovers.Clear();
            Boxes.Clear();
            foreach (HudMover mover in Movers)
            {
                if (mover.Target.panel != panel)
                {
                    continue;
                }

                // A held one (a panel under the pointer) is where it is drawn and stays there; the others move off it.
                Rect footprint = UnmovedFootprint(mover);
                HudPush held = mover.Push;
                if (mover.Held && footprint.width > 0f)
                {
                    footprint.position += DrawnMove(mover);
                    held = HudPush.Anchored;
                }

                PanelMovers.Add(mover);
                Boxes.Add(new HudOverlapSolver.Box(footprint, held));
            }

            if (Offsets.Length < Boxes.Count)
            {
                Offsets = new Vector2[Boxes.Count * 2];
            }

            Rect screen = panel.visualTree.worldBound;
            float gapScale = 1f;
            foreach (VisualElement marked in Screens)
            {
                if (marked.panel == panel)
                {
                    screen = marked.worldBound;
                    gapScale = marked.worldTransform.lossyScale.x;
                    break;
                }
            }

            float gap = HudSettings.Current.OverlapGap * gapScale;
            Gaps[panel] = gap;
            if (push)
            {
                HudOverlapSolver.Solve(Boxes, screen, gap, Offsets, Placed);
            }
            else
            {
                Array.Clear(Offsets, 0, Boxes.Count);
            }

            for (int i = 0; i < PanelMovers.Count; i++)
            {
                HudMover mover = PanelMovers[i];
                Rect rect = Boxes[i].Rect;
                bool shown = rect.width > 0f && rect.height > 0f;
                Rect placed = shown ? new Rect(rect.position + Offsets[i], rect.size) : Rect.zero;
                if (!Approximately(placed, mover.PlacedRect))
                {
                    mover.PlacedRect = placed;
                    PlacesChanged = true;
                }

                if (!push)
                {
                    continue;
                }

                if (shown)
                {
                    if (!mover.WasShown)
                    {
                        mover.SnapNext();
                    }

                    mover.TargetOffset = Offsets[i];
                }

                mover.WasShown = shown;
            }
        }

        private static bool Approximately(Rect a, Rect b) =>
            Mathf.Abs(a.x - b.x) < 0.5f && Mathf.Abs(a.y - b.y) < 0.5f
            && Mathf.Abs(a.width - b.width) < 0.5f && Mathf.Abs(a.height - b.height) < 0.5f;

        /// <summary>Where the element would be drawn without its move: its footprint less the mover's translate.</summary>
        private static Rect UnmovedFootprint(HudMover mover)
        {
            if (mover.Push == HudPush.None || !Shown(mover.MeasuredRoot))
            {
                return Rect.zero;
            }

            bool any = false;
            Rect union = default;
            Accumulate(mover.MeasuredRoot, ref union, ref any);
            if (!any)
            {
                return Rect.zero;
            }

            union.position -= DrawnMove(mover);
            return union;
        }

        /// <summary>The translate on the mover's target in panel pixels (it is set in the target's parent's).</summary>
        private static Vector2 DrawnMove(HudMover mover)
        {
            Vector3 moved = mover.Target.resolvedStyle.translate;
            return new Vector2(moved.x, moved.y) * mover.ParentScale;
        }

        /// <summary>The element and every ancestor displayed, visible and not faded out.</summary>
        private static bool Shown(VisualElement element)
        {
            for (VisualElement e = element; e != null; e = e.hierarchy.parent)
            {
                IResolvedStyle style = e.resolvedStyle;
                if (style.display == DisplayStyle.None || style.visibility == Visibility.Hidden || style.opacity < 0.01f)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Unions the world rect of everything under <paramref name="element"/> that draws, skipping hidden subtrees.</summary>
        private static void Accumulate(VisualElement element, ref Rect union, ref bool any)
        {
            IResolvedStyle style = element.resolvedStyle;
            if (style.display == DisplayStyle.None || style.visibility == Visibility.Hidden || style.opacity < 0.01f
                || IsIgnored(element))
            {
                return;
            }

            if (Draws(element, style))
            {
                Rect bound = element.worldBound;
                if (bound.width > 0f && bound.height > 0f && !float.IsNaN(bound.x) && !float.IsNaN(bound.y))
                {
                    union = any ? Rect.MinMaxRect(
                        Mathf.Min(union.xMin, bound.xMin),
                        Mathf.Min(union.yMin, bound.yMin),
                        Mathf.Max(union.xMax, bound.xMax),
                        Mathf.Max(union.yMax, bound.yMax)) : bound;
                    any = true;
                }
            }

            int count = element.hierarchy.childCount;
            for (int i = 0; i < count; i++)
            {
                Accumulate(element.hierarchy[i], ref union, ref any);
            }
        }

        /// <summary>
        /// Names that show under the pointer (slot, Expand toggle and vitals names) hang well outside their element
        /// and come and go, so they never count.
        /// </summary>
        private static bool IsIgnored(VisualElement element)
        {
            return element.ClassListContains(HudFrame.FootprintIgnoreClass)
                || element.ClassListContains("inventory-slot__label-host")
                || element.ClassListContains("equipment-grid__toggle-label-host")
                || element.ClassListContains("vitals__name-host");
        }

        private static bool Draws(VisualElement element, IResolvedStyle style)
        {
            if (style.backgroundColor.a > 0.01f || element.generateVisualContent != null)
            {
                return true;
            }

            Background background = style.backgroundImage;
            if (background.texture != null || background.sprite != null || background.vectorImage != null
                || background.renderTexture != null)
            {
                return true;
            }

            if ((style.borderTopWidth > 0f && style.borderTopColor.a > 0.01f)
                || (style.borderBottomWidth > 0f && style.borderBottomColor.a > 0.01f)
                || (style.borderLeftWidth > 0f && style.borderLeftColor.a > 0.01f)
                || (style.borderRightWidth > 0f && style.borderRightColor.a > 0.01f))
            {
                return true;
            }

            return element switch
            {
                TextElement text => !string.IsNullOrEmpty(text.text),
                Image image => image.image != null || image.sprite != null || image.vectorImage != null,
                _ => false,
            };
        }

        private static int CompareOrder(HudMover a, HudMover b)
        {
            int anchoredFirst = (a.Push == HudPush.Anchored ? 0 : 1).CompareTo(b.Push == HudPush.Anchored ? 0 : 1);
            if (anchoredFirst != 0)
            {
                return anchoredFirst;
            }

            int element = ((int)a.Element).CompareTo((int)b.Element);
            return element != 0 ? element : a.Rank.CompareTo(b.Rank);
        }
    }
}
