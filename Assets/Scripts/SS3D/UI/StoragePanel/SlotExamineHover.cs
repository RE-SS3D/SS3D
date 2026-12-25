using System;
using SS3D.Core;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Items;
using UnityEngine.UIElements;

namespace SS3D.UI.StoragePanel
{
    /// <summary>
    /// Tells examine which inventory slot the pointer is on (owner, 2026-12-25: examine did nothing on inventory items), for
    /// the Main HUD's wells and the storage panels' cells.
    /// </summary>
    public static class SlotExamineHover
    {
        /// <param name="slot">The slot; wired once, for good.</param>
        /// <param name="item">Reads what the slot holds now, or null.</param>
        public static void Wire(VisualElement slot, Func<Item> item)
        {
            slot.RegisterCallback<PointerEnterEvent>(_ =>
            {
                if (SubSystems.TryGet(out ExamineSubSystem examine))
                {
                    examine.EnterInventorySlot(slot, item);
                }
            });
            slot.RegisterCallback<PointerLeaveEvent>(_ => Leave(slot));
            slot.RegisterCallback<DetachFromPanelEvent>(_ => Leave(slot));
        }

        private static void Leave(VisualElement slot)
        {
            if (SubSystems.TryGet(out ExamineSubSystem examine))
            {
                examine.LeaveInventorySlot(slot);
            }
        }
    }
}
