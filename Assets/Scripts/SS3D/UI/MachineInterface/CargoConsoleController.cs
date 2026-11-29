using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Core;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Cargo;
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
    /// The supply ordering console in the cargo bay (cargo.md §2–§4, first pass). Lists the catalog, places
    /// orders against the shared station budget (<see cref="CargoLedger.Shared"/>), approves or denies pending
    /// ones for an ID with the approval access, and shows the ledger. Approved orders arrive after the
    /// catalog's delivery delay as a crate on the nearest <see cref="CargoPad"/>. A pending order is announced
    /// on the Supply radio channel. The server drives stipends and deliveries from this console's Update, so the
    /// first pass needs no new subsystem.
    /// </summary>
    public sealed class CargoConsoleController : MachineInterfaceBehaviour
    {
        public const string SupplyChannelId = "Supply";

        [SerializeField]
        private string _deviceKind = "Supply Ordering Console";

        [SerializeField]
        private string _modelLabel = "NT-SUP · supply requisitions";

        [SerializeField]
        [Tooltip("What the console sells and the budget's rules. Edit the asset, not code.")]
        private SupplyCatalog _catalog;

        [SerializeField]
        [Tooltip("The crate item an order ships in (SupplyCrate, the small model).")]
        private ObjectAssetReference _crate;

        [SerializeField]
        [Tooltip("The large crate, for a pack that ships large. Empty: everything ships in the small one.")]
        private ObjectAssetReference _largeCrate;

        private BasicPowerConsumer _powerConsumer;
        private int _refusalSequence;
        private string _refusalText = string.Empty;
        private int _noticeSequence;
        private string _noticeText = string.Empty;
        private int _lastLedgerCount = -1;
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
                CargoLedger.Shared.Sync(CurrentRound(out _), _catalog);
                return CargoLedger.Shared;
            }
        }

        private void Update()
        {
            if (!IsServer || _catalog == null)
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

            if (ledger.Entries.Count != _lastLedgerCount || roundId != _lastRoundId)
            {
                _lastLedgerCount = ledger.Entries.Count;
                _lastRoundId = roundId;
                RefreshAllViewers();
            }
        }

        protected override void SendOpenToViewer(NetworkConnection conn) => TargetOpenInterface(conn, BuildSnapshot());

        protected override void SendRefreshToViewer(NetworkConnection conn) => TargetRefreshInterface(conn, BuildSnapshot());

        protected override bool ApplyControl(byte controlId, bool value) => false;

        protected override bool ApplyActionControl(byte controlId, int value)
        {
            switch (controlId)
            {
                case MachineInterfaceControlIds.Cargo.Order:
                    ServerOrder(value, LastControlConnection);
                    return true;
                case MachineInterfaceControlIds.Cargo.Approve:
                    ServerDecide(value, true, LastControlConnection);
                    return true;
                case MachineInterfaceControlIds.Cargo.Deny:
                    ServerDecide(value, false, LastControlConnection);
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Server: orders catalog pack <paramref name="packIndex"/> for whoever is at the console.</summary>
        [Server]
        public CargoRefusal ServerOrder(int packIndex, NetworkConnection buyer)
        {
            CargoLedger ledger = Ledger;
            CurrentRound(out int seconds);
            ledger.Tick(seconds);

            SupplyPack pack = _catalog != null ? _catalog.At(packIndex) : null;
            CargoRefusal refusal = IsPowered
                ? ledger.TryOrder(pack, ActorName(buyer), seconds, out CargoOrder order)
                : Unpowered(out order);

            if (refusal == CargoRefusal.None && order != null)
            {
                // The crate opens for the orderer's ID (tgstation's account-locked crates), so remember whose it is.
                order.OrderedByRecord = OrdererRecord(buyer);
                if (order.State == CargoOrderState.Pending)
                {
                    Notice($"Order #{order.Id} placed. It costs {order.Cost} cr, over the {_catalog.ApprovalThreshold} cr limit: it needs approval.");
                    AnnounceOnSupply($"Order #{order.Id} ({order.PackName}, {order.Cost} cr) by {order.OrderedBy} needs approval at the {_deviceKind}.");
                }
                else
                {
                    Notice($"Order #{order.Id} approved. {order.PackName} arrives on the cargo pad in {Mathf.Max(0, order.DueAtSeconds - seconds)} s.");
                }
            }

            Refuse(refusal);
            RefreshAllViewers();
            return refusal;
        }

        /// <summary>Server: approves (or denies) pending order <paramref name="orderId"/>, checking the actor's ID.</summary>
        [Server]
        public CargoRefusal ServerDecide(int orderId, bool approve, NetworkConnection approver)
        {
            CargoLedger ledger = Ledger;
            CurrentRound(out int seconds);
            ledger.Tick(seconds);

            bool authorised = HasApprovalAccess(approver);
            string name = ActorName(approver);
            CargoRefusal refusal = !IsPowered
                ? CargoRefusal.NoAuthority
                : approve
                    ? ledger.TryApprove(orderId, name, authorised, seconds)
                    : ledger.TryDeny(orderId, name, authorised, seconds);

            if (refusal == CargoRefusal.None)
            {
                CargoOrder order = ledger.Find(orderId);
                Notice(approve
                    ? $"Order #{orderId} approved. {order?.PackName} arrives on the cargo pad in {Mathf.Max(0, (order?.DueAtSeconds ?? seconds) - seconds)} s."
                    : $"Order #{orderId} denied.");
            }

            Refuse(refusal);
            RefreshAllViewers();
            return refusal;
        }

        /// <summary>Server: spawns <paramref name="order"/>'s crate on the nearest cargo pad (else in front of the console).</summary>
        [Server]
        private bool ServerDeliver(CargoOrder order)
        {
            SupplyPack pack = _catalog != null ? _catalog.At(_catalog.IndexOf(order.PackId)) : null;
            ObjectAssetReference crateItem = pack != null && pack.ShipsLarge && _largeCrate != null && !string.IsNullOrEmpty(_largeCrate.Id)
                ? _largeCrate
                : _crate;
            if (pack == null || crateItem == null || string.IsNullOrEmpty(crateItem.Id) || !SubSystems.TryGet(out ItemSubSystem items))
            {
                Debug.LogWarning($"Cargo order #{order.Id}: no pack or crate to ship it in", this);
                return false;
            }

            CargoPad pad = CargoPad.Nearest(transform.position);
            Vector3 point = pad != null ? pad.DropPoint : transform.position + (transform.forward * 1f);
            float yaw = pad != null ? pad.transform.eulerAngles.y : transform.eulerAngles.y;
            Item crate = items.SpawnItemAtRest(crateItem.Id, point, yaw);
            if (crate == null)
            {
                return false;
            }

            SupplyCrate supply = crate.GetComponent<SupplyCrate>();
            if (supply != null)
            {
                supply.ServerPack(pack, order.Id, order.OrderedBy, new CrewRecordId(order.OrderedByRecord));
            }

            return true;
        }

        [TargetRpc(RunLocally = true)]
        private void TargetOpenInterface(NetworkConnection conn, CargoConsoleSnapshot snapshot) => DispatchClientOpen(conn, snapshot);

        [TargetRpc(RunLocally = true)]
        private void TargetRefreshInterface(NetworkConnection conn, CargoConsoleSnapshot snapshot) => DispatchClientRefresh(conn, snapshot);

        private CargoConsoleSnapshot BuildSnapshot()
        {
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
                    NeedsApproval = _catalog != null && pack.Cost > _catalog.ApprovalThreshold,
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
                    Cost = order.Cost,
                    OrderedBy = order.OrderedBy,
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
                ApprovalThreshold = _catalog != null ? _catalog.ApprovalThreshold : 0,
                ApprovalAccess = _catalog != null ? _catalog.ApprovalAccess.ToString() : string.Empty,
                Powered = IsPowered,
                Categories = categories,
                Packs = packs,
                Orders = orders,
                Ledger = entries,
                RefusalSequence = string.IsNullOrEmpty(_refusalText) ? 0 : _refusalSequence,
                RefusalText = _refusalText,
                NoticeSequence = _noticeSequence,
                NoticeText = _noticeText,
            };
        }

        private bool HasApprovalAccess(NetworkConnection conn)
        {
            if (_catalog == null || !MachineInterfaceOperatorResolver.TryResolveInventory(conn, out HumanInventory inventory))
            {
                return false;
            }

            if (_catalog.ApprovalAccess == AccessLevel.None)
            {
                return true;
            }

            return SubSystems.TryGet(out IdAccessSubSystem idAccess)
                && idAccess.CheckAccess(inventory, new AccessMask(_catalog.ApprovalAccess), GetComponent<IAuthLogDevice>()).Passed;
        }

        /// <summary>The crew record bound to the ID the actor carries; zero (no record) without one.</summary>
        private static uint OrdererRecord(NetworkConnection conn) =>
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
