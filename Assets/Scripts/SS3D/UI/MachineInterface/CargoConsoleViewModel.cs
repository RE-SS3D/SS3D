using System.Collections.Generic;
using SS3D.Systems.Cargo;

namespace SS3D.UI.MachineInterface
{
    public sealed class CargoPackViewData
    {
        /// <summary>Index into the snapshot's Packs array, which matches the catalog; what Order sends.</summary>
        public int Index { get; set; }

        public string Name { get; set; }

        public string Category { get; set; }

        public int Cost { get; set; }

        public string Description { get; set; }

        public string Manifest { get; set; }

        /// <summary>The access its crate's ID lock needs, e.g. "Security"; empty for a plain crate.</summary>
        public string LockedTo { get; set; }

        public bool NeedsApproval { get; set; }

        /// <summary>Within the budget, or over the approval threshold (a pending order costs nothing until approved).</summary>
        public bool Affordable { get; set; }

        public bool IsLocked => !string.IsNullOrEmpty(LockedTo);

        /// <summary>"Locked: Security".</summary>
        public string LockBadge => IsLocked ? "Locked: " + LockedTo : string.Empty;
    }

    public sealed class CargoOrderViewData
    {
        public int Id { get; set; }

        public string PackName { get; set; }

        public int Cost { get; set; }

        public string OrderedBy { get; set; }

        public CargoOrderState State { get; set; }

        /// <summary>"Pending", "Approved", "Denied" or "Delivered".</summary>
        public string StateLabel { get; set; }

        public string DecidedBy { get; set; }

        /// <summary>Seconds until the crate is due, as of the snapshot; 0 unless approved.</summary>
        public int ArrivesInSeconds { get; set; }

        public bool IsPending => State == CargoOrderState.Pending;

        public bool IsApproved => State == CargoOrderState.Approved;
    }

    public sealed class CargoLedgerViewData
    {
        public int Number { get; set; }

        /// <summary>Round time as mm:ss.</summary>
        public string Time { get; set; }

        public CargoLedgerKind Kind { get; set; }

        public string Text { get; set; }

        public int Delta { get; set; }

        /// <summary>"+250", "-120" or "0".</summary>
        public string DeltaText { get; set; }

        public int BalanceAfter { get; set; }
    }

    public sealed class CargoConsoleViewModel : IMachineInterfaceViewModel
    {
        public string Title => "SUPPLY";

        public string ModelLabel { get; set; } = "NT-SUP · supply requisitions";

        public string LocationLabel { get; set; } = "Supply Ordering Console";

        public int Balance { get; set; }

        public int ApprovalThreshold { get; set; }

        public string ApprovalAccess { get; set; } = string.Empty;

        /// <summary>"Orders over 500 cr need approval by a Command ID."</summary>
        public string ApprovalRule { get; set; } = string.Empty;

        public bool Powered { get; set; } = true;

        public List<string> Categories { get; } = new();

        /// <summary>In catalog order; <see cref="CargoPackViewData.Index"/> is the position in it.</summary>
        public List<CargoPackViewData> Packs { get; } = new();

        /// <summary>Newest first, as the panel lists it.</summary>
        public List<CargoOrderViewData> Orders { get; } = new();

        /// <summary>Newest first, as the panel lists it.</summary>
        public List<CargoLedgerViewData> Ledger { get; } = new();

        public int PendingOrderCount { get; set; }

        public int RefusalSequence { get; set; }

        public string RefusalText { get; set; } = string.Empty;

        public int NoticeSequence { get; set; }

        public string NoticeText { get; set; } = string.Empty;
    }
}
