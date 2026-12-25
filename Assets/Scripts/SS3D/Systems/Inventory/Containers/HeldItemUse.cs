using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// The held item used on an item in the inventory: a worn slot, a pocket or a cell of an open panel. Storage takes it in
    /// (<see cref="ItemStorage"/>); an <see cref="IInventoryUseTarget"/> gets the verb a click in the world would run.
    /// </summary>
    public static class HeldItemUse
    {
        /// <summary>True when the click is spent; false leaves it to the slot itself (take, put in, swap).</summary>
        public static bool TryOn(HumanInventory inventory, Item target)
        {
            Hand selected = inventory != null && inventory.Hands != null ? inventory.Hands.SelectedHand : null;
            Item held = selected != null ? inventory.HeldAfterPending(selected) : null;
            if (held == null || target == null || held == target)
            {
                return false;
            }

            if (ItemStorage.TryFindStoreTarget(inventory, held, target, out AttachedContainer storage, out Vector2Int position))
            {
                inventory.ClientTransferItem(held, position, storage);
                return true;
            }

            if (!target.TryGetComponent(out IInventoryUseTarget use)
                || held != selected.ItemInHand
                || inventory.Pending.Destination(target) != null)
            {
                return false;
            }

            if (inventory.TryGetComponent(out InteractionController controller)
                && controller.InteractInHand(target.gameObject, selected.gameObject, includeSourceOnly: false))
            {
                return true;
            }

            // Nothing it takes: the server's answer says so.
            if (use is not IInventoryDropTarget drop)
            {
                return false;
            }

            drop.ClientDrop(held);
            return true;
        }
    }
}
