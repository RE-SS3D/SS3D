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
        public const string PackBuyer = "examine.cargo.crate_pack_buyer";
        public const string PackBuyerFallback = "{0}, purchased by {1}.";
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
        public const string LockedAnyId = "examine.cargo.crate_locked_any";
        public const string LockedAnyIdFallback = "<k=danger>Locked</k>: any ID opens it.";
        public const string Unlocked = "examine.cargo.crate_unlocked";
        public const string UnlockedFallback = "<k=good>Unlocked</k>.";
        public const string Open = "examine.cargo.crate_open";
        public const string OpenFallback = "<k=good>Open</k>.";
        public const string Blocked = "examine.cargo.crate_blocked";
        public const string BlockedFallback = "<k=warn>Something big is still inside</k>: clear the floor around it, then close and reopen it.";
        public const string Delivery = "examine.cargo.crate_delivery";
        public const string DeliveryFallback = "An electronic delivery lock prevents this from opening until it reaches its destination, <k=warn>{0}</k>.";
        public const string DeliverySale = "examine.cargo.crate_delivery_sale";
        public const string DeliverySaleFallback = "This crate cannot be sold until it is opened.";
        public const string DepartmentComputer = "examine.cargo.department_computer";
        public const string DepartmentComputerFallback = "It is set up to order supplies for <k=amount>{0}</k>.";

        public const string OrderCase = "examine.cargo.order_case";
        public const string OrderCaseFallback = "goody case - purchased by {0}";
        public const string Coupon = "examine.cargo.coupon";
        public const string CouponFallback = "coupon - {0}% off {1}";

        public const string Mail = "examine.cargo.mail";
        public const string MailFallback = "Certified NT mail for <k=amount>{0}</k>. Distribute by hand, or with a destination tagger and the disposal system.";
        public const string Cash = "examine.cargo.cash";
        public const string CashFallback = "{0} credit bill";

        public const string LabelerLeft = "examine.cargo.labeler_left";
        public const string LabelerLeftFallback = "It looks like it could label {0} more things.";
        public const string LabelerEmpty = "examine.cargo.labeler_empty";
        public const string LabelerEmptyFallback = "It's out of labels.";
        public const string LabelerOff = "examine.cargo.labeler_off";
        public const string LabelerOffFallback = "It is off: it takes labels off things.";
        public const string LabelerNoText = "examine.cargo.labeler_no_text";
        public const string LabelerNoTextFallback = "It is on, with no text set.";
        public const string LabelerText = "examine.cargo.labeler_text";
        public const string LabelerTextFallback = "It is on, set to write \"{0}\".";

        public const string CopierTray = "examine.cargo.copier_tray";
        public const string CopierTrayFallback = "There is something inside the scanner tray.";
        public const string CopierPaper = "examine.cargo.copier_paper";
        public const string CopierPaperFallback = "Put blank paper in it to print a form on, or to copy something onto.";
        public const string TonerLevel = "examine.cargo.toner_level";
        public const string TonerLevelFallback = "The ink level gauge on the side reads {0}%.";

        public const string BountyTerminal = "examine.cargo.bounty_terminal";
        public const string BountyTerminalFallback = "It assigns civilian bounties to inserted ID cards, and controls the bounty pad.";
        public const string MarketTerminal = "examine.cargo.market_terminal";
        public const string MarketTerminalFallback = "It trades sheets on the galactic materials market. Use a stack of them on it to turn it into a stock block.";
        public const string StockLocked = "examine.cargo.stock_locked";
        public const string StockLockedFallback = "Its value is still locked in. Sell it before it becomes liquid!";
        public const string StockLiquid = "examine.cargo.stock_liquid";
        public const string StockLiquidFallback = "It is liquid: its value follows the market price.";
        public const string StockWorth = "examine.cargo.stock_worth";
        public const string StockWorthFallback = "It is worth <k=amount>{0}</k> credits, from selling {1} sheets of {2}.";
        public const string CubeBonus = "examine.cargo.cube_bonus";
        public const string CubeBonusFallback = "{0} remains until the {1} credits speedy delivery bonus is lost.";
        public const string CubeTip = "examine.cargo.cube_tip";
        public const string CubeTipFallback = "Scan this on the cargo shuttle with an export scanner to register your bank account for the {0} credits handling tip.";
        public const string CardBounty = "examine.cargo.card_bounty";
        public const string CardBountyFallback = "There is an active civilian bounty.";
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
                (BountyTerminal, BountyTerminalFallback), (CubeBonus, CubeBonusFallback), (CubeTip, CubeTipFallback),
                (MarketTerminal, MarketTerminalFallback), (StockLocked, StockLockedFallback), (StockLiquid, StockLiquidFallback),
                (StockWorth, StockWorthFallback),
                (CardBounty, CardBountyFallback), (ScannerScans, ScannerScansFallback), (ScannerTags, ScannerTagsFallback), (ScannerPaper, ScannerPaperFallback),
                (ScannerPays, ScannerPaysFallback), (ScannerNobody, ScannerNobodyFallback),
                (OrderCase, OrderCaseFallback), (Coupon, CouponFallback),
                (LabelerLeft, LabelerLeftFallback), (LabelerEmpty, LabelerEmptyFallback), (LabelerOff, LabelerOffFallback),
                (LabelerNoText, LabelerNoTextFallback), (LabelerText, LabelerTextFallback),
                (CopierTray, CopierTrayFallback), (CopierPaper, CopierPaperFallback), (TonerLevel, TonerLevelFallback),
                (Description, DescriptionFallback), (PackOrderer, PackOrdererFallback), (Pack, PackFallback), (Sealed, SealedFallback),
                (Closed, ClosedFallback), (Locked, LockedFallback), (LockedOrderer, LockedOrdererFallback),
                (LockedAnyId, LockedAnyIdFallback), (Unlocked, UnlockedFallback),
                (Open, OpenFallback), (Blocked, BlockedFallback),
            };
            (string, string)[] all = new (string, string)[lines.Length + Styles.Length];
            lines.CopyTo(all, 0);
            Styles.CopyTo(all, lines.Length);
            return all;
        }
    }
}
