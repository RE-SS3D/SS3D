using SS3D.Systems.Inventory.Items;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// An item that takes what is used on it without being storage: a click on it in the inventory, with something in the
    /// hand, runs the held item's verb on it (<see cref="HeldItemUse"/>), as a click on it in the world would.
    /// </summary>
    public interface IInventoryUseTarget
    {
    }

    /// <summary>An <see cref="IInventoryUseTarget"/> that also takes an item dragged onto it from a hand, a pocket or a bag.</summary>
    public interface IInventoryDropTarget : IInventoryUseTarget
    {
        /// <summary>Whether <paramref name="item"/> would go in now; colours the drop highlight.</summary>
        bool TakesDrop(Item item);

        /// <summary>Owner: asks the server to put <paramref name="item"/> in. The server says why when it won't.</summary>
        void ClientDrop(Item item);
    }
}
