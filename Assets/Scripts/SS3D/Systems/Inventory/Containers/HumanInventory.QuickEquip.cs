using FishNet.Connection;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>The quick equip keys, for as long as this client has the body.</summary>
    public sealed partial class HumanInventory
    {
        private QuickEquip _quickEquip;

        /// <summary>Owner: what the quick equip keys do.</summary>
        internal QuickEquip QuickEquip => _quickEquip ??= new QuickEquip(this);

        public override void OnOwnershipClient(NetworkConnection prevOwner)
        {
            base.OnOwnershipClient(prevOwner);
            if (IsOwner)
            {
                QuickEquip.Listen();
            }
            else
            {
                _quickEquip?.StopListening();
            }
        }

        public override void OnStopClient()
        {
            _quickEquip?.StopListening();
            base.OnStopClient();
        }
    }
}
