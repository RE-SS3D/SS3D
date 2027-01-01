using System;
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

        public bool IsLocked => !string.IsNullOrEmpty(LockedTo);

        /// <summary>"Locked: Security".</summary>
        public string LockBadge => IsLocked ? "Locked: " + LockedTo : string.Empty;
    }

    /// <summary>Whose money an order is to spend (economy.md §6).</summary>
    public enum CargoPayer
    {
        Cargo,
        Department,
        Account,
    }

    public sealed class CargoOrderViewData
    {
        public int Id { get; set; }

        public string PackName { get; set; }

        public int Cost { get; set; }

        public string OrderedBy { get; set; }

        /// <summary>Who pays when that isn't Cargo; empty otherwise.</summary>
        public string PaidBy { get; set; } = string.Empty;

        public string Note { get; set; } = string.Empty;

        /// <summary>"300 cr", "330 cr, private purchase" or "Free".</summary>
        public string CostText => Cost <= 0 ? "Free" : PaidBy.Length > 0 ? $"{Cost} cr, {PaidBy}" : $"{Cost} cr";

        public CargoOrderState State { get; set; }

        /// <summary>"Pending", "Approved" and so on (<see cref="CargoOrderState"/>).</summary>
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

    public sealed class CargoExportViewData
    {
        public string Name { get; set; }

        public int Amount { get; set; }

        public int Credits { get; set; }
    }

    public sealed class CargoConsoleViewModel : IMachineInterfaceViewModel
    {
        public string Title => "SUPPLY";

        public string ModelLabel { get; set; } = "NT-SUP · supply requisitions";

        public string LocationLabel { get; set; } = "Supply Ordering Console";

        public int Balance { get; set; }

        public string ApprovalAccess { get; set; } = string.Empty;

        /// <summary>"A Cargo ID orders at once. Anyone else's order waits for Cargo's approval."</summary>
        public string ApprovalRule { get; set; } = string.Empty;

        public bool Powered { get; set; } = true;

        /// <summary>This viewer orders for Cargo; anyone else asks.</summary>
        public bool MayOrder { get; set; }

        /// <summary>The department this viewer can ask to pay; empty for none.</summary>
        public string Department { get; set; } = string.Empty;

        public int DepartmentBalance { get; set; }

        /// <summary>What this viewer's account holds; below zero without an account.</summary>
        public int Funds { get; set; } = -1;

        /// <summary>Sends a control with its number and something typed.</summary>
        public Action<byte, int, string> SendText { get; set; }

        public List<string> Categories { get; } = new();

        /// <summary>In catalog order; <see cref="CargoPackViewData.Index"/> is the position in it.</summary>
        public List<CargoPackViewData> Packs { get; } = new();

        /// <summary>Newest first, as the panel lists it.</summary>
        public List<CargoOrderViewData> Orders { get; } = new();

        /// <summary>Newest first, as the panel lists it.</summary>
        public List<CargoLedgerViewData> Ledger { get; } = new();

        /// <summary>Whether this viewer can have <paramref name="payer"/> pay. Cargo does not ask another department to.</summary>
        public bool CanPay(CargoPayer payer) => payer switch
        {
            CargoPayer.Department => Department.Length > 0 && !MayOrder,
            CargoPayer.Account => Funds >= 0,
            _ => true,
        };

        public static int PriceOf(CargoPackViewData pack, CargoPayer payer) =>
            payer == CargoPayer.Account ? CargoLedger.PrivatePrice(pack.Cost) : pack.Cost;

        /// <summary>Within the payer's money. One that isn't can still be asked for: a request costs nothing until approved.</summary>
        public bool IsAffordable(CargoPackViewData pack, CargoPayer payer) => PriceOf(pack, payer) <= payer switch
        {
            CargoPayer.Department => DepartmentBalance,
            CargoPayer.Account => Funds,
            _ => Balance,
        };

        public int PendingOrderCount { get; set; }

        public int ExportPads { get; set; }

        /// <summary>What on the export pads would sell, a line for each kind.</summary>
        public List<CargoExportViewData> Exports { get; } = new();

        public int ExportTotal { get; set; }

        /// <summary>Things on the pads nobody buys.</summary>
        public int ExportsLeft { get; set; }

        public bool ExportsBlocked { get; set; }

        /// <summary>What the Exports tab says beside its title: how much is waiting, or why nothing goes.</summary>
        public string ExportReadout =>
            ExportPads == 0 ? "No export pad"
            : ExportsBlocked ? "Can't be sent: clear the pads of people, creatures, remains and undelivered department crates"
            : Exports.Count == 0 && ExportsLeft == 0 ? "The pads are empty"
            : ExportsLeft > 0 ? $"{ExportTotal} cr to Cargo · {ExportsLeft} nobody buys"
            : $"{ExportTotal} cr to Cargo";

        public int RefusalSequence { get; set; }

        public string RefusalText { get; set; } = string.Empty;

        public int NoticeSequence { get; set; }

        public string NoticeText { get; set; } = string.Empty;
    }
}
