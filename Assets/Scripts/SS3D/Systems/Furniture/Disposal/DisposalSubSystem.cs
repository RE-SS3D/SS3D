using Cysharp.Threading.Tasks;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Core.WorldReadiness;
using SS3D.Interactions;
using SS3D.Logging;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Furniture;
using SS3D.Systems.Furniture.TrashRoom;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.ScreenEffects;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using SS3D.Systems.WorldReadiness;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// The server side of the pipes: moves what a flush sends from one pipe to the next, as each piece directs
    /// (/tg/ <c>holder.dm</c>), lets it out where the run ends, and keeps every peer's hold on the bodies inside.
    /// There is no network or planned route: the pipes are read as they are when the load gets there.
    /// </summary>
    public sealed class DisposalSubSystem : NetworkSubSystem, IWorldReady
    {
        /// <summary>Pipes a load may pass before it stops where it is (/tg/ <c>count</c>): a loop.</summary>
        private const int MaxPipes = 1000;

        /// <summary>How long forcing a way out of a stopped load takes, and the bruises each body in it gets (/tg/
        /// <c>struggle_free</c>).</summary>
        private const float StruggleSeconds = 20f;
        private const float StruggleBruteMin = 5f;
        private const float StruggleBruteMax = 15f;

        /// <summary>How far things are thrown, tiles: out of a broken pipe, and out of a unit (/tg/ <c>pipe.dm</c>, <c>eject.dm</c>).</summary>
        private const float PipeThrow = 10f;

        private const float UnitThrow = 3f;

        /// <summary>One item after another onto a conveyor belt, where they pass through each other.</summary>
        private const float LaySeconds = 0.12f;

        private DisposalPipeObserver _observer;
        private CancellationTokenSource _readinessCts;

        /// <summary>A rider knocking about in the pipes is heard at most this often, seconds.</summary>
        private const float ClangEverySeconds = 1f;

        /// <summary>How far to the side of a unit things are thrown from, m, so they start clear of it.</summary>
        private const float ClearOfEnd = 0.75f;

        private readonly List<DisposalCapsule> _activeCapsules = new();

        /// <summary>Server: loads that stopped, lying in their pipe until something moves them.</summary>
        private readonly List<DisposalCapsule> _stoppedCapsules = new();

        /// <summary>Server: when each rider forcing a way out gets there, by network object id.</summary>
        private readonly Dictionary<int, float> _struggleEnds = new();

        /// <summary>Every body inside a unit or the pipes, by its network object id.</summary>
        // Every tick: a rider covers metres between the default sends.
        private readonly SyncDictionary<int, DisposalRide> _rides = new(new SyncTypeSettings(0f));

        /// <summary>This peer's holds on those bodies (<see cref="StowRegistry"/>).</summary>
        private readonly Dictionary<int, (GameObject Body, DisposalStow Stow)> _stows = new();

        private bool _enclosed;

        /// <summary>Server: the unit each rider not yet flushed is in.</summary>
        private readonly Dictionary<int, DisposalUnit> _unitOf = new();

        private readonly Dictionary<int, float> _clangedAt = new();
        private readonly List<int> _ended = new();

        /// <summary>Server: the trash room's launches.</summary>
        internal LaunchSequences Launches { get; } = new();

        public event Action WhenReady;

        public bool IsReady { get; private set; }

        public override void OnStartServer()
        {
            base.OnStartServer();

            ForgetLoads();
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
            ForgetLoads();
            _rides.Clear();
            _unitOf.Clear();
            InitializeWhenMapReady().Forget();
        }

        private void ForgetLoads()
        {
            _activeCapsules.Clear();
            _stoppedCapsules.Clear();
            _struggleEnds.Clear();
            Launches.Clear();
        }

        private async UniTaskVoid InitializeWhenMapReady()
        {
            _readinessCts?.Cancel();
            _readinessCts?.Dispose();
            _readinessCts = new CancellationTokenSource();
            CancellationToken ct = _readinessCts.Token;

            WorldReadinessSubSystem readiness = await SubSystems.WaitForRegistered<WorldReadinessSubSystem>(ct);
            await readiness.WaitUntilAsync(WorldReadyPhase.TileMapLoaded, ct);

            if (!IsServerInitialized || ct.IsCancellationRequested)
                return;

            TileSubSystem tileSubSystem = SubSystems.Get<TileSubSystem>();
            if (tileSubSystem?.CurrentMap == null)
                return;

            if (_observer == null)
            {
                _observer = new DisposalPipeObserver(OnSegmentCut);
                tileSubSystem.Maps.AddObserver(_observer);
            }

            IsReady = true;
            WhenReady?.Invoke();
            readiness.NotifyDisposalReady();

            Log.Information(this, "Disposal pipes ready.");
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
                tileSubSystem?.Maps.RemoveObserver(_observer);

            _observer = null;
            base.OnDestroyed();
        }

        private void Update()
        {
            if (!IsServerInitialized || !IsReady)
                return;

            LetOutOfGoneGrids(_activeCapsules);
            LetOutOfGoneGrids(_stoppedCapsules);
            TickCapsules(Time.deltaTime);
            TickStruggles();
            DropGoneRiders();
            Launches.Tick();
        }

        private void LateUpdate()
        {
            if (_rides.Count == 0 && _stows.Count == 0)
                return;

            ApplyStows();
            foreach ((GameObject body, DisposalStow _) in _stows.Values)
            {
                StowRegistry.Refresh(body);
            }
        }

        public override void OnStopNetwork()
        {
            base.OnStopNetwork();
            foreach ((GameObject body, DisposalStow _) in _stows.Values)
            {
                StowRegistry.Clear(body);
            }

            _stows.Clear();
            ShowEnclosure();
        }

        /// <summary>A shuttle taken out of play takes its pipes along, not what is in them.</summary>
        private void LetOutOfGoneGrids(List<DisposalCapsule> loads)
        {
            for (int i = loads.Count - 1; i >= 0; i--)
            {
                DisposalCapsule load = loads[i];
                if (TileMaps.MapWithId(load.Cell.MapId) != null)
                    continue;

                loads.RemoveAt(i);
                ServerLetOut(load.Items, load.Riders, load.Air, load.CarriedTo, Vector3.zero, 0f, load.Freight);
            }
        }

        private void TickCapsules(float deltaTime)
        {
            // A stopped load moves only when its shuttle does.
            foreach (DisposalCapsule stopped in _stoppedCapsules)
            {
                if (stopped.CurrentPosition != stopped.CarriedTo)
                    Carry(stopped);
            }

            if (_activeCapsules.Count == 0)
                return;

            float distance = DisposalConstants.TransitSpeed * deltaTime;

            for (int i = _activeCapsules.Count - 1; i >= 0; i--)
            {
                DisposalCapsule capsule = _activeCapsules[i];
                capsule.Progress += distance;
                bool left = false;
                while (!left && capsule.Progress >= 1f)
                {
                    capsule.Progress -= 1f;
                    left = Arrive(capsule);
                }

                if (left)
                    _activeCapsules.RemoveAt(i);
                else
                    Carry(capsule);
            }
        }

        private void Carry(DisposalCapsule capsule)
        {
            Vector3 position = capsule.CurrentPosition;
            capsule.CarriedTo = position;
            foreach (Item item in capsule.Items)
            {
                if (item != null)
                    item.transform.position = position;
            }

            foreach (FurnitureParcel furniture in capsule.Freight)
            {
                if (furniture != null)
                    furniture.ServerCarry(position);
            }

            foreach (GameObject rider in capsule.Riders)
            {
                if (rider != null && TryGetId(rider, out int id))
                {
                    StowRegistry.Carry(rider, position);
                    _rides[id] = new DisposalRide { Position = position, InPipe = true };
                }
            }
        }

        /// <summary>The load reaches the next tile. True when it is out of the pipes.</summary>
        private bool Arrive(DisposalCapsule capsule)
        {
            TileCoord next = DisposalCapsule.Step(capsule.Cell, capsule.Heading);
            if (!TryGetPipe(next, out DisposalPipeAdjacencyConnector pipe)
                || !DisposalPipeRouting.Has(pipe.Ends, TileHelper.GetOpposite(capsule.Heading)))
            {
                // The pipe was cut or changed since the load set off.
                Spill(capsule, capsule.Cell, capsule.Heading);
                return true;
            }

            capsule.Cell = next;
            DisposalCapsule stopped = _stoppedCapsules.Find(load => load.Cell == next);
            if (stopped != null)
            {
                // /tg/ transfer_to_dir: one with a body in it takes the newcomer and stays; anything else is pushed along.
                if (stopped.Riders.Count > 0)
                {
                    stopped.Absorb(capsule);
                    Carry(stopped);
                    return true;
                }

                _stoppedCapsules.Remove(stopped);
                capsule.Absorb(stopped);
            }

            return PassThrough(capsule, pipe);
        }

        /// <summary>Picks the way on from the piece the load is in. True when it leaves the moving loads there.</summary>
        private bool PassThrough(DisposalCapsule capsule, DisposalPipeAdjacencyConnector pipe)
        {
            if (pipe.VerticalConnection
                && DisposalPipeConnectionRule.TryGetDisposalElementAbovePipe(TileMaps.MapOf(pipe.PlacedObject), pipe.PlacedObject, out IDisposalElement machine))
            {
                Deliver(capsule, machine);
                return true;
            }

            capsule.Passed++;
            if (capsule.Passed > MaxPipes)
            {
                Stop(capsule);
                return true;
            }

            if (!DisposalPipeRouting.TryExit(pipe.Kind, pipe.FacingDirection, pipe.Ends, capsule.Heading,
                    pipe.TakesAside(capsule.Destination, capsule.Wrapped), UnityEngine.Random.value < 0.5f, out Direction exit))
            {
                Spill(capsule, capsule.Cell, capsule.Heading);
                return true;
            }

            capsule.Heading = exit;
            if (Joins(DisposalCapsule.Step(capsule.Cell, exit), exit))
                return false;

            Spill(capsule, capsule.Cell, exit);
            return true;
        }

        /// <summary>A load that has run too far stays in the pipe it is in (/tg/ <c>movement_stop</c>).</summary>
        private void Stop(DisposalCapsule capsule)
        {
            capsule.Progress = 0f;
            _stoppedCapsules.Add(capsule);
            Carry(capsule);
            foreach (GameObject rider in capsule.Riders)
            {
                if (rider != null && rider.TryGetComponent(out NetworkObject body))
                {
                    DisposalBuilding.Tell(ActionMessageKeys.DisposalStopped, body);
                }
            }
        }

        private DisposalCapsule StoppedLoadOf(GameObject rider) =>
            _stoppedCapsules.Find(load => Holds(load, rider));

        private static bool Holds(DisposalCapsule load, GameObject rider)
        {
            foreach (GameObject held in load.Riders)
            {
                if (held == rider)
                {
                    return true;
                }
            }

            return false;
        }

        private void ServerStartStruggle(NetworkObject body, Vector3 at)
        {
            if (_struggleEnds.ContainsKey(body.ObjectId))
                return;

            _struggleEnds[body.ObjectId] = Time.time + StruggleSeconds;
            DisposalEffects.Play(DisposalAudioTrackIds.Pry, at);
            DisposalBuilding.Tell(ActionMessageKeys.DisposalStruggle, body);
            if (body.Owner.IsActive)
                TargetStruggle(body.Owner, at, StruggleSeconds);
        }

        /// <summary>One struggle that is over is dealt with each frame: given up, or through.</summary>
        private void TickStruggles()
        {
            foreach (KeyValuePair<int, float> pair in _struggleEnds)
            {
                NetworkObject body = ServerManager.Objects.Spawned.TryGetValue(pair.Key, out NetworkObject spawned) ? spawned : null;
                DisposalCapsule load = body != null ? StoppedLoadOf(body.gameObject) : null;
                bool down = body != null && body.TryGetComponent(out Ragdoll ragdoll) && ragdoll.IsKnockedDown;
                bool givenUp = load == null || down;
                if (!givenUp && Time.time < pair.Value)
                    continue;

                _struggleEnds.Remove(pair.Key);
                if (body != null && body.Owner.IsActive)
                    TargetStruggleOver(body.Owner, !givenUp);

                if (!givenUp)
                    ServerBreakOut(load);

                // The list changed under the loop: the rest wait a frame.
                return;
            }
        }

        /// <summary>
        /// /tg/ <c>struggle_free</c>: everyone in the load is bruised and the pipe gives way, leaving its stubs and spilling
        /// what it held.
        /// </summary>
        private void ServerBreakOut(DisposalCapsule load)
        {
            foreach (GameObject rider in load.Riders)
            {
                if (rider != null && rider.TryGetComponent(out HumanHealthController health))
                    health.ApplyDamage(BodyZone.Chest, UnityEngine.Random.Range(StruggleBruteMin, StruggleBruteMax), 0f);
            }

            if (!TryGetPipe(load.Cell, out DisposalPipeAdjacencyConnector pipe))
                return;

            Direction placed = pipe.PlacedObject.Direction;
            ((IStructuralBreak)pipe).ServerBrokenByDamage();
            // Taking the pipe off the map spills the load (OnSegmentCut).
            DisposalBuilding.TryClear(load.Cell, TileLayer.Disposal, placed);
        }

        [TargetRpc]
        private void TargetStruggle(NetworkConnection owner, Vector3 at, float seconds) =>
            DelayedProgressFeedback.Begin(DelayedProgressFeedback.KeyFor(transform), null, at, seconds);

        [TargetRpc]
        private void TargetStruggleOver(NetworkConnection owner, bool through)
        {
            int key = DelayedProgressFeedback.KeyFor(transform);
            if (through && DelayedProgressFeedback.TryGetRunning(key, out int ring))
                DelayedProgressFeedback.Complete(ring);
            else
                DelayedProgressFeedback.Clear(key);
        }

        private bool Joins(TileCoord cell, Direction heading) =>
            TryGetPipe(cell, out DisposalPipeAdjacencyConnector pipe)
            && DisposalPipeRouting.Has(pipe.Ends, TileHelper.GetOpposite(heading));

        private bool TryGetPipe(TileCoord cell, out DisposalPipeAdjacencyConnector pipe)
        {
            pipe = null;
            return DisposalBuilding.TryGet(cell, TileLayer.Disposal, out PlacedTileObject placed)
                && placed.TryGetComponent(out pipe);
        }

        /// <summary>An outlet keeps the load until it throws it; a unit on the line spits it straight back out.</summary>
        private void Deliver(DisposalCapsule capsule, IDisposalElement machine)
        {
            if (machine is DisposalOutlet outlet && outlet != null)
            {
                outlet.OnFlushArrived(capsule.Items, capsule.Riders, capsule.Air, capsule.Freight);
                return;
            }

            DisposalEffects.Play(DisposalAudioTrackIds.OutletHiss, machine.GameObject.transform.position);
            Transform back = machine.GameObject.transform;
            ThrowBack(back.position, capsule.Items, capsule.Riders, capsule.Air, capsule.Freight, back.forward);
        }

        /// <summary>Out of the end of a run, or a break: thrown the way it was going.</summary>
        private void Spill(DisposalCapsule capsule, TileCoord cell, Direction heading)
        {
            Vector3 way = (DisposalCapsule.World(DisposalCapsule.Step(cell, heading)) - DisposalCapsule.World(cell)).normalized;
            Vector3 origin = DisposalCapsule.World(cell);
            DisposalEffects.Play(DisposalAudioTrackIds.OutletHiss, origin);
            // /tg/ pops the floor tile over the pipe the load bursts out of.
            DisposalBuilding.TryPopFloor(cell);
            ServerLetOut(capsule.Items, capsule.Riders, capsule.Air, origin, way, PipeThrow, capsule.Freight);
        }

        /// <summary>
        /// Server: what left the pipes is thrown <paramref name="tiles"/> from <paramref name="origin"/> along
        /// <paramref name="way"/>, and the flush's air comes with it. With <paramref name="beltsOf"/>, a map, items are laid on a
        /// conveyor belt at the origin instead, if one is there.
        /// </summary>
        public void ServerLetOut(IReadOnlyList<Item> items, IReadOnlyList<GameObject> riders, DisposalAir air,
            Vector3 origin, Vector3 way, float tiles, IReadOnlyList<FurnitureParcel> freight = null, int? beltsOf = null)
        {
            foreach (FurnitureParcel furniture in freight ?? System.Array.Empty<FurnitureParcel>())
            {
                // Onto the tile ahead of where the rest comes out, and on from there.
                if (furniture != null)
                    furniture.ServerLetOut(origin + (way * 0.15f), way, tiles - 1f);
            }

            SpitOut(items, item => beltsOf.HasValue && BeltRide.ServerLay(item, origin, beltsOf.Value)
                ? LaySeconds : DisposalEffects.Toss(item, origin, way, tiles));

            foreach (GameObject rider in riders)
            {
                if (rider != null)
                {
                    EndRide(rider);
                    DisposalEffects.Toss(rider, origin, way, tiles);
                }
            }

            DisposalTileAir.Release(origin, air);
        }

        /// <summary>Whether a disposal pipe's trunk is under <paramref name="element"/>.</summary>
        public bool HasPipeUnder(IDisposalElement element) => TryGetTrunk(element, out _, out _);

        private bool TryGetTrunk(IDisposalElement element, out DisposalPipeAdjacencyConnector trunk, out TileCoord cell)
        {
            trunk = null;
            cell = default;
            if (element == null || element.GameObject == null)
                return false;

            cell = TileMaps.TileOf(element.GameObject.transform);
            return TryGetPipe(cell, out trunk) && trunk.VerticalConnection;
        }

        /// <summary>Server: hides an item a chute holds that fits no container, until it goes down the pipes.</summary>
        public void ServerHold(Item item)
        {
            if (this.RefuseOnClient()) return;
            if (IsServerInitialized)
            {
                item.SetHolder(ItemHolder.Transit);
            }
        }

        /// <summary>
        /// Server: a unit's flush. Everything leaves together down the pipe (/tg/ one holder for one flush), or comes
        /// straight back into the room when the unit sits on no trunk.
        /// </summary>
        public void ServerFlush(DisposalUnit unit, IReadOnlyList<Item> items, IReadOnlyList<GameObject> riders, DisposalAir air,
            IReadOnlyList<FurnitureParcel> freight = null)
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

            if (!TryGetTrunk(unit.Bin, out DisposalPipeAdjacencyConnector trunk, out TileCoord cell))
            {
                ThrowBack(unit.transform.position, items, riders, air, freight, unit.transform.forward);
                return;
            }

            // Replicated on the item, so a late joiner sees it in the pipe too.
            foreach (Item item in items)
            {
                item.SetHolder(ItemHolder.Transit);
            }

            // One flush, one destination: the last parcel put in decides for the whole load, tagged or not. A load with a
            // body in it follows no tag (/tg/ hasmob).
            DisposalDestination destination = DisposalDestination.Disposals;
            bool wrapped = false;
            foreach (Item item in items)
            {
                if (item.TryGetComponent(out IDisposalDelivery parcel))
                {
                    wrapped = true;
                    if (riders.Count == 0)
                    {
                        destination = parcel.Destination;
                    }
                }
            }

            foreach (FurnitureParcel furniture in freight ?? System.Array.Empty<FurnitureParcel>())
            {
                if (furniture != null && furniture.Wrapped)
                {
                    wrapped = true;
                    if (riders.Count == 0)
                    {
                        destination = furniture.Destination;
                    }
                }
            }

            DisposalCapsule capsule = new(items, riders, air, destination, wrapped, cell, trunk.FacingDirection, freight);
            if (Joins(DisposalCapsule.Step(cell, capsule.Heading), capsule.Heading))
                _activeCapsules.Add(capsule);
            else
                Spill(capsule, cell, capsule.Heading);
        }

        private void ThrowBack(Vector3 centre, IReadOnlyList<Item> items, IReadOnlyList<GameObject> riders, DisposalAir air,
            IReadOnlyList<FurnitureParcel> freight, Vector3 front)
        {
            // Too big to scatter: back out the way a chute took it in.
            foreach (FurnitureParcel furniture in freight ?? System.Array.Empty<FurnitureParcel>())
            {
                if (furniture != null)
                    furniture.ServerLetOut(centre + front, front, 0f);
            }

            SpitOut(items, item =>
            {
                Vector3 way = DisposalEffects.AnyWay();
                return DisposalEffects.Toss(item, centre + (way * ClearOfEnd) + (Vector3.up * 0.5f), way, UnitThrow);
            });

            foreach (GameObject rider in riders)
            {
                if (rider != null)
                {
                    Vector3 way = DisposalEffects.AnyWay();
                    EndRide(rider);
                    DisposalEffects.Toss(rider, centre + (way * ClearOfEnd), way, UnitThrow);
                }
            }

            DisposalTileAir.Release(centre, air);
        }

        /// <summary>
        /// Server: <paramref name="items"/> come out one behind the other, the next once <paramref name="toss"/>'s last
        /// has cleared the spot. All at once they would start inside each other, and physics would fling them apart.
        /// </summary>
        private void SpitOut(IReadOnlyList<Item> items, Func<Item, float> toss)
        {
            List<Item> waiting = new(items.Count);
            foreach (Item item in items)
            {
                if (item != null)
                {
                    // Out of sight until its turn.
                    item.SetHolder(ItemHolder.Transit);
                    waiting.Add(item);
                }
            }

            StartCoroutine(SpitInTurn(waiting, toss));
        }

        private static IEnumerator SpitInTurn(List<Item> waiting, Func<Item, float> toss)
        {
            foreach (Item item in waiting)
            {
                if (item != null)
                {
                    yield return new WaitForSeconds(toss(item));
                }
            }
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
                bool stopped = StoppedLoadOf(body.gameObject) != null;
                bool first = !_clangedAt.TryGetValue(body.ObjectId, out float at);
                if (first || Time.time >= at + ClangEverySeconds)
                {
                    // Once a ride, while it is still moving: no grip to push from.
                    if (first && !stopped)
                        DisposalBuilding.Warn(ActionMessageKeys.DisposalSlid, body);

                    _clangedAt[body.ObjectId] = Time.time;
                    DisposalEffects.Play(DisposalAudioTrackIds.Clang, ride.Position);
                }

                if (stopped)
                    ServerStartStruggle(body, ride.Position);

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
                    held.Stow.Position = pair.Value.Position;
                    continue;
                }

                IReadOnlyDictionary<int, NetworkObject> spawned = IsServerInitialized
                    ? ServerManager.Objects.Spawned
                    : ClientManager.Objects.Spawned;
                if (!spawned.TryGetValue(pair.Key, out NetworkObject body) || body == null)
                    continue;

                DisposalStow stow = new(this, body) { InPipe = pair.Value.InPipe, Position = pair.Value.Position };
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

            ShowEnclosure();
        }

        /// <summary>This peer's own body shut in a unit sees only a little round it (/tg/).</summary>
        private void ShowEnclosure()
        {
            bool enclosed = false;
            foreach ((GameObject body, DisposalStow stow) in _stows.Values)
            {
                enclosed |= !stow.InPipe && body != null && body.TryGetComponent(out NetworkObject networkObject)
                    && networkObject.IsOwner;
            }

            if (enclosed != _enclosed && SubSystems.TryGet(out ScreenEffectsSubSystem effects))
            {
                _enclosed = enclosed;
                effects.SetEffect(ScreenEffectType.Enclosed, enclosed ? 1f : 0f);
            }
        }

        /// <summary>A pipe was taken up: what was in it comes out there (design disposal.md §3).</summary>
        private void OnSegmentCut(PlacedTileObject cutSegment)
        {
            TileCoord cell = new(cutSegment.MapId, cutSegment.WorldOrigin);
            for (int i = _activeCapsules.Count - 1; i >= 0; i--)
            {
                DisposalCapsule capsule = _activeCapsules[i];
                if (capsule.Cell != cell)
                    continue;

                _activeCapsules.RemoveAt(i);
                Spill(capsule, cell, capsule.Heading);
            }

            for (int i = _stoppedCapsules.Count - 1; i >= 0; i--)
            {
                DisposalCapsule capsule = _stoppedCapsules[i];
                if (capsule.Cell != cell)
                    continue;

                _stoppedCapsules.RemoveAt(i);
                // It has no way it was going any more (/tg/ spew_forth: any direction).
                Spill(capsule, cell, DisposalPipeRouting.Cardinals[UnityEngine.Random.Range(0, DisposalPipeRouting.Cardinals.Length)]);
            }
        }
    }
}
