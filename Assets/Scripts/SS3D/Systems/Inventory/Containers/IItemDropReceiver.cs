using FishNet.Object;
using SS3D.Systems.Inventory.Items;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// Something an item dragged off the HUD can be released on (a disposal unit), whichever way the surface under the
    /// cursor faces. The inventory has already checked the item may leave its container and that the spot is in reach and in
    /// sight.
    /// </summary>
    public interface IItemDropReceiver
    {
        /// <summary>Server: <paramref name="item"/> was released on this by <paramref name="actor"/>.</summary>
        void ServerReceiveDrop(Item item, NetworkObject actor);
    }
}
