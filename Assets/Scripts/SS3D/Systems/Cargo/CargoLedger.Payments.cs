using System.Text;
using SS3D.Systems.Economy;
using SS3D.Systems.IdAccess;

namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// Orders Cargo's budget doesn't pay for (economy.md §6; /tg/ <c>orderconsole.dm</c> <c>add_item</c>): a request charged to
    /// the asker's department, and a pack somebody buys with their own money. Also whom an order is for, and why.
    /// </summary>
    public sealed partial class CargoLedger
    {
        /// <summary>What the console and the packing slip name as having decided a private purchase.</summary>
        public const string PrivatePurchase = "Private purchase";

        /// <summary>The longest reason or recipient an order keeps.</summary>
        public const int MaxWords = 80;

        // /tg/'s private_order_cost_modifier of a player's account, 1.1, in tenths; it rounds down.
        private const int PrivatePriceTenths = 11;

        /// <summary>What a pack of this price costs out of your own pocket; Cargo keeps what is above the price.</summary>
        public static int PrivatePrice(int cost) => cost * PrivatePriceTenths / 10;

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
        /// Buys <paramref name="pack"/> with the money of the account <paramref name="buyer"/> holds, charged now and on its way
        /// at once. Nobody approves it, but a locked pack needs its <paramref name="access"/>.
        /// </summary>
        public CargoRefusal TryBuy(SupplyPack pack, CrewRecordId buyer, AccessMask access, int roundSeconds, out CargoOrder order)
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

            if (!access.HasAll(new AccessMask(pack.LockAccess)))
            {
                return CargoRefusal.NoPackAccess;
            }

            int price = PrivatePrice(pack.Cost);
            if (!_bank.TryPay(buyer, price, $"Cargo: {pack.Name}"))
            {
                return CargoRefusal.AccountCannotAfford;
            }

            order = Add(pack, account.HolderName, roundSeconds);
            order.Price = price;
            order.IsPrivate = true;
            order.OrderedByRecord = buyer.Value;
            order.ApprovedByRecord = buyer.Value;
            order.DecidedBy = PrivatePurchase;
            order.State = CargoOrderState.Approved;
            order.DueAtSeconds = roundSeconds + _rules.DeliverySeconds;
            Post(roundSeconds, CargoLedgerKind.PrivatePurchase,
                $"Order #{order.Id}: {order.PackName}, bought by {order.OrderedBy} for {price}", price - pack.Cost);
            return CargoRefusal.None;
        }

        /// <summary>What the Supply channel hears of an order somebody outside Cargo placed.</summary>
        public static string Announcement(CargoOrder order)
        {
            if (order.IsPrivate)
            {
                return $"{order.OrderedBy} bought {order.PackName} privately. Order #{order.Id} needs only delivery.";
            }

            string reason = order.Reason.Length > 0 ? $": \"{order.Reason}\"" : string.Empty;
            return $"{order.OrderedBy} asks for {order.PackName} ({order.Price} cr{ChargedText(order)}){reason}. Order #{order.Id} needs approval.";
        }

        private static string ChargedText(CargoOrder order) =>
            order.ChargedTo == Department.None ? string.Empty : $", charged to {DepartmentDisplay.GetName(order.ChargedTo)}";

        private DepartmentBudget PayerOf(CargoOrder order) =>
            order.ChargedTo == Department.None ? _budget : _bank?.BudgetOf(order.ChargedTo);

        /// <summary>A name or number an account has is that person, whose ID then opens the crate; anything else is only written on it.</summary>
        private void SetRecipient(CargoOrder order, string recipient)
        {
            order.Recipient = CleanWords(recipient);
            if (order.Recipient.Length > 0 && _bank != null && _bank.Find(order.Recipient, out BankAccount account) == TransferResult.None)
            {
                order.Recipient = account.HolderName;
                order.RecipientRecord = account.Holder.Value;
            }
        }
    }
}
