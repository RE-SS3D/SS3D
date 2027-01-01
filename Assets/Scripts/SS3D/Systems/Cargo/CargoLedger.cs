using System;
using System.Collections.Generic;
using SS3D.Systems.Economy;
using SS3D.Systems.IdAccess;

namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// The cargo orders and the ledger of the Cargo budget (cargo.md §2–§4). The money is the bank's Cargo budget
    /// (economy.md §6). Every credit that moves is a ledger line with a reason: an order shipped, the grant, the
    /// payroll. Orders placed, approved, denied and cancelled are lines too, though they move nothing. Plain C# so the
    /// rules are EditMode-testable; one <see cref="Shared"/> instance per server, reset when the round changes (the
    /// same round-keyed shape as the uplink's squad stock).
    /// </summary>
    public sealed partial class CargoLedger
    {
        public static readonly CargoLedger Shared = new();

        private readonly List<CargoOrder> _orders = new();
        private readonly CargoBooks _books = new();
        private SupplyCatalog _rules;
        private StationBank _bank;
        private int _roundId = int.MinValue;
        private int _nextOrderId = 1;

        public CargoLedger() => Sheets = new CargoSheetOrders(this);

        /// <summary>What was ordered from the materials market.</summary>
        public CargoSheetOrders Sheets { get; }

        /// <summary>What Cargo sells this round and on what terms; null until a console has opened the books.</summary>
        public SupplyCatalog Rules => _rules;

        public int Balance => _books.Balance;

        public IReadOnlyList<CargoOrder> Orders => _orders;

        public IReadOnlyList<CargoLedgerEntry> Entries => _books.Entries;

        /// <summary>
        /// Binds the ledger to this round, these rules and the budget it spends. A new round id or another budget (or
        /// a first call) starts the books over; within a round, the first catalog seen keeps the rules. The
        /// <paramref name="bank"/> holds the other departments' budgets and the crew's accounts.
        /// </summary>
        public void Sync(int roundId, SupplyCatalog rules, DepartmentBudget budget, StationBank bank = null)
        {
            _bank = bank;
            if (roundId == _roundId && _rules != null && _books.AreOf(budget))
            {
                return;
            }

            _roundId = roundId;
            _rules = rules;
            _books.Open(budget);
            _orders.Clear();
            _nextOrderId = 1;
            _departmentReadyAt.Clear();
            _nextAnnouncement = 0;
        }

        /// <summary>
        /// Puts <paramref name="amount"/> of <paramref name="pack"/> in the cart, at the console or for whoever holds a budget, which the
        /// caller has checked; anyone else asks for it (<see cref="TryRequest"/>). Nothing is paid before it ships.
        /// <paramref name="orderedByRecord"/> is their card, zero for none, and <paramref name="chargedTo"/> pays when that isn't Cargo.
        /// </summary>
        public CargoRefusal TryOrder(SupplyPack pack, string orderedBy, uint orderedByRecord, int roundSeconds, out CargoOrder order,
            int amount = 1, CargoCoupons coupons = null, Department chargedTo = Department.None)
        {
            CargoRefusal refusal = Place(pack, amount, coupons, placed =>
            {
                placed.OrderedBy = Who(orderedBy);
                placed.OrderedByRecord = orderedByRecord;
                placed.ChargedTo = PayerOf(chargedTo);
                placed.State = CargoOrderState.Approved;
            }, roundSeconds, out order);
            if (refusal == CargoRefusal.None)
            {
                Post(roundSeconds, CargoLedgerKind.Order, $"{Numbered(order)}, in the cart, by {order.OrderedBy}{ChargedText(order)}", 0);
            }

            return refusal;
        }

        /// <summary>
        /// Asks for <paramref name="pack"/>, at the console or from a PDA: it waits for an approver.
        /// <paramref name="orderedByRecord"/> is the card that asks, zero for none. To have a department pay
        /// (<paramref name="chargedTo"/>), a restricted pack needs its <paramref name="access"/> on that card.
        /// </summary>
        public CargoRefusal TryRequest(SupplyPack pack, string orderedBy, uint orderedByRecord, int roundSeconds, out CargoOrder order,
            string reason = null, Department chargedTo = Department.None, AccessMask access = default, int amount = 1, CargoCoupons coupons = null)
        {
            order = null;
            if (pack != null && PayerOf(chargedTo) != Department.None && !access.HasAll(new AccessMask(pack.BuyAccess)))
            {
                return CargoRefusal.NoPackAccess;
            }

            CargoRefusal refusal = Place(pack, amount, coupons, placed =>
            {
                placed.OrderedBy = Who(orderedBy);
                placed.OrderedByRecord = orderedByRecord;
                placed.Reason = CleanWords(reason);
                placed.ChargedTo = PayerOf(chargedTo);
            }, roundSeconds, out order);
            if (refusal == CargoRefusal.None)
            {
                Post(roundSeconds, CargoLedgerKind.Order, $"{Numbered(order)}, by {order.OrderedBy}{ChargedText(order)} (awaiting approval)", 0);
            }

            return refusal;
        }

        /// <summary>
        /// Puts pending order <paramref name="orderId"/> in the cart for <paramref name="approver"/>, whom the caller has checked. A
        /// budget holder who approves it away from the console pays for it from their own department's budget
        /// (<paramref name="payer"/>), as in /tg/; otherwise whoever was asked to pays.
        /// </summary>
        public CargoRefusal TryApprove(int orderId, string approver, int roundSeconds, Department? payer = null)
        {
            CargoOrder order = Find(orderId);
            if (order == null)
            {
                return CargoRefusal.NoSuchOrder;
            }

            if (order.State != CargoOrderState.Pending)
            {
                return CargoRefusal.NotPending;
            }

            order.State = CargoOrderState.Approved;
            order.ChargedTo = payer is { } department ? PayerOf(department) : order.ChargedTo;
            order.DecidedBy = Who(approver);
            Post(roundSeconds, CargoLedgerKind.Approved, $"Order #{order.Id}: {order.PackName}, approved by {order.DecidedBy}{ChargedText(order)}", 0);
            return CargoRefusal.None;
        }

        /// <summary>Denies pending order <paramref name="orderId"/>. It costs nothing (§2).</summary>
        public CargoRefusal TryDeny(int orderId, string approver, int roundSeconds)
        {
            CargoOrder order = Find(orderId);
            if (order == null)
            {
                return CargoRefusal.NoSuchOrder;
            }

            if (order.State != CargoOrderState.Pending)
            {
                return CargoRefusal.NotPending;
            }

            order.State = CargoOrderState.Denied;
            order.DecidedBy = Who(approver);
            Post(roundSeconds, CargoLedgerKind.Denied, $"Order #{order.Id}: {order.PackName}, denied by {order.DecidedBy}", 0);
            return CargoRefusal.None;
        }

        /// <summary>Denies every pending order. False when there is none.</summary>
        public bool TryDenyAll(string approver, int roundSeconds)
        {
            List<CargoOrder> pending = _orders.FindAll(order => order.State == CargoOrderState.Pending);
            foreach (CargoOrder order in pending)
            {
                order.State = CargoOrderState.Denied;
                order.DecidedBy = Who(approver);
            }

            if (pending.Count > 0)
            {
                Post(roundSeconds, CargoLedgerKind.Denied, $"All {pending.Count} pending orders denied by {Who(approver)}", 0);
            }

            return pending.Count > 0;
        }

        /// <summary>Brings the ledger up to date with what the bank moved. Safe to call every frame.</summary>
        public void Tick()
        {
            if (_rules != null)
            {
                _books.Pull();
            }
        }

        /// <summary>The shuttle docked with the order aboard.</summary>
        public void MarkDelivered(CargoOrder order, int roundSeconds)
        {
            if (order == null || order.State != CargoOrderState.Shipped)
            {
                return;
            }

            order.State = CargoOrderState.Delivered;
            Post(roundSeconds, CargoLedgerKind.Delivered, $"Order #{order.Id}: {order.PackName}, delivered by the cargo shuttle", 0);
        }

        /// <summary>
        /// The order's packing slip came back to CentCom, graded (<see cref="PackingSlipAudit"/>): a good stamp
        /// job earns its reward or refund, a bad one costs its penalty. The order is Received when it was approved,
        /// Disputed when it was denied. The line names no one: a stamp can be stolen, and the paperwork can't tell.
        /// Only a delivered order, and only once.
        /// </summary>
        public bool PostPaperwork(int orderId, PaperworkVerdict verdict, bool approvedStamp, int roundSeconds)
        {
            CargoOrder order = Find(orderId);
            if (order == null || order.State != CargoOrderState.Delivered || verdict.Outcome == PaperworkOutcome.NotStamped)
            {
                return false;
            }

            order.State = approvedStamp ? CargoOrderState.Received : CargoOrderState.Disputed;
            // As in /tg/, a penalty the budget can't pay in full takes nothing.
            int delta = verdict.Delta + Balance < 0 ? 0 : verdict.Delta;
            Post(roundSeconds, approvedStamp ? CargoLedgerKind.Received : CargoLedgerKind.Disputed,
                $"Order #{order.Id}: {order.PackName}, paperwork returned. {verdict.Summary}", delta);
            return true;
        }

        /// <summary>
        /// Goods the cargo shuttle brought to CentCom (cargo.md §7), one line for each kind: "Sold: steel sheets (30) for 150." The crew's
        /// cuts are paid by Central, so only what is left comes to the budget.
        /// </summary>
        public void PostExport(int roundSeconds, ExportLine line)
        {
            string cut = line.Cuts > 0 ? $", {line.Cuts} of it to the crew on its barcode" : string.Empty;
            Post(roundSeconds, CargoLedgerKind.Export, $"Sold: {line.Row.Name} ({line.Amount}) for {line.Credits}{cut}", line.Credits - line.Cuts);
        }

        public CargoOrder Find(int orderId)
        {
            foreach (CargoOrder order in _orders)
            {
                if (order.Id == orderId)
                {
                    return order;
                }
            }

            return null;
        }

        /// <summary>
        /// Adds <paramref name="amount"/> orders of <paramref name="pack"/>, each with its own number, set up by
        /// <paramref name="setUp"/> and with a coupon each while there are any. The limit on a pack counts the cart and the requests.
        /// </summary>
        private CargoRefusal Place(SupplyPack pack, int amount, CargoCoupons coupons, Action<CargoOrder> setUp, int roundSeconds, out CargoOrder first)
        {
            first = null;
            if (pack == null || _rules == null)
            {
                return CargoRefusal.NoSuchPack;
            }

            int waiting = 0;
            foreach (CargoOrder placed in _orders)
            {
                waiting += placed.PackId == pack.Id && placed.State is (CargoOrderState.Pending or CargoOrderState.Approved) ? 1 : 0;
            }

            if (waiting >= MaxOfAPack)
            {
                return CargoRefusal.TooMany;
            }

            amount = Math.Clamp(amount, 1, MaxOfAPack - waiting);
            for (int i = 0; i < amount; i++)
            {
                CargoOrder order = new()
                {
                    Id = _nextOrderId,
                    PackId = pack.Id,
                    PackName = pack.Name,
                    Cost = pack.Cost,
                    IsGoody = pack.IsGoody,
                    OrderedBy = UnknownName,
                    OrderedAtSeconds = roundSeconds,
                    State = CargoOrderState.Pending,
                    Batch = amount,
                };
                setUp(order);
                if (pack.IsGoody && !order.IsPrivate)
                {
                    return CargoRefusal.GoodyNeedsAccount;
                }

                _nextOrderId++;
                order.CouponPercent = coupons?.Take(pack.Id) ?? 0;
                order.Price = PriceOf(pack.Cost, pack.IsGoody, order.IsPrivate, order.CouponPercent);
                first ??= order;
                _orders.Add(order);
            }

            return CargoRefusal.None;
        }

        /// <summary>"Order #3: Medical supplies" or "Orders #3–#5: Medical supplies ×3".</summary>
        internal static string Numbered(CargoOrder first) => first.Batch > 1
            ? $"Orders #{first.Id}–#{first.Id + first.Batch - 1}: {first.PackName} ×{first.Batch}"
            : $"Order #{first.Id}: {first.PackName}";

        internal StationBank Bank => _bank;

        /// <summary>Gives <paramref name="order"/> the next number and books it.</summary>
        internal void Add(CargoOrder order)
        {
            order.Id = _nextOrderId++;
            _orders.Add(order);
        }

        internal void Post(int roundSeconds, CargoLedgerKind kind, string text, int delta) => _books.Post(roundSeconds, kind, text, delta);

        /// <summary>What the ledger writes for someone it has no name for.</summary>
        public const string UnknownName = "Unknown";

        /// <summary>Whether <paramref name="name"/> names someone, rather than being empty or <see cref="UnknownName"/>.</summary>
        public static bool IsNamed(string name) => !string.IsNullOrWhiteSpace(name) && name.Trim() != UnknownName;

        /// <summary><paramref name="name"/> as the ledger writes it.</summary>
        public static string NameOf(string name) => Who(name);

        internal static string Who(string name) => string.IsNullOrWhiteSpace(name) ? UnknownName : name.Trim();
    }
}
