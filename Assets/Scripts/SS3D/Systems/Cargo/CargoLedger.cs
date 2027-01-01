using System.Collections.Generic;
using SS3D.Systems.Economy;
using SS3D.Systems.IdAccess;

namespace SS3D.Systems.Cargo
{
    public enum CargoOrderState : byte
    {
        /// <summary>Asked for by someone outside Cargo: waiting for Cargo to decide at the console. Nothing deducted yet.</summary>
        Pending = 0,

        /// <summary>Paid for; the crate is on its way to the cargo pad.</summary>
        Approved = 1,

        /// <summary>Turned down at the console. Cost nothing.</summary>
        Denied = 2,

        /// <summary>The crate is on the pad.</summary>
        Delivered = 3,

        /// <summary>Its packing slip came back to the console approved (APPROVED or RECEIVED).</summary>
        Received = 4,

        /// <summary>Its packing slip came back to the console DENIED: something was wrong with the shipment.</summary>
        Disputed = 5,

        /// <summary>A department's order that a head of staff took back before its crate came. Cost nothing.</summary>
        Cancelled = 6,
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

        /// <summary>Goods sent off an export pad.</summary>
        Export = 9,

        Cancelled = 10,

        /// <summary>Central paid for a department's crate, opened where it was going.</summary>
        DepartmentDelivery = 11,

        /// <summary>Someone bought a pack with their own money; the line is what Cargo keeps of it.</summary>
        PrivatePurchase = 12,
    }

    public enum CargoRefusal : byte
    {
        None = 0,
        NoSuchPack,
        CannotAfford,
        NoSuchOrder,
        NotPending,
        NoAuthority,
        NoExportPad,
        NothingToSell,
        UnsafeCargo,
        NoExportAuthority,
        NotForDepartment,
        DepartmentWaits,
        AlreadyShipped,
        NoCard,
        NoAccount,
        NoPackAccess,
        AccountCannotAfford,
        DepartmentCannotAfford,
    }

    public sealed class CargoOrder
    {
        public int Id;
        public string PackId;
        public string PackName;

        /// <summary>The pack's price in the catalog, which the paperwork is graded on whoever pays.</summary>
        public int Cost;

        /// <summary>What is paid for it: <see cref="Cost"/>, or more for a private purchase.</summary>
        public int Price;

        public string OrderedBy;

        /// <summary>The orderer's crew record (<c>CrewRecordId.Value</c>), set by the console; zero when they carried no ID.</summary>
        public uint OrderedByRecord;

        public int OrderedAtSeconds;
        public CargoOrderState State;

        /// <summary>The department that gets it free (<see cref="CargoLedger.TryOrderForDepartment"/>); None when Cargo pays.</summary>
        public Department Department;

        /// <summary>The department whose budget pays for it once Cargo approves; None when it isn't one that asked to.</summary>
        public Department ChargedTo;

        /// <summary>Bought with the orderer's own money (<see cref="CargoLedger.TryBuy"/>).</summary>
        public bool IsPrivate;

        /// <summary>Why it was asked for, in the asker's words; empty without one.</summary>
        public string Reason = string.Empty;

        /// <summary>Who Cargo ordered it for, when that is somebody else; empty otherwise.</summary>
        public string Recipient = string.Empty;

        /// <summary>The crew record of <see cref="Recipient"/>; zero when no account on the station has that name.</summary>
        public uint RecipientRecord;

        public string DecidedBy;

        /// <summary>The crew record of whoever approved it, the orderer's own when Cargo ordered it at the console; zero without an ID.</summary>
        public uint ApprovedByRecord;

        /// <summary>
        /// Whether the orderer's own ID opens a crate locked to a department: only when someone else approved it, or
        /// Cargo could order guns and let itself in (/tg/ locks budget orders to the pack's access alone).
        /// </summary>
        public bool OrdererMayUnlock => OrderedByRecord != ApprovedByRecord;

        /// <summary>Round time the crate is due on the pad; meaningful once approved.</summary>
        public int DueAtSeconds;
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
    /// (economy.md §6). Every credit that moves is a ledger line with a reason: an order paid, an approval, the
    /// grant, the payroll. A denial and a pending order are lines too, though they move nothing. Plain C# so the
    /// rules are EditMode-testable; one <see cref="Shared"/> instance per server, reset when the round changes (the
    /// same round-keyed shape as the uplink's squad stock).
    /// </summary>
    public sealed partial class CargoLedger
    {
        public static readonly CargoLedger Shared = new();

