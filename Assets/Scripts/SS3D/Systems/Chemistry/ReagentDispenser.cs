using FishNet;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Logging;
using SS3D.Systems.Electricity;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Chemistry
{
    /// <summary>
    /// A reagent dispenser (/tg/ <c>/obj/machinery/chem_dispenser</c>; chemistry §3, §10): one slot for an open vessel and a
    /// list of taps. A tap pours the vessel's own pour amount, or what room it has left, from the station's supply through
    /// the ledger at the dispenser's temperature (the room's, or its own: the drinks one pours chilled). Each mL costs energy
    /// from its own store, which its area's power refills slowly while it is powered (/tg/'s cell: 100 J a unit, 100 kJ,
    /// 300 W), so heavy use runs it dry for a while. The chem and drinks dispensers are this machine with other taps.
    /// </summary>
    [RequireComponent(typeof(MachinePowerConsumer))]
    public sealed class ReagentDispenser : InteractionTargetNetworkBehaviour, IStorageAccessGate, IItemPresenter
    {
        [SerializeField]
        [Tooltip("The 1x1 slot that holds the vessel being filled.")]
        private AttachedContainer _vesselSlot;

        [SerializeField]
        [Tooltip("The reagent ids its taps pour, in the order they are offered.")]
        private string[] _tapIds = { };

        [SerializeField]
        [Tooltip("Kelvin it pours at. 0: the air's around it (the chem dispenser); the drinks one pours at 274.5.")]
        private float _dispenseKelvin;

        [SerializeField]
        [Tooltip("Joules its store holds (/tg/'s high cell: 100 kJ).")]
        private float _storeJoules = 100_000f;

        [SerializeField]
        [Tooltip("Joules a mL costs (/tg/'s power_cost: 100 J a unit).")]
        private float _joulesPerMl = 100f;

        [SerializeField]
        [Tooltip("Watts its store refills at while powered (/tg/'s recharge_amount: 300 W).")]
        private float _rechargeWatts = 300f;

        // Server: the energy it has to dispense with; full when it spawns.
        private float _chargeJoules = float.NaN;
        private ElectricitySubSystem _ticking;

        private MachinePowerConsumer _power;
        private SubstanceContainer _vessel;
        private ReagentRegistry _resolvedFor;
        private ushort[] _taps = { };

        // The vessel moves only through this machine's own verbs.
        public bool AllowsStorageAccess => false;

        public AttachedContainer VesselSlot => _vesselSlot;

        /// <summary>The vessel in the slot, or null. Kept in step by the slot's change event; clients rescan until it fires.</summary>
        public SubstanceContainer Vessel
        {
            get
            {
                if (_vessel == null && _vesselSlot != null && _vesselSlot.ItemCount > 0)
                {
                    _vessel = VesselIn(_vesselSlot);
                }

                return _vessel;
            }
        }

        /// <summary>How many taps it has.</summary>
        public int TapCount => Taps.Length;

        public bool IsPowered => PowerGate.IsPowered(Power, NullConsumerPolicy.Deny);

        /// <summary>Server: joules in its store.</summary>
        public float ChargeJoules => float.IsNaN(_chargeJoules) ? _chargeJoules = _storeJoules : _chargeJoules;

        public float StoreJoules => _storeJoules;

        /// <summary>Server: the mL its store still pays for.</summary>
        public float ChargeMl => DispenserRules.AffordableMl(ChargeJoules, _joulesPerMl);

        private MachinePowerConsumer Power => _power != null ? _power : _power = GetComponent<MachinePowerConsumer>();

        // Offline (EditMode) the object owns itself; spawned, only the server writes.
        private bool CanWriteState => NetworkObject == null || !NetworkObject.IsSpawned || IsServerInitialized;

        protected override void OnAwake()
        {
            base.OnAwake();
            if (_vesselSlot != null)
            {
                _vesselSlot.OnContentsChanged += HandleSlotChanged;
                _vesselSlot.SetPresenter(this);
            }
        }

        protected override void OnDestroyed()
        {
            if (_vesselSlot != null)
            {
                _vesselSlot.OnContentsChanged -= HandleSlotChanged;
            }

            base.OnDestroyed();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            if (SubSystems.TryGet(out ElectricitySubSystem electricity))
            {
                _ticking = electricity;
                _ticking.OnTick += HandleElectricityTick;
            }
        }

        public override void OnStopServer()
        {
            if (_ticking != null)
            {
                _ticking.OnTick -= HandleElectricityTick;
                _ticking = null;
            }

            // A dispenser that leaves its floor takes the vessel in it (/tg/ Destroy: QDEL_NULL(beaker)). One that is
            // destroyed has already dropped it (AttachedContainer.ReleaseForDestruction).
            if (InstanceFinder.IsServerStarted && _vesselSlot != null)
            {
                ItemLifecycle.ServerDeleteContents(_vesselSlot.gameObject);
            }

            base.OnStopServer();
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => DispenserVerbs.For(this);

        /// <summary>The registry index tap <paramref name="tap"/> pours, or <see cref="ReagentRegistry.None"/>.</summary>
        public ushort TapReagent(int tap) => tap >= 0 && tap < Taps.Length ? Taps[tap] : ReagentRegistry.None;

        /// <summary>Tap <paramref name="tap"/>'s name, the reagent's own.</summary>
        public string TapName(int tap)
        {
            ReagentDefinition definition = SubstancesSubSystem.CurrentRegistry?.Get(TapReagent(tap));
            return definition != null ? definition.DisplayName : "Tap";
        }

        /// <summary>Tap <paramref name="tap"/>'s colour, the reagent's own, opaque.</summary>
        public Color TapColor(int tap)
        {
            ReagentDefinition definition = SubstancesSubSystem.CurrentRegistry?.Get(TapReagent(tap));
            Color color = definition != null ? definition.Color : Color.gray;
            color.a = 1f;
            return color;
        }

        /// <summary>Kelvin it pours at; 0 is the air's around it.</summary>
        public float DispenseKelvin => _dispenseKelvin;

        /// <summary>mL a full store pays for.</summary>
        public float StoreMl => DispenserRules.AffordableMl(_storeJoules, _joulesPerMl);

        /// <summary>mL a second its store refills while powered.</summary>
        public float RechargeMlPerSecond => _joulesPerMl > 0f ? _rechargeWatts / _joulesPerMl : 0f;

        /// <summary>Whether <paramref name="vessel"/> may go in: open, refillable, poured by hand and not locked.</summary>
        public static bool Accepts(SubstanceContainer vessel) =>
            vessel != null && vessel.PoursByHand && vessel.CanTakeIn;

        /// <summary>Whether <paramref name="item"/> is small enough for its slot (a beaker or a glass; a bucket isn't).</summary>
        public bool Fits(Item item) => item != null && _vesselSlot != null && item.SizeClass <= _vesselSlot.MaxSizeClass;

        /// <summary>
        /// Server: puts the held vessel <paramref name="item"/> in. One already in goes to the hand it came from, as /tg/'s
        /// <c>replace_beaker</c> swaps them. Returns whether it went in.
        /// </summary>
        public bool ServerPutIn(Item item, Hand hand)
        {
            if (!CanWriteState || !Fits(item) || !item.TryGetComponent(out SubstanceContainer vessel) || !Accepts(vessel))
            {
                return false;
            }

            Item old = Vessel != null ? Vessel.GetComponent<Item>() : null;
            if (old != null)
            {
                ItemLifecycle.ServerReleaseInPlace(old, ignoreConditions: true);
            }

            AttachedContainer from = item.Container;
            bool inserted = from != null && _vesselSlot.TryFindPositionFor(item, out Vector2Int position)
                && from.TransferItemToOther(item, position, _vesselSlot);
            if (old != null && hand != null && hand.IsEmpty())
            {
                hand.Pickup(old);
            }

            return inserted;
        }

        /// <summary>Server: the vessel out into <paramref name="hand"/>, which must be empty.</summary>
        public bool ServerTakeOut(Hand hand)
        {
            Item item = Vessel != null ? Vessel.GetComponent<Item>() : null;
            if (!CanWriteState || item == null || hand == null || !hand.IsEmpty())
            {
                return false;
            }

            hand.Pickup(item);
            return hand.Container != null && hand.Container.ContainsItem(item);
        }

        /// <summary>
        /// Server: tap <paramref name="tap"/> pours into the vessel: its pour amount, or the room it has left, from the
        /// station's supply. Returns the mL that went in; 0 unpowered, with no vessel, or a full one.
        /// </summary>
        public float ServerDispense(int tap)
        {
            SubstanceContainer vessel = Vessel;
            ushort reagent = TapReagent(tap);
            if (!CanWriteState || !IsPowered || vessel == null || !Accepts(vessel) || reagent == ReagentRegistry.None)
            {
                return 0f;
            }

            float amount = DispenserRules.PourMl(vessel.TransferAmountMl, vessel.RemainingVolumeMl);
            // /tg/ refuses a press its cell can't pay for in full, rather than pouring part of it.
            if (amount <= 0f || amount > ChargeMl)
            {
                return 0f;
            }

            float added = vessel.Add(MatterAccount.Supply, reagent, amount, _dispenseKelvin > 0f ? _dispenseKelvin : float.NaN);
            _chargeJoules = Mathf.Max(0f, ChargeJoules - added * _joulesPerMl);
            Power.isIdle = !DispenserRules.NeedsCharge(ChargeJoules, _storeJoules);
            return added;
        }

        /// <summary>Server: refills its store from a powered tick of <paramref name="seconds"/>; full, it draws only its idle load.</summary>
        public void ServerRecharge(float seconds)
        {
            if (!CanWriteState)
            {
                return;
            }

            if (IsPowered)
            {
                _chargeJoules = DispenserRules.Recharged(ChargeJoules, _storeJoules, _rechargeWatts, seconds);
            }

            Power.isIdle = !DispenserRules.NeedsCharge(ChargeJoules, _storeJoules);
        }

        private void HandleElectricityTick() => ServerRecharge(_ticking != null ? _ticking.TickSeconds : 0f);

        // The slot shows its vessel upright: the attachment offset sets only the position, so a vessel from a hand would keep its tilt.
        public void Present(Item item, AttachedContainer from)
        {
            ItemPlacementApplier.PlaceAtOffset(_vesselSlot, item);
            item.transform.localRotation = Quaternion.identity;
        }

        public void Release(Item item, AttachedContainer to) { }

        public bool Shows(Item item) => false;

        private ushort[] Taps
        {
            get
            {
                ReagentRegistry registry = SubstancesSubSystem.CurrentRegistry;
                if (!ReferenceEquals(registry, _resolvedFor))
                {
                    _taps = ResolveTaps(registry);
                    _resolvedFor = registry;
                }

                return _taps;
            }
        }

        [ReagentIdBoundary("the dispenser's authored taps, resolved once per registry")]
        private ushort[] ResolveTaps(ReagentRegistry registry)
        {
            if (registry == null || _tapIds == null)
            {
                return new ushort[0];
            }

            var taps = new ushort[_tapIds.Length];
            for (int i = 0; i < _tapIds.Length; i++)
            {
                taps[i] = registry.IndexOf(_tapIds[i]);
                if (taps[i] == ReagentRegistry.None)
                {
                    Log.Error(this, $"{name}'s tap '{_tapIds[i]}' isn't in the reagent registry: it pours nothing.");
                }
            }

            return taps;
        }

        private static SubstanceContainer VesselIn(AttachedContainer slot, Item leaving = null)
        {
            foreach (Item item in slot.Items)
            {
                if (item != null && item != leaving && item.TryGetComponent(out SubstanceContainer vessel))
                {
                    return vessel;
                }
            }

            return null;
        }

        private void HandleSlotChanged(AttachedContainer container, Item oldItem, Item newItem, ContainerChangeType type)
        {
            _vessel = VesselIn(_vesselSlot, type == ContainerChangeType.Remove ? oldItem : null);
        }
    }
}
