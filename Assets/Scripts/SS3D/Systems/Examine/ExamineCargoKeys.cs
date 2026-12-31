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
        public const string PackOrderer = "examine.cargo.crate_pack_orderer";
        public const string PackOrdererFallback = "{0}, ordered by {1}.";
        public const string Pack = "examine.cargo.crate_pack";
        public const string PackFallback = "{0}.";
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

        public const string ScannerScans = "examine.cargo.scanner_scans";
        public const string ScannerScansFallback = "It is set to scan for export value.";
        public const string ScannerTags = "examine.cargo.scanner_tags";
        public const string ScannerTagsFallback = "It is set to tag packages for sale.";
        public const string ScannerPaper = "examine.cargo.scanner_paper";
        public const string ScannerPaperFallback = "It has {0}/{1} available barcodes. Refill with paper.";
        public const string ScannerPays = "examine.cargo.scanner_pays";
        public const string ScannerPaysFallback = "Its barcodes pay {0}% of the sale to {1}.";
        public const string ScannerNobody = "examine.cargo.scanner_nobody";
        public const string ScannerNobodyFallback = "It has no ID card registered.";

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
                (ScannerScans, ScannerScansFallback), (ScannerTags, ScannerTagsFallback), (ScannerPaper, ScannerPaperFallback),
                (ScannerPays, ScannerPaysFallback), (ScannerNobody, ScannerNobodyFallback),
                (Description, DescriptionFallback), (PackOrderer, PackOrdererFallback), (Pack, PackFallback), (Sealed, SealedFallback),
                (Closed, ClosedFallback), (Locked, LockedFallback), (LockedOrderer, LockedOrdererFallback),
                (LockedBoth, LockedBothFallback), (LockedAnyId, LockedAnyIdFallback), (Unlocked, UnlockedFallback),
                (Open, OpenFallback),
            };
            (string, string)[] all = new (string, string)[lines.Length + Styles.Length];
            lines.CopyTo(all, 0);
            Styles.CopyTo(all, lines.Length);
            return all;
        }
    }
}
