using System.Collections;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.WorldReadiness;
using SS3D.Data.Generated;
using SS3D.Data.Persistence;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Atmospherics.Canisters;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Construction;
using SS3D.Systems.Engineering;
using SS3D.Systems.Examine;
using SS3D.Systems.Tile;
using SS3D.Systems.WorldReadiness;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// A wrench fastens a canister standing on a connector port to it, and unfastens it again
    /// (atmospherics.md §6, /tg/ <c>portable_atmospherics.dm wrench_act</c>). Fastened, its gas is
    /// part of the line and it can't be dragged. The server slides it onto the port's middle, and the port's collar comes up
    /// round its foot, which is how it shows (/tg/'s <c>can-connector</c> overlay). It stands on the port's plate, not in it,
    /// fastened or not (<see cref="PortSeat"/>).
    /// </summary>
    [RequireComponent(typeof(GasCanister), typeof(Draggable))]
    public sealed class CanisterPortFastener : InteractionTargetNetworkBehaviour, IDragLock, IPersistentSetup, IExamineContentProvider,
        ITileMutationObserver
    {
        /// <summary>/tg/'s wrench on a portable machine is instant; a short delay reads better with the ratchet sound.</summary>
        public const float WrenchSeconds = 1f;

        /// <summary>How long the canister takes to slide onto the port's middle.</summary>
        public const float SlideSeconds = 0.45f;

        /// <summary>A port further off than this doesn't touch the canister's foot, m.</summary>
        private const float PortReach = 1.5f;

        private const float CollarSeconds = 0.25f;

        /// <summary>How far down the collar starts, inside the port's plate, m.</summary>
        private const float CollarDepth = 0.2f;

        [SerializeField, Tooltip("The port's collar round the canister's foot, shown while it is fastened.")]
        private Transform _collar;

        private readonly SyncVar<bool> _fastened = new();
        private AtmosConnectorPort _port;
        private Coroutine _slide;
        private Coroutine _collarMove;
        private readonly CollarRaise _raise = new();
        private TileMapRegistry _maps;
        private bool _lifted;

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

            return TryGetPort(map, TileRelocation.CellAt(map, transform.position), out port) && !port.IsOccupied;
        }

        /// <summary>
        /// Server: fastens to the port underneath, or lets go. False when it can't. It slides onto the port's middle, or stands
        /// there <paramref name="atOnce"/> (a loaded map).
        /// </summary>
        public bool ServerSetFastened(TileMap map, bool fastened, bool atOnce = false)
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
                _lifted = true;
                if (atOnce || !isActiveAndEnabled || !IsServerInitialized)
                    transform.position = SeatOn(port);
                else
                    _slide = StartCoroutine(SlideOnto(port));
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
            GetComponent<Draggable>().ServerMoved += StandOnPort;
            if (SubSystems.TryGet(out TileSubSystem tiles))
            {
                _maps = tiles.Maps;
                _maps.AddObserver(this);
            }

            StandOnceLoaded().Forget();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            _fastened.OnChange += HandleFastenedChanged;
            _raise.Place(_fastened.Value);
            ShowCollar(_raise.Height);
        }

        public override void OnStopClient()
        {
            _fastened.OnChange -= HandleFastenedChanged;
            StopCollar();
            base.OnStopClient();
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (_fastened.Value)
                sections.Add(new ExamineSection(ExamineText.Get(ExamineCanisterKeys.Fastened, ExamineCanisterKeys.FastenedFallback)));
        }

        public override void OnStopServer()
        {
            GetComponent<GasCanister>().OnServerBurst -= HandleBurst;
            GetComponent<Draggable>().ServerMoved -= StandOnPort;
            _maps?.RemoveObserver(this);
            _maps = null;
            Release();
            base.OnStopServer();
        }

        public void OnTilePlaced(ITileOccupant occupant, TileCoord coord) => StandAgainBy(occupant);

        public void OnTileCleared(ITileOccupant occupant, TileCoord coord, TileLayer layer) => StandAgainBy(occupant);

        public void OnChunkCreated(TileChunkRef chunk)
        {
        }

        public void OnTileStateChanged(TileCoord coord)
        {
        }

        public string CaptureSetup() => _fastened.Value ? JsonUtility.ToJson(new FastenSetup { fastened = true }) : null;

        public void RestoreSetup(string json)
        {
            FastenSetup setup = new();
            if (!string.IsNullOrEmpty(json))
                JsonUtility.FromJsonOverwrite(json, setup);

            ServerSetFastened(Map, setup.fastened, atOnce: true);
        }

        // /tg/ canister_break() disconnects it; left on, the open shell would keep taking the line's gas.
        private void HandleBurst() => ServerSetFastened(Map, false);

        private static bool TryGetPort(TileMap map, Vector2Int cell, out AtmosConnectorPort port)
        {
            port = null;
            return map.TryGetTileLocation(TileLayer.PipeSurface, new Vector3(cell.x, 0f, cell.y), out ITileLocation location)
                && location.TryGetPlacedObject(out PlacedTileObject placed)
                && placed != null
                && placed.TryGetComponent(out port);
        }

        // By the map: on a host, FishNet keeps a port taken up alive a little longer.
        private bool IsOnItsTile(AtmosConnectorPort port)
        {
            TileMap map = Map;
            return port != null && map != null && TryGetPort(map, TileRelocation.CellAt(map, port.transform.position), out AtmosConnectorPort there)
                && there == port;
        }

        private static Vector3 SeatOn(AtmosConnectorPort port) => port.transform.position + (Vector3.up * PortSeat.PlateHeight);

        // One placed on a port, not dragged there: the map may put the port down after it.
        private async UniTaskVoid StandOnceLoaded()
        {
            await UniTask.NextFrame(destroyCancellationToken);
            if (SubSystems.TryGet(out WorldReadinessSubSystem world))
                await world.WaitUntilAsync(WorldReadyPhase.TileMapLoaded, destroyCancellationToken);

            if (IsServerInitialized)
                StandOnPort();
        }

        // A port put down or taken up under it or beside it, as in the map editor.
        private void StandAgainBy(ITileOccupant occupant)
        {
            if (isActiveAndEnabled && occupant is PlacedTileObject placed && placed.TryGetComponent(out AtmosConnectorPort _)
                && (placed.transform.position - transform.position).sqrMagnitude < PortReach * PortReach)
            {
                StartCoroutine(StandAgain());
            }
        }

        private IEnumerator StandAgain()
        {
            // One taken up is still on its tile while the map says so.
            yield return null;
            if (!IsServerInitialized)
                yield break;

            if (_fastened.Value && !IsOnItsTile(_port))
                ServerSetFastened(Map, false);

            StandOnPort();
        }

        /// <summary>Server: puts a loose canister on the plate of a port it stands over, or back on the floor beside one.</summary>
        private void StandOnPort()
        {
            TileMap map = Map;
            if (_fastened.Value || map == null)
                return;

            // Its foot meets a port's before its middle is on that tile.
            Vector2Int cell = TileRelocation.CellAt(map, transform.position);
            float lift = 0f;
            for (int x = -1; x <= 1; x++)
            {
                for (int z = -1; z <= 1; z++)
                {
                    if (TryGetPort(map, cell + new Vector2Int(x, z), out AtmosConnectorPort port))
                        lift = Mathf.Max(lift, PortSeat.Lift(port.transform.InverseTransformPoint(transform.position)));
                }
            }

            if (lift <= 0f && !_lifted)
                return;

            _lifted = lift > 0f;
            Vector3 at = transform.position;
            at.y = map.Frame.ToWorld(new Vector3(cell.x, lift, cell.y)).y;
            transform.position = at;
        }

        // Relative to the port, so it holds aboard a shuttle under way.
        private IEnumerator SlideOnto(AtmosConnectorPort port)
        {
            Vector3 from = transform.position - port.transform.position;
            for (float seconds = 0f; seconds < SlideSeconds && port != null; seconds += Time.deltaTime)
            {
                transform.position = port.transform.position
                    + Vector3.Lerp(from, Vector3.up * PortSeat.PlateHeight, Mathf.SmoothStep(0f, 1f, seconds / SlideSeconds));
                yield return null;
            }

            if (port != null)
                transform.position = SeatOn(port);

            _slide = null;
        }

        private void HandleFastenedChanged(bool before, bool now, bool asServer)
        {
            // The host hears it twice, as the server and as a client.
            if (asServer)
                return;

            // FishNet tells the spawn value again after OnStartClient, which placed the collar for it.
            if (!_raise.TryTurn(now))
                return;

            StopCollar();
            _collarMove = StartCoroutine(MoveCollar());
        }

        private void StopCollar()
        {
            if (_collarMove != null)
                StopCoroutine(_collarMove);

            _collarMove = null;
        }

        private IEnumerator MoveCollar()
        {
            if (_raise.Up)
                yield return new WaitForSeconds(SlideSeconds);

            for (float seconds = 0f; seconds < CollarSeconds; seconds += Time.deltaTime)
            {
                ShowCollar(_raise.Advance(seconds / CollarSeconds));
                yield return null;
            }

            ShowCollar(_raise.Advance(1f));
            _collarMove = null;
        }

        private void ShowCollar(float raised)
        {
            if (_collar == null)
                return;

            _collar.localPosition = Vector3.down * (CollarDepth * (1f - raised));
            _collar.gameObject.SetActive(raised > 0f);
        }

        private void Release()
        {
            if (_slide != null)
                StopCoroutine(_slide);

            _slide = null;
            // Also from a port that is gone, or its gas would still count as a line's.
            if (_port is not null && Contents != null)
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
