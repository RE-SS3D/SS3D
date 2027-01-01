using System;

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
    }

    /// <summary>One order in the console's Orders tab.</summary>
    public struct CargoOrderSnapshot
    {
        public int Id;

        public string PackName;

        /// <summary>What is paid for it; 0 for one a department gets free.</summary>
        public int Cost;

        /// <summary>Who ordered it, and their department when it is that department's.</summary>
        public string OrderedBy;

        /// <summary>Who pays when that isn't Cargo, e.g. "Medical budget"; empty otherwise.</summary>
        public string PaidBy;

        /// <summary>Why it was asked for, or whom Cargo ordered it for; empty for neither.</summary>
        public string Note;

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

    /// <summary>One kind of thing on the export pads (cargo.md §7) and what it would sell for now.</summary>
    public struct CargoExportSnapshot
    {
        public string Name;

        public int Amount;

        public int Credits;
    }

    /// <summary>The supply ordering console's panel state, sent whole on open and on every change.</summary>
    public struct CargoConsoleSnapshot
    {
        public const int MaxPacks = 64;

        public const int MaxCategories = 16;

        public const int MaxOrders = 64;

        public const int MaxLedgerEntries = 255;

        public const int MaxExports = 64;

        public int MachineObjectId;

        public string InterfaceId;

        public string ModelLabel;

        /// <summary>"{room} — Supply Ordering Console" (<see cref="MachineAreaLabel"/>).</summary>
        public string LocationLabel;

        public int Balance;

        /// <summary>Whose ID orders at once and approves, e.g. "Cargo".</summary>
        public string ApprovalAccess;

        public bool Powered;

        /// <summary>This viewer's ID card spends the Cargo budget, so what they order needs no approval.</summary>
        public bool MayOrder;

        /// <summary>The department this viewer can ask to pay, as <see cref="SS3D.Systems.IdAccess.Department"/>; 0 for none.</summary>
        public byte PayingDepartment;

        public int DepartmentBalance;

        /// <summary>What this viewer's account holds; below zero without an account.</summary>
        public int Funds;

        /// <summary>Client: sends a control with its number and something typed. Not sent over the network.</summary>
        public Action<byte, int, string> SendText;

        public string[] Categories;

        public CargoPackSnapshot[] Packs;

        /// <summary>Newest last. Capped at <see cref="MaxOrders"/>, keeping the newest.</summary>
        public CargoOrderSnapshot[] Orders;

        /// <summary>Oldest first. Capped at <see cref="MaxLedgerEntries"/>, keeping the newest.</summary>
        public CargoLedgerSnapshot[] Ledger;

        /// <summary>Export pads on the station; the tab says so when there are none.</summary>
        public int ExportPads;

        /// <summary>What on the pads would sell, a line for each kind. Capped at <see cref="MaxExports"/>.</summary>
        public CargoExportSnapshot[] Exports;

        /// <summary>What sending everything now brings Cargo, the crew's barcode cuts taken off.</summary>
        public int ExportTotal;

        /// <summary>Things on the pads nobody buys: they stay.</summary>
        public int ExportsLeft;

        /// <summary>Something on a pad may never be sent, so nothing goes until it's off.</summary>
        public bool ExportsBlocked;

        /// <summary>Bumped on each refusal so the panel shows each one once (machine-interface Pitfalls).</summary>
        public int RefusalSequence;

        public string RefusalText;

        /// <summary>Bumped on each order placed or decided here, with a one-line confirmation.</summary>
        public int NoticeSequence;

        public string NoticeText;
    }
}
