using SS3D.Systems.Economy;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    [System.Serializable]
    public class VendingMachineProductStock
    {
        public ItemObjectSo Product;
        public int Stock;

        [Tooltip("Premium goods are never discounted; contraband shows only once the Stock wire is pulsed.")]
        public VendorTier Tier;

        [Tooltip("The item's own price; 0 takes the vendor's.")]
        public int Price;

        [Tooltip("The item's own premium price, for premium and contraband goods; 0 adds its price to the vendor's premium.")]
        public int PremiumPrice;
    }
}