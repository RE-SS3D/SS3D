using FishNet;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Electricity;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Chemistry
{
    /// <summary>
    /// A powered chemistry machine that works on one open vessel set in its slot (chemistry §10): the dispenser, the heater and
    /// the ChemMaster. The vessel goes in and out by hand (<see cref="VesselMachineVerbs"/>) or its panel, and shows upright.
    /// </summary>
    [RequireComponent(typeof(MachinePowerConsumer))]
    public abstract class VesselMachine : InteractionTargetNetworkBehaviour, IStorageAccessGate, IItemPresenter
    {
        [SerializeField]
        [Tooltip("The 1x1 slot that holds the vessel it works on.")]
        private AttachedContainer _vesselSlot;

        private ElectricitySubSystem _ticking;
        private MachinePowerConsumer _power;
        private SubstanceContainer _vessel;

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
                    _vessel = SingleSlotOps.ItemIn<SubstanceContainer>(_vesselSlot);
                }

                return _vessel;
            }
        }

        public bool IsPowered => PowerGate.IsPowered(Power, NullConsumerPolicy.Deny);

        protected MachinePowerConsumer Power => _power != null ? _power : _power = GetComponent<MachinePowerConsumer>();

        // Offline (EditMode) the object owns itself; spawned, only the server writes.
        protected bool CanWriteState => NetworkObject == null || !NetworkObject.IsSpawned || IsServerInitialized;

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

            // A machine that leaves its floor takes the vessel in it (/tg/ Destroy: QDEL_NULL(beaker)). One that is
            // destroyed has already dropped it (AttachedContainer.ReleaseForDestruction).
            if (InstanceFinder.IsServerStarted && _vesselSlot != null)
            {
                ItemLifecycle.ServerDeleteContents(_vesselSlot.gameObject);
            }

            base.OnStopServer();
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => VesselMachineVerbs.For(this);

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

            bool inserted = SingleSlotOps.Insert(_vesselSlot, item);
            if (old != null && hand != null && hand.IsEmpty())
            {
                hand.Pickup(old);
            }

            return inserted;
        }

        /// <summary>Server: the vessel out into <paramref name="hand"/>, which must be empty.</summary>
        public bool ServerTakeOut(Hand hand)
        {
            return CanWriteState && SingleSlotOps.TakeInto(Vessel, hand);
        }

        // The slot shows its vessel upright: the attachment offset sets only the position, so a vessel from a hand would keep its tilt.
        public void Present(Item item, AttachedContainer from)
        {
            ItemPlacementApplier.PlaceAtOffset(_vesselSlot, item);
            item.transform.localRotation = Quaternion.identity;
        }

        public void Release(Item item, AttachedContainer to) { }

        public bool Shows(Item item) => false;

        /// <summary>Server: one of the area's power ticks, powered or not.</summary>
        protected abstract void ServerPowerTick(float seconds);

        /// <summary>The slot's vessel changed; either may be null.</summary>
        protected virtual void OnVesselChanged(SubstanceContainer old, SubstanceContainer now)
        {
        }

        private void HandleElectricityTick() => ServerPowerTick(_ticking != null ? _ticking.TickSeconds : 0f);

        private void HandleSlotChanged(AttachedContainer container, Item oldItem, Item newItem, ContainerChangeType type)
        {
            SubstanceContainer old = _vessel;
            _vessel = SingleSlotOps.ItemIn<SubstanceContainer>(_vesselSlot, type == ContainerChangeType.Remove ? oldItem : null);
            if (old != _vessel)
            {
                OnVesselChanged(old, _vessel);
            }
        }
    }
}
