using System;
using SS3D.Systems.IdAccess;

namespace SS3D.Systems.Economy
{
    /// <summary>Which shelf a vending machine stocks an item on.</summary>
    public enum VendorTier : byte
    {
        Standard = 0,

        /// <summary>Dearer, and never discounted.</summary>
        Premium = 1,

        /// <summary>Shown only when the machine is hacked, and priced as premium.</summary>
        Contraband = 2,
    }

    /// <summary>
    /// What a vending machine charges (economy.md §5), from /tg/'s <c>code/modules/vending/vendor/inventory.dm</c>.
    /// </summary>
    public static class VendorPricing
    {
        /// <summary>Someone paid by the vendor's own department pays one part in this of a standard price.</summary>
        private const int StaffDiscountDivisor = 5;

        /// <summary>The job that gets the staff discount at every vendor.</summary>
        private const string Captain = "Captain";

        /// <summary>
        /// The price on the shelf. <paramref name="itemPrice"/> and <paramref name="itemPremiumPrice"/> are the
        /// item's own prices, 0 where it has none and the vendor's apply.
        /// </summary>
        public static int ListPrice(VendorTier tier, int itemPrice, int itemPremiumPrice, int vendorPrice, int vendorPremiumPrice)
        {
            if (tier == VendorTier.Standard)
            {
                return itemPrice > 0 ? itemPrice : vendorPrice;
            }

            return itemPremiumPrice > 0 ? itemPremiumPrice : vendorPremiumPrice + itemPrice;
        }

        public static int BuyerPrice(int listPrice, VendorTier tier, bool staffDiscount) =>
            staffDiscount && tier == VendorTier.Standard && listPrice > 0
                ? Math.Max(listPrice / StaffDiscountDivisor, 1)
                : listPrice;

        public static bool HasStaffDiscount(Department payDepartment, string jobName, Department vendorDepartment) =>
            jobName == Captain || (vendorDepartment != Department.None && payDepartment == vendorDepartment);
    }
}
