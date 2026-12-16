using Cysharp.Threading.Tasks;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Core.WorldReadiness;
using SS3D.Logging;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Furniture;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using SS3D.Systems.WorldReadiness;
using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// Server-authoritative disposal network coordinator — owns pipe topology, routes items dropped
    /// into a chute, and ticks in-transit capsules along their route (design doc §3-§7).
    /// Mirrors <c>ElectricitySubSystem</c>/<c>AtmosSubSystem</c>'s role for their own networks.
    /// </summary>
    public sealed class DisposalSubSystem : NetworkSubSystem, IWorldReady
    {
        private DisposalNetworkRegistry _registry;
        private DisposalPipeObserver _observer;
        private TileMap _map;
        private CancellationTokenSource _readinessCts;

        /// <summary>A rider knocking about in the pipes is heard at most this often, seconds.</summary>
        private const float ClangEverySeconds = 1f;

        /// <summary>How far to the side of an open end or a unit things are thrown from, m, so they start clear of it.</summary>
        private const float ClearOfEnd = 0.75f;

        private readonly List<DisposalCapsule> _activeCapsules = new();

        /// <summary>Every body inside a unit or the pipes, by its network object id.</summary>
        // Every tick: a rider covers metres between the default sends.
        private readonly SyncDictionary<int, DisposalRide> _rides = new(new SyncTypeSettings(0f));

        /// <summary>This peer's holds on those bodies (<see cref="StowRegistry"/>).</summary>
        private readonly Dictionary<int, (GameObject Body, DisposalStow Stow)> _stows = new();

        /// <summary>Server: the unit each rider not yet flushed is in.</summary>
        private readonly Dictionary<int, DisposalUnit> _unitOf = new();

        private readonly Dictionary<int, float> _clangedAt = new();
        private readonly List<int> _ended = new();

        public event Action WhenReady;

        public bool IsReady { get; private set; }

        public DisposalNetworkRegistry Registry => _registry;

        /// <summary>
        /// Queue disposal topology mutations without rebuilding (bulk map import).
        /// Pair with <see cref="EndDeferredNetworkRebuild"/>.
        /// </summary>
        public void BeginDeferredNetworkRebuild()
        {
            if (_observer != null)
                _observer.SuspendRebuilds = true;
        }

        /// <summary>
        /// Drop queued per-tile rebuilds and rebuild the whole disposal topology once.
        /// </summary>
        public void EndDeferredNetworkRebuild()
        {
            if (_observer != null)
            {
                _observer.SuspendRebuilds = false;
                _observer.ClearPendingRebuilds();
            }

            if (_registry != null && _map != null)
                _registry.RebuildAll(_map);
        }

        public override void OnStartServer()
        {
            base.OnStartServer();

            _activeCapsules.Clear();
            _rides.Clear();
            _unitOf.Clear();

            if (SubSystems.TryGet(out WorldReadinessSubSystem readiness))
            {
                readiness.PhaseChanged += HandleReadinessPhaseChanged;
            }

            InitializeWhenMapReady().Forget();
        }

        private void HandleReadinessPhaseChanged(WorldReadyPhase phase)
        {
            if (phase != WorldReadyPhase.None || !IsServerInitialized)
            {
                return;
            }

            IsReady = false;
            _activeCapsules.Clear();
            _rides.Clear();
            _unitOf.Clear();
            InitializeWhenMapReady().Forget();
        }

        private async UniTaskVoid InitializeWhenMapReady()
        {
            _readinessCts?.Cancel();
            _readinessCts?.Dispose();
            _readinessCts = new CancellationTokenSource();
            CancellationToken ct = _readinessCts.Token;

            WorldReadinessSubSystem readiness = null;
            await UniTask.WaitUntil(() => SubSystems.TryGet(out readiness), cancellationToken: ct);
            await readiness.WaitUntilAsync(WorldReadyPhase.TileMapLoaded, ct);

            if (!IsServerInitialized || ct.IsCancellationRequested)
                return;

            TileSubSystem tileSubSystem = SubSystems.Get<TileSubSystem>();
            if (tileSubSystem?.CurrentMap == null)
                return;

            _map = tileSubSystem.CurrentMap;

            if (_registry == null)
            {
                _registry = new DisposalNetworkRegistry();
                _observer = new DisposalPipeObserver(_map, _registry, OnSegmentCut);
                tileSubSystem.RegisterTileMutationObserver(_observer);
            }

            _registry.RebuildAll(_map);

            IsReady = true;
            WhenReady?.Invoke();
            readiness.NotifyDisposalReady();

            Log.Information(this, $"Disposal network started with {_registry.NetworkCount} network(s).");
        }

        protected override void OnDestroyed()
        {
            _readinessCts?.Cancel();
            _readinessCts?.Dispose();
            _readinessCts = null;

            if (SubSystems.TryGet(out WorldReadinessSubSystem readiness))
            {
                readiness.PhaseChanged -= HandleReadinessPhaseChanged;
            }

            TileSubSystem tileSubSystem = SubSystems.Get<TileSubSystem>();
            if (_observer != null)
                tileSubSystem?.UnregisterTileMutationObserver(_observer);

            _observer = null;
            _registry = null;
            base.OnDestroyed();
        }

        private void Update()
        {
            if (!IsServerInitialized || _registry == null)
                return;

            _observer?.FlushPendingRebuilds();

            TickCapsules(Time.deltaTime);
            DropGoneRiders();
        }

        private void LateUpdate()
        {
            if (_rides.Count == 0 && _stows.Count == 0)
                return;

            ApplyStows();
            if (!IsServerInitialized)
                FollowRides(Time.deltaTime);
        }

        public override void OnStopNetwork()
        {
            base.OnStopNetwork();
            foreach ((GameObject body, DisposalStow _) in _stows.Values)
            {
                StowRegistry.Clear(body);
            }

            _stows.Clear();
        }

        private void TickCapsules(float deltaTime)
        {
            if (_activeCapsules.Count == 0)
                return;

            float distance = DisposalConstants.TransitSpeed * deltaTime;

            for (int i = _activeCapsules.Count - 1; i >= 0; i--)
            {
                DisposalCapsule capsule = _activeCapsules[i];
                bool arrived = capsule.Advance(distance);
                Vector3 position = capsule.CurrentPosition;
                if (capsule.Item != null)
                    capsule.Item.transform.position = position;

                if (capsule.Rider != null && TryGetId(capsule.Rider, out int id))
                {
                    StowRegistry.Place(capsule.Rider, position);
                    _rides[id] = new DisposalRide { Position = position, InPipe = true };
                }

                if (arrived)
                {
                    _activeCapsules.RemoveAt(i);
                    HandleArrival(capsule);
                }
            }
        }

        private void HandleArrival(DisposalCapsule capsule)
        {
            if (capsule.Destination is DisposalOutlet outlet && outlet != null)
            {
                // Stays inside the outlet until it throws it out.
                outlet.OnFlushArrived(capsule.Item, capsule.Rider, capsule.Air);
                return;
            }

            // An open end, a break, or another unit on the line: out it comes.
            Vector3 way = capsule.EndHeading;
            if (way == Vector3.zero || EndsAtUnit(capsule))
                way = DisposalEffects.AnyWay();

            DisposalEffects.Play(DisposalAudioTrackIds.OutletHiss, capsule.CurrentPosition);
            ServerLetOut(capsule.Item, capsule.Rider, capsule.Air, capsule.CurrentPosition + (way * ClearOfEnd), way);
        }

        private bool EndsAtUnit(DisposalCapsule capsule) =>
            _map != null && capsule.SegmentPath.Count > 0
            && DisposalPipeConnectivity.TryGetSegment(_map, capsule.SegmentPath[capsule.SegmentPath.Count - 1].Coord, out PlacedTileObject end)
            && DisposalPipeConnectionRule.TryGetDisposalElementAbovePipe(_map, end, out IDisposalElement element)
            && element is DisposalBin;

        /// <summary>
        /// Server: what left the pipes (or never got in) is thrown out at <paramref name="origin"/> along
        /// <paramref name="way"/>, and the flush's air with it.
        /// </summary>
        public void ServerLetOut(Item item, GameObject rider, DisposalAir air, Vector3 origin, Vector3 way)
        {
            if (item != null)
                DisposalEffects.Toss(item, origin, way);

            if (rider != null)
            {
                EndRide(rider);
                DisposalEffects.Toss(rider, origin, way);
            }

            DisposalTileAir.Release(origin, air);
        }

        /// <summary>Whether a disposal pipe runs under <paramref name="element"/>.</summary>
        public bool HasPipeUnder(IDisposalElement element) => TryGetPipeBelow(element, out _);

        /// <summary>
        /// Server: a unit's flush. Each thing goes to where it is tagged for, the main outlet failing that, the pipe's open
        /// end failing that, and straight back into the room when there is no pipe to go down (design disposal.md §2, §4).
        /// </summary>
        public void ServerFlush(DisposalUnit unit, IReadOnlyList<Item> items, IReadOnlyList<GameObject> riders, DisposalAir air)
        {
            if (!IsServerInitialized || unit == null)
                return;

            foreach (GameObject rider in riders)
            {
                if (TryGetId(rider, out int id))
                {
                    _unitOf.Remove(id);
                    _rides[id] = new DisposalRide { Position = unit.transform.position, InPipe = true };
                }
            }

            ApplyStows();

            if (_registry == null || _map == null || !TryGetPipeBelow(unit.Bin, out PlacedTileObject entry)
                || !TryGetNetwork(entry, out DisposalNetworkId networkId, out DisposalNetworkRecord network))
            {
                ThrowBack(unit, items, riders, air);
                return;
            }

            DisposalAir carried = air;
            List<Item> stuckItems = new();
            List<GameObject> stuckRiders = new();

            foreach (Item item in items)
            {
                Department tag = item.TryGetComponent(out DisposalTag label) ? label.Destination : Department.None;
                if (!TryRoute(entry, networkId, network, tag, out IDisposalElement destination, out List<PlacedTileObject> path))
                {
                    stuckItems.Add(item);
                    continue;
                }

                // Replicated on the item, so a late joiner sees it in the pipe too.
                item.SetHolder(ItemHolder.Transit);
                _activeCapsules.Add(new DisposalCapsule(item, null, carried, destination, networkId, path));
                carried = null;
            }

            foreach (GameObject rider in riders)
            {
                if (!TryRoute(entry, networkId, network, Department.None, out IDisposalElement destination, out List<PlacedTileObject> path))
                {
                    stuckRiders.Add(rider);
                    continue;
                }

                _activeCapsules.Add(new DisposalCapsule(null, rider, carried, destination, networkId, path));
                carried = null;
            }

            // An empty flush still sends its air down the pipe, and the outlet still hears it.
            if (carried != null && items.Count == 0 && riders.Count == 0
                && TryRoute(entry, networkId, network, Department.None, out IDisposalElement end, out List<PlacedTileObject> route))
            {
                _activeCapsules.Add(new DisposalCapsule(null, null, carried, end, networkId, route));
                carried = null;
            }

            ThrowBack(unit, stuckItems, stuckRiders, carried);
        }

        private void ThrowBack(DisposalUnit unit, IReadOnlyList<Item> items, IReadOnlyList<GameObject> riders, DisposalAir air)
        {
            Vector3 centre = unit.transform.position;
            foreach (Item item in items)
            {
                Vector3 way = DisposalEffects.AnyWay();
                ServerLetOut(item, null, null, centre + (way * ClearOfEnd) + (Vector3.up * 0.5f), way);
            }

            foreach (GameObject rider in riders)
            {
                Vector3 way = DisposalEffects.AnyWay();
                ServerLetOut(null, rider, null, centre + (way * ClearOfEnd), way);
            }

            DisposalTileAir.Release(centre, air);
        }

        /// <summary>The way to the outlet for <paramref name="tag"/>, else to the pipe's open end with no destination.</summary>
        private bool TryRoute(PlacedTileObject entry, DisposalNetworkId networkId, DisposalNetworkRecord network, Department tag,
            out IDisposalElement destination, out List<PlacedTileObject> path)
        {
            if (TryResolveDestination(network, tag, out destination)
                && DisposalPipeConnectivity.TryFindRoute(_map, entry, destination, out path))
            {
                return true;
            }

            destination = null;
            return DisposalPipeConnectivity.TryFindOpenEnd(_map, entry, out path);
        }

        private bool TryGetNetwork(PlacedTileObject entry, out DisposalNetworkId networkId, out DisposalNetworkRecord network)
        {
            DisposalSegmentKey key = DisposalSegmentKey.From(entry);

            // Rebuilt each flush: terminals go stale when an outlet is placed after the pipe formed.
            _registry.RebuildAround(_map, key.Coord);
            return _registry.TryGetNetworkForSegment(key, out networkId, out network);
        }

        private static bool TryGetId(GameObject body, out int id)
        {
            id = 0;
            if (body == null || !body.TryGetComponent(out NetworkObject networkObject))
                return false;

            id = networkObject.ObjectId;
            return true;
        }

        /// <summary>Server: <paramref name="body"/> goes inside <paramref name="unit"/>. False when it is stowed already.</summary>
        public bool ServerStow(GameObject body, DisposalUnit unit)
        {
            if (!IsServerInitialized || unit == null || !TryGetId(body, out int id) || _rides.ContainsKey(id)
                || StowRegistry.IsStowed(body))
            {
                return false;
            }

            _unitOf[id] = unit;
            _rides[id] = new DisposalRide { Position = unit.transform.position, InPipe = false };
            ApplyStows();
            StowRegistry.Place(body, unit.transform.position);
            return true;
        }

        /// <summary>Server: <paramref name="body"/> is no longer held; the caller puts it somewhere.</summary>
        public void EndRide(GameObject body)
        {
            if (!IsServerInitialized || !TryGetId(body, out int id))
                return;

            _rides.Remove(id);
            _unitOf.Remove(id);
            _clangedAt.Remove(id);
            ApplyStows();
        }

        /// <summary>The rider's owner is trying to get out (<see cref="DisposalStow"/>).</summary>
        public void RequestRiderOut(NetworkObject body)
        {
            if (IsServerInitialized)
                ServerRiderStruggles(body);
            else
                CmdRiderStruggles(body);
        }

        [AuthorityCheck(AuthorityKind.OwnerOfArgument)]
        [ServerRpc(RequireOwnership = false)]
        private void CmdRiderStruggles(NetworkObject body, NetworkConnection sender = null)
        {
            if (body != null && sender != null && body.Owner == sender)
                ServerRiderStruggles(body);
        }

        /// <summary>Out of a unit between flushes; in the pipes, only a clang for whoever is near (/tg/ relaymove).</summary>
        private void ServerRiderStruggles(NetworkObject body)
        {
            if (body == null || !_rides.TryGetValue(body.ObjectId, out DisposalRide ride))
                return;

            // Unconscious and dead bodies don't struggle.
            if (body.TryGetComponent(out Ragdoll ragdoll) && ragdoll.IsKnockedDown)
                return;

            if (ride.InPipe)
            {
                if (!_clangedAt.TryGetValue(body.ObjectId, out float at) || Time.time >= at + ClangEverySeconds)
                {
                    _clangedAt[body.ObjectId] = Time.time;
                    DisposalEffects.Play(DisposalAudioTrackIds.Clang, ride.Position);
                }

                return;
            }

            if (_unitOf.TryGetValue(body.ObjectId, out DisposalUnit unit) && unit != null)
                unit.ServerTryLetOut(body.gameObject);
        }

        private void DropGoneRiders()
        {
            if (_rides.Count == 0)
                return;

            _ended.Clear();
            foreach (KeyValuePair<int, DisposalRide> pair in _rides)
            {
                if (!ServerManager.Objects.Spawned.ContainsKey(pair.Key))
                    _ended.Add(pair.Key);
            }

            foreach (int id in _ended)
            {
                _rides.Remove(id);
                _unitOf.Remove(id);
            }
        }

        /// <summary>Every peer: holds each body the rides name, and lets go of those they no longer do.</summary>
        private void ApplyStows()
        {
            foreach (KeyValuePair<int, DisposalRide> pair in _rides)
            {
                if (_stows.TryGetValue(pair.Key, out (GameObject Body, DisposalStow Stow) held) && held.Body != null)
                {
                    held.Stow.InPipe = pair.Value.InPipe;
                    continue;
                }

                IReadOnlyDictionary<int, NetworkObject> spawned = IsServerInitialized
                    ? ServerManager.Objects.Spawned
                    : ClientManager.Objects.Spawned;
                if (!spawned.TryGetValue(pair.Key, out NetworkObject body) || body == null)
                    continue;

                DisposalStow stow = new(this, body) { InPipe = pair.Value.InPipe };
                _stows[pair.Key] = (body.gameObject, stow);
                StowRegistry.Set(body.gameObject, stow);
            }

            _ended.Clear();
            foreach (KeyValuePair<int, (GameObject Body, DisposalStow Stow)> pair in _stows)
            {
                if (!_rides.ContainsKey(pair.Key))
                    _ended.Add(pair.Key);
            }

            foreach (int id in _ended)
            {
                StowRegistry.Clear(_stows[id].Body);
                _stows.Remove(id);
            }
        }

        /// <summary>A client: each held body follows where the server says it is.</summary>
        private void FollowRides(float deltaTime)
        {
            foreach (KeyValuePair<int, (GameObject Body, DisposalStow Stow)> pair in _stows)
            {
                GameObject body = pair.Value.Body;
                if (body == null || !_rides.TryGetValue(pair.Key, out DisposalRide ride))
                    continue;

                // A ragdolled body's bones come from its own replicated timeline.
                if (body.TryGetComponent(out Ragdoll ragdoll) && ragdoll.IsKnockedDown)
                    continue;

                Vector3 at = body.transform.position;
                Vector3 next = (ride.Position - at).sqrMagnitude > 4f
                    ? ride.Position
                    : Vector3.MoveTowards(at, ride.Position, DisposalConstants.TransitSpeed * 1.5f * deltaTime);
                StowRegistry.Place(body, next);
            }
        }

        private static bool TryResolveDestination(DisposalNetworkRecord network, Department destinationTag, out IDisposalElement destination)
        {
            destination = null;
            IDisposalElement mainOutlet = null;

            foreach (IDisposalElement terminal in network.Terminals)
            {
                if (terminal is not DisposalOutlet outlet)
                    continue;

                if (destinationTag != Department.None && outlet.TargetDepartment == destinationTag)
                {
                    destination = outlet;
                    return true;
                }

                if (outlet.IsMainOutlet)
                    mainOutlet = outlet;
            }

            // No reachable outlet matches the tag (or it was untagged) — fall back to the main outlet (§4).
            destination = mainOutlet;
            return destination != null;
        }

        private bool TryGetPipeBelow(IDisposalElement element, out PlacedTileObject pipe)
        {
            pipe = null;
            if (_map == null || element == null || element.GameObject == null)
                return false;

            if (!_map.TryGetTileLocation(TileLayer.Disposal, element.GameObject.transform.position, out ITileLocation location))
                return false;

            if (!location.TryGetPlacedObject(out pipe, Direction.North))
                return false;

            return DisposalPipeConnectivity.ParticipatesInDisposalNetwork(pipe);
        }

        /// <summary>
        /// Pipe-cut sabotage (design doc §7): immediately spills any capsule that hasn't yet passed the
        /// cut segment, right where the cut happened — never a hidden roll.
        /// </summary>
        /// <summary>
        /// A pipe was cut: what is in that segment spills out there; what is still behind it comes out at the break when it
        /// gets there (design disposal.md §3).
        /// </summary>
        private void OnSegmentCut(PlacedTileObject cutSegment)
        {
            DisposalSegmentKey key = DisposalSegmentKey.From(cutSegment);
            Vector3 spillPosition = cutSegment.transform.position;

            for (int i = _activeCapsules.Count - 1; i >= 0; i--)
            {
                DisposalCapsule capsule = _activeCapsules[i];
                int index = capsule.IndexAhead(key);
                if (index < 0)
                    continue;

                if (index > capsule.CurrentSegmentIndex)
                {
                    capsule.EndAt(index);
                    continue;
                }

                _activeCapsules.RemoveAt(i);
                ServerLetOut(capsule.Item, capsule.Rider, capsule.Air, spillPosition, DisposalEffects.AnyWay());
            }
        }
    }
}
