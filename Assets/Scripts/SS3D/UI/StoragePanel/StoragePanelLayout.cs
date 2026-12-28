using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Inputs;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Screens;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.StoragePanel
{
    /// <summary>
    /// Places <see cref="StoragePanelHost"/>'s open panels (Documents/design/inventory-storage.md §6, the UI bible's
    /// <c>#gameplay/storage</c>): a panel opened from a slot centred over it with its tether on the slot, one opened from a
    /// cell stacked above that whole panel, a new one moved clear of those already open, and one with no slot on screen
    /// (a toolbox, medkit, or locker) placed above the world container in screen space (falling back to a cascade when off
    /// screen). A panel the player has dragged stays where it was put; its tether stretches. The sums are
    /// <see cref="StoragePanelPlacement"/>'s.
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
        /// A panel just added to the root. It is placed once it has a size, and again whenever its size really changes
        /// (compact mode switched) until the player moves it; its tether follows every move.
        /// </summary>
        public void Open(StoragePanelView view)
        {
            // Until it has a size: at the slot, near the world container, or the next cascade place when off screen.
            Vector2 start;
            Rect slot = view.Anchor?.panel != null ? _root.WorldToLocal(view.Anchor.worldBound) : default;
            if (slot.width > 0f)
            {
                start = slot.position;
            }
            else
            {
                view.Anchor = null;
                if (TryGetWorldRect(view.Container, out Rect worldRect))
                {
                    start = new Vector2(worldRect.center.x, worldRect.yMin);
                }
                else
                {
                    start = CascadeOrigin + (CascadeStep * _cascadeIndex);
                    _cascadeIndex = (_cascadeIndex + 1) % CascadeSteps;
                }
            }

            view.style.left = start.x;
            view.style.top = start.y;
            view.RegisterCallback<GeometryChangedEvent>(evt =>
            {
                if (evt.target != view)
                {
                    return;
                }

                if (!view.Moved && StoragePanelPlacement.Resized(view.PlacedSize, evt.newRect.size))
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

        /// <summary>
        /// Once a frame, after the camera has moved: the tether of a panel with no slot follows its container in the world. The
        /// panel itself stays put, so it doesn't swim with the camera while the player reads it.
        /// </summary>
        public void TrackWorld(ScreenProjector screen, StoragePanelView view)
        {
            if (view.Anchor != null || view.Container == null)
            {
                return;
            }

            view.WorldTip ??= new StoragePanelWorldTip(view.Container);
            view.PointAtWorld(view.WorldTip.Find(screen, _root));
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
            else if (TryGetWorldRect(view.Container, out Rect worldRect))
            {
                position = StoragePanelPlacement.Place(worldRect.center.x, worldRect, StoragePanelPlacement.SlotGapPx, size, screen, OthersThan(view));
            }
            else
            {
                position = StoragePanelPlacement.KeepOnScreen(view.layout.position, size, screen);
            }

            view.style.left = position.x;
            view.style.top = position.y;
            view.Placed = true;
            view.PlacedSize = size;
        }

        /// <summary>
        /// Projects a world container's rendered bounds into <see cref="_root"/>'s local panel space so its panel can
        /// spawn centred above it. Returns false when no camera/panel is ready or the object is behind the camera.
        /// </summary>
        [System.Diagnostics.CodeAnalysis.SuppressMessage("SS3D", "SS3D0018:Hang UI on the world through ScreenProjector", Justification = "Read once to place a panel that then stays put.")]
        private bool TryGetWorldRect(AttachedContainer container, out Rect rect)
        {
            rect = default;
            IPanel panel = _root.panel;
            Camera camera = ResolveGameplayCamera();
            if (container == null || panel == null || camera == null)
            {
                return false;
            }

            Transform target = WorldTarget(container);
            if (TryGetWorldBounds(target, out Bounds bounds))
            {
                Vector3 min = bounds.min;
                Vector3 max = bounds.max;
                float minX = float.PositiveInfinity;
                float minY = float.PositiveInfinity;
                float maxX = float.NegativeInfinity;
                float maxY = float.NegativeInfinity;
                bool anyInFront = false;

                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = new(
                        (i & 1) == 0 ? min.x : max.x,
                        (i & 2) == 0 ? min.y : max.y,
                        (i & 4) == 0 ? min.z : max.z);
                    Vector3 screenPoint = camera.WorldToScreenPoint(corner);
                    if (screenPoint.z <= 0f)
                    {
                        continue;
                    }

                    Vector2 local = _root.WorldToLocal(InputInterface.ScreenToPanel(panel, new Vector2(screenPoint.x, screenPoint.y)));
                    minX = Mathf.Min(minX, local.x);
                    minY = Mathf.Min(minY, local.y);
                    maxX = Mathf.Max(maxX, local.x);
                    maxY = Mathf.Max(maxY, local.y);
                    anyInFront = true;
                }

                if (!anyInFront)
                {
                    return false;
                }

                rect = Rect.MinMaxRect(minX, minY, maxX, maxY);
                return true;
            }

            Vector3 pivotScreen = camera.WorldToScreenPoint(target.position);
            if (pivotScreen.z <= 0f)
            {
                return false;
            }

            Vector2 pivotLocal = _root.WorldToLocal(InputInterface.ScreenToPanel(panel, new Vector2(pivotScreen.x, pivotScreen.y)));
            rect = new Rect(pivotLocal, Vector2.zero);
            return true;
        }

        private static bool TryGetWorldBounds(Transform target, out Bounds bounds)
        {
            bounds = default;
            bool hasBounds = false;

            Renderer[] renderers = target.GetComponentsInChildren<Renderer>();
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null || !r.enabled)
                {
                    continue;
                }

                if (!hasBounds)
                {
                    bounds = r.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(r.bounds);
                }
            }

            if (hasBounds)
            {
                return true;
            }

            Collider[] colliders = target.GetComponentsInChildren<Collider>();
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider c = colliders[i];
                if (c == null || !c.enabled)
                {
                    continue;
                }

                if (!hasBounds)
                {
                    bounds = c.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(c.bounds);
                }
            }

            return hasBounds;
        }

        /// <summary>The object in the world a container belongs to: what the player clicks to open it.</summary>
        internal static Transform WorldTarget(AttachedContainer container) =>
            container.ContainerInteractive != null ? container.ContainerInteractive.transform : container.transform;

        internal static Camera ResolveGameplayCamera()
        {
            if (SubSystems.TryGet(out CameraSubSystem cameras)
                && cameras.PlayerCamera != null
                && cameras.PlayerCamera.TryGetComponent(out Camera playerCamera))
            {
                return playerCamera;
            }

            return null;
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
