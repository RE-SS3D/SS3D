using System;
using System.Collections.Generic;
using SS3D.Systems.Cargo.Market;
using SS3D.Systems.Economy;
using SS3D.Systems.IdAccess;

namespace SS3D.Systems.Cargo
{
    /// <summary>What CentCom shipped as the shuttle left, and what stayed in the cart for want of money.</summary>
    public sealed class CargoDispatch
    {
        public List<CargoOrder> Shipped { get; } = new();

        /// <summary>Each with what its payer needed to have.</summary>
        public List<(CargoOrder Order, int Needed)> Unpaid { get; } = new();

        /// <summary>The goodies whose buyers had to pay for a crate (<see cref="CargoLedger.GoodyCrateFee"/>).</summary>
        public List<CargoOrder> Feed { get; } = new();

        /// <summary>Orders the materials market could not fill, and what of them doesn't come.</summary>
        public List<(CargoOrder Order, string What)> Adjusted { get; } = new();
    }

    /// <summary>
    /// The cart (/tg/ <c>orderconsole.dm</c> and the supply shuttle's <c>buy()</c>): approved orders wait in it, unpaid and free to
    /// take out, until the shuttle leaves CentCom. Then each is charged to its payer and ships, or stays when they can't pay or it is full.
    /// </summary>
    public sealed partial class CargoLedger
    {
        /// <summary>/tg/ <c>CARGO_MAX_ORDER</c>: how many of one pack the cart and the requests hold together.</summary>
        public const int MaxOfAPack = 50;

        /// <summary>/tg/ <c>GOODY_FREE_SHIPPING_MAX</c>: as many of one buyer's goodies come in a case for nothing.</summary>
        public const int FreeGoodies = 5;

        /// <summary>/tg/ <c>CRATE_TAX</c>: what a buyer of more pays once, for the crate.</summary>
        public const int GoodyCrateFee = 700;

        private const int AnnouncementSeconds = 30;

        private int _nextAnnouncement;

        /// <summary>What is in the cart, the oldest first.</summary>
        public List<CargoOrder> Cart => _orders.FindAll(order => order.State == CargoOrderState.Approved);

        /// <summary>Whether <paramref name="other"/> shows on one line with <paramref name="order"/>: the same pack, payer and price, for the same person.</summary>
        public static bool AreAlike(CargoOrder order, CargoOrder other) =>
            order.PackId == other.PackId && order.State == other.State && order.OrderedByRecord == other.OrderedByRecord
            && order.OrderedBy == other.OrderedBy && order.Department == other.Department && order.ChargedTo == other.ChargedTo
            && order.IsPrivate == other.IsPrivate && order.Price == other.Price && order.DecidedBy == other.DecidedBy
            && order.DueAtSeconds == other.DueAtSeconds && order.Reason == other.Reason;

        /// <summary>
        /// Takes <paramref name="amount"/> orders like <paramref name="orderId"/> out of the cart, the newest first, for someone the
        /// caller has checked. They are added to <paramref name="removed"/>, for the
        /// caller to give their coupons back.
        /// </summary>
        public CargoRefusal TryRemove(int orderId, int amount, string by, int roundSeconds, List<CargoOrder> removed)
        {
            CargoOrder order = Find(orderId);
            if (order == null || order.State != CargoOrderState.Approved)
            {
                return order is { State: CargoOrderState.Shipped or CargoOrderState.Delivered } ? CargoRefusal.AlreadyShipped : CargoRefusal.NoSuchOrder;
            }

            if (order.Department != Department.None)
            {
                return CargoRefusal.DepartmentsOwn;
            }

            if (order.IsSheets)
            {
                return CargoRefusal.MarketsOwn;
            }

            List<CargoOrder> alike = AllLike(orderId);
            for (int i = alike.Count - 1; i >= 0 && amount > 0; i--, amount--)
            {
                Cancel(alike[i], by);
                removed.Add(alike[i]);
            }

            Post(roundSeconds, CargoLedgerKind.Cancelled, $"{Counted(removed)}, taken out of the cart by {Who(by)}", 0);
            return CargoRefusal.None;
        }

        /// <summary>Empties the cart of everything but what departments ordered and what comes from the materials market.</summary>
        public CargoRefusal TryClearCart(string by, int roundSeconds, List<CargoOrder> removed)
        {
            removed.AddRange(_orders.FindAll(order => order.State == CargoOrderState.Approved && order.Department == Department.None && !order.IsSheets));
            if (removed.Count == 0)
            {
                return CargoRefusal.EmptyCart;
            }

            foreach (CargoOrder order in removed)
            {
                Cancel(order, by);
            }

            Post(roundSeconds, CargoLedgerKind.Cancelled, $"Cart cleared of {removed.Count} {(removed.Count == 1 ? "order" : "orders")} by {Who(by)}", 0);
            return CargoRefusal.None;
        }

