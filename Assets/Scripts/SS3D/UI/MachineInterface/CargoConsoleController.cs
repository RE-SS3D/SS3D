using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.AssetDatabases;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Cargo;
using SS3D.Systems.Economy;
using SS3D.Systems.Comms;
using SS3D.Systems.Electricity;
using SS3D.Systems.Entities;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Paper;
using SS3D.Systems.Rounds;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// The supply ordering console in the cargo bay (cargo.md §2–§4, first pass). Lists the catalog, places
    /// orders against the Cargo budget (<see cref="CargoLedger.Shared"/>), approves or denies pending
    /// ones for an ID with the approval access, and shows the ledger. Approved orders arrive after the
    /// catalog's delivery delay as a crate on the nearest <see cref="CargoPad"/>. A pending order is announced
    /// on the Supply radio channel. The server drives deliveries from this console's Update, so the
    /// first pass needs no new subsystem. What stands on the <see cref="ExportPad"/>s is sold from here
    /// (<see cref="ExportSale"/>). A stamped packing slip is handed back by clicking the console with it: it's
    /// graded on the spot (<see cref="PackingSlipAudit"/>), the result goes on the ledger, and the player hears and
    /// reads the verdict.
    /// </summary>
    public sealed class CargoConsoleController : MachineInterfaceBehaviour
    {
        public const string SupplyChannelId = "Supply";

        [SerializeField]
        private string _deviceKind = "Supply Ordering Console";

        /// <summary>Sounds for the paperwork verdict (Sounds database ids): a beep for a good job, the deny buzz for a bad one.</summary>
        private const string GoodPaperworkSound = "9c25cbf72a814b7daecb30325916da0a";
        private const string BadPaperworkSound = "a7f3e91c2b4d4856a1c0e8f92d35b647";

        [SerializeField]
        private string _modelLabel = "NT-SUP · supply requisitions";

        [SerializeField]
        [Tooltip("What the console sells and the budget's rules. Edit the asset, not code.")]
        private SupplyCatalog _catalog;

        [SerializeField]
        [Tooltip("The crate item an order ships in (SupplyCrate).")]
        private ObjectAssetReference _crate;

        [SerializeField]
        [Tooltip("What Central buys off the export pads, and for how much.")]
        private ExportCatalog _exports;

        /// <summary>How often the console looks at the export pads while somebody has it open, seconds.</summary>
        private const float ExportLookSeconds = 1f;

        private readonly List<GameObject> _goods = new();
        private readonly List<Item> _slips = new();
        private ExportReport _quote = new();
        private bool _goodsMaySend = true;
        private float _nextExportLook;
        private int _exportSignature;

        private BasicPowerConsumer _powerConsumer;
        private int _refusalSequence;
        private string _refusalText = string.Empty;
        private int _noticeSequence;
        private string _noticeText = string.Empty;
        private int _lastLedgerCount = -1;
        private int _lastRoundId = int.MinValue;

        public override string InterfaceId => MachineInterfaceIds.CargoConsole;

        public SupplyCatalog Catalog => _catalog;

        public ExportCatalog Exports => _exports;

        public bool IsPowered => PowerGate.IsPowered(_powerConsumer, NullConsumerPolicy.Allow);

        protected override void OnAwake()
        {
            base.OnAwake();
            _powerConsumer = GetComponent<BasicPowerConsumer>();
        }

        /// <summary>Server: the station ledger, bound to the current round.</summary>
        public CargoLedger Ledger
        {
            get
            {
                StationBank bank = SubSystems.TryGet(out EconomySubSystem economy) ? economy.Bank : null;
                CargoLedger.Shared.Sync(CurrentRound(out _), _catalog, bank?.BudgetOf(Department.Cargo), bank);
                return CargoLedger.Shared;
            }
        }

        private void Update()
        {
            if (!IsServerInitialized || _catalog == null)
            {
                return;
            }

            int roundId = CurrentRound(out int seconds);
            CargoLedger ledger = Ledger;
            IReadOnlyList<CargoOrder> due = ledger.Tick(seconds);
            if (due.Count > 0)
            {
                // Copy: delivering marks orders, and Tick reuses its list.
                CargoOrder[] arriving = new CargoOrder[due.Count];
                for (int i = 0; i < arriving.Length; i++)
                {
                    arriving[i] = due[i];
                }

                foreach (CargoOrder order in arriving)
                {
                    if (ServerDeliver(order))
                    {
                        ledger.MarkDelivered(order, seconds);
                    }
                }
            }

            if (Viewers.Count > 0 && Time.time >= _nextExportLook)
            {
                _nextExportLook = Time.time + ExportLookSeconds;
                if (ServerLookAtExports())
                {
                    _lastLedgerCount = -1; // shown below
                }
            }

            if (ledger.Entries.Count != _lastLedgerCount || roundId != _lastRoundId)
            {
                _lastLedgerCount = ledger.Entries.Count;
                _lastRoundId = roundId;
                RefreshAllViewers();
            }
        }

        public override SS3D.Interactions.Interfaces.IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            SS3D.Interactions.Interfaces.IInteraction[] opening = base.CreateTargetInteractions(interactionEvent);
            SS3D.Interactions.Interfaces.IInteraction[] all = new SS3D.Interactions.Interfaces.IInteraction[opening.Length + 1];
            opening.CopyTo(all, 0);
            all[opening.Length] = new ReturnPaperworkInteraction(this);
            return all;
        }

        /// <summary>
        /// Server: a packing slip handed back. Graded on its approval and denial stamps against the mistake it was
        /// printed with, plus a bonus when its recipient signed it; the result is a ledger line, and the slip is
        /// taken. An unstamped slip is handed back with a reminder.
        /// </summary>
        public bool ServerReturnPaperwork(Hand hand, Item slip)
        {
            if (this.RefuseOnClient()) return false;
            NetworkConnection conn = hand != null && hand.HandsController != null ? hand.HandsController.Owner : null;
            if (!IsPowered)
            {
                Verdict(conn, "The console has no power.", false);
                return false;
            }

            if (slip == null || !slip.TryGetComponent(out NetworkedCanvas canvas) || !PackingSlipReceipts.TryGet(canvas, out PackingSlipRecord record))
            {
                Verdict(conn, "That isn't a packing slip for one of our orders.", false);
                return false;
            }

            PaperworkVerdict verdict = PackingSlipReceipts.Grade(canvas, record);
            if (verdict.Outcome == PaperworkOutcome.NotStamped)
            {
                Verdict(conn, verdict.Summary, false);
                return false;
            }

            if (!ServerSettle(slip, canvas, record, verdict))
            {
                Verdict(conn, $"Order #{record.OrderId}'s paperwork is already settled.", false);
                return false;
            }

            Verdict(conn, $"Order #{record.OrderId}: {verdict.Summary} {PackingSlipAudit.Credits(verdict.Delta)}", verdict.Outcome == PaperworkOutcome.Good);
            RefreshAllViewers();
            return true;
        }

        /// <summary>Puts a stamped slip on the books and takes it. False when its order was settled before; then it's only paper.</summary>
        private bool ServerSettle(Item slip, NetworkedCanvas canvas, PackingSlipRecord record, PaperworkVerdict verdict)
        {
            CurrentRound(out int seconds);
            CargoLedger ledger = Ledger;
            ledger.Tick(seconds);
            bool settled = ledger.PostPaperwork(record.OrderId, verdict, !canvas.HasFlag(PackingSlipReceipts.DeniedFlag), seconds);
            PackingSlipReceipts.Forget(canvas);
            if (settled)
            {
                ItemLifecycle.ServerDelete(slip);
            }

            return settled;
        }

        /// <summary>The verdict, on the console's screen and in the player's feed with a beep or a buzz.</summary>
        private void Verdict(NetworkConnection conn, string text, bool good)
        {
            Notice(text);
            if (conn != null && SubSystems.TryGet(out CommsSubSystem comms))
            {
                comms.SendPrivateFeed(conn, _deviceKind, text, good ? GoodPaperworkSound : BadPaperworkSound);
            }
        }

        protected override void SendOpenToViewer(NetworkConnection conn)
        {
            ServerLookAtExports();
            TargetOpenInterface(conn, BuildSnapshot(conn));
        }

        protected override void SendRefreshToViewer(NetworkConnection conn) => TargetRefreshInterface(conn, BuildSnapshot(conn));

        /// <summary>A dark screen makes no terminal sounds.</summary>
        protected override bool IsConsole => IsPowered;

        protected override bool ApplyControl(byte controlId, bool value) => false;

        protected override bool ApplyActionControl(byte controlId, int value)
        {
            switch (controlId)
            {
                case MachineInterfaceControlIds.Cargo.Approve:
                    ServerDecide(value, true, LastControlConnection);
                    return true;
                case MachineInterfaceControlIds.Cargo.Deny:
                    ServerDecide(value, false, LastControlConnection);
                    return true;
                case MachineInterfaceControlIds.Cargo.SendExports:
                    ServerSendExports(LastControlConnection);
                    return true;
                default:
                    return false;
            }
        }

        protected override bool ApplyTextControl(byte controlId, int value, string text)
        {
            if (this.RefuseOnClient()) return false;
            CargoPayer? payer = controlId switch
            {
                MachineInterfaceControlIds.Cargo.Order => CargoPayer.Cargo,
                MachineInterfaceControlIds.Cargo.OrderForDepartment => CargoPayer.Department,
                MachineInterfaceControlIds.Cargo.Buy => CargoPayer.Account,
                _ => null,
            };
            if (payer == null)
            {
                return false;
            }

            ServerOrder(value, LastControlConnection, payer.Value, text);
            return true;
        }

        /// <summary>
        /// Server: orders catalog pack <paramref name="packIndex"/> for whoever is at the console. The <paramref name="words"/>
        /// are whom Cargo orders it for, or why anyone else asks for it.
        /// </summary>
        public CargoRefusal ServerOrder(int packIndex, NetworkConnection buyer, CargoPayer payer = CargoPayer.Cargo, string words = null)
        {
            if (this.RefuseOnClient()) return CargoRefusal.NoAuthority;
            CargoLedger ledger = Ledger;
            CurrentRound(out int seconds);
            ledger.Tick(seconds);

            SupplyPack pack = _catalog != null ? _catalog.At(packIndex) : null;
            CargoRefusal refusal = IsPowered
                ? Place(ledger, pack, buyer, payer, words, seconds, out CargoOrder order)
                : Unpowered(out order);

            if (refusal == CargoRefusal.None && order != null)
            {
                if (order.State == CargoOrderState.Pending)
                {
                    Notice($"Order #{order.Id} requested. {order.PackName} ships once Cargo approves it.");
                    AnnounceOnSupply(CargoLedger.Announcement(order));
                }
                else
                {
                    if (order.IsPrivate)
                    {
                        AnnounceOnSupply(CargoLedger.Announcement(order));
                    }

                    Notice($"Order #{order.Id} approved. {order.PackName} arrives on the cargo pad in {Mathf.Max(0, order.DueAtSeconds - seconds)} s.");
                }

                ConsoleAudio.ServerPlay(ConsoleAudio.SynthYes, transform.position);
            }

            Refuse(refusal);
            RefreshAllViewers();
            return refusal;
        }

        private CargoRefusal Place(CargoLedger ledger, SupplyPack pack, NetworkConnection buyer, CargoPayer payer, string words, int seconds,
            out CargoOrder order)
        {
            uint card = CardRecord(buyer);
            if (payer == CargoPayer.Account)
            {
                return CargoCustomer.Of(new CrewRecordId(card)).Buy(ledger, pack, seconds, out order);
            }

            if (payer == CargoPayer.Cargo && HasApprovalAccess(buyer))
            {
                return ledger.TryOrder(pack, ActorName(buyer), card, true, seconds, out order, words);
            }

            CargoCustomer customer = CargoCustomer.Of(new CrewRecordId(card));
            return ledger.TryRequest(pack, ActorName(buyer), card, seconds, out order, words,
                payer == CargoPayer.Department ? customer.Department : Department.None, customer.Access);
        }

        /// <summary>Server: approves (or denies) pending order <paramref name="orderId"/>, checking the actor's ID.</summary>
        public CargoRefusal ServerDecide(int orderId, bool approve, NetworkConnection approver)
        {
            if (this.RefuseOnClient()) return CargoRefusal.NoAuthority;
            CargoLedger ledger = Ledger;
            CurrentRound(out int seconds);
            ledger.Tick(seconds);

            bool authorised = HasApprovalAccess(approver);
            string name = ActorName(approver);
            CargoRefusal refusal = !IsPowered
                ? CargoRefusal.NoAuthority
                : approve
                    ? ledger.TryApprove(orderId, name, CardRecord(approver), authorised, seconds)
                    : ledger.TryDeny(orderId, name, authorised, seconds);

            if (refusal == CargoRefusal.None)
            {
                CargoOrder order = ledger.Find(orderId);
                Notice(approve
                    ? $"Order #{orderId} approved. {order?.PackName} arrives on the cargo pad in {Mathf.Max(0, (order?.DueAtSeconds ?? seconds) - seconds)} s."
                    : $"Order #{orderId} denied.");
                ConsoleAudio.ServerPlay(approve ? ConsoleAudio.SynthYes : ConsoleAudio.Click, transform.position);
            }

            Refuse(refusal);
            RefreshAllViewers();
            return refusal;
        }

        /// <summary>
        /// Server: sells everything on the export pads (cargo.md §7) for whoever is at the console: a ledger line for each
        /// kind of thing, and stamped packing slips settled as if handed in. Nothing goes while a pad holds something that
        /// may never be sent.
        /// </summary>
        public CargoRefusal ServerSendExports(NetworkConnection seller)
        {
            if (this.RefuseOnClient()) return CargoRefusal.NoExportAuthority;
            ServerLookAtExports();
            CargoLedger ledger = Ledger;
            CurrentRound(out int seconds);
            ledger.Tick(seconds);
            _slips.Clear();
            CargoRefusal refusal = CargoRefusal.None;
            if (!IsPowered || !HasApprovalAccess(seller))
            {
                refusal = CargoRefusal.NoExportAuthority;
            }
            else if (SceneRegistry<ExportPad>.All.Count == 0)
            {
                refusal = CargoRefusal.NoExportPad;
            }
            else if (!_goodsMaySend)
            {
                refusal = CargoRefusal.UnsafeCargo;
            }
            else
            {
                ExportSale.GatherSlips(_goods, _slips);
                int settled = ServerSettleSlips();
                ExportReport sold = ExportSale.Sell(_goods, _exports, ledger, seconds);
                if (sold.Sold.Count == 0 && settled == 0)
                {
                    refusal = CargoRefusal.NothingToSell;
                }
                else
                {
                    string papers = settled == 0 ? string.Empty : settled == 1 ? " One packing slip settled." : $" {settled} packing slips settled.";
                    Notice(sold.Sold.Count == 0 ? papers.Trim() : $"Exports sold for {EarnedBy(sold)} cr.{papers}");
                    ConsoleAudio.ServerPlay(ConsoleAudio.SynthYes, transform.position);
                }

                // What was sold is only gone at the end of the frame: look again on the next one.
                _goods.Clear();
                _quote = new ExportReport();
                _nextExportLook = 0f;
            }

            Refuse(refusal);
            RefreshAllViewers();
            return refusal;
        }

        private int ServerSettleSlips()
        {
            int settled = 0;
            foreach (Item slip in _slips)
            {
                if (slip.TryGetComponent(out NetworkedCanvas canvas) && PackingSlipReceipts.TryGet(canvas, out PackingSlipRecord record))
                {
                    PaperworkVerdict verdict = PackingSlipReceipts.Grade(canvas, record);
                    if (verdict.Outcome != PaperworkOutcome.NotStamped && ServerSettle(slip, canvas, record, verdict))
                    {
                        settled++;
                    }
                }
            }

            return settled;
        }

        /// <summary>Server: what stands on the pads and what it's worth now. True when that isn't what the screen shows.</summary>
        private bool ServerLookAtExports()
        {
            ExportMarket.Shared.Sync(CurrentRound(out int seconds), seconds);
            _goodsMaySend = ExportSale.Gather(_goods);
            _quote = ExportSale.Quote(_goods, _exports);

            System.HashCode signature = default;
            signature.Add(SceneRegistry<ExportPad>.All.Count);
            signature.Add(_goodsMaySend);
            signature.Add(_goods.Count);
            foreach (ExportLine line in _quote.Lines)
            {
                signature.Add(line.Row.Id);
                signature.Add(line.Amount);
                signature.Add(line.Credits);
                signature.Add(line.Cuts);
            }

            int now = signature.ToHashCode();
            bool changed = now != _exportSignature;
            _exportSignature = now;
            return changed;
        }

        /// <summary>What a sale brings the Cargo budget: Central's price less what the barcodes pay the crew.</summary>
        private static int EarnedBy(ExportReport sale)
        {
            int earned = sale.Total;
            foreach (int cut in sale.Cuts.Values)
            {
                earned -= cut;
            }

            return earned;
        }

        /// <summary>Server: stands <paramref name="order"/>'s crate on the nearest free cargo pad (else in front of the console).</summary>
        private bool ServerDeliver(CargoOrder order)
        {
            SupplyPack pack = _catalog != null ? _catalog.At(_catalog.IndexOf(order.PackId)) : null;
            if (pack == null || _crate == null || string.IsNullOrEmpty(_crate.Id))
            {
                Debug.LogWarning($"Cargo order #{order.Id}: no pack or crate to ship it in", this);
                return false;
            }

            SupplyCrate supply = SupplyCrateSpawner.ServerDeliver(_crate, transform.position,
                transform.position + transform.forward, transform.eulerAngles.y);
            if (supply == null)
            {
                return false;
            }

            ConsoleAudio.ServerPlay(ConsoleAudio.Ping, supply.transform.position);

            supply.ServerPack(pack, CrateShipment.Of(order, pack));
            CargoCustomer.TellOfArrival(order);
            return true;
        }

        [TargetRpc(RunLocally = true)]
        private void TargetOpenInterface(NetworkConnection conn, CargoConsoleSnapshot snapshot)
        {
            snapshot.SendText = SetTextControl;
            DispatchClientOpen(conn, snapshot);
        }

        [TargetRpc(RunLocally = true)]
        private void TargetRefreshInterface(NetworkConnection conn, CargoConsoleSnapshot snapshot)
        {
            snapshot.SendText = SetTextControl;
            DispatchClientRefresh(conn, snapshot);
        }

        private CargoConsoleSnapshot BuildSnapshot(NetworkConnection viewer)
        {
            CargoCustomer customer = CargoCustomer.Of(new CrewRecordId(CardRecord(viewer)));
            CargoLedger ledger = Ledger;
            CurrentRound(out int seconds);

            IReadOnlyList<SupplyPack> catalog = _catalog != null ? _catalog.Packs : System.Array.Empty<SupplyPack>();
            CargoPackSnapshot[] packs = new CargoPackSnapshot[catalog.Count];
            for (int i = 0; i < packs.Length; i++)
            {
                SupplyPack pack = catalog[i];
                packs[i] = new CargoPackSnapshot
                {
                    Name = pack.Name,
                    Category = pack.Category,
                    Cost = pack.Cost,
                    Description = pack.Description ?? string.Empty,
                    Manifest = SupplyManifest.Describe(pack),
                    LockedTo = !pack.IsSecure ? string.Empty
                        : pack.LockAccess != AccessLevel.None ? "orderer or " + pack.LockAccess : "orderer",
                };
            }

            CargoOrderSnapshot[] orders = new CargoOrderSnapshot[ledger.Orders.Count];
            for (int i = 0; i < orders.Length; i++)
            {
                CargoOrder order = ledger.Orders[i];
                orders[i] = new CargoOrderSnapshot
                {
                    Id = order.Id,
                    PackName = order.PackName,
                    Cost = order.Department == Department.None ? order.Price : 0,
                    OrderedBy = order.Department == Department.None ? order.OrderedBy : $"{order.OrderedBy}, {DepartmentDisplay.GetName(order.Department)}",
                    PaidBy = order.IsPrivate ? "private purchase"
                        : order.ChargedTo != Department.None ? DepartmentDisplay.GetName(order.ChargedTo) + " budget" : string.Empty,
                    Note = order.Recipient.Length > 0 ? "For " + order.Recipient : order.Reason,
                    State = (byte)order.State,
                    DecidedBy = order.DecidedBy ?? string.Empty,
                    ArrivesInSeconds = order.State == CargoOrderState.Approved ? Mathf.Max(0, order.DueAtSeconds - seconds) : 0,
                };
            }

            CargoLedgerSnapshot[] entries = new CargoLedgerSnapshot[ledger.Entries.Count];
            for (int i = 0; i < entries.Length; i++)
            {
                CargoLedgerEntry entry = ledger.Entries[i];
                entries[i] = new CargoLedgerSnapshot
                {
                    Number = entry.Number,
                    RoundSeconds = entry.RoundSeconds,
                    Kind = (byte)entry.Kind,
                    Text = entry.Text,
                    Delta = entry.Delta,
                    BalanceAfter = entry.BalanceAfter,
                };
            }

            CargoExportSnapshot[] exports = new CargoExportSnapshot[_quote.Lines.Count];
            for (int i = 0; i < exports.Length; i++)
            {
                ExportLine line = _quote.Lines[i];
                exports[i] = new CargoExportSnapshot { Name = line.Row.Name, Amount = line.Amount, Credits = line.Credits - line.Cuts };
            }

            HashSet<GameObject> buys = new(_quote.Sold);
            int left = 0;
            foreach (GameObject thing in _goods)
            {
                left += thing != null && !buys.Contains(thing) ? 1 : 0;
            }

            IReadOnlyList<string> categoryNames = _catalog != null ? _catalog.Categories : System.Array.Empty<string>();
            string[] categories = new string[categoryNames.Count];
            for (int i = 0; i < categories.Length; i++)
            {
                categories[i] = categoryNames[i];
            }

            return new CargoConsoleSnapshot
            {
                MachineObjectId = NetworkObject.ObjectId,
                InterfaceId = InterfaceId,
                ModelLabel = _modelLabel,
                LocationLabel = MachineAreaLabel.ComposeForDevice(this, _deviceKind),
                Balance = ledger.Balance,
                ApprovalAccess = _catalog != null ? _catalog.ApprovalAccess.ToString() : string.Empty,
                Powered = IsPowered,
                MayOrder = _catalog != null && customer.Access.HasAll(new AccessMask(_catalog.ApprovalAccess)),
                PayingDepartment = (byte)customer.Department,
                DepartmentBalance = SubSystems.TryGet(out EconomySubSystem economy) && economy.TryGetBudget(customer.Department, out int held) ? held : 0,
                Funds = customer.Account?.Balance ?? -1,
                Categories = categories,
                Packs = packs,
                Orders = orders,
                Ledger = entries,
                ExportPads = SceneRegistry<ExportPad>.All.Count,
                Exports = exports,
                ExportTotal = EarnedBy(_quote),
                ExportsLeft = left,
                ExportsBlocked = !_goodsMaySend,
                RefusalSequence = string.IsNullOrEmpty(_refusalText) ? 0 : _refusalSequence,
                RefusalText = _refusalText,
                NoticeSequence = _noticeSequence,
                NoticeText = _noticeText,
            };
        }

        private bool HasApprovalAccess(NetworkConnection conn)
        {
            if (_catalog == null)
            {
                return false;
            }

            if (_catalog.ApprovalAccess == AccessLevel.None)
            {
                return true;
            }

            return MachineInterfaceOperatorResolver.TryResolveInventory(conn, out HumanInventory inventory)
                && SubSystems.TryGet(out IdAccessSubSystem idAccess)
                && idAccess.CheckAccess(inventory, new AccessMask(_catalog.ApprovalAccess), GetComponent<IAuthLogDevice>()).Passed;
        }

        /// <summary>The crew record bound to the ID the actor carries; zero (no record) without one.</summary>
        private static uint CardRecord(NetworkConnection conn) =>
            MachineInterfaceOperatorResolver.TryResolveInventory(conn, out HumanInventory inventory)
            && AccessCredentialResolver.TryResolveBoundRecord(inventory, out CrewRecordId record, out _)
                ? record.Value
                : CrewRecordId.None;

        private static string ActorName(NetworkConnection conn)
        {
            if (conn != null && SubSystems.TryGet(out EntitySubSystem entities) && entities.TryGetSpawnedEntity(conn, out Entity entity)
                && entity != null && entity.Mind != null)
            {
                return entity.Mind.DisplayName;
            }

            return null;
        }

        private void AnnounceOnSupply(string text)
        {
            if (SubSystems.TryGet(out CommsSubSystem comms))
            {
                comms.SendDeviceRadio(SupplyChannelId, _deviceKind, text);
            }
        }

        private void Refuse(CargoRefusal refusal)
        {
            if (refusal == CargoRefusal.None)
            {
                _refusalText = string.Empty;
                return;
            }

            _refusalSequence++;
            _refusalText = !IsPowered ? "The console has no power." : CargoLedger.Explain(refusal);
            if (IsPowered)
            {
                ConsoleAudio.ServerPlay(ConsoleAudio.BuzzSigh, transform.position);
            }
        }

        private void Notice(string text)
        {
            _noticeSequence++;
            _noticeText = text;
        }

        private static CargoRefusal Unpowered(out CargoOrder order)
        {
            order = null;
            return CargoRefusal.NoAuthority;
        }

        private static int CurrentRound(out int roundSeconds)
        {
            if (SubSystems.TryGet(out RoundSubSystem rounds))
            {
                roundSeconds = rounds.CurrentTimerSeconds;
                return rounds.RoundId;
            }

            roundSeconds = 0;
            return 0;
        }

        /// <summary>Clicking the console with a sheet of paper in hand: hands it in as a packing slip.</summary>
        private sealed class ReturnPaperworkInteraction : SS3D.Interactions.Interfaces.IInteraction, IHeldItemInteraction
        {
            private readonly CargoConsoleController _console;

            public ReturnPaperworkInteraction(CargoConsoleController console) => _console = console;

            /// <summary>Above opening the console (60): with paper in hand, the click hands it in.</summary>
            public int Priority => 61;

            public string GetName(InteractionEvent interactionEvent) => "Hand in paperwork";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(InteractionIcons.Give);

            public bool CanInteract(InteractionEvent interactionEvent) =>
                _console != null
                && interactionEvent.Source is Item held
                && held.TryGetComponent(out SS3D.Systems.Paper.Paper paper) && paper.IsFlat
                && interactionEvent.Source.GetRootSource() is Hand
                && InteractionExtensions.RangeCheck(interactionEvent);

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (CanInteract(interactionEvent) && _console.IsServerInitialized)
                {
                    _console.ServerReturnPaperwork(interactionEvent.Source.GetRootSource() as Hand, interactionEvent.Source as Item);
                }

                return false;
            }
        }
    }
}
