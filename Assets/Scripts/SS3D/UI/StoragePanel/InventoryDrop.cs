using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;

namespace SS3D.UI.StoragePanel
{
    /// <summary>A drag let go over an item that takes others in without being storage (<see cref="IInventoryDropTarget"/>: a PDA).</summary>
    public static class InventoryDrop
    {
        public static bool Takes(Item dragged, Item target) =>
            TryGetTarget(dragged, target, out IInventoryDropTarget drop) && drop.TakesDrop(dragged);

        /// <summary>True when the target dealt with it, a refusal included.</summary>
        public static bool TryDrop(Item dragged, Item target)
        {
            if (!TryGetTarget(dragged, target, out IInventoryDropTarget drop))
            {
                return false;
            }

            drop.ClientDrop(dragged);
            return true;
        }

        private static bool TryGetTarget(Item dragged, Item target, out IInventoryDropTarget drop)
        {
            drop = null;
            return dragged != null && target != null && dragged != target && target.TryGetComponent(out drop);
        }
    }
}
