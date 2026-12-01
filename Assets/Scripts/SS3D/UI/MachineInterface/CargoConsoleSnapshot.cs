namespace SS3D.UI.MachineInterface
{
    /// <summary>One catalog entry as the console shows it (cargo.md §2): name, manifest and cost.</summary>
    public struct CargoPackSnapshot
    {
        public string Name;

        public string Category;

        public int Cost;

        public string Description;

        /// <summary>The crate's manifest, e.g. "2× Medkit, 1× Health Scanner".</summary>
        public string Manifest;

        /// <summary>Empty for a plain crate; otherwise the access its ID lock needs, e.g. "Security".</summary>
        public string LockedTo;

        /// <summary>Over the approval threshold: ordering it queues a pending order.</summary>
        public bool NeedsApproval;
    }

    /// <summary>One order in the console's Orders tab.</summary>
    public struct CargoOrderSnapshot
    {
        public int Id;

        public string PackName;

        public int Cost;

        public string OrderedBy;

        /// <summary><see cref="SS3D.Systems.Cargo.CargoOrderState"/> as a byte.</summary>
        public byte State;

        /// <summary>Who approved or denied it; empty when it shipped under the threshold or is still pending.</summary>
        public string DecidedBy;

        /// <summary>Seconds until the crate is due on the pad; 0 when it's not on its way.</summary>
        public int ArrivesInSeconds;
    }

    /// <summary>One ledger line (cargo.md §4): every credit gained or spent, with its reason.</summary>
    public struct CargoLedgerSnapshot
    {
        public int Number;

        public int RoundSeconds;

        /// <summary><see cref="SS3D.Systems.Cargo.CargoLedgerKind"/> as a byte.</summary>
        public byte Kind;

        public string Text;

        public int Delta;

        public int BalanceAfter;
    }

    /// <summary>The supply ordering console's panel state, sent whole on open and on every change.</summary>
    public struct CargoConsoleSnapshot
    {
        public const int MaxPacks = 64;

        public const int MaxCategories = 16;

        public const int MaxOrders = 64;

        public const int MaxLedgerEntries = 255;

        public int MachineObjectId;

        public string InterfaceId;

        public string ModelLabel;

        /// <summary>"{room} — Supply Ordering Console" (<see cref="MachineAreaLabel"/>).</summary>
        public string LocationLabel;

        public int Balance;

        public int ApprovalThreshold;

        /// <summary>Who may approve, e.g. "Command".</summary>
        public string ApprovalAccess;

        public bool Powered;

        public string[] Categories;

        public CargoPackSnapshot[] Packs;

        /// <summary>Newest last. Capped at <see cref="MaxOrders"/>, keeping the newest.</summary>
        public CargoOrderSnapshot[] Orders;

        /// <summary>Oldest first. Capped at <see cref="MaxLedgerEntries"/>, keeping the newest.</summary>
        public CargoLedgerSnapshot[] Ledger;

        /// <summary>Bumped on each refusal so the panel shows each one once (machine-interface Pitfalls).</summary>
        public int RefusalSequence;

        public string RefusalText;

        /// <summary>Bumped on each order placed or decided here, with a one-line confirmation.</summary>
        public int NoticeSequence;

        public string NoticeText;
    }
}
