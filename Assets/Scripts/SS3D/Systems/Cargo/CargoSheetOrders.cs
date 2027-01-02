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
    public sealed class CargoSheetOrders
    {
        public const string PackId = "materials-market";

        /// <summary>/tg/ <c>CARGO_CRATE_VALUE</c>: what the crate adds to an order, once.</summary>
        public const int CrateFee = 200;

        /// <summary>/tg/ <c>MAX_STACK_LIMIT</c> stacks of 50: as much of one material as an order takes.</summary>
        public const int Max = 500;

        private readonly CargoLedger _ledger;

        public CargoSheetOrders(CargoLedger ledger) => _ledger = ledger;

        /// <summary>What <paramref name="sheets"/> credits of sheets come to with the crate: a tenth more out of somebody's own pocket.</summary>
        public static int PriceOf(int sheets, bool isPrivate) => (isPrivate ? sheets * CargoLedger.PrivatePriceTenths / 10 : sheets) + CrateFee;

        /// <summary>The order that <paramref name="buyer"/>, or Cargo, has open at the market; null without one.</summary>
        public CargoOrder Find(CrewRecordId buyer, bool forCargo)
        {
            foreach (CargoOrder order in _ledger.Orders)
            {
                if (order.IsSheets && order.State == CargoOrderState.Approved && order.IsPrivate != forCargo
                    && (forCargo || order.OrderedByRecord == buyer.Value))
                {
                    return order;
                }
            }

            return null;
        }

        /// <summary>
        /// Adds <paramref name="amount"/> sheets of <paramref name="good"/>, for Cargo to pay, which the caller has checked the card may
        /// ask, or the buyer's own account.
        /// </summary>
        public CargoRefusal TryOrder(MarketGood good, int amount, string by, CrewRecordId buyer, bool forCargo, int roundSeconds, out CargoOrder order)
        {
            order = null;
            if (good == null || _ledger.Rules == null || amount <= 0)
            {
                return CargoRefusal.MarketClosed;
            }

            if (buyer.IsNone)
            {
                return CargoRefusal.NoCard;
            }

            BankAccount account = null;
            if (!forCargo && (_ledger.Bank == null || !_ledger.Bank.TryGetAccount(buyer, out account)))
            {
                return CargoRefusal.NoAccount;
            }

            CargoOrder open = Find(buyer, forCargo);
            SheetOrder line = open?.Sheets.Find(sheets => sheets.Material.Id == good.Row.Id);
            int all = (line?.Amount ?? 0) + amount;
            if (all > good.Stock)
            {
                return CargoRefusal.NotInStock;
            }

            if (all > Max)
            {
                return CargoRefusal.TooManySheets;
            }

            int cost = good.Price * amount;
            int before = open != null ? open.Cost - CrateFee : 0;
            if (PriceOf(before + cost, !forCargo) > (account?.Balance ?? _ledger.Balance))
            {
                return CargoRefusal.NoFunds;
            }

            if (open == null)
            {
                string owner = forCargo ? "Cargo" : account.HolderName;
                open = new CargoOrder
                {
                    PackId = PackId,
                    PackName = $"{owner}'s Materials Order",
                    OrderedBy = forCargo ? CargoLedger.Who(by) : account.HolderName,
                    OrderedByRecord = buyer.Value,
                    OrderedAtSeconds = roundSeconds,
                    IsPrivate = !forCargo,
                    DecidedBy = forCargo ? null : CargoLedger.PrivatePurchase,
                    State = CargoOrderState.Approved,
                };
                _ledger.Add(open);
                _ledger.Post(roundSeconds, forCargo ? CargoLedgerKind.Order : CargoLedgerKind.PrivatePurchase,
                    $"{CargoLedger.Numbered(open)}, in the cart, by {open.OrderedBy}", 0);
            }

            if (line == null)
            {
                line = new SheetOrder { Material = good.Row };
                open.Sheets.Add(line);
            }

            line.Amount = all;
            line.Cost += cost;
            Price(open);
            order = open;
            return CargoRefusal.None;
        }

        /// <summary>Takes the open order out of the cart.</summary>
        public CargoRefusal TryClear(string by, CrewRecordId buyer, bool forCargo, int roundSeconds)
        {
            CargoOrder order = Find(buyer, forCargo);
            if (order == null)
            {
                return CargoRefusal.NoSuchOrder;
            }

            CargoLedger.Cancel(order, by);
            _ledger.Post(roundSeconds, CargoLedgerKind.Cancelled, $"{CargoLedger.Numbered(order)}, cleared by {CargoLedger.Who(by)}", 0);
            return CargoRefusal.None;
        }

        private static void Price(CargoOrder order)
        {
            int sheets = 0;
            foreach (SheetOrder line in order.Sheets)
            {
                sheets += line.Cost;
            }

            order.Cost = sheets + CrateFee;
            order.Price = PriceOf(sheets, order.IsPrivate);
        }

        /// <summary>
        /// Takes the sheets of <paramref name="order"/> off the market as it ships, and of each only what is left there. Nobody pays for
        /// what doesn't come. False, cancelling it, when nothing does.
        /// </summary>
        internal bool TrySettle(CargoOrder order, MaterialsMarket market, int roundSeconds, CargoDispatch dispatch)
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
                CargoLedger.Cancel(order, CargoLedger.CentCom);
                changes.Clear();
                changes.Add("cancelled due to insufficient materials in the market");
            }
            else
            {
                Price(order);
            }

            if (changes.Count > 0)
            {
                string what = string.Join("; ", changes);
                dispatch.Adjusted.Add((order, what));
                _ledger.Post(roundSeconds, CargoLedgerKind.Cancelled, $"{CargoLedger.Numbered(order)}, changed by the market. {what}", 0);
            }

            return order.Sheets.Count > 0;
        }
    }
}
