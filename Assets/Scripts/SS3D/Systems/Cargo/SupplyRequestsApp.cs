using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using SS3D.Core;
using SS3D.Systems.Cargo.Shuttle;
using SS3D.Systems.Comms;
using SS3D.Systems.Computers;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Rounds;

namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// What Cargo sells, from anywhere (cargo.md §3; /tg/ <c>budgetordering.dm</c>). Whatever it costs, an order waits for
    /// approval, unless the card's own account pays (economy.md §6). The card of a head of staff or a cargo technician orders at once, from their own
    /// department's budget, and decides what others ask for. On an ordering console (<see cref="CargoConsole"/>) anybody fills the
    /// cart, decides the requests and sends the shuttle with it.
    /// </summary>
    public sealed class SupplyRequestsApp : ComputerApp
    {
        public const string AppId = "orders";

        /// <summary>
        /// Asks for a pack, for Cargo to pay; at the console and from whoever holds a budget it goes in the cart. <see cref="ComputerInput.Text"/> is its id
        /// and the reason (<see cref="Words"/>).
        /// </summary>
        public const byte Request = 1;

        /// <summary>The same, for the department that pays the card's holder to pay.</summary>
        public const byte RequestForDepartment = 2;

        /// <summary>Buys the pack whose id is <see cref="ComputerInput.Text"/> with the card's own account.</summary>
        public const byte Buy = 3;

        // The rest are for an ordering console and, but for the shuttle, for whoever holds a budget.

        /// <summary>Has as many as the text says of what order <see cref="ComputerInput.Value"/> is for in the cart; 0 takes them all out.</summary>
        public const byte SetAmount = 4;

        /// <summary>Takes everything out of the cart but what departments ordered.</summary>
        public const byte ClearCart = 5;

        /// <summary>Calls the cargo shuttle, or sends it to CentCom when it is at the dock.</summary>
        public const byte SendShuttle = 6;

        /// <summary>Approves the request <see cref="ComputerInput.Value"/> and those alike.</summary>
        public const byte Approve = 7;

        public const byte Deny = 8;

        public const byte DenyAll = 9;

        /// <summary>Lends the cargo shuttle to CentCom, which asked for it.</summary>
        public const byte LendShuttle = 10;

        private const string RadioChannel = "Supply";

        private readonly List<CargoOrder> _removed = new();
        private string _answer = string.Empty;
        private bool _isRefusal;
        private int _answers;
        private int _shown;

        public override string Id => AppId;

        public override int MaxTextLength => 64 + 1 + CargoLedger.MaxWords;

        private static CargoLedger Ledger => CargoLedger.Shared;

        private static int RoundSeconds => SubSystems.TryGet(out RoundSubSystem rounds) ? rounds.CurrentTimerSeconds : 0;

        /// <summary>The ordering console it is on, or null.</summary>
        private CargoConsole Console => Device.TryGetComponent(out CargoConsole console) ? console : null;

        private uint Owner => Device.Card != null ? Device.Card.BoundRecordId.Value : CrewRecordId.None;

        private string OwnerName => Device.Card != null ? Device.Card.OwnerName : null;

        private CargoCustomer Customer => CargoCustomer.Of(new CrewRecordId(Owner));

        /// <summary>A request as its one line of text: the pack's id, and the reason on the line after it.</summary>
        public static string Words(string packId, string reason) => packId + "\n" + reason;

        public override void Write(BinaryWriter data)
        {
            CargoConsole console = Console;
            CargoCustomer customer = Customer;
            (string answer, bool isRefusal, int answers) = console != null ? console.ServerAnswer : (_answer, _isRefusal, _answers);
            SupplyRequestsReport report = new()
            {
                Card = Owner != CrewRecordId.None ? CargoLedger.NameOf(OwnerName) : string.Empty,
                Answer = answer,
                IsRefusal = isRefusal,
                Answers = answers,
                Department = customer.Department,
                Funds = customer.Account?.Balance ?? -1,
            };
            if (Ledger.Rules != null)
            {
                foreach (SupplyPack pack in Ledger.Rules.Packs)
                {
                    if (console != null || customer.MayOrder(pack))
                    {
                        report.Packs.Add(Describe(pack, console));
                    }
                }
            }

            int now = RoundSeconds;
            for (int i = Ledger.Orders.Count - 1; i >= 0; i--)
            {
                CargoOrder order = Ledger.Orders[i];
                if (report.HasCard && order.OrderedByRecord == Owner)
                {
                    int seconds = order.State == CargoOrderState.Shipped ? Math.Max(0, order.DueAtSeconds - now) : 0;
                    report.Orders.Add((order.Id, order.PackName, order.Price, order.State, seconds));
                }
            }

            SubSystems.TryGet(out CargoShuttleSubSystem shuttle);
            if (shuttle != null)
            {
                report.ShuttlePlace = shuttle.ServerPlace;
                report.ShuttleSeconds = shuttle.ServerSecondsToArrival;
                report.ShuttleTripSeconds = shuttle.ServerTripSeconds;
                report.CentComMessage = shuttle.ServerMessage;
            }

            if (console != null || customer.HoldsBudget)
            {
                report.Desk = Desk(shuttle, console != null ? Department.Cargo : customer.Account.PayDepartment, console != null);
            }

            report.Write(data);
        }

        public override void Input(in ComputerInput input)
        {
            if (Ledger.Rules == null)
            {
                return;
            }

            CargoConsole console = Console;
            if (input.Action is Request or RequestForDepartment or Buy)
            {
                string[] words = input.Text.Split('\n', 2);
                if (console != null)
                {
                    console.ServerOrder(console.Catalog.IndexOf(words[0]), Device.Card, input.Action == Buy);
                }
                else
                {
                    Ask(Ledger.Rules.At(Ledger.Rules.IndexOf(words[0])), input.Action, words.Length > 1 ? words[1] : string.Empty);
                }
            }
            else if (console != null)
            {
                Work(console, input);
            }
            else if (Customer.HoldsBudget)
            {
                Decide(input);
            }

            Changed();
        }

        public override void OnClosed() => _answer = string.Empty;

        /// <summary>While it is open, it follows what Cargo does with the orders and where the shuttle is. A console does so by itself.</summary>
        public override void Run(float seconds)
        {
            if (!IsOpen || Console != null)
            {
                return;
            }

            HashCode hash = default;
            hash.Add(Ledger.Rules != null);
            hash.Add(SubSystems.TryGet(out CargoShuttleSubSystem shuttle) ? shuttle.ServerRevision : 0);
            CargoCustomer customer = Customer;
            hash.Add(customer.Account?.Balance);
            hash.Add(customer.HoldsBudget ? Ledger.BalanceOf(customer.Department) : 0);
            foreach (CargoOrder order in Ledger.Orders)
            {
                if (customer.HoldsBudget || order.OrderedByRecord == Owner)
                {
                    hash.Add(order.Id);
                    hash.Add(order.State);
                }
            }

            int now = hash.ToHashCode();
            if (now != _shown)
            {
                _shown = now;
                Changed();
            }
        }

        private static SupplyRequestsReport.Pack Describe(SupplyPack pack, CargoConsole console) => new()
        {
            Id = pack.Id,
            Category = pack.Category,
            Name = pack.Name,
            Cost = pack.Cost,
            Description = pack.Description ?? string.Empty,
            Contents = SupplyManifest.Describe(pack),
            LockedTo = !pack.IsSecure ? string.Empty : pack.LockAccess != AccessLevel.None ? $"{pack.LockAccess} access only" : "any ID card",
            IsGoody = pack.IsGoody,
            Coupon = console != null ? console.ServerCouponFor(pack) : 0,
        };

        private static SupplyDeskReport Desk(CargoShuttleSubSystem shuttle, Department department, bool isConsole)
        {
            SupplyDeskReport desk = new()
            {
                IsConsole = isConsole,
                Department = department,
                Balance = Ledger.BalanceOf(department),
                Cart = CargoOrderLines.Of(Ledger.Orders, CargoOrderState.Approved),
                Requests = CargoOrderLines.Of(Ledger.Orders, CargoOrderState.Pending),
            };
            if (shuttle != null)
            {
                desk.Aboard = CargoOrderLines.Of(shuttle.ServerBrings, null);
            }

            if (!isConsole)
            {
                desk.Cart.ForEach(line => line.TakesMore = false);
                return desk;
            }

            if (shuttle != null && shuttle.ServerLoan.Offer is { } offer)
            {
                desk.LoanFrom = offer.Sender;
                desk.IsLent = shuttle.ServerLoan.IsLent;
                desk.LoanWords = desk.IsLent ? offer.Cargo : offer.Words;
            }

            for (int i = Ledger.Entries.Count - 1; i >= 0 && desk.Entries.Count < SupplyDeskReport.MaxEntries; i--)
            {
                CargoLedgerEntry entry = Ledger.Entries[i];
                desk.Entries.Add((entry.RoundSeconds, entry.Text, entry.Delta));
            }

            return desk;
        }

        private void Work(CargoConsole console, in ComputerInput input)
        {
            switch (input.Action)
            {
                case SetAmount when int.TryParse(input.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int amount):
                    console.ServerSetAmount(input.Value, amount, Device.Card);
                    break;
                case ClearCart:
                    console.ServerClearCart(Device.Card);
                    break;
                case SendShuttle:
                    console.ServerSendShuttle();
                    break;
                case LendShuttle:
                    console.ServerLendShuttle();
                    break;
                case Approve or Deny:
                    console.ServerDecide(input.Value, input.Action == Approve, Device.Card);
                    break;
                case DenyAll:
                    console.ServerDenyAll(Device.Card);
                    break;
            }
        }

        /// <summary>What whoever holds a budget does with the cart and the requests from here. What they approve, their own department pays.</summary>
        private void Decide(in ComputerInput input)
        {
            CargoRefusal refusal = CargoRefusal.NoSuchOrder;
            _removed.Clear();
            switch (input.Action)
            {
                case SetAmount when int.TryParse(input.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int amount)
                    && amount < Ledger.AllLike(input.Value).Count:
                    refusal = Ledger.TryRemove(input.Value, Ledger.AllLike(input.Value).Count - amount, OwnerName, RoundSeconds, _removed);
                    break;
                case ClearCart:
                    refusal = Ledger.TryClearCart(OwnerName, RoundSeconds, _removed);
                    break;
                case Approve or Deny:
                    Department payer = Customer.Department;
                    foreach (CargoOrder order in Ledger.AllLike(input.Value))
                    {
                        refusal = input.Action == Approve
                            ? Ledger.TryApprove(order.Id, OwnerName, RoundSeconds, payer)
                            : Ledger.TryDeny(order.Id, OwnerName, RoundSeconds);
                    }

                    break;
                case DenyAll:
                    refusal = Ledger.TryDenyAll(OwnerName, RoundSeconds) ? CargoRefusal.None : CargoRefusal.NoSuchOrder;
                    break;
                default:
                    return;
            }

            Answer(refusal, string.Empty);
        }

        /// <summary>Away from the console only heads of staff and cargo technicians fill the cart, and only with what their card may order; the rest ask.</summary>
        private void Ask(SupplyPack pack, byte action, string reason)
        {
            CargoCustomer customer = Customer;
            Department payer = action == RequestForDepartment ? customer.Department : Department.None;
            CargoOrder order = null;
            CargoRefusal refusal;
            if (pack != null && !customer.MayOrder(pack))
            {
                refusal = CargoRefusal.NoPackAccess;
            }
            else if (action == Buy)
            {
                refusal = Ledger.TryBuy(pack, customer.Record, customer.Access, RoundSeconds, out order);
            }
            else if (customer.HoldsBudget)
            {
                refusal = Ledger.TryOrder(pack, OwnerName, Owner, RoundSeconds, out order, chargedTo: payer);
            }
            else
            {
                refusal = Ledger.TryRequest(pack, OwnerName, Owner, RoundSeconds, out order, reason, payer, customer.Access);
            }

            if (refusal != CargoRefusal.None)
            {
                Answer(refusal, string.Empty);
                return;
            }

            Answer(refusal, order.IsPrivate ? $"{order.PackName} bought. You pay {order.Price} cr when it ships"
                : order.State == CargoOrderState.Approved ? $"{order.PackName} added to the shipment"
                : $"{order.PackName} requested from Cargo");

            // Cargo hears that something was ordered, unless it only just did.
            if (!customer.HoldsBudget && Ledger.Announce(1, RoundSeconds) is { } text && SubSystems.TryGet(out CommsSubSystem comms))
            {
                comms.SendDeviceRadio(RadioChannel, "Supply requests", text);
            }
        }

        private void Answer(CargoRefusal refusal, string done)
        {
            _isRefusal = refusal != CargoRefusal.None;
            _answer = _isRefusal ? CargoRefusals.Explain(refusal) : done;
            _answers++;
        }
    }
}
