using System;
using System.Collections.Generic;
using SS3D.Systems.Economy;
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

        /// <summary>What it brings from the materials market (<see cref="CargoLedger.TryOrderSheets"/>); empty for a pack from the catalog.</summary>
        public List<SheetOrder> Sheets = new();

        public bool IsSheets => PackId == CargoLedger.MaterialsPackId;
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
        private readonly List<CargoLedgerEntry> _entries = new();
        private SupplyCatalog _rules;
        private DepartmentBudget _budget;
        private StationBank _bank;
        private int _roundId = int.MinValue;
        private int _nextOrderId = 1;

        /// <summary>The last of the budget's own lines copied into the ledger.</summary>
        private int _lastBudgetLine;

        /// <summary>What Cargo sells this round and on what terms; null until a console has opened the books.</summary>
        public SupplyCatalog Rules => _rules;

        public int Balance => _budget?.Balance ?? 0;

        public IReadOnlyList<CargoOrder> Orders => _orders;

        public IReadOnlyList<CargoLedgerEntry> Entries => _entries;

        /// <summary>
        /// Binds the ledger to this round, these rules and the budget it spends. A new round id or another budget (or
        /// a first call) starts the books over; within a round, the first catalog seen keeps the rules. The
        /// <paramref name="bank"/> holds the other departments' budgets and the crew's accounts.
        /// </summary>
        public void Sync(int roundId, SupplyCatalog rules, DepartmentBudget budget, StationBank bank = null)
        {
            _bank = bank;
            if (roundId == _roundId && _rules != null && ReferenceEquals(budget, _budget))
            {
                return;
            }

            _roundId = roundId;
            _rules = rules;
            _budget = budget;
            _orders.Clear();
            _entries.Clear();
            _nextOrderId = 1;
            _lastBudgetLine = 0;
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
                PullBudgetLines();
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
            CargoRefusal.TooMany => $"No more than {MaxOfAPack} of any pack may be ordered at once.",
            CargoRefusal.EmptyCart => "There is nothing in the cart.",
            CargoRefusal.NoShuttle => "CentCom has no supply shuttle to send.",
            CargoRefusal.NoDock => "There is no free airlock near this console for the supply shuttle to dock at.",
            CargoRefusal.ShuttleOnItsWay => "The supply shuttle is on its way.",
            CargoRefusal.NoLoan => "CentCom isn't asking for the supply shuttle.",
            CargoRefusal.DepartmentsOwn => "Only the department that ordered this item may cancel it.",
            CargoRefusal.MarketsOwn => "That order can only be cleared at the materials market.",
            CargoRefusal.MarketClosed => "The market isn't trading that.",
            CargoRefusal.NotInStock => "Not enough sheets on the market.",
            CargoRefusal.TooManySheets => $"No more than {MaxSheets} sheets of any material may be ordered at once.",
            CargoRefusal.NoFunds => "Insufficient funds.",
            _ => "Refused.",
        };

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
        private static string Numbered(CargoOrder first) => first.Batch > 1
            ? $"Orders #{first.Id}–#{first.Id + first.Batch - 1}: {first.PackName} ×{first.Batch}"
            : $"Order #{first.Id}: {first.PackName}";

        private void Post(int roundSeconds, CargoLedgerKind kind, string text, int delta)
        {
            // What the bank moved first, so the lines stay in the order the money moved.
            PullBudgetLines();
            int moved = _budget?.Adjust(delta) ?? 0;
            Add(roundSeconds, kind, text, moved, Balance);
        }

        private void PullBudgetLines()
        {
            if (_budget == null)
            {
                return;
            }

            foreach (BudgetLine line in _budget.Lines)
            {
                if (line.Number <= _lastBudgetLine)
                {
                    continue;
                }

                _lastBudgetLine = line.Number;
                CargoLedgerKind kind = line.Kind switch
                {
                    BudgetLineKind.Grant => CargoLedgerKind.Grant,
                    BudgetLineKind.Payroll => CargoLedgerKind.Payroll,
                    _ => CargoLedgerKind.Sale,
                };
                Add(line.RoundSeconds, kind, line.Text, line.Delta, line.BalanceAfter);
            }
        }

        private void Add(int roundSeconds, CargoLedgerKind kind, string text, int delta, int balanceAfter)
        {
            _entries.Add(new CargoLedgerEntry
            {
                Number = _entries.Count + 1,
                RoundSeconds = roundSeconds,
                Kind = kind,
                Text = text,
                Delta = delta,
                BalanceAfter = balanceAfter,
            });
        }

        /// <summary>What the ledger writes for someone it has no name for.</summary>
        public const string UnknownName = "Unknown";

        /// <summary>Whether <paramref name="name"/> names someone, rather than being empty or <see cref="UnknownName"/>.</summary>
        public static bool IsNamed(string name) => !string.IsNullOrWhiteSpace(name) && name.Trim() != UnknownName;

        /// <summary><paramref name="name"/> as the ledger writes it.</summary>
        public static string NameOf(string name) => Who(name);

        private static string Who(string name) => string.IsNullOrWhiteSpace(name) ? UnknownName : name.Trim();
    }
}
