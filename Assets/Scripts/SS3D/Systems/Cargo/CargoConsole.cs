using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Audio;
using SS3D.Systems.Cargo.Shuttle;
using SS3D.Systems.Computers;
using SS3D.Systems.Economy;
using SS3D.Systems.Electricity;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Items.Generic;
using SS3D.Systems.Rounds;
using UnityEngine;

namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// Makes a station computer the supply ordering console of the cargo bay (cargo.md §2–§4): the Supply app on it
    /// (<see cref="SupplyRequestsApp"/>) also shows the cart, the requests and the ledger, and sends the cargo shuttle
    /// (<see cref="CargoShuttleSubSystem"/>). Whoever is at it may do all of that, with no card at all, as in /tg/: the door of
    /// the cargo bay is what keeps others out. The shuttle buys the cart, brings it, and sells what
    /// it takes away. It holds the catalog and keeps the books (<see cref="CargoLedger.Shared"/>) whether or not anybody looks.
    /// </summary>
    [RequireComponent(typeof(ComputerDevice))]
    public sealed partial class CargoConsole : InteractionTargetNetworkBehaviour
    {
        [SerializeField]
        [Tooltip("What the console sells and the budget's rules. Edit the asset, not code.")]
        private SupplyCatalog _catalog;

        private ComputerDevice _computer;
        private BasicPowerConsumer _powerConsumer;
        private int _lastLedgerCount = -1;
        private int _lastShuttleRevision = -1;
        private int _lastRoundId = int.MinValue;

        public SupplyCatalog Catalog => _catalog;

        public bool IsPowered => PowerGate.IsPowered(_powerConsumer, NullConsumerPolicy.Allow);

        /// <summary>Server: what it last had to say, whether that was no, and how many times it has spoken.</summary>
        public (string Text, bool IsRefusal, int Number) ServerAnswer { get; private set; } = (string.Empty, false, 0);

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

        private ComputerDevice Computer => _computer != null ? _computer : _computer = GetComponent<ComputerDevice>();

        public override void OnStartServer()
        {
            base.OnStartServer();
            Computer.ServerDedicate(SupplyRequestsApp.AppId, true);
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            new IInteraction[] { new ApplyCouponInteraction(this) };

        /// <summary>Server: what the next coupon in it takes off this pack, in percent; 0 without one.</summary>
        public int ServerCouponFor(SupplyPack pack) => _coupons.Next(pack.Id);

        /// <summary>
        /// Server: puts <paramref name="amount"/> of catalog pack <paramref name="packIndex"/> in the cart, with any coupon this
        /// console holds. Cargo pays, whoever asks, or the account on <paramref name="card"/> for <paramref name="isPrivate"/>.
        /// </summary>
        public CargoRefusal ServerOrder(int packIndex, IDCard card, bool isPrivate = false, int amount = 1)
        {
            if (this.RefuseOnClient()) return CargoRefusal.NoAuthority;
            CargoLedger ledger = ReadyLedger(out int seconds);
            CargoOrder order = null;
            CargoRefusal refusal = CargoRefusal.NoAuthority;
            if (IsPowered)
            {
                SupplyPack pack = _catalog != null ? _catalog.At(packIndex) : null;
                CargoCustomer customer = CargoCustomer.Of(new CrewRecordId(RecordOn(card)));
                refusal = isPrivate
                    ? ledger.TryBuy(pack, customer.Record, customer.Access, seconds, out order, amount, _coupons)
                    : ledger.TryOrder(pack, NameOn(card), RecordOn(card), seconds, out order, amount, _coupons);
            }

            if (refusal != CargoRefusal.None)
            {
                return Answer(refusal, string.Empty);
            }

            ConsoleAudio.ServerPlay(ConsoleAudio.SynthYes, transform.position);
            string what = order.Batch > 1 ? $"{order.PackName} ×{order.Batch}" : order.PackName;
            string coupon = order.CouponPercent > 0 ? $"Coupon found! {order.CouponPercent}% off applied! " : string.Empty;
            return Answer(refusal, coupon + (order.IsPrivate ? $"{what} bought. You pay {order.Price} cr when it ships" : $"{what} added to the shipment"));
        }

        /// <summary>Server: approves (or denies) pending order <paramref name="orderId"/> and those alike.</summary>
        public CargoRefusal ServerDecide(int orderId, bool approve, IDCard card)
        {
            if (this.RefuseOnClient()) return CargoRefusal.NoAuthority;
            CargoLedger ledger = ReadyLedger(out int seconds);
            CargoRefusal refusal = IsPowered ? CargoRefusal.NoSuchOrder : CargoRefusal.NoAuthority;
            if (IsPowered)
            {
                // Those on the same line of the screen go with it. Gone over first: deciding one makes it unlike the rest.
                foreach (CargoOrder order in ledger.AllLike(orderId))
                {
                    refusal = approve
                        ? ledger.TryApprove(order.Id, NameOn(card), seconds)
                        : ledger.TryDeny(order.Id, NameOn(card), seconds);
                }
            }

            if (refusal == CargoRefusal.None)
            {
                ConsoleAudio.ServerPlay(approve ? ConsoleAudio.SynthYes : ConsoleAudio.Click, transform.position);
            }

            string name = ledger.Find(orderId)?.PackName;
            return Answer(refusal, approve ? $"{name} approved and added to the shipment" : $"{name} denied");
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            _powerConsumer = GetComponent<BasicPowerConsumer>();
        }

        /// <summary>The crew record bound to the card; zero (no record) without one.</summary>
        private static uint RecordOn(IDCard card) => card != null ? card.BoundRecordId.Value : CrewRecordId.None;

        private static string NameOn(IDCard card) => card != null ? card.OwnerName : null;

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
                Computer.ServerChanged();
            }
        }

        /// <summary>The screen says what came of it: <paramref name="done"/>, or why not.</summary>
        private CargoRefusal Answer(CargoRefusal refusal, string done)
        {
            bool no = refusal != CargoRefusal.None;
            if (no && IsPowered)
            {
                ConsoleAudio.ServerPlay(ConsoleAudio.BuzzSigh, transform.position);
            }

            ServerAnswer = (!no ? done : IsPowered ? CargoRefusals.Explain(refusal) : "The console has no power.", no, ServerAnswer.Number + 1);
            Computer.ServerChanged();
            return refusal;
        }
    }
}
