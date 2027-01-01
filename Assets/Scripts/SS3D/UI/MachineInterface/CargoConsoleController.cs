using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Systems.Cargo;
using SS3D.Systems.Cargo.Shuttle;
using SS3D.Systems.Economy;
using SS3D.Systems.Comms;
using SS3D.Systems.Electricity;
using SS3D.Systems.Entities;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Rounds;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// The supply ordering console in the cargo bay (cargo.md §2–§4). Lists the catalog, puts orders in the cart or asks Cargo for
    /// them (<see cref="CargoLedger.Shared"/>), calls the cargo shuttle and sends it back (<see cref="CargoShuttleSubSystem"/>), and
    /// shows the ledger. The shuttle buys the cart, brings it, and sells what it takes away.
    /// </summary>
    public sealed partial class CargoConsoleController : MachineInterfaceBehaviour
    {
        public const string SupplyChannelId = "Supply";

        [SerializeField]
        private string _deviceKind = "Supply Ordering Console";

        [SerializeField]
        private string _modelLabel = "NT-SUP · supply requisitions";

        [SerializeField]
        [Tooltip("What the console sells and the budget's rules. Edit the asset, not code.")]
        private SupplyCatalog _catalog;

        private BasicPowerConsumer _powerConsumer;
        private int _refusalSequence;
        private string _refusalText = string.Empty;
        private int _noticeSequence;
        private string _noticeText = string.Empty;
        private int _lastLedgerCount = -1;
        private int _lastShuttleRevision = -1;
        private int _lastRoundId = int.MinValue;

        public override string InterfaceId => MachineInterfaceIds.CargoConsole;

        public SupplyCatalog Catalog => _catalog;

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

            int roundId = CurrentRound(out int _);
            CargoLedger ledger = Ledger;
            ledger.Tick();
            int shuttle = SubSystems.TryGet(out CargoShuttleSubSystem shuttles) ? shuttles.ServerRevision : -1;

            if (ledger.Entries.Count != _lastLedgerCount || roundId != _lastRoundId || shuttle != _lastShuttleRevision)
            {
                _lastShuttleRevision = shuttle;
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
            all[opening.Length] = new ApplyCouponInteraction(this);
            return all;
        }

        protected override void SendOpenToViewer(NetworkConnection conn) => TargetOpenInterface(conn, BuildSnapshot(conn));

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
                case MachineInterfaceControlIds.Cargo.ClearCart:
                    ServerClearCart(LastControlConnection);
                    return true;
                case MachineInterfaceControlIds.Cargo.SendShuttle:
                    ServerSendShuttle(LastControlConnection);
                    return true;
                case MachineInterfaceControlIds.Cargo.DenyAll:
                    ServerDenyAll(LastControlConnection);
                    return true;
                default:
                    return false;
            }
        }

        protected override bool ApplyTextControl(byte controlId, int value, string text)
        {
            if (this.RefuseOnClient()) return false;
            (int amount, string words) = CargoOrderText.Read(text);
            if (controlId == MachineInterfaceControlIds.Cargo.SetAmount)
            {
                ServerSetAmount(value, amount, LastControlConnection);
                return true;
            }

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

            ServerOrder(value, LastControlConnection, payer.Value, words, amount);
            return true;
        }

        /// <summary>
        /// Server: orders <paramref name="amount"/> of catalog pack <paramref name="packIndex"/> for whoever is at the console, with
        /// any coupon this console holds. The <paramref name="words"/> are why somebody who isn't Cargo asks for it.
        /// </summary>
        public CargoRefusal ServerOrder(int packIndex, NetworkConnection buyer, CargoPayer payer = CargoPayer.Cargo, string words = null, int amount = 1)
        {
            if (this.RefuseOnClient()) return CargoRefusal.NoAuthority;
            CargoLedger ledger = Ledger;
            CurrentRound(out int seconds);
            ledger.Tick();

            SupplyPack pack = _catalog != null ? _catalog.At(packIndex) : null;
            CargoRefusal refusal = IsPowered
                ? Place(ledger, pack, buyer, payer, words, amount, seconds, out CargoOrder order)
                : Unpowered(out order);

            if (refusal == CargoRefusal.None && order != null)
            {
                string what = order.Batch > 1 ? $"{order.PackName} ×{order.Batch}" : order.PackName;
                string coupon = order.CouponPercent > 0 ? $"Coupon found! {order.CouponPercent}% off applied! " : string.Empty;
                Notice(coupon + (order.State == CargoOrderState.Pending ? $"{what} requested. It goes in the cart once Cargo approves it."
                    : order.IsPrivate ? $"Order processed. The price will be charged to {order.OrderedBy}'s bank account on delivery."
                    : $"{what} added to the cart."));
                if (!HasApprovalAccess(buyer) && ledger.Announce(order.Batch, seconds) is { } heard)
                {
                    AnnounceOnSupply(heard);
                }

                ConsoleAudio.ServerPlay(ConsoleAudio.SynthYes, transform.position);
            }

            Refuse(refusal);
            RefreshAllViewers();
            return refusal;
        }

        private CargoRefusal Place(CargoLedger ledger, SupplyPack pack, NetworkConnection buyer, CargoPayer payer, string words, int amount,
            int seconds, out CargoOrder order)
        {
            uint card = CardRecord(buyer);
            CargoCustomer customer = CargoCustomer.Of(new CrewRecordId(card));
            if (payer == CargoPayer.Account)
            {
                return ledger.TryBuy(pack, customer.Record, customer.Access, seconds, out order, amount, _coupons);
            }

            if (payer == CargoPayer.Cargo && HasApprovalAccess(buyer))
            {
                return ledger.TryOrder(pack, ActorName(buyer), card, true, seconds, out order, amount, _coupons);
            }

            return ledger.TryRequest(pack, ActorName(buyer), card, seconds, out order, words,
                payer == CargoPayer.Department ? customer.Department : Department.None, customer.Access, amount, _coupons);
        }

        /// <summary>Server: approves (or denies) pending order <paramref name="orderId"/> and those alike, checking the actor's ID.</summary>
        public CargoRefusal ServerDecide(int orderId, bool approve, NetworkConnection approver)
        {
            if (this.RefuseOnClient()) return CargoRefusal.NoAuthority;
            CargoLedger ledger = Ledger;
            CurrentRound(out int seconds);
            ledger.Tick();

            bool authorised = HasApprovalAccess(approver);
            string name = ActorName(approver);
            CargoRefusal refusal = IsPowered ? CargoRefusal.NoSuchOrder : CargoRefusal.NoAuthority;
            if (IsPowered)
            {
                // Those on the same line of the screen go with it. Gone over first: deciding one makes it unlike the rest.
                foreach (CargoOrder order in ledger.AllLike(orderId))
                {
                    refusal = approve
                        ? ledger.TryApprove(order.Id, name, CardRecord(approver), authorised, seconds)
                        : ledger.TryDeny(order.Id, name, authorised, seconds);
                }
            }

            if (refusal == CargoRefusal.None)
            {
                Notice(approve ? $"Order #{orderId} approved: {ledger.Find(orderId).PackName} is in the cart." : $"Order #{orderId} denied.");
                ConsoleAudio.ServerPlay(approve ? ConsoleAudio.SynthYes : ConsoleAudio.Click, transform.position);
            }

            Refuse(refusal);
            RefreshAllViewers();
            return refusal;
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
                    IsGoody = pack.IsGoody,
                    Coupon = _coupons.Next(pack.Id),
                };
            }

            int cartTotal = 0;
            foreach (CargoOrder order in ledger.Orders)
            {
                cartTotal += order.State == CargoOrderState.Approved && order.Department == Department.None ? order.Price : 0;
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

            IReadOnlyList<string> categoryNames = _catalog != null ? _catalog.Categories : System.Array.Empty<string>();
            string[] categories = new string[categoryNames.Count];
            for (int i = 0; i < categories.Length; i++)
            {
                categories[i] = categoryNames[i];
            }

            SubSystems.TryGet(out CargoShuttleSubSystem shuttle);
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
                Orders = CargoConsoleOrderRows.Of(ledger.Orders),
                CartTotal = cartTotal,
                Ledger = entries,
                ShuttlePlace = (byte)(shuttle != null ? shuttle.ServerPlace : CargoShuttlePlace.CentCom),
                ShuttleSeconds = shuttle != null ? shuttle.ServerSecondsToArrival : 0,
                CentComMessage = shuttle != null ? shuttle.ServerMessage : string.Empty,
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
    }
}
