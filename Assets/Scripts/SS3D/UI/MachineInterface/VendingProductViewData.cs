using SS3D.Systems.Economy;

namespace SS3D.UI.MachineInterface
{
    public sealed class VendingProductViewData
    {
        public int Index { get; set; }

        public string Name { get; set; } = string.Empty;

        public string ItemId { get; set; } = string.Empty;

        public int Stock { get; set; }

        public int Price { get; set; }

        public VendorTier Tier { get; set; }

        /// <summary>False only when the viewer's balance is known and short of the price.</summary>
        public bool Affordable { get; set; } = true;

        public bool Locked { get; set; }

        public bool CanSelect { get; set; }
    }
}
