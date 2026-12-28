using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Systems.Examine;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.UI.StoragePanel;

namespace SS3D.UI.Examine
{
    /// <summary>
    /// The Search view's slots as places to let a dragged item go (inventory-storage.md §9): an empty one it fits puts it on
    /// them, as a click there with it in hand does; any other refuses it.
    /// </summary>
    internal static class CharacterSlotDropTargets
    {
        public static List<HudDropTarget> Of(CharacterExamineWindowView view, HumanInventory victim) =>
            Enum.GetValues(typeof(CharacterExamineSlot)).Cast<CharacterExamineSlot>()
                .Select(slot => new HudDropTarget(
                    view.GetSlot(slot),
                    item => victim != null && CharacterSlotInteractions.TakesDrop(victim, slot, item),
                    item => view.PutOn(slot, item)))
                .ToList();
    }
}
