namespace SS3D.Systems.Cargo
{
    public enum CargoLedgerKind : byte
    {
        Order = 0,
        Approved = 1,
        Denied = 2,
        /// <summary>The station's grant to the budget (economy.md §3).</summary>
        Grant = 3,
        Delivered = 4,
        Received = 5,
        Disputed = 6,

        /// <summary>Cargo staff paid out of the budget.</summary>
        Payroll = 7,

        /// <summary>A vendor earning for Cargo sold something.</summary>
        Sale = 8,

        /// <summary>Goods the cargo shuttle brought to CentCom.</summary>
        Export = 9,

        Cancelled = 10,

        /// <summary>Central paid for a department's crate, opened where it was going.</summary>
        DepartmentDelivery = 11,

        /// <summary>Someone ordered a pack with their own money; what Cargo keeps of it comes when it ships.</summary>
        PrivatePurchase = 12,

        /// <summary>An order left for the station and was paid for.</summary>
        Shipped = 13,

        /// <summary>CentCom paid for a loan of the shuttle or for paperwork, or fined for it.</summary>
        CentCom = 14,
    }

    public sealed class CargoLedgerEntry
    {
        public int Number;
        public int RoundSeconds;
        public CargoLedgerKind Kind;

        /// <summary>The line as the ledger tab shows it, e.g. "Order #3: Medical resupply, by Ada Price".</summary>
        public string Text;

        /// <summary>Credits in (positive) or out (negative); 0 for lines that move nothing.</summary>
        public int Delta;

        public int BalanceAfter;
    }
}
