using System.Collections.Generic;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Selection;
using UnityEngine;

namespace SS3D.Systems.Interactions
{
    /// <summary>What a plain click with the held item would do to the hovered spot, as far as the game cursor cares.</summary>
    public enum HeldClick
    {
        /// <summary>Something the cursor has no icon for, or nothing.</summary>
        None = 0,

        /// <summary>Put the held item down there (floor, table): the placing cross.</summary>
        Place = 1,

        /// <summary>Operate the hovered object (<see cref="IUseInteraction"/>): the pressing finger.</summary>
        Use = 2,

        /// <summary>Work on the hovered object with the held tool or material (<see cref="IToolInteraction"/>): the wrench.</summary>
        Tool = 3,
    }

    /// <summary>
    /// Owner-client hover probe for a click with an item in hand: asks which entry a plain click on the hovered spot
    /// would run (<see cref="InteractionPipeline.DefaultIndex"/> of the viable interactions, the entry
    /// <c>HandleRunPrimary</c> runs) and sorts it into what the cursor shows (<see cref="Classify"/>): the placing cross
    /// where it would put the item down, the wrench where it would work on something with it, the finger where it would
    /// operate something. Asking the click's own question means a door's Open or a container's Store shows no cross, and
    /// a crowbar over a powered door shows no wrench. It runs the full discovery, which allocates, so it only runs with an
    /// item in hand (or an empty hand while dragging, whose click may place the drag) in Help intent, and about 10 times a
    /// second, never per frame (see the interactions-runtime pitfalls).
    /// </summary>
    public sealed class HoverClickProbe
    {
        private const float EvalIntervalSeconds = 0.1f;

        private Selectable _selectable;
        private IInteractionSource _source;
        private bool _evaluated;
        private float _nextEvalTime;

        /// <summary>What a click on the hovered spot would do with the held item.</summary>
        public HeldClick Click { get; private set; }

        /// <summary>The verb that click would run, null for none; it goes with <see cref="Hovered"/>.</summary>
        public IInteraction Entry { get; private set; }

        /// <summary>What <see cref="Entry"/> was last asked about; null while no click on the world is asked about.</summary>
        public Selectable Hovered => _evaluated ? _selectable : null;

        /// <summary>
        /// The cursor's reading of <paramref name="defaultEntry"/>, the verb a click would run: a drop, or placing what the
        /// body drags, places; a tool verb is tool work, a use verb operates; anything else (or none) has no icon.
        /// </summary>
        public static HeldClick Classify(IInteraction defaultEntry) => defaultEntry switch
        {
            DropInteraction or DragPlaceInteraction or IPutDownLoadInteraction => HeldClick.Place,
            IToolInteraction => HeldClick.Tool,
            IUseInteraction => HeldClick.Use,
            _ => HeldClick.None,
        };

        /// <param name="dragging">The body drags something or carries a machine, so an empty hand's click may place it (<see cref="DragPlaceInteraction"/>).</param>
        public void Refresh(
            SelectionSubSystem selectionSystem,
            Camera camera,
            IntentType intent,
            IInteractionSource source,
            bool dragModifierHeld,
            bool dragging)
        {
            Selectable hovered = selectionSystem != null ? selectionSystem.GetCurrentSelectable() : null;

            // Only a held item counts (an empty hand's source is the hand itself, and HoverHandProbe answers for it), unless
            // the body drags something an empty hand's click would place; the cursor's clicks are Help verbs; with Ctrl held
            // the click is a drag click.
            if (hovered == null || source == null || (source is Hand && !dragging) || intent != IntentType.Help || dragModifierHeld)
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
            Entry = DefaultEntry(source, hovered, camera, intent);
            Click = Classify(Entry);
        }

        public void Clear()
        {
            _selectable = null;
            _source = null;
            _evaluated = false;
            Entry = null;
            Click = HeldClick.None;
        }

        /// <summary>The verb a plain click on <paramref name="hovered"/> would run, or null when it would run none.</summary>
        public static IInteraction DefaultEntry(IInteractionSource source, Selectable hovered, Camera camera, IntentType intent)
        {
            List<InteractionEntry> entries = InteractionDispatch.FilterRadialInteractions(
                InteractionDiscovery.GetViableInteractionsFromSelection(source, hovered, camera, intent, out _));
            int index = InteractionPipeline.DefaultIndex(entries);
            return index >= 0 ? entries[index].Interaction : null;
        }
    }
}
