namespace SS3D.Systems.Examine
{
    /// <summary>
    /// A supply crate's state and packing-slip lines (cargo.md §5), readable at any range. Read by
    /// <c>SupplyCrate.AppendSections</c>.
    /// </summary>
    public static class ExamineCargoKeys
    {
        public const string Sealed = "examine.cargo.crate_sealed";
        public const string SealedFallback = "Its lid is <k=warn>nailed shut</k>. A crowbar would pry it off.";
        public const string Closed = "examine.cargo.crate_closed";
        public const string ClosedFallback = "It is closed. The lid comes off by hand.";
        public const string Locked = "examine.cargo.crate_locked";
        public const string LockedFallback = "It is <k=danger>locked</k>. It opens for an ID with {0} access.";
        public const string LockedOrderer = "examine.cargo.crate_locked_orderer";
        public const string LockedOrdererFallback = "It is <k=danger>locked</k>. It opens for {0}'s ID.";
        public const string LockedBoth = "examine.cargo.crate_locked_both";
        public const string LockedBothFallback = "It is <k=danger>locked</k>. It opens for {0}'s ID or an ID with {1} access.";
        public const string LockedAnyId = "examine.cargo.crate_locked_any";
        public const string LockedAnyIdFallback = "It is <k=danger>locked</k>. Any ID opens it.";
        public const string Unlocked = "examine.cargo.crate_unlocked";
        public const string UnlockedFallback = "Its lock is <k=good>open</k>. The lid comes off by hand.";
        public const string Open = "examine.cargo.crate_open";
        public const string OpenFallback = "It is <k=good>open</k>.";
        public const string Order = "examine.cargo.crate_order";
        public const string OrderFallback = "Packing slip: order #{0}, {1}, ordered by {2}.";
        public const string Manifest = "examine.cargo.crate_manifest";
        public const string ManifestFallback = "Contents: {0}.";

        public static readonly (string Key, string English)[] All =
        {
            (Sealed, SealedFallback), (Closed, ClosedFallback), (Locked, LockedFallback),
            (LockedOrderer, LockedOrdererFallback), (LockedBoth, LockedBothFallback), (LockedAnyId, LockedAnyIdFallback),
            (Unlocked, UnlockedFallback), (Open, OpenFallback), (Order, OrderFallback), (Manifest, ManifestFallback),
        };
    }
}
