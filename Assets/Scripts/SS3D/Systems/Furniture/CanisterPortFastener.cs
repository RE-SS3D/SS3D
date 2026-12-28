using FishNet.Object.Synchronizing;
using SS3D.Data.Generated;
using SS3D.Data.Persistence;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Atmospherics.Canisters;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Construction;
using SS3D.Systems.Engineering;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// A wrench fastens a canister standing on a connector port to it, and unfastens it again
    /// (atmospherics.md §6, /tg/ <c>portable_atmospherics.dm wrench_act</c>). Fastened, its gas is
    /// part of the line and it can't be dragged.
    /// </summary>
    [RequireComponent(typeof(GasCanister), typeof(Draggable))]
    public sealed class CanisterPortFastener : InteractionTargetNetworkBehaviour, IDragLock, IPersistentSetup
    {
        /// <summary>/tg/'s wrench on a portable machine is instant; a short delay reads better with the ratchet sound.</summary>
        public const float WrenchSeconds = 1f;

        private readonly SyncVar<bool> _fastened = new();
        private AtmosConnectorPort _port;

        public bool Fastened => _fastened.Value;

        public bool DragLocked => _fastened.Value;

        public string SetupKey => "canisterPort";

        /// <summary>The map under it: one dragged aboard a shuttle is still the station's until it is let go.</summary>
        private TileMap Map => TileMaps.MapUnder(GetComponent<PlacedTileObject>());

        private CanisterContents Contents => GetComponent<GasCanister>().Contents;

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            new IInteraction[] { new WrenchInteraction(this) };

        /// <summary>The free connector port under the canister, if it stands on one.</summary>
        public bool TryFindPort(TileMap map, out AtmosConnectorPort port)
        {
            port = null;
            if (map == null)
                return false;

            Vector2Int cell = TileRelocation.CellAt(map, transform.position);
            return map.TryGetTileLocation(TileLayer.PipeSurface, new Vector3(cell.x, 0f, cell.y), out ITileLocation location)
                && location.TryGetPlacedObject(out PlacedTileObject placed)
                && placed != null
                && placed.TryGetComponent(out port)
                && !port.IsOccupied;
        }

        /// <summary>Server: fastens to the port underneath, or lets go. False when it can't.</summary>
        public bool ServerSetFastened(TileMap map, bool fastened)
        {
            if ((NetworkObject != null && NetworkObject.IsSpawned && !IsServerInitialized) || fastened == _fastened.Value)
                return false;

            CanisterContents contents = Contents;
            if (contents == null)
                return false;

            if (fastened)
            {
                if (GetComponent<GasCanister>().IsBurst || GetComponent<Draggable>().Dragged || !TryFindPort(map, out AtmosConnectorPort port) || !port.ServerAttach(contents))
                    return false;

                _port = port;
                GetComponent<Draggable>().ServerStopSlide();
            }
            else
            {
                Release();
            }

            _fastened.Value = fastened;
            return true;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            GetComponent<GasCanister>().OnServerBurst += HandleBurst;
        }

        public override void OnStopServer()
        {
            GetComponent<GasCanister>().OnServerBurst -= HandleBurst;
            Release();
            base.OnStopServer();
        }

        public string CaptureSetup() => _fastened.Value ? JsonUtility.ToJson(new FastenSetup { fastened = true }) : null;

        public void RestoreSetup(string json)
        {
            FastenSetup setup = new();
            if (!string.IsNullOrEmpty(json))
                JsonUtility.FromJsonOverwrite(json, setup);

            ServerSetFastened(Map, setup.fastened);
        }

        // /tg/ canister_break() disconnects it; left on, the open shell would keep taking the line's gas.
        private void HandleBurst() => ServerSetFastened(Map, false);

        private void Release()
        {
            if (_port != null && Contents != null)
                _port.ServerDetach(Contents);

            _port = null;
        }

        [System.Serializable]
        private sealed class FastenSetup
        {
            public bool fastened;
        }

        private sealed class WrenchInteraction : DelayedInteraction, IInteraction, IToolInteraction, IHeldItemInteraction
        {
            private readonly CanisterPortFastener _fastener;
            private bool _fastening;

            public WrenchInteraction(CanisterPortFastener fastener)
            {
                _fastener = fastener;
                Delay = WrenchSeconds;
                CheckInterval = 0.1f;
            }

            public int Priority => 45;

            public override string GetName(InteractionEvent interactionEvent) =>
                _fastener.Fastened ? "Unfasten from port" : "Fasten to port";

            public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Wrench;

            public override bool CanInteract(InteractionEvent interactionEvent)
            {
                if (_fastener == null || !MaintenancePanel.IsHolding(interactionEvent, Items.Wrench)
                    || !InteractionExtensions.RangeCheck(interactionEvent))
                {
                    return false;
                }

                // Someone else finished first: don't undo their work.
                if (HasStarted && _fastening == _fastener.Fastened)
                    return false;

                return _fastener.Fastened || (!_fastener.GetComponent<GasCanister>().IsBurst && _fastener.TryFindPort(_fastener.Map, out _));
            }

            public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                _fastening = !_fastener.Fastened;
                ConstructionToolAudio.ServerPlayWrench(_fastener.transform.position);
                return base.Start(interactionEvent, reference);
            }

            public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference)
            {
            }

            protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (_fastener.ServerSetFastened(_fastener.Map, _fastening))
                    ConstructionToolAudio.ServerPlaySecured(_fastener.transform.position);
            }
        }
    }
}
