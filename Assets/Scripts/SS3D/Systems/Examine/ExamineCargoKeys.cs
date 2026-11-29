namespace SS3D.Systems.Examine
{
    /// <summary>
    /// A supply crate's examine text (cargo.md §5): "A medical crate. Too heavy to pick up.", then what it contains,
    /// how it opens and who ordered it. Read by <c>SupplyCrate</c>.
    /// </summary>
    public static class ExamineCargoKeys
    {
        public const string Description = "examine.cargo.crate_description";
        public const string DescriptionFallback = "{0}. Too heavy to pick up.";
        public const string Manifest = "examine.cargo.crate_manifest";
        public const string ManifestFallback = "It contains {0}.";
        public const string Sealed = "examine.cargo.crate_sealed";
        public const string SealedFallback = "<k=warn>Nailed shut</k>: it needs a crowbar.";
        public const string Closed = "examine.cargo.crate_closed";
        public const string ClosedFallback = "The lid comes off by hand.";
        public const string Locked = "examine.cargo.crate_locked";
        public const string LockedFallback = "<k=danger>Locked</k>: opens for {0} access.";
        public const string LockedOrderer = "examine.cargo.crate_locked_orderer";
        public const string LockedOrdererFallback = "<k=danger>Locked</k>: opens for {0}'s ID.";
        public const string LockedBoth = "examine.cargo.crate_locked_both";
        public const string LockedBothFallback = "<k=danger>Locked</k>: opens for {0}'s ID or {1} access.";
        public const string LockedAnyId = "examine.cargo.crate_locked_any";
        public const string LockedAnyIdFallback = "<k=danger>Locked</k>: any ID opens it.";
        public const string Unlocked = "examine.cargo.crate_unlocked";
        public const string UnlockedFallback = "<k=good>Unlocked</k>.";
        public const string Open = "examine.cargo.crate_open";
        public const string OpenFallback = "<k=good>Open</k>.";
        public const string Order = "examine.cargo.crate_order";
        public const string OrderFallback = "Ordered by {1} (order #{0}).";

        /// <summary>Key and English name ("A medical crate") of each crate style, in <c>SupplyCrateStyle</c> order.</summary>
        public static readonly (string Key, string English)[] Styles =
        {
            ("examine.cargo.crate_style.plain", "A supply crate"),
            ("examine.cargo.crate_style.engineering", "An engineering crate"),
            ("examine.cargo.crate_style.electrical", "An electrical crate"),
            ("examine.cargo.crate_style.freezer", "A freezer crate"),
            ("examine.cargo.crate_style.hydroponics", "A hydroponics crate"),
            ("examine.cargo.crate_style.medical", "A medical crate"),
            ("examine.cargo.crate_style.oxygen", "An oxygen crate"),
            ("examine.cargo.crate_style.personal", "A personal crate"),
            ("examine.cargo.crate_style.plasma", "A plasma crate"),
            ("examine.cargo.crate_style.radiation", "A radiation crate"),
            ("examine.cargo.crate_style.science", "A science crate"),
            ("examine.cargo.crate_style.security", "A security crate"),
            ("examine.cargo.crate_style.weapons", "A weapons crate"),
            ("examine.cargo.crate_style.wooden", "A wooden crate"),
        };

        public static readonly (string Key, string English)[] All = BuildAll();

        private static (string Key, string English)[] BuildAll()
        {
            (string, string)[] lines =
            {
                (Description, DescriptionFallback), (Manifest, ManifestFallback), (Sealed, SealedFallback),
                (Closed, ClosedFallback), (Locked, LockedFallback), (LockedOrderer, LockedOrdererFallback),
                (LockedBoth, LockedBothFallback), (LockedAnyId, LockedAnyIdFallback), (Unlocked, UnlockedFallback),
                (Open, OpenFallback), (Order, OrderFallback),
            };
            (string, string)[] all = new (string, string)[lines.Length + Styles.Length];
            lines.CopyTo(all, 0);
            Styles.CopyTo(all, lines.Length);
            return all;
        }
    }
}
