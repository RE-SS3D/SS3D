using System.Collections.Generic;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Grabbing;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Selection;
using UnityEngine;

namespace SS3D.Systems.Interactions
{
    /// <summary>
    /// Owner-client hover probe for the game cursor's hands: asks, of the hovered object, whether a click would pick
    /// it up (open hand), operate it with an empty hand (pressing finger: its panel, door, lid or switch) or, with Ctrl
    /// held, start dragging it (closed hand). It asks the pipeline the same question a click does
    /// (<see cref="InteractionPipeline.HasViableInteraction{T}"/>: range, intent, free hand, the target's own rules), so
    /// the hand never promises what the click then refuses. Like the hover outline it re-asks at 10 Hz while the same
    /// object stays hovered, and runs full Discover only under an <see cref="IUseTarget"/> that has a viable use verb, to
    /// check the click would run that verb and not another (see the interactions-runtime pitfalls). With an item in hand
    /// <see cref="HoverClickProbe"/> answers the finger instead, from the discovery it runs anyway.
    /// </summary>
    public sealed class HoverHandProbe
    {
        /// <summary>Re-ask rate while the same object, source and Ctrl state hold.</summary>
        private const float EvalIntervalSeconds = 0.1f;

        private readonly List<IInteractionTarget> _targets = new(8);
        private InteractionEvent _event;
        private IInteractionSource _eventSource;

        private Selectable _selectable;
        private IInteractionSource _source;
        private bool _dragModifier;
        private bool _evaluated;
        private float _nextEvalTime;
        private bool _canGrab;
        private bool _canDrag;
        private bool _canUse;
        private bool _canTighten;

        /// <summary>The hand to show now (<see cref="HoverHand.None"/> when nothing is hovered or viable).</summary>
        public HoverHand Current { get; private set; }

        public void Refresh(
            SelectionSubSystem selectionSystem,
            Camera camera,
            IntentType intent,
            IInteractionSource source,
            bool dragModifierHeld,
            bool dragging)
        {
            Selectable hovered = selectionSystem != null ? selectionSystem.GetCurrentSelectable() : null;
            if (hovered == null || source == null)
            {
                Clear();
                return;
            }

            float now = Time.unscaledTime;
            bool changed = !_evaluated
                || hovered != _selectable
                || !ReferenceEquals(source, _source)
                || dragModifierHeld != _dragModifier;
            if (changed || now >= _nextEvalTime)
            {
                Evaluate(hovered, camera, intent, source, dragModifierHeld);
                _selectable = hovered;
                _source = source;
                _dragModifier = dragModifierHeld;
                _evaluated = true;
                _nextEvalTime = now + EvalIntervalSeconds;
            }

            Current = HoverHandRules.Resolve(dragModifierHeld, dragging, _canGrab, _canDrag, _canUse, _canTighten);
        }

        public void Clear()
        {
            _selectable = null;
            _source = null;
            _evaluated = false;
            _canGrab = false;
            _canDrag = false;
            _canUse = false;
            _canTighten = false;
            Current = HoverHand.None;
        }

        private void Evaluate(Selectable hovered, Camera camera, IntentType intent, IInteractionSource source, bool dragModifierHeld)
        {
            _canGrab = false;
            _canDrag = false;
            _canUse = false;
            _canTighten = false;

            // Only the question the click would ask: Ctrl clicks drag, plain clicks interact. The component checks
            // are cheap pre-filters (walls and floors have none of them), so most hovers never reach the pipeline.
            bool askGrab = !dragModifierHeld && hovered.GetComponentInParent<Item>() != null;
            bool askDrag = dragModifierHeld && hovered.GetComponentInParent<IDragTarget>() != null;
            bool askUse = !dragModifierHeld && source is Hand && hovered.GetComponentInParent<IUseTarget>() != null;
            if (!askGrab && !askDrag && !askUse)
            {
                return;
            }

            InteractionDiscovery.CollectTargetsInto(source, hovered.gameObject, _targets);
            InteractionEvent interactionEvent = GetOrCreateEvent(source);
            if (SelectionTargetUtility.TryResolveInteractionPoint(camera, hovered, out Vector3 point, out Vector3 normal))
            {
                interactionEvent.SetResolvedHit(point, normal);
            }
            else
            {
                interactionEvent.ClearResolvedHit();
            }

            interactionEvent.Target = null;
            if (askGrab)
            {
                _canGrab = InteractionPipeline.HasViableInteraction<PickupInteraction>(source, _targets, interactionEvent, intent)
                    || InteractionPipeline.HasViableInteraction<StackPickupInteraction>(source, _targets, interactionEvent, intent);
            }

            if (askDrag)
            {
                _canDrag = InteractionPipeline.HasViableInteraction<DragInteraction>(source, _targets, interactionEvent, intent);
                _canTighten = InteractionPipeline.HasViableInteraction<TightenGrabInteraction>(source, _targets, interactionEvent, intent);
            }

            // A grab wins the click, so a use is asked about only when there is none. A viable use verb is not enough:
            // an airlock's wires are on its menu with an empty hand while the click opens the door, and an open locker's
            // click may take an item out. So the click's own discovery, which allocates, settles it, and only after the
            // cheap check found a use verb.
            if (askUse && !_canGrab)
            {
                _canUse = InteractionPipeline.HasViableInteraction<IUseInteraction>(source, _targets, interactionEvent, intent)
                    && HoverClickProbe.DefaultEntry(source, hovered, camera, intent) is IUseInteraction;
            }
        }

        private InteractionEvent GetOrCreateEvent(IInteractionSource source)
        {
            if (_event == null || !ReferenceEquals(_eventSource, source))
            {
                _event = new InteractionEvent(source, null);
                _eventSource = source;
            }

            return _event;
        }
    }
}
