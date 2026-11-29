namespace SS3D.Systems.Examine
{
    /// <summary>
    /// A supply crate's state and manifest lines (cargo.md §5), readable at any range. Read by
    /// <c>SupplyCrate.AppendSections</c>.
    /// </summary>
    public static class ExamineCargoKeys
    {
        public const string Sealed = "examine.cargo.crate_sealed";
        public const string SealedFallback = "It is <k=warn>sealed</k>. A crowbar would pry it open.";
        public const string Locked = "examine.cargo.crate_locked";
        public const string LockedFallback = "It is <k=danger>locked</k>. It opens for an ID with {0} access.";
        public const string Open = "examine.cargo.crate_open";
        public const string OpenFallback = "It is <k=good>open</k>.";
        public const string Order = "examine.cargo.crate_order";
        public const string OrderFallback = "Packing slip: order #{0}, {1}.";
        public const string Manifest = "examine.cargo.crate_manifest";
        public const string ManifestFallback = "Contents: {0}.";

        public static readonly (string Key, string English)[] All =
        {
            (Sealed, SealedFallback), (Locked, LockedFallback), (Open, OpenFallback),
            (Order, OrderFallback), (Manifest, ManifestFallback),
        };
    }
}
