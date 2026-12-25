using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Inventory.Items;
using SS3D.UI.MachineInterface.Components;
using SS3D.UI.StoragePanel;

namespace SS3D.UI.MainHud
{
    /// <summary>
    /// The HUD wells with the item each one shows: their open buttons, the motion of an item coming and going, and examining it.
    /// Each item is read when it is asked for, so the wells stay wired across rebinds and respawns.
    /// </summary>
    internal sealed class HudSlotItems
    {
        private readonly List<(InventorySlot Slot, Func<Item> Resolve)> _slots = new();

        public void Clear() => _slots.Clear();

        public void Add(InventorySlot slot, Func<Item> item)
        {
            SlotExamineHover.Wire(slot, item);
            _slots.Add((slot, item));
        }

        /// <summary>After the wells' contents were set: open buttons show where there is something to open (<see cref="OpenButton"/>).</summary>
        public void Refresh(bool bound)
        {
            SubSystems.TryGet(out StoragePanelHost panelHost);
            foreach ((InventorySlot slot, Func<Item> resolve) in _slots)
            {
                Item item = bound ? resolve() : null;
                (slot.ShowOpenButton, slot.OpenButtonActive) = OpenButton.For(item, panelHost);
                slot.FollowItem(item != null ? item : null);
            }
        }
    }
}