        private readonly List<CargoOrder> _orders = new();
        private readonly List<CargoLedgerEntry> _entries = new();
        private readonly List<CargoOrder> _dueScratch = new();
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
        }

        /// <summary>
        /// Places an order for <paramref name="pack"/> at the console. Someone who may spend the budget
        /// (<paramref name="hasAuthority"/>, checked by the caller) pays for it at once; anyone else's waits for
        /// Cargo's approval and nothing is deducted (§2, §3). <paramref name="orderedByRecord"/> is their card, zero for none.
        /// Cargo may order it for a <paramref name="recipient"/>: a name, an account number or anything else to put on the crate.
        /// </summary>
        public CargoRefusal TryOrder(SupplyPack pack, string orderedBy, uint orderedByRecord, bool hasAuthority,
            int roundSeconds, out CargoOrder order, string recipient = null)
        {
            order = null;
            if (pack == null || _rules == null)
            {
                return CargoRefusal.NoSuchPack;
            }

            if (!hasAuthority)
            {
                return TryRequest(pack, orderedBy, orderedByRecord, roundSeconds, out order);
            }

            if (pack.Cost > Balance)
            {
                return CargoRefusal.CannotAfford;
            }

            order = Add(pack, orderedBy, roundSeconds);
            order.OrderedByRecord = orderedByRecord;
            SetRecipient(order, recipient);
            Approve(order, null, orderedByRecord, roundSeconds);
            return CargoRefusal.None;
        }

        /// <summary>
        /// Asks for <paramref name="pack"/>, at the console or from a PDA: whatever it costs, it waits for an approver and
        /// nothing is deducted. <paramref name="orderedByRecord"/> is the card that asks, zero for none. To have a department
        /// pay (<paramref name="chargedTo"/>), a locked pack needs its <paramref name="access"/> on that card.
        /// </summary>
        public CargoRefusal TryRequest(SupplyPack pack, string orderedBy, uint orderedByRecord, int roundSeconds, out CargoOrder order,
            string reason = null, Department chargedTo = Department.None, AccessMask access = default)
        {
            order = null;
            if (pack == null || _rules == null)
            {
                return CargoRefusal.NoSuchPack;
            }

            bool charged = chargedTo != Department.None && chargedTo != Department.Cargo;
            if (charged && !access.HasAll(new AccessMask(pack.LockAccess)))
            {
                return CargoRefusal.NoPackAccess;
            }

            order = Add(pack, orderedBy, roundSeconds);
            order.OrderedByRecord = orderedByRecord;
            order.Reason = CleanWords(reason);
            order.ChargedTo = charged ? chargedTo : Department.None;
            Post(roundSeconds, CargoLedgerKind.Order,
                $"Order #{order.Id}: {order.PackName}, by {order.OrderedBy}{ChargedText(order)} (awaiting approval)", 0);
            return CargoRefusal.None;
        }

        /// <summary>
        /// Approves pending order <paramref name="orderId"/> for <paramref name="approver"/>, who the caller has
        /// already checked holds the approval access (<paramref name="hasAuthority"/>). Deducts the cost now.
        /// </summary>
        public CargoRefusal TryApprove(int orderId, string approver, uint approverRecord, bool hasAuthority, int roundSeconds)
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

            if (!hasAuthority)
            {
                return CargoRefusal.NoAuthority;
            }

            if (order.Price > (PayerOf(order)?.Balance ?? 0))
            {
                return order.ChargedTo == Department.None ? CargoRefusal.CannotAfford : CargoRefusal.DepartmentCannotAfford;
            }

            Approve(order, Who(approver), approverRecord, roundSeconds);
            return CargoRefusal.None;
        }

        /// <summary>Denies pending order <paramref name="orderId"/>. It costs nothing (§2).</summary>
        public CargoRefusal TryDeny(int orderId, string approver, bool hasAuthority, int roundSeconds)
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

            if (!hasAuthority)
            {
                return CargoRefusal.NoAuthority;
            }

