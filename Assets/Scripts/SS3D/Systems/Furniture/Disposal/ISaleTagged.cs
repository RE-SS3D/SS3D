namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// A wrapped thing that can carry a sales barcode (design cargo.md §7, /tg/ <c>obj/item/barcode</c>): sold as it is,
    /// it and everything in it pays part of its price to whoever the barcode names. The barcode goes with the paper.
    /// </summary>
    public interface ISaleTagged
    {
        /// <summary>The crew record paid; zero without a barcode.</summary>
        uint SalePayee { get; }

        string SalePayeeName { get; }

        /// <summary>The part of the price they get, 0 to 1.</summary>
        float SaleCut { get; }

        /// <summary>Wrapped, and not tagged yet.</summary>
        bool CanTagForSale { get; }

        /// <summary>Server: sticks a barcode on it.</summary>
        void ServerTagForSale(uint payee, string payeeName, float cut);
    }
}
