using System;
using System.Collections.Generic;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Selection;

namespace SS3D.Systems.Interactions
{
    /// <summary>
    /// The interaction menu a right click in the world opens, for <see cref="InteractionController"/>: what can be done with what
    /// is under the cursor, or for the item in the body's own hand what its slot offers (owner, 2026-12-25).
    /// </summary>
    public static class WorldMenuInput
    {
        /// <summary>Finds the viable interactions under the cursor.</summary>
        public delegate List<InteractionEntry> EntriesFinder(out InteractionEvent interactionEvent);

        /// <param name="controller">The owner's interaction controller.</param>
        /// <param name="selection">What the cursor is on.</param>
        /// <param name="menu">The menu to open.</param>
        /// <param name="find">Finds the entries under the cursor.</param>
        /// <param name="run">Runs a picked instant verb.</param>
        public static void Open(
            InteractionController controller,
            SelectionSubSystem selection,
            RadialMenuFlow menu,
            EntriesFinder find,
            Action<InteractionEntry, InteractionEvent> run)
        {
            if (InteractionDiscovery.TryGetOwnHeldItem(controller, selection, out Item held))
            {
                controller.ShowInventoryItemInteractions(held);
                return;
            }

            List<InteractionEntry> entries = InteractionDispatch.FilterRadialInteractions(find(out InteractionEvent interactionEvent));

            // A click with an aimed tool in hand already uses it, so far from anything there is no menu.
            if (AimHold.TryGetTool(controller.GetComponent<Hands>(), out IAimedTool tool) && tool is ICarriedAimTool)
            {
                entries.RemoveAll(entry => entry.Interaction is IOpenSpaceInteraction);
            }

            menu.Open(entries, interactionEvent, run);
        }
    }
}