        /// <summary>
        /// The shuttle leaves CentCom, to arrive in <paramref name="arrivesIn"/> seconds: charges each order in the cart to whoever
        /// pays and ships it. One nobody can pay for stays, and so does everything once there is no more <paramref name="room"/> for
        /// containers. Of what an account or another department pays, Cargo gets what is above the pack's price. Sheets come off
        /// <paramref name="market"/>.
        /// </summary>
        public CargoDispatch Ship(int roundSeconds, int arrivesIn, int room, MaterialsMarket market = null)
        {
            CargoDispatch dispatch = new();
            List<CargoOrder> cart = Cart;
            Dictionary<uint, int> goodies = new();
            while (cart.Count > 0)
            {
                List<CargoOrder> alike = cart.FindAll(order => AreAlike(cart[0], order));
                cart.RemoveAll(alike.Contains);
                ShipAlike(alike, goodies, roundSeconds, arrivesIn, ref room, market, dispatch);
            }

            return dispatch;
        }

        /// <summary>
        /// What the Supply channel hears when somebody outside Cargo ordered <paramref name="amount"/>, or null when it heard of
        /// another just now. Who and why is on the console.
        /// </summary>
        public string Announce(int amount, int roundSeconds)
        {
            if (roundSeconds < _nextAnnouncement)
            {
                return null;
            }

            _nextAnnouncement = roundSeconds + AnnouncementSeconds;
            return amount == 1 ? "A new order has been requested." : $"{amount} orders have been requested.";
        }

        /// <summary>Every order on one line with <paramref name="orderId"/> (<see cref="AreAlike"/>), the oldest first; none without that order.</summary>
        public List<CargoOrder> AllLike(int orderId)
        {
            CargoOrder order = Find(orderId);
            return order == null ? new List<CargoOrder>() : _orders.FindAll(other => AreAlike(order, other));
        }

        private static void Cancel(CargoOrder order, string by)
        {
            order.State = CargoOrderState.Cancelled;
            order.DecidedBy = Who(by);
        }

        private void ShipAlike(List<CargoOrder> alike, Dictionary<uint, int> goodies, int roundSeconds, int arrivesIn, ref int room,
            MaterialsMarket market, CargoDispatch dispatch)
        {
            List<CargoOrder> shipped = new();
            int toCargo = 0;
            foreach (CargoOrder order in alike)
            {
                goodies.TryGetValue(order.OrderedByRecord, out int before);

                // One buyer's goodies come together in the first one's case.
                int takes = order.IsGoody && before > 0 ? 0 : 1;
                if (takes > room)
                {
                    break;
                }

                if (order.IsSheets && !TrySettleSheets(order, market, roundSeconds, dispatch))
                {
                    continue;
                }

                int fee = order.IsGoody && before == FreeGoodies ? GoodyCrateFee : 0;
                int price = order.Price + fee;
                if (!TryCharge(order, price, Balance + toCargo, roundSeconds))
                {
                    dispatch.Unpaid.Add((order, price));
                    if (order.IsSheets)
                    {
                        Cancel(order, CentCom); // the sheets have left the market, so it can't wait for the next shuttle
                    }

                    continue;
                }

                order.Price = price;
                order.State = CargoOrderState.Shipped;
                order.DueAtSeconds = roundSeconds + arrivesIn;
                room -= takes;
                shipped.Add(order);
                if (order.IsGoody)
                {
                    goodies[order.OrderedByRecord] = before + 1;
                }

                if (fee > 0)
                {
                    dispatch.Feed.Add(order);
                }

                toCargo += order.Department != Department.None ? 0
                    : PaysCargo(order) ? -price
                    : Math.Max(price - order.Cost, -(Balance + toCargo));
            }

            if (shipped.Count > 0)
            {
                dispatch.Shipped.AddRange(shipped);
                string payer = alike[0].IsPrivate ? $", paid by {alike[0].OrderedBy}" : ChargedText(alike[0]);
                Post(roundSeconds, CargoLedgerKind.Shipped, $"{Counted(shipped)}, shipped{payer}", toCargo);
            }
        }

        /// <summary>Takes the price from whoever pays. Cargo's own share is taken by the line that says so, so here it only has to be there.</summary>
        private bool TryCharge(CargoOrder order, int price, int cargoHolds, int roundSeconds)
        {
            if (order.Department != Department.None)
            {
                return true;
            }

            if (order.IsPrivate)
            {
                return _bank != null && _bank.TryPay(new CrewRecordId(order.OrderedByRecord), price, $"Cargo: {order.PackName}");
            }

            if (order.ChargedTo == Department.None)
            {
                return price <= cargoHolds;
            }

            DepartmentBudget budget = _bank?.BudgetOf(order.ChargedTo);
            if (budget == null || budget.Balance < price)
            {
                return false;
            }

            budget.Post(roundSeconds, BudgetLineKind.Purchase, $"Cargo order #{order.Id}: {order.PackName}", -price);
            return true;
        }

        private static bool PaysCargo(CargoOrder order) => !order.IsPrivate && order.ChargedTo == Department.None;

        private static string Counted(List<CargoOrder> orders)
        {
            CargoOrder first = orders[0];
            return orders.Count == 1 ? $"Order #{first.Id}: {first.PackName}" : $"{first.PackName} ×{orders.Count} (order #{LowestId(orders)} and others)";
        }

        private static int LowestId(List<CargoOrder> orders)
        {
            int lowest = int.MaxValue;
            foreach (CargoOrder order in orders)
            {
                lowest = Math.Min(lowest, order.Id);
            }

            return lowest;
        }
    }
}
