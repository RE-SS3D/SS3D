using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Selection;
using UnityEngine;

namespace SS3D.Systems.Interactions
{
    /// <summary>
    /// Owner-client hover probe for the placing cursor: asks whether a plain click on the hovered spot would put the
    /// held item down (floor, table). It asks the click's own question, the entry <c>HandleRunPrimary</c> would run
    /// (<see cref="InteractionPipeline.DefaultIndex"/> of the viable interactions), so a door's Open, a container's
    /// Store or a tool's use shows no cross where the click would do that instead. It runs the full discovery, which
    /// allocates, so it only runs with an item in hand in Help intent, and about 10 times a second, never per frame
    /// (see the interactions-runtime pitfalls).
    /// </summary>
    public sealed class HoverPlaceProbe
    {
        private const float EvalIntervalSeconds = 0.1f;

        private Selectable _selectable;
        private IInteractionSource _source;
        private bool _evaluated;
        private float _nextEvalTime;

        /// <summary>A click on the hovered spot would put the held item down.</summary>
        public bool CanPlace { get; private set; }

        public void Refresh(
            SelectionSubSystem selectionSystem,
            Camera camera,
            IntentType intent,
            IInteractionSource source,
            bool dragModifierHeld)
        {
            Selectable hovered = selectionSystem != null ? selectionSystem.GetCurrentSelectable() : null;

            // Only a held item is put down (an empty hand's source is the hand itself); Drop is a Help verb; with Ctrl
            // held the click is a drag click.
            if (hovered == null || source == null || source is Hand || intent != IntentType.Help || dragModifierHeld)
            {
                Clear();
                return;
            }

            float now = Time.unscaledTime;
            bool changed = !_evaluated || hovered != _selectable || !ReferenceEquals(source, _source);
            if (!changed && now < _nextEvalTime)
            {
                return;
            }

            _selectable = hovered;
            _source = source;
            _evaluated = true;
            _nextEvalTime = now + EvalIntervalSeconds;
            CanPlace = ClickWouldDrop(source, hovered, camera, intent);
        }

        public void Clear()
        {
            _selectable = null;
            _source = null;
            _evaluated = false;
            CanPlace = false;
        }

        private static bool ClickWouldDrop(IInteractionSource source, Selectable hovered, Camera camera, IntentType intent)
        {
            System.Collections.Generic.List<InteractionEntry> entries = InteractionDispatch.FilterRadialInteractions(
                InteractionDiscovery.GetViableInteractionsFromSelection(source, hovered, camera, intent, out _));
            int index = InteractionPipeline.DefaultIndex(entries);
            return index >= 0 && entries[index].Interaction is DropInteraction;
        }
    }
}
