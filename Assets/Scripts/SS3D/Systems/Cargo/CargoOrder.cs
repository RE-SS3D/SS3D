using System.Collections.Generic;
using SS3D.Systems.IdAccess;

namespace SS3D.Systems.Cargo
{
    public enum CargoOrderState : byte
    {
        /// <summary>Asked for by someone outside Cargo: waiting for Cargo to decide at the console. Nothing deducted yet.</summary>
        Pending = 0,

        /// <summary>In the cart: Cargo agreed to it, and it ships and is paid for when Cargo next sends for the orders.</summary>
        Approved = 1,

        /// <summary>Turned down at the console. Cost nothing.</summary>
        Denied = 2,

        /// <summary>The cargo shuttle brought it to the station.</summary>
        Delivered = 3,

        /// <summary>Its packing slip came back to CentCom approved (APPROVED or RECEIVED).</summary>
        Received = 4,

        /// <summary>Its packing slip came back to CentCom DENIED: something was wrong with the shipment.</summary>
        Disputed = 5,

        /// <summary>Taken out of the cart before it shipped. Cost nothing.</summary>
        Cancelled = 6,

        /// <summary>Paid for; it is on the cargo shuttle, on its way.</summary>
        Shipped = 7,
    }

    public sealed class CargoOrder
    {
        public int Id;
        public string PackId;
        public string PackName;

        /// <summary>The pack's price in the catalog, which the paperwork is graded on whoever pays.</summary>
        public int Cost;

        /// <summary>What is paid for it when it ships: <see cref="Cost"/>, more for a private purchase, less with a coupon.</summary>
        public int Price;

        /// <summary>A small thing that ships with the buyer's others (<see cref="SupplyPack.IsGoody"/>).</summary>
        public bool IsGoody;

        /// <summary>What the coupon on it takes off, in percent; 0 without one.</summary>
        public int CouponPercent;

        /// <summary>How many were ordered at once, this one included; they have the numbers after the first one's.</summary>
        public int Batch = 1;

        public string OrderedBy;

        /// <summary>The orderer's crew record (<c>CrewRecordId.Value</c>), set by the console; zero when they carried no ID.</summary>
        public uint OrderedByRecord;

        public int OrderedAtSeconds;
        public CargoOrderState State;

        /// <summary>The department that gets it free (<see cref="CargoLedger.TryOrderForDepartment"/>); None when Cargo pays.</summary>
        public Department Department;

        /// <summary>The department whose budget pays for it; None when it isn't one that asked to.</summary>
        public Department ChargedTo;

        /// <summary>Bought with the orderer's own money (<see cref="CargoLedger.TryBuy"/>).</summary>
        public bool IsPrivate;

        /// <summary>Why it was asked for, in the asker's words; empty without one.</summary>
        public string Reason = string.Empty;

        public string DecidedBy;

        /// <summary>Round time the shuttle brings it; meaningful once shipped.</summary>
        public int DueAtSeconds;

        /// <summary>What it brings from the materials market (<see cref="CargoSheetOrders.TryOrder"/>); empty for a pack from the catalog.</summary>
        public List<SheetOrder> Sheets = new();

        public bool IsSheets => PackId == CargoSheetOrders.PackId;
    }
}
