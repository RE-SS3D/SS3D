namespace SS3D.Systems.Cargo
{
    public enum CargoRefusal : byte
    {
        None = 0,
        NoSuchPack,
        NoSuchOrder,
        NotPending,
        NoAuthority,
        UnsafeCargo,
        NotForDepartment,
        DepartmentWaits,
        AlreadyShipped,
        NoCard,
        NoAccount,
        NoPackAccess,
        GoodyNeedsAccount,
        TooMany,
        EmptyCart,
        NoShuttle,
        NoDock,
        ShuttleOnItsWay,
        NoLoan,
        DepartmentsOwn,
        MarketsOwn,
        MarketClosed,
        NotInStock,
        TooManySheets,
        NoFunds,
    }

    public static class CargoRefusals
    {
        /// <summary>What the one who was refused reads.</summary>
        public static string Explain(CargoRefusal refusal) => refusal switch
        {
            CargoRefusal.None => string.Empty,
            CargoRefusal.NoSuchPack => "That pack isn't in the catalog.",
            CargoRefusal.NoSuchOrder => "That order no longer exists.",
            CargoRefusal.NotPending => "That order has already been decided.",
            CargoRefusal.NoAuthority => "That needs the ID card of a head of staff or a cargo technician.",
            CargoRefusal.UnsafeCargo => "For safety and ethical reasons, the automated supply shuttle cannot transport live organisms, "
                + "human remains, classified nuclear weaponry, or undelivered departmental order crates.",
            CargoRefusal.NotForDepartment => "Your department can't order that.",
            CargoRefusal.DepartmentWaits => "Your department has to wait before its next order.",
            CargoRefusal.AlreadyShipped => "The crate already shipped.",
            CargoRefusal.NoCard => "No ID card detected.",
            CargoRefusal.NoAccount => "Invalid bank account.",
            CargoRefusal.NoPackAccess => "Your ID card lacks the requisite access for this purchase.",
            CargoRefusal.GoodyNeedsAccount => "Small crates may only be purchased by private accounts.",
            CargoRefusal.TooMany => $"No more than {CargoLedger.MaxOfAPack} of any pack may be ordered at once.",
            CargoRefusal.EmptyCart => "There is nothing in the cart.",
            CargoRefusal.NoShuttle => "CentCom has no supply shuttle to send.",
            CargoRefusal.NoDock => "There is no free airlock near this console for the supply shuttle to dock at.",
            CargoRefusal.ShuttleOnItsWay => "The supply shuttle is on its way.",
            CargoRefusal.NoLoan => "CentCom isn't asking for the supply shuttle.",
            CargoRefusal.DepartmentsOwn => "Only the department that ordered this item may cancel it.",
            CargoRefusal.MarketsOwn => "That order can only be cleared at the materials market.",
            CargoRefusal.MarketClosed => "The market isn't trading that.",
            CargoRefusal.NotInStock => "Not enough sheets on the market.",
            CargoRefusal.TooManySheets => $"No more than {CargoSheetOrders.Max} sheets of any material may be ordered at once.",
            CargoRefusal.NoFunds => "Insufficient funds.",
            _ => "Refused.",
        };
    }
}
