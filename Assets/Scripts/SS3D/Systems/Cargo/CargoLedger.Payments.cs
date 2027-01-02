using System.Text;
using SS3D.Systems.Economy;
using SS3D.Systems.IdAccess;

namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// Orders Cargo's budget doesn't pay for (economy.md §6; /tg/ <c>orderconsole.dm</c> <c>add_item</c>): one charged to
    /// another department, and a pack somebody buys with their own money. Also why something was asked for.
    /// </summary>
    public sealed partial class CargoLedger
    {
        /// <summary>What the console and the packing slip name as having decided a private purchase.</summary>
        public const string PrivatePurchase = "Private purchase";

        /// <summary>The longest reason an order keeps.</summary>
        public const int MaxWords = 80;

        // /tg/'s private_order_cost_modifier of a player's account, 1.1, in tenths; it rounds down.
        internal const int PrivatePriceTenths = 11;

        /// <summary>What a pack of this price costs out of your own pocket; Cargo keeps what is above the price. A goody costs no more.</summary>
        public static int PrivatePrice(int cost, bool isGoody = false) => PriceOf(cost, isGoody, true, 0);

        /// <summary>What an order of a pack is charged at: a tenth more on an account, less the coupon, rounded down.</summary>
        public static int PriceOf(int cost, bool isGoody, bool isPrivate, int couponPercent) =>
            cost * (100 - couponPercent) * (isPrivate && !isGoody ? PrivatePriceTenths : 10) / 1000;

        /// <summary>What the budget that pays for <paramref name="department"/>'s orders holds; Cargo's own for none.</summary>
        public int BalanceOf(Department department) =>
            PayerOf(department) == Department.None ? Balance : _bank?.BudgetOf(department)?.Balance ?? 0;

        /// <summary>A player's words as an order keeps them: one line, no markup, no longer than <see cref="MaxWords"/>.</summary>
        public static string CleanWords(string raw)
        {
            StringBuilder words = new();
            foreach (char letter in (raw ?? string.Empty).Trim())
            {
                if (words.Length == MaxWords)
                {
                    break;
                }

                if (letter is not ('<' or '>' or '\\'))
                {
                    words.Append(char.IsControl(letter) ? ' ' : letter);
                }
            }

            return words.ToString().Trim();
        }

        /// <summary>
        /// Orders <paramref name="pack"/> with the money of the account <paramref name="buyer"/> holds, which is charged when it
        /// ships. It goes straight in the cart, but a restricted pack needs its <paramref name="access"/>.
        /// </summary>
        public CargoRefusal TryBuy(SupplyPack pack, CrewRecordId buyer, AccessMask access, int roundSeconds, out CargoOrder order,
            int amount = 1, CargoCoupons coupons = null)
        {
            order = null;
            if (pack == null || _rules == null)
            {
                return CargoRefusal.NoSuchPack;
            }

            if (buyer.IsNone)
            {
                return CargoRefusal.NoCard;
            }

            if (_bank == null || !_bank.TryGetAccount(buyer, out BankAccount account))
            {
                return CargoRefusal.NoAccount;
            }

            if (!access.HasAll(new AccessMask(pack.BuyAccess)))
            {
                return CargoRefusal.NoPackAccess;
            }

            CargoRefusal refusal = Place(pack, amount, coupons, placed =>
            {
                placed.OrderedBy = account.HolderName;
                placed.IsPrivate = true;
                placed.OrderedByRecord = buyer.Value;
                placed.DecidedBy = PrivatePurchase;
                placed.State = CargoOrderState.Approved;
            }, roundSeconds, out order);
            if (refusal == CargoRefusal.None)
            {
                Post(roundSeconds, CargoLedgerKind.PrivatePurchase, $"{Numbered(order)}, in the cart, to be paid by {order.OrderedBy}", 0);
            }

            return refusal;
        }

        /// <summary>Who an order is charged to for <paramref name="department"/>: none when that is Cargo itself.</summary>
        private static Department PayerOf(Department department) => department == Department.Cargo ? Department.None : department;

        private static string ChargedText(CargoOrder order) =>
            order.ChargedTo == Department.None ? string.Empty : $", charged to {DepartmentDisplay.GetName(order.ChargedTo)}";
    }
}
