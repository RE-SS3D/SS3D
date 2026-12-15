using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.StoragePanel
{
    /// <summary>
    /// Places <see cref="StoragePanelHost"/>'s open panels (Documents/design/inventory-storage.md §6, the UI bible's
    /// <c>#gameplay/storage</c>): a panel opened from a slot centred over it with its tether on the slot, one opened from a
    /// cell stacked above that whole panel, a new one moved clear of those already open, and one with no slot on screen (a
    /// locker) cascaded with no tether. A panel the player has dragged stays where it was put; its tether stretches. The
    /// sums are <see cref="StoragePanelPlacement"/>'s.
    /// </summary>
    internal sealed class StoragePanelLayout
    {
        private static readonly Vector2 CascadeOrigin = new(160f, 120f);
        private static readonly Vector2 CascadeStep = new(40f, 30f);
        private const int CascadeSteps = 6;

        private readonly VisualElement _root;
        private readonly IEnumerable<StoragePanelView> _open;
        private readonly List<Rect> _others = new();
        private int _cascadeIndex;

        /// <param name="root">The storage document's root, the panels' parent.</param>
        /// <param name="open">The host's open panels, live.</param>
        public StoragePanelLayout(VisualElement root, IEnumerable<StoragePanelView> open)
        {
            _root = root;
            _open = open;
        }

        /// <summary>
        /// A panel just added to the root. It is placed once it has a size, and again whenever its size changes (compact
        /// mode switched) until the player moves it; its tether follows every move.
        /// </summary>
        public void Open(StoragePanelView view)
        {
            // Until it has a size: at the slot, or the next cascade place when there is none on screen.
            Vector2 start = CascadeOrigin + (CascadeStep * _cascadeIndex);
            Rect slot = view.Anchor?.panel != null ? _root.WorldToLocal(view.Anchor.worldBound) : default;
            if (slot.width > 0f)
            {
                start = slot.position;
            }
            else
            {
                view.Anchor = null;
                _cascadeIndex = (_cascadeIndex + 1) % CascadeSteps;
            }

            view.style.left = start.x;
            view.style.top = start.y;
            view.RegisterCallback<GeometryChangedEvent>(evt =>
            {
                if (evt.target != view)
                {
                    return;
                }

                if (evt.oldRect.size != evt.newRect.size && !view.Moved)
                {
                    Place(view);
                }

                view.RefreshTether();
            });
        }

        /// <summary>Back to the first cascade place: the game scene has gone, and every panel with it.</summary>
        public void ResetCascade() => _cascadeIndex = 0;

        /// <summary>
        /// Once a frame: a slot that moved (its panel dragged, the HUD laid out again) takes its panel along, or only the
        /// tether when the player has put the panel somewhere.
        /// </summary>
        public void Track(StoragePanelView view)
        {
            VisualElement anchor = view.Anchor;
            if (anchor == null || (anchor.panel != null && anchor.worldBound == view.TetheredTo))
            {
                return;
            }

            if (!view.Moved)
            {
                Place(view);
            }

            view.RefreshTether();
        }

        private void Place(StoragePanelView view)
        {
            Vector2 size = view.layout.size;
            Rect screen = new(0f, 0f, _root.layout.width, _root.layout.height);
            if (!(size.x > 0f) || !(size.y > 0f) || !(screen.width > 0f) || !(screen.height > 0f))
            {
                return;
            }

            Vector2 position;
            VisualElement anchor = view.Anchor;
            Rect slot = anchor?.panel != null ? _root.WorldToLocal(anchor.worldBound) : default;
            if (slot.width > 0f)
            {
                // A cell of another panel: clear that whole panel, keep the tether on the cell.
                StoragePanelView host = anchor.GetFirstAncestorOfType<StoragePanelView>();
                Rect over = host != null ? host.layout : slot;
                float gap = host != null ? StoragePanelPlacement.NestedGapPx : StoragePanelPlacement.SlotGapPx;
                position = StoragePanelPlacement.Place(slot.center.x, over, gap, size, screen, OthersThan(view));
            }
            else
            {
                position = StoragePanelPlacement.KeepOnScreen(view.layout.position, size, screen);
            }

            view.style.left = position.x;
            view.style.top = position.y;
            view.Placed = true;
        }

        /// <summary>
        /// The panels already placed, where they were put: their left and top as set, since two panels placed in one
        /// layout pass (both pockets) have not been laid out there yet.
        /// </summary>
        private IReadOnlyList<Rect> OthersThan(StoragePanelView view)
        {
            _others.Clear();
            foreach (StoragePanelView other in _open)
            {
                Vector2 size = other.layout.size;
                if (other != view && other.Placed && size.x > 0f)
                {
                    _others.Add(new Rect(other.style.left.value.value, other.style.top.value.value, size.x, size.y));
                }
            }

            return _others;
        }
    }
}
