using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Electricity
{
    /// <summary>Server moves of a power cell between a hand and a slot, shared by the APC and the cell charger.</summary>
    public static class PowerCellSlotOps
    {
        /// <summary>The power cell in <paramref name="slot"/>, or null.</summary>
        public static PowerCellItem CellIn(AttachedContainer slot, Item leaving = null)
        {
            if (slot == null)
            {
                return null;
            }

            foreach (Item item in slot.Items)
            {
                if (item != null && item != leaving && item.TryGetComponent(out PowerCellItem cell))
                {
                    return cell;
                }
            }

            return null;
        }

        /// <summary>Moves <paramref name="item"/> out of whatever holds it (a hand) into <paramref name="slot"/>.</summary>
        public static bool Insert(AttachedContainer slot, Item item)
        {
            AttachedContainer from = item != null ? item.Container : null;
            if (slot == null || from == null || !slot.TryFindPositionFor(item, out Vector2Int position))
            {
                return false;
            }

            return from.TransferItemToOther(item, position, slot);
        }

        /// <summary>Moves the cell out of its slot into <paramref name="hand"/>, which must be empty.</summary>
        public static bool TakeInto(PowerCellItem cell, Hand hand)
        {
            if (cell == null || hand == null || !hand.IsEmpty() || !cell.TryGetComponent(out Item item))
            {
                return false;
            }

            hand.Pickup(item);
            return hand.Container != null && hand.Container.ContainsItem(item);
        }
    }
}
