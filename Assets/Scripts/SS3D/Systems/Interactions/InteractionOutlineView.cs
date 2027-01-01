#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Rendering.URP;
using SS3D.Systems.Selection;
using SS3D.Systems.Tile.FloorVisuals;
using UnityEngine;
using Actor = SS3D.Core.Behaviours.Actor;

namespace SS3D.Systems.Interactions
{
    /// <summary>
    /// Renders a coloured mesh outline for interaction feedback on a <see cref="Selectable"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class InteractionOutlineView : Actor
    {
        public enum OutlineState
        {
            Hidden,
            Pending,
            Available,
            Unavailable,
            /// <summary>Open in the admin inspector; held by <see cref="SetInspected"/> over hover and pending.</summary>
            Inspected,
            /// <summary>Aimed at with a tool that would work on it (<see cref="IAimMarker"/>); shows with hover hints off too.</summary>
            AimReady,
            /// <summary>Aimed at with a tool that can do nothing to it; shows with hover hints off too.</summary>
            AimRefused,
        }

        /// <summary>Name of the child GameObjects that hold outline shells.</summary>
        public const string OutlineObjectName = "InteractionOutline";

        private static readonly HashSet<int> PendingSelectableIds = new();
        private static readonly Dictionary<int, InteractionOutlineView> PendingViews = new();

        private static readonly Color PendingColor = new(0.55f, 0.85f, 1f, 1f);
        private static readonly Color AvailableColor = new(0.15f, 0.95f, 0.35f, 1f);
        private static readonly Color UnavailableColor = new(0.98f, 0.88f, 0.15f, 1f);
        private static readonly Color RefusedColor = new(1f, 0.15f, 0.1f, 1f);
        private static readonly Color InspectedColor = new(1f, 0.35f, 0.35f, 1f);
        private static InteractionOutlineView InspectedView;

        private readonly List<Renderer> _sources = new();
        private OutlineState _currentState;

        public void SetState(OutlineState state)
        {
            // The admin inspector holds its outline: hover and pending can't repaint the thing it has open.
            if (InspectedView == this)
            {
                state = OutlineState.Inspected;
            }

            if (!HoverHints.Enabled && state is not (OutlineState.Inspected or OutlineState.AimReady or OutlineState.AimRefused))
            {
                state = OutlineState.Hidden;
            }

            if (!isActiveAndEnabled || _currentState == state)
                return;

            _currentState = state;
            if (state == OutlineState.Hidden)
            {
                ClearSources();
                return;
            }

            if (_sources.Count == 0)
                CollectSources(transform, GetComponent<Selectable>());

            Color color = state switch
            {
                OutlineState.Pending => PendingColor,
                OutlineState.Available => AvailableColor,
                OutlineState.Unavailable => UnavailableColor,
                OutlineState.Inspected => InspectedColor,
                OutlineState.AimReady => AvailableColor,
                OutlineState.AimRefused => RefusedColor,
                _ => AvailableColor,
            };

            foreach (Renderer source in _sources)
            {
                if (source != null)
                    InteractionSilhouettes.Show(source, color);
            }
        }

        private void ClearSources()
        {
            foreach (Renderer source in _sources)
                InteractionSilhouettes.Hide(source);
            _sources.Clear();
        }

        protected override void OnDisabled()
        {
            _currentState = OutlineState.Hidden;
            ClearSources();
            base.OnDisabled();
        }

        protected override void OnEnabled()
        {
            base.OnEnabled();
            if (InspectedView == this)
                SetState(OutlineState.Inspected);
        }

        protected override void OnDestroyed()
        {
            base.OnDestroyed();

            int selectableId = GetComponent<Selectable>()?.GetInstanceID() ?? 0;
            if (selectableId != 0)
            {
                PendingSelectableIds.Remove(selectableId);
                PendingViews.Remove(selectableId);
            }

            ClearSources();
        }

        /// <summary>
        /// Outline shells own their own <see cref="Renderer.enabled"/> state. Bulk renderer toggles
        /// (map editor show-all, layer dimming, item visibility) must skip them, or every object that
        /// was ever hovered keeps a visible outline.
        /// </summary>
        public static bool IsOutlineRenderer(Renderer renderer) =>
            renderer != null && renderer.transform.name == OutlineObjectName;

        /// <summary>
        /// Removes every outline shell under <paramref name="root"/>, a throwaway preview clone, so none shows in the icon it is
        /// rendered for. Must DestroyImmediate: Coimbra Dispose → Destroy is end-of-frame, but the preview camera renders in this
        /// frame while hover shells are still enabled.
        /// </summary>
        public static void DestroyShells(Transform root)
        {
            for (int i = root.childCount - 1; i >= 0; i--)
            {
                Transform child = root.GetChild(i);
                if (child.name == OutlineObjectName)
                {
                    UnityEngine.Object.DestroyImmediate(child.gameObject);
                    continue;
                }

                DestroyShells(child);
            }
        }

        /// <summary>
        /// Holds the admin inspector's outline on <paramref name="selectable"/> (Decision 9), whatever hover does, until
        /// another selectable or null replaces it. Shows with hover hints off too.
        /// </summary>
        public static void SetInspected(Selectable selectable)
        {
            InteractionOutlineView next = selectable != null ? GetOrCreate(selectable) : null;
            if (InspectedView == next)
            {
                return;
            }

            InteractionOutlineView previous = InspectedView;
            InspectedView = next;
            if (previous)
            {
                previous.SetState(OutlineState.Hidden);
            }

            if (next)
            {
                next.SetState(OutlineState.Inspected);
            }
        }

        [SessionReset(StateScope.Session, ResetExpect.Clears, Reason = "the view under inspection belongs to the session")]
        private static int ResetInspected()
        {
            int found = InspectedView != null ? 1 : 0;
            InspectedView = null;
            return found;
        }

        public static bool IsPending(Selectable selectable)
        {
            return selectable != null && PendingSelectableIds.Contains(selectable.GetInstanceID());
        }

        public static void TryBeginPending(IInteraction interaction, InteractionEvent interactionEvent)
        {
            if (interaction is IDelayedInteraction)
            {
                return;
            }

            if (!TryGetSelectable(interactionEvent, out Selectable selectable))
            {
                return;
            }

            InteractionOutlineView view = GetOrCreate(selectable);
            int selectableId = selectable.GetInstanceID();
            PendingSelectableIds.Add(selectableId);
            PendingViews[selectableId] = view;
            view.SetState(OutlineState.Pending);
        }

        public static void ClearPendingExcept(Selectable hovered)
        {
            int hoveredId = hovered != null ? hovered.GetInstanceID() : 0;

            foreach (int selectableId in new List<int>(PendingSelectableIds))
            {
                if (selectableId == hoveredId)
                {
                    continue;
                }

                ClearPendingView(selectableId);
            }
        }

        public static void ClearPending()
        {
            foreach (int selectableId in new List<int>(PendingSelectableIds))
            {
                ClearPendingView(selectableId);
            }

            PendingSelectableIds.Clear();
            PendingViews.Clear();
        }

        private static void ClearPendingView(int selectableId)
        {
            if (PendingViews.TryGetValue(selectableId, out InteractionOutlineView view) && view != null)
            {
                view.SetState(OutlineState.Hidden);
            }

            PendingSelectableIds.Remove(selectableId);
            PendingViews.Remove(selectableId);
        }

        public static InteractionOutlineView GetOrCreate(Selectable selectable)
        {
            if (!selectable.TryGetComponent(out InteractionOutlineView outlineView))
            {
                outlineView = selectable.gameObject.AddComponent<InteractionOutlineView>();
            }

            return outlineView;
        }

        private static bool TryGetSelectable(InteractionEvent interactionEvent, out Selectable selectable)
        {
            selectable = null;

            if (interactionEvent?.Target is not IGameObjectProvider provider)
            {
                return false;
            }

            selectable = provider.GameObject.GetComponentInParent<Selectable>();
            return selectable != null;
        }

        private void CollectSources(Transform root, Selectable owner)
        {
            if (root.name == OutlineObjectName || root.TryGetComponent(out FloorInsetLid _))
                return;
            if (root.TryGetComponent(out Selectable nested) && nested != owner)
                return;

            if (root.TryGetComponent(out Renderer source) && source is MeshRenderer or SkinnedMeshRenderer
                && (source.renderingLayerMask & SelectionRenderingLayers.ExcludeFromSelectionPick) == 0)
                _sources.Add(source);

            for (int i = 0; i < root.childCount; i++)
                CollectSources(root.GetChild(i), owner);
        }
    }
}
