using System.Collections.Generic;
using FishNet;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// A water cooler (/tg/'s <c>water_cooler</c>, which hands out water from its tank): a machine with a socket for one
    /// <see cref="WaterJug"/>, which sits on its head on top as the real ones do. The water is the jug's own, so a jug is filled
    /// at a sink, carried over, set on the cooler, and the cooler serves it: a plain click drinks a gulp, or fills the vessel in
    /// hand by its pour amount. Running dry is the jug's: take it off and fill another. The jug moves only through the cooler's own
    /// verbs, never the inventory's container commands.
    /// </summary>
    public sealed class WaterCooler : InteractionTargetNetworkBehaviour, IItemPresenter, IStorageAccessGate, IExamineContentProvider
    {
        private const string NoJugKey = "examine.water_cooler.no_jug";
        private const string NoJugFallback = "It has no water jug on it.";

        [SerializeField]
        [Tooltip("The 1x1 socket that holds the jug, at the middle of the jug as it stands on the cooler.")]
        private AttachedContainer _jugSlot;

        [SerializeField]
        [Tooltip("mL a swallow at the spout takes, up to what the stomach has room for.")]
        private float _gulpMl = 50f;

        [SerializeField]
        [Tooltip("How the jug stands in its socket, relative to how it is carried: on its head.")]
        private Vector3 _jugRotation = new(180f, 0f, 0f);

        private WaterJug _jug;

        // The cooler's jug moves only through its own verbs: the inventory's container commands would skip the rules.
        public bool AllowsStorageAccess => false;

        public AttachedContainer JugSlot => _jugSlot;

        /// <summary>mL a swallow takes.</summary>
        public float GulpMl => Mathf.Max(0f, _gulpMl);

        /// <summary>The jug in the socket, or null. Kept in step by the socket's change event; clients rescan until it fires.</summary>
        public WaterJug Jug
        {
            get
            {
                if (_jug == null && _jugSlot != null && _jugSlot.ItemCount > 0)
                {
                    _jug = JugIn(_jugSlot, null);
                }

                return _jug;
            }
        }

        /// <summary>What the jug holds, or null with no jug.</summary>
        public SubstanceContainer Vessel => Jug != null ? Jug.Vessel : null;

        /// <summary>The socket can take a jug now.</summary>
        public bool AcceptsJug => _jugSlot != null && Jug == null;

        /// <summary>The tap would give something: a jug with water that pours.</summary>
        public bool CanServe
        {
            get
            {
                SubstanceContainer vessel = Vessel;
                return WaterCoolerRules.CanServe(vessel != null, vessel != null && vessel.CanGiveOut, vessel != null && vessel.HasLoose);
            }
        }

        // Offline (EditMode) the object owns itself; spawned, only the server writes.
        private bool CanWriteState => NetworkObject == null || !NetworkObject.IsSpawned || IsServerInitialized;

        protected override void OnAwake()
        {
            base.OnAwake();
            if (_jugSlot != null)
            {
                _jugSlot.OnContentsChanged += HandleSlotChanged;
                _jugSlot.SetPresenter(this);
            }
        }

        protected override void OnDestroyed()
        {
            if (_jugSlot != null)
            {
                _jugSlot.OnContentsChanged -= HandleSlotChanged;
            }

            base.OnDestroyed();
        }

        public override void OnStopServer()
        {
            // A cooler that leaves its floor takes the jug on it.
            if (InstanceFinder.IsServerStarted)
            {
                ItemLifecycle.ServerDeleteContents(gameObject);
            }

            base.OnStopServer();
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            return new IInteraction[]
            {
                new PlaceWaterJugInteraction(),
                new TakeWaterJugInteraction(),
                new FillFromCoolerInteraction(),
                new DrinkFromCoolerInteraction(),
            };
        }

        /// <summary>Server: sets the held jug in the socket.</summary>
        public bool ServerPlaceJug(Item item)
        {
            if (!CanWriteState || !AcceptsJug || item == null || !item.TryGetComponent(out WaterJug _))
            {
                return false;
            }

            AttachedContainer from = item.Container;
            if (from == null || !_jugSlot.TryFindPositionFor(item, out Vector2Int position))
            {
                return false;
            }

            return from.TransferItemToOther(item, position, _jugSlot);
        }

        /// <summary>Server: lifts the jug into <paramref name="hand"/>, which must be empty.</summary>
        public bool ServerTakeJugInto(Hand hand)
        {
            WaterJug jug = Jug;
            if (!CanWriteState || jug == null || hand == null || !hand.IsEmpty() || !jug.TryGetComponent(out Item item))
            {
                return false;
            }

            hand.Pickup(item);
            return hand.Container != null && hand.Container.ContainsItem(item);
        }

        // The jug stands on its head, as it is carried upright: the attachment offset sets only the position.
        public void Present(Item item, AttachedContainer from)
        {
            ItemPlacementApplier.PlaceAtOffset(_jugSlot, item);
            item.transform.localRotation = Quaternion.Euler(_jugRotation);
        }

        public void Release(Item item, AttachedContainer to) { }

        public bool Shows(Item item) => false;

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            SubstanceContainer vessel = Vessel;
            if (vessel == null)
            {
                sections.Add(new ExamineSection(ExamineText.Get(NoJugKey, NoJugFallback)));
                return;
            }

            (string key, string fallback) = SubstanceContainerExaminable.FillLine(
                SubstanceContainerExaminable.Band(vessel.CurrentVolumeMl, vessel.CapacityMl));
            sections.Add(new ExamineSection(ExamineText.Get(key, fallback)));
        }

        private void HandleSlotChanged(AttachedContainer container, Item oldItem, Item newItem, ContainerChangeType type)
        {
            _jug = JugIn(_jugSlot, type == ContainerChangeType.Remove ? oldItem : null);
        }

        private static WaterJug JugIn(AttachedContainer slot, Item leaving)
        {
            if (slot == null)
            {
                return null;
            }

            foreach (Item item in slot.Items)
            {
                if (item != null && item != leaving && item.TryGetComponent(out WaterJug jug))
                {
                    return jug;
                }
            }

            return null;
        }
    }
}
