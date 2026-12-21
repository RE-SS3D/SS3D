using SS3D.Systems.Economy;

namespace SS3D.UI.MachineInterface
{
    public struct VendingProductSnapshot
    {
        /// <summary>The product's place in the machine's stock, which buying it names.</summary>
        public byte Index;

        public string Name;

        /// <summary>Item asset id, for the card's icon.</summary>
        public string ItemId;

        public int Stock;

        /// <summary>What the viewer would pay; 0 is free.</summary>
        public int Price;

        public VendorTier Tier;
    }
}