            order.State = CargoOrderState.Denied;
            order.DecidedBy = Who(approver);
            Post(roundSeconds, CargoLedgerKind.Denied, $"Order #{order.Id}: {order.PackName}, denied by {order.DecidedBy}", 0);
            return CargoRefusal.None;
        }

        /// <summary>
        /// Brings the ledger up to date with what the bank moved, and returns the approved orders now due on the pad.
        /// The caller spawns each crate and then calls <see cref="MarkDelivered"/>. Safe to call every frame.
        /// </summary>
        public IReadOnlyList<CargoOrder> Tick(int roundSeconds)
        {
            _dueScratch.Clear();
            if (_rules == null)
            {
                return _dueScratch;
            }

            PullBudgetLines();

            foreach (CargoOrder order in _orders)
            {
                if (order.State == CargoOrderState.Approved && order.DueAtSeconds <= roundSeconds)
                {
                    _dueScratch.Add(order);
                }
            }

            return _dueScratch;
        }

        /// <summary>The order's crate is on the pad.</summary>
        public void MarkDelivered(CargoOrder order, int roundSeconds)
        {
            if (order == null || order.State != CargoOrderState.Approved)
            {
                return;
            }

            order.State = CargoOrderState.Delivered;
            Post(roundSeconds, CargoLedgerKind.Delivered, $"Order #{order.Id}: {order.PackName}, delivered to the cargo pad", 0);
        }

        /// <summary>
        /// The order's packing slip came back to the console, graded (<see cref="PackingSlipAudit"/>): a good stamp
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
            // A penalty takes what's left, never more: the budget doesn't go below zero (orders and approvals
            // already refuse what it can't cover).
            int delta = System.Math.Max(verdict.Delta, -Balance);
            Post(roundSeconds, approvedStamp ? CargoLedgerKind.Received : CargoLedgerKind.Disputed,
                $"Order #{order.Id}: {order.PackName}, paperwork returned. {verdict.Summary}", delta);
            return true;
        }

        /// <summary>
        /// Goods sold off the export pads (cargo.md §7), one line for each kind: "Sold: steel sheets (30) for 150." The crew's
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
            CargoRefusal.CannotAfford => "Insufficient funds in the Cargo budget.",
            CargoRefusal.NoSuchOrder => "That order no longer exists.",
            CargoRefusal.NotPending => "That order has already been decided.",
            CargoRefusal.NoAuthority => "Approval needs a Cargo ID.",
            CargoRefusal.NoExportPad => "There's no export pad to send from.",
            CargoRefusal.NothingToSell => "Nothing on the export pads is worth sending.",
            CargoRefusal.UnsafeCargo => "For safety and ethical reasons, the export pads cannot send live organisms, "
                + "human remains, classified nuclear weaponry, or undelivered departmental order crates.",
            CargoRefusal.NoExportAuthority => "Sending exports needs a Cargo ID.",
            CargoRefusal.NotForDepartment => "Your department can't order that.",
            CargoRefusal.DepartmentWaits => "Your department has to wait before its next order.",
            CargoRefusal.AlreadyShipped => "The crate already shipped.",
            CargoRefusal.NoCard => "No ID card detected.",
            CargoRefusal.NoAccount => "Invalid bank account.",
            CargoRefusal.NoPackAccess => "Your ID card lacks the requisite access for this purchase.",
            CargoRefusal.AccountCannotAfford => "Your account doesn't hold enough for that.",
            CargoRefusal.DepartmentCannotAfford => "Insufficient funds in that department's budget.",
            _ => "Refused.",
        };

        private CargoOrder Add(SupplyPack pack, string orderedBy, int roundSeconds)
        {
            CargoOrder order = new()
            {
                Id = _nextOrderId++,
                PackId = pack.Id,
                PackName = pack.Name,
                Cost = pack.Cost,
                Price = pack.Cost,
                OrderedBy = Who(orderedBy),
                OrderedAtSeconds = roundSeconds,
                State = CargoOrderState.Pending,
            };
            _orders.Add(order);
            return order;
        }

        private void Approve(CargoOrder order, string approver, uint approverRecord, int roundSeconds)
        {
            order.State = CargoOrderState.Approved;
            order.ApprovedByRecord = approverRecord;
            order.DecidedBy = approver;
            order.DueAtSeconds = roundSeconds + (_rules != null ? _rules.DeliverySeconds : 0);
            string text = approver == null
                ? $"Order #{order.Id}: {order.PackName}, by {order.OrderedBy}{(order.Recipient.Length > 0 ? " for " + order.Recipient : string.Empty)}"
                : $"Order #{order.Id}: {order.PackName}, approved by {approver}{ChargedText(order)}";
            if (order.ChargedTo != Department.None)
            {
                PayerOf(order).Post(roundSeconds, BudgetLineKind.Purchase, $"Cargo order #{order.Id}: {order.PackName}", -order.Price);
            }

            Post(roundSeconds, approver == null ? CargoLedgerKind.Order : CargoLedgerKind.Approved, text,
                order.ChargedTo == Department.None ? -order.Price : 0);
        }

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

        private static string Who(string name) => string.IsNullOrWhiteSpace(name) ? UnknownName : name.Trim();
    }
}
