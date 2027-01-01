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

        /// <summary>Only an account can buy it, at its plain price (<see cref="SS3D.Systems.Cargo.SupplyPack.IsGoody"/>).</summary>
        public bool IsGoody;

        /// <summary>What the coupon in this console takes off the next one, in percent; 0 without one.</summary>
        public int Coupon;
    }

    /// <summary>A line in the console's Orders tab: an order, or several alike (<see cref="SS3D.Systems.Cargo.CargoLedger.AreAlike"/>).</summary>
    public struct CargoOrderSnapshot
    {
        /// <summary>The first one's number.</summary>
        public int Id;

        public int Amount;

        public string PackName;

        /// <summary>What is paid for each; 0 for one a department gets free.</summary>
        public int Cost;

        /// <summary>Who ordered it, and their department when it is that department's.</summary>
        public string OrderedBy;

        /// <summary>Who pays when that isn't Cargo, e.g. "Medical budget"; empty otherwise.</summary>
        public string PaidBy;

        /// <summary>Why it was asked for; empty without a reason.</summary>
        public string Note;

        /// <summary><see cref="SS3D.Systems.Cargo.CargoOrderState"/> as a byte.</summary>
        public byte State;

        /// <summary>It can't be taken out of the cart here: a department ordered it.</summary>
        public bool IsDepartments;

        /// <summary>Who approved or denied it; empty when Cargo ordered it itself or it is still pending.</summary>
        public string DecidedBy;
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

        /// <summary>What everything in the cart costs Cargo and whoever else pays.</summary>
        public int CartTotal;

        public string[] Categories;

        public CargoPackSnapshot[] Packs;

        /// <summary>What is over first, then what is on its way, in the cart and pending. Capped at <see cref="MaxOrders"/>, keeping the last.</summary>
        public CargoOrderSnapshot[] Orders;

        /// <summary>Oldest first. Capped at <see cref="MaxLedgerEntries"/>, keeping the newest.</summary>
        public CargoLedgerSnapshot[] Ledger;

        /// <summary><see cref="SS3D.Systems.Cargo.Shuttle.CargoShuttlePlace"/> as a byte.</summary>
        public byte ShuttlePlace;

        /// <summary>Until the cargo shuttle is at the other end; 0 while it stands.</summary>
        public int ShuttleSeconds;

        /// <summary>What CentCom says of the last shipment it got.</summary>
        public string CentComMessage;

        /// <summary>Bumped on each refusal so the panel shows each one once (machine-interface Pitfalls).</summary>
        public int RefusalSequence;

        public string RefusalText;

        /// <summary>Bumped on each order placed or decided here, with a one-line confirmation.</summary>
        public int NoticeSequence;

        public string NoticeText;
    }
}
