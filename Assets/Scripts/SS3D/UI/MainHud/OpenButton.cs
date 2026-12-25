using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.UI.StoragePanel;

namespace SS3D.UI.MainHud
{
    /// <summary>The open button on a slot: for an item with a screen of its own, or with storage.</summary>
    internal static class OpenButton
    {
        /// <summary>Whether the slot holding <paramref name="item"/> has the button, and whether it is lit.</summary>
        public static (bool Shown, bool Active) For(Item item, StoragePanelHost panels)
        {
            if (item != null && item.TryGetComponent(out IItemScreen screen))
            {
                return (true, screen.IsScreenOpen);
            }

            bool hasStorage = ItemStorage.TryGetStorageOn(item, out AttachedContainer storage);
            return (hasStorage, hasStorage && panels != null && panels.IsOpen(storage));
        }

        /// <summary>Opens or closes the item's own screen; false when it has none.</summary>
        public static bool ToggleScreen(Item item)
        {
            if (item == null || !item.TryGetComponent(out IItemScreen screen))
            {
                return false;
            }

            screen.ClientToggleScreen();
            return true;
        }
    }
}
