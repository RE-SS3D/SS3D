using System;
using System.Collections.Generic;
using SS3D.Systems.Cargo;
using SS3D.Systems.Cargo.Shuttle;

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

        /// <summary>Only an account can buy it.</summary>
        public bool IsGoody { get; set; }

        /// <summary>What a coupon takes off the next one, in percent.</summary>
        public int Coupon { get; set; }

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

    /// <summary>An order, or several alike.</summary>
    public sealed class CargoOrderViewData
    {
        /// <summary>The first one's number.</summary>
        public int Id { get; set; }

        public int Amount { get; set; } = 1;

        /// <summary>A department ordered it, and only it can cancel.</summary>
        public bool IsDepartments { get; set; }

        public string PackName { get; set; }

        public int Cost { get; set; }

        public string OrderedBy { get; set; }

        /// <summary>Who pays when that isn't Cargo; empty otherwise.</summary>
        public string PaidBy { get; set; } = string.Empty;

        public string Note { get; set; } = string.Empty;

        /// <summary>"Medical supplies" or "Medical supplies ×3".</summary>
        public string Title => Amount > 1 ? $"{PackName} ×{Amount}" : PackName;

        /// <summary>"300 cr", "330 cr each, private purchase" or "Free".</summary>
        public string CostText => Cost <= 0 ? "Free" : $"{Cost} cr{(Amount > 1 ? " each" : string.Empty)}{(PaidBy.Length > 0 ? ", " + PaidBy : string.Empty)}";

        public CargoOrderState State { get; set; }

        /// <summary>"Pending", "In cart" and so on (<see cref="CargoOrderState"/>).</summary>
        public string StateLabel { get; set; }

        public string DecidedBy { get; set; }

        public bool IsPending => State == CargoOrderState.Pending;

        public bool IsInCart => State == CargoOrderState.Approved;

        /// <summary>Cargo pays for it, so Cargo can have more of it.</summary>
        public bool HasAmount => IsInCart && !IsDepartments && PaidBy.Length == 0;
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

        public string ApprovalAccess { get; set; } = string.Empty;

        /// <summary>Whose orders need approval, and when they are paid.</summary>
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

        /// <summary>Pending ones first, then the cart, what is on its way and what is over, as the panel lists them.</summary>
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
            CargoLedger.PriceOf(pack.Cost, pack.IsGoody, payer == CargoPayer.Account, pack.Coupon);

        /// <summary>Whether <paramref name="payer"/> can get it at all: a goody is for accounts only.</summary>
        public static bool IsSoldTo(CargoPackViewData pack, CargoPayer payer) => !pack.IsGoody || payer == CargoPayer.Account;

        /// <summary>Within the payer's money. One that isn't can still be ordered: it is paid for when it ships.</summary>
        public bool IsAffordable(CargoPackViewData pack, CargoPayer payer) => PriceOf(pack, payer) <= payer switch
        {
            CargoPayer.Department => DepartmentBalance,
            CargoPayer.Account => Funds,
            _ => Balance,
        };

        public int OrderCount { get; set; }

        public int PendingOrderCount { get; set; }

        public int CartCount { get; set; }

        public int CartTotal { get; set; }

        /// <summary>"2 pending · 3 in the cart for 900 cr".</summary>
        public string OrdersReadout => OrderCount == 0 ? string.Empty : $"{PendingOrderCount} pending · {CartCount} in the cart for {CartTotal} cr";

        public CargoShuttlePlace ShuttlePlace { get; set; }

        /// <summary>Until it is at the other end, as of the snapshot; 0 while it stands.</summary>
        public int ShuttleSeconds { get; set; }

        /// <summary>What CentCom says of the last shipment it got.</summary>
        public string CentComMessage { get; set; } = string.Empty;

        /// <summary>It stands at CentCom or at the dock, and can be called or sent away.</summary>
        public bool IsShuttleStanding => ShuttlePlace is CargoShuttlePlace.CentCom or CargoShuttlePlace.Station;

        /// <summary>What the button that calls it or sends it away says.</summary>
        public string ShuttleAction => ShuttlePlace is CargoShuttlePlace.Station or CargoShuttlePlace.LeavingStation or CargoShuttlePlace.ToCentCom
            ? "Send to CentCom" : "Call shuttle";

        /// <summary>"At CentCom", or "On its way to the station, 42 s".</summary>
        public string ShuttleReadout(int elapsed)
        {
            string where = ShuttlePlace switch
            {
                CargoShuttlePlace.LeavingCentCom => "Leaving CentCom",
                CargoShuttlePlace.ToStation => "On its way to the station",
                CargoShuttlePlace.Station => "At the cargo dock",
                CargoShuttlePlace.LeavingStation => "Leaving the cargo dock",
                CargoShuttlePlace.ToCentCom => "On its way to CentCom",
                _ => "At CentCom",
            };
            return IsShuttleStanding ? where : $"{where}, {Math.Max(0, ShuttleSeconds - elapsed)} s";
        }

        public int RefusalSequence { get; set; }

        public string RefusalText { get; set; } = string.Empty;

        public int NoticeSequence { get; set; }

        public string NoticeText { get; set; } = string.Empty;
    }
}
