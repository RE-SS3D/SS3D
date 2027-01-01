using System;
using System.Collections.Generic;
using SS3D.Systems.Cargo.Market;
using SS3D.Systems.Economy;
using SS3D.Systems.IdAccess;

namespace SS3D.Systems.Cargo
{
    /// <summary>So many sheets of one material in an order from the materials market, and what they cost when they were added.</summary>
    public sealed class SheetOrder
    {
        public ExportRow Material;
        public int Amount;
        public int Cost;
    }

    /// <summary>
    /// Orders from the materials market (cargo.md §7b, /tg/ <c>materials_market.dm</c>): each buyer has one open order, and Cargo one
    /// of its own, which sheets are added to at the price of the moment. It waits in the cart like any other, but only the market
    /// clears it. When it ships, what has sold out since is left out.
    /// </summary>
    public sealed partial class CargoLedger
    {
        public const string MaterialsPackId = "materials-market";

        /// <summary>/tg/ <c>CARGO_CRATE_VALUE</c>: what the crate adds to an order, once.</summary>
        public const int SheetCrateFee = 200;

        /// <summary>/tg/ <c>MAX_STACK_LIMIT</c> stacks of 50: as much of one material as an order takes.</summary>
        public const int MaxSheets = 500;

        private const string CentCom = "CentCom";

        /// <summary>What <paramref name="sheets"/> credits of sheets come to with the crate: a tenth more out of somebody's own pocket.</summary>
        public static int SheetPrice(int sheets, bool isPrivate) => (isPrivate ? sheets * PrivatePriceTenths / 10 : sheets) + SheetCrateFee;

        /// <summary>The order that <paramref name="buyer"/>, or Cargo, has open at the market; null without one.</summary>
        public CargoOrder FindSheetOrder(CrewRecordId buyer, bool forCargo) => _orders.Find(order => order.IsSheets
            && order.State == CargoOrderState.Approved && order.IsPrivate != forCargo && (forCargo || order.OrderedByRecord == buyer.Value));

        /// <summary>
        /// Adds <paramref name="amount"/> sheets of <paramref name="good"/>, for Cargo to pay, which the caller has checked the card may
        /// ask, or the buyer's own account.
        /// </summary>
        public CargoRefusal TryOrderSheets(MarketGood good, int amount, string by, CrewRecordId buyer, bool forCargo, int roundSeconds, out CargoOrder order)
        {
            order = null;
            if (good == null || _rules == null || amount <= 0)
            {
                return CargoRefusal.MarketClosed;
            }

            if (buyer.IsNone)
            {
                return CargoRefusal.NoCard;
            }

            BankAccount account = null;
            if (!forCargo && (_bank == null || !_bank.TryGetAccount(buyer, out account)))
            {
                return CargoRefusal.NoAccount;
            }

            CargoOrder open = FindSheetOrder(buyer, forCargo);
            SheetOrder line = open?.Sheets.Find(sheets => sheets.Material.Id == good.Row.Id);
            int all = (line?.Amount ?? 0) + amount;
            if (all > good.Stock)
            {
                return CargoRefusal.NotInStock;
            }

            if (all > MaxSheets)
            {
                return CargoRefusal.TooManySheets;
            }

            int cost = good.Price * amount;
            int before = open != null ? open.Cost - SheetCrateFee : 0;
            if (SheetPrice(before + cost, !forCargo) > (account?.Balance ?? Balance))
            {
                return CargoRefusal.NoFunds;
            }

            if (open == null)
            {
                string owner = forCargo ? "Cargo" : account.HolderName;
                open = new CargoOrder
                {
                    Id = _nextOrderId++,
                    PackId = MaterialsPackId,
                    PackName = $"{owner}'s Materials Order",
                    OrderedBy = forCargo ? Who(by) : account.HolderName,
                    OrderedByRecord = buyer.Value,
                    OrderedAtSeconds = roundSeconds,
                    IsPrivate = !forCargo,
                    DecidedBy = forCargo ? null : PrivatePurchase,
                    State = CargoOrderState.Approved,
                };
                _orders.Add(open);
                Post(roundSeconds, forCargo ? CargoLedgerKind.Order : CargoLedgerKind.PrivatePurchase,
                    $"{Numbered(open)}, in the cart, by {open.OrderedBy}", 0);
            }

            if (line == null)
            {
                line = new SheetOrder { Material = good.Row };
                open.Sheets.Add(line);
            }

            line.Amount = all;
            line.Cost += cost;
            PriceSheets(open);
            order = open;
            return CargoRefusal.None;
        }

        /// <summary>Takes the open order out of the cart.</summary>
        public CargoRefusal TryClearSheets(string by, CrewRecordId buyer, bool forCargo, int roundSeconds)
        {
            CargoOrder order = FindSheetOrder(buyer, forCargo);
            if (order == null)
            {
                return CargoRefusal.NoSuchOrder;
            }

            Cancel(order, by);
            Post(roundSeconds, CargoLedgerKind.Cancelled, $"{Numbered(order)}, cleared by {Who(by)}", 0);
            return CargoRefusal.None;
        }

        private static void PriceSheets(CargoOrder order)
        {
            int sheets = 0;
            foreach (SheetOrder line in order.Sheets)
            {
                sheets += line.Cost;
            }

            order.Cost = sheets + SheetCrateFee;
            order.Price = SheetPrice(sheets, order.IsPrivate);
        }

        /// <summary>
        /// Takes the sheets of <paramref name="order"/> off the market as it ships, and of each only what is left there. Nobody pays for
        /// what doesn't come. False, cancelling it, when nothing does.
        /// </summary>
        private bool TrySettleSheets(CargoOrder order, MaterialsMarket market, int roundSeconds, CargoDispatch dispatch)
        {
            List<string> changes = new();
            foreach (SheetOrder line in order.Sheets)
            {
                MarketGood good = market?.Find(line.Material.Id);
                int comes = Math.Min(line.Amount, good?.Stock ?? 0);
                if (comes < line.Amount)
                {
                    changes.Add(comes == 0 ? $"{line.Material.Name}: cancelled, sold out" : $"{line.Material.Name}: {comes} of {line.Amount}");
                    line.Cost = (int)((long)line.Cost * comes / line.Amount);
                    line.Amount = comes;
                }

                if (comes > 0)
                {
                    market.Bought(good, comes);
                }
            }

            order.Sheets.RemoveAll(line => line.Amount == 0);
            if (order.Sheets.Count == 0)
            {
                Cancel(order, CentCom);
                changes.Clear();
                changes.Add("cancelled due to insufficient materials in the market");
            }
            else
            {
                PriceSheets(order);
            }

            if (changes.Count > 0)
            {
                string what = string.Join("; ", changes);
                dispatch.Adjusted.Add((order, what));
                Post(roundSeconds, CargoLedgerKind.Cancelled, $"{Numbered(order)}, changed by the market. {what}", 0);
            }

            return order.Sheets.Count > 0;
        }
    }
}
