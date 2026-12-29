using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Electricity;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Shoving;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// A disposal unit (design disposal.md §2, /tg/ <c>obj/machinery/disposal/bin</c>): holds what is put in it, items and
    /// bodies, pumps itself up with air from its tile, and flushes the lot into the pipes by its handle or by itself. The
    /// server runs it through <see cref="DisposalUnitRules"/> and replicates what the lamps, examine and the window show.
    /// <para>
    /// As a delivery chute (/tg/ <c>disposal/delivery_chute</c>) it has no pump, handle or window: it is always ready,
    /// flushes whatever goes in, and takes what moves into its front (<see cref="DisposalChuteMouth"/>).
    /// </para>
    /// </summary>
    [RequireComponent(typeof(DisposalBin))]
    public sealed class DisposalUnit : NetworkActor, IShoveReceiver, IItemDropReceiver, IStructuralBreak
    {
        [Flags]
        private enum State : byte
        {
            None = 0,
            Charging = 1,
            Full = 2,
            Handle = 4,
            Loaded = 8,
            Flushing = 16,
            Panel = 32,
            NoPower = 64,
        }

        /// <summary>A step longer than this is taken in parts, so what it passes happens in order.</summary>
        private const float MaxStepSeconds = 0.5f;

        /// <summary>/tg/ <c>use_tool(src, user, 20)</c> to cut a unit off its floorweld.</summary>
        public const float SliceSeconds = 2f;

        /// <summary>How often what keeps coming near holds a chute's doors open, seconds.</summary>
        private const float DoorsAgainSeconds = 0.3f;

        /// <summary>How far in front of the unit's middle things and bodies come out, m.</summary>
        private const float ExitDistance = 0.8f;

        /// <summary>How far ahead of a chute's middle counts as in front of it, m.</summary>
        private const float FrontMargin = 0.2f;

        [SerializeField] private AttachedContainer _contents;

        [SerializeField]
        private bool _chute;

        private readonly SyncVar<byte> _state = new();
        private readonly SyncVar<byte> _pressure = new();
        private readonly DisposalUnitRules _rules = new();
        private readonly DisposalDoors _doors = DisposalDoors.OfChute();
        private float _doorsAgainAt;
        private readonly List<GameObject> _riders = new();

        /// <summary>Server: what a chute holds that fits no container, loose disposal pieces pushed into it.</summary>
        private readonly List<Item> _bulk = new();

        /// <summary>Server: the crates and lockers a chute has taken.</summary>
        private readonly List<FurnitureParcel> _freight = new();
        private IDisposalRoom _room;
        private DisposalBin _bin;
        private DisposalPowerConsumer _power;
        private bool _started;
        private bool _built;
        private bool _panelOpen;

        /// <summary>The replicated state changed (every peer).</summary>
        public event Action StateChanged;

        public DisposalBin Bin => _bin != null ? _bin : _bin = GetComponent<DisposalBin>();

        public AttachedContainer Contents => _contents;

        public bool IsChute => _chute;

        public bool Charging => Has(State.Charging);

        public bool Full => Has(State.Full);

        public bool HandleDown => Has(State.Handle);

        public bool Loaded => Has(State.Loaded);

        public bool Flushing => Has(State.Flushing);

        /// <summary>The screws around the power connection are out, so a welder can cut it loose.</summary>
        public bool PanelOpen => Has(State.Panel);

        /// <summary>No power reaches it: the pump stands still and the window is dark, but a flush still works (/tg/).</summary>
        public bool Unpowered => Has(State.NoPower);

        /// <summary>/tg/ lets the panel move only while it neither pumps, holds pressure nor flushes; a chute only not mid-flush.</summary>
        public bool CanOpenUp => _chute ? !Flushing : !Charging && !Full && !Flushing;

        /// <summary>The pressure gauge, 0 to 100.</summary>
        public int PressurePercent => _pressure.Value;

        private bool HasAnything => (_contents != null && _contents.ItemCount > 0) || _bulk.Count > 0 || _riders.Count > 0
            || _freight.Count > 0;

        /// <summary>Server: every item inside.</summary>
        private Item[] Held => (_contents != null ? _contents.Items : Enumerable.Empty<Item>()).Concat(_bulk)
            .Where(item => item != null).ToArray();

        /// <summary>Server: whether the pump has power. A chute needs none (/tg/).</summary>
        private bool HasPower => _chute || PowerGate.IsPowered(_power, NullConsumerPolicy.Allow);

        protected override void OnAwake()
        {
            base.OnAwake();
            _state.OnChange += HandleSynced;
            _pressure.OnChange += HandleSynced;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            TryGetComponent(out _power);
            _room = new DisposalTileAir(transform.position);
            _started = false;
            if (_chute)
            {
                if (!TryGetComponent(out DisposalChuteMouth _))
                {
                    gameObject.AddComponent<DisposalChuteMouth>();
                }
            }
            else if (GetComponentInChildren<DisposalMouth>() == null)
            {
                DisposalMouth.Create(this);
            }
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            // Destroyed, or the round is over: whoever is inside comes out. The items go with the placed object.
            foreach (GameObject rider in _riders.ToArray())
            {
                LetOut(rider);
            }

            // What no container holds wouldn't go with the placed object, and would stay hidden.
            foreach (Item item in _bulk)
            {
                ItemLifecycle.ServerReleaseToWorld(item, transform.position, Quaternion.identity, onSurface: true);
            }

            _bulk.Clear();
            LetOutFreight(transform.forward);
            DisposalTileAir.Release(transform.position, _rules.Air);
        }

        private void Update()
        {
            if (!IsServerInitialized)
            {
                return;
            }

            if (!_started)
            {
                if (!SubSystems.TryGet(out DisposalSubSystem disposal) || !disposal.IsReady)
                {
                    return;
                }

                // A unit on a pipe starts ready, as /tg/'s mapped ones do; one welded down in the round pumps up from
                // empty, and one with no pipe starts switched off.
                _started = true;
                if (!_chute && _built)
                {
                    _rules.SetPump(true);
                }
                else if (_chute || disposal.HasPipeUnder(Bin))
                {
                    _rules.StartReady();
                }

                Publish();
                return;
            }

            ServerAdvance(Time.deltaTime);
        }

        /// <summary>Server: it was welded down in the round.</summary>
        public void ServerBuilt() => _built = true;

        /// <summary>Server: the screwdriver on the panel.</summary>
        public void ServerTogglePanel(NetworkObject actor)
        {
            if (!IsServerInitialized)
            {
                return;
            }

            if (!CanOpenUp)
            {
                Warn(ActionMessageKeys.DisposalBusy, actor, null);
                return;
            }

            _panelOpen = !_panelOpen;
            Say(_panelOpen ? ActionMessageKeys.DisposalPanelOpened : ActionMessageKeys.DisposalPanelClosed, actor, null);
            Publish();
        }

        /// <summary>Server: whether the welder may start on it; says why when it may not.</summary>
        public bool ServerAllowsSlice(NetworkObject actor)
        {
            if (PanelOpen && CanOpenUp)
            {
                return true;
            }

            Warn(PanelOpen ? ActionMessageKeys.DisposalBusy : ActionMessageKeys.DisposalPanelShut, actor, null);
            return false;
        }

        /// <summary>Server: the welder takes it off the floor as a loose piece, with what it held (/tg/).</summary>
        public void ServerSlice(NetworkObject actor)
        {
            if (!IsServerInitialized || !_panelOpen || !CanOpenUp || !TryGetComponent(out PlacedTileObject placed))
            {
                return;
            }

            ServerEject(actor);
            ServerDropTagger();
            TileCoord cell = new(placed.MapId, placed.WorldOrigin);
            Direction facing = placed.Direction;
            DisposalPiece piece = _chute ? DisposalPiece.Chute : DisposalPiece.Unit;
            if (DisposalBuilding.TryClear(cell, TileLayer.FurnitureBase, facing))
            {
                DisposalConstruct.ServerSpawn(piece, facing, DisposalBuilding.World(cell), anchored: false);
            }
        }

        /// <summary>A destroyed unit leaves its loose piece behind (/tg/ <c>on_deconstruction</c>).</summary>
        void IStructuralBreak.ServerBrokenByDamage()
        {
            ServerDropTagger();
            Direction facing = TryGetComponent(out PlacedTileObject placed) ? placed.Direction : Direction.North;
            DisposalConstruct.ServerSpawn(_chute ? DisposalPiece.Chute : DisposalPiece.Unit, facing, transform.position,
                anchored: false);
        }

        private void ServerDropTagger()
        {
            if (TryGetComponent(out DisposalTaggerMount mount))
            {
                mount.ServerDrop();
            }
        }

        /// <summary>Server: <paramref name="seconds"/> pass for the unit.</summary>
        public void ServerAdvance(float seconds)
        {
            if (!IsServerInitialized)
            {
                return;
            }

            _riders.RemoveAll(rider => rider == null);
            _bulk.RemoveAll(item => item == null);
            _freight.RemoveAll(furniture => furniture == null);
            while (seconds > 0f)
            {
                float step = Mathf.Min(seconds, MaxStepSeconds);
                seconds -= step;
                bool flushing = _rules.Flushing;
                DisposalStep result = _rules.Step(step, HasAnything, _room, HasPower);
                if (!flushing && _rules.Flushing)
                {
                    Bin.PlayFlushAnimation();
                }

                if ((result & DisposalStep.FlushSound) != 0)
                {
                    DisposalEffects.Play(DisposalAudioTrackIds.Flush, transform.position);
                }

                if ((result & DisposalStep.Leave) != 0)
                {
                    Flush();
                    if (_chute)
                    {
                        _rules.StartReady();
                    }
                }
            }

            Publish();
        }

        /// <summary>
        /// Server: <paramref name="item"/> goes in, from the hand or slot it is in. A trash bag, empty or not, empties into a
        /// unit and stays where it is (cleaning.md §5); a chute takes the bag itself. On a refusal nothing moves, and
        /// <paramref name="actor"/> is told why.
        /// </summary>
        public bool ServerTryInsert(Item item, NetworkObject actor)
        {
            if (!IsServerInitialized || item == null || _contents == null || ServerRefusesSide(actor, item))
            {
                return false;
            }

            if (!_chute && item.TryGetComponent(out TrashBag bag) && bag.Contents != null)
            {
                Dump(bag.Contents, item, actor);
                return true;
            }

            if (!Bin.AcceptsSize(item.SizeClass) || !_contents.CanContainItem(item))
            {
                Warn(ActionMessageKeys.DisposalWontFit, actor, item);
                return false;
            }

            AttachedContainer from = item.Container;
            if (from != null)
            {
                if (!from.CanRemoveItem(item))
                {
                    Warn(ActionMessageKeys.DisposalStuck, actor, item);
                    return false;
                }

                from.RemoveItem(item);
            }

            if (!_contents.AddItem(item))
            {
                if (from != null)
                {
                    from.AddItem(item);
                }

                Warn(ActionMessageKeys.DisposalWontFit, actor, item);
                return false;
            }

            Say(ActionMessageKeys.DisposalInsert, actor, item.NetworkObject);
            TookIn();
            return true;
        }

        /// <summary>Dragging a bag or box with something in it onto the unit tips it out (/tg/ storage dump).</summary>
        void IItemDropReceiver.ServerReceiveDrop(Item item, NetworkObject actor)
        {
            AttachedContainer storage = item == null ? null : item.GetComponentsInChildren<AttachedContainer>(true)
                .FirstOrDefault(container => container.HasUi && container.GetComponentInParent<Item>(true) == item);
            if (!IsServerInitialized || storage == null || storage.Empty || _contents == null)
            {
                ServerTryInsert(item, actor);
                return;
            }

            if (!ServerRefusesSide(actor, item))
            {
                Dump(storage, item, actor);
            }
        }

        private void Dump(AttachedContainer from, Item holder, NetworkObject actor)
        {
            foreach (Item item in from.Items.Where(item => item != null).ToArray())
            {
                if (Bin.AcceptsSize(item.SizeClass) && _contents.CanContainItem(item) && from.CanRemoveItem(item))
                {
                    from.RemoveItem(item);
                    if (!_contents.AddItem(item))
                    {
                        from.AddItem(item);
                    }
                }
            }

            Say(ActionMessageKeys.DisposalEmptyBag, actor, holder.NetworkObject);
            TookIn();
        }

        /// <summary>Whether something at <paramref name="from"/> is on a side it takes things from: a chute only its front.</summary>
        public bool OpenTo(Vector3 from)
        {
            Vector3 front = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            return !_chute || Vector3.Dot(from - transform.position, front) > FrontMargin;
        }

        /// <summary>Server: true when <paramref name="actor"/> is behind or beside a chute, and tells them.</summary>
        public bool ServerRefusesSide(NetworkObject actor, Item item = null)
        {
            if (actor == null || OpenTo(actor.transform.position))
            {
                return false;
            }

            Warn(ActionMessageKeys.DisposalFrontOnly, actor, item);
            return true;
        }

        /// <summary>Server: an item that was thrown or pushed in off the floor.</summary>
        public bool ServerCatch(Item item)
        {
            if (!IsServerInitialized || item == null || _contents == null || item.Container != null)
            {
                return false;
            }

            // /tg/'s chute takes whatever moves into it; a loose piece fits no container, so the chute holds it as it is.
            if (_chute && item.TryGetComponent(out DisposalConstruct piece) && !piece.Anchored && !_bulk.Contains(item)
                && SubSystems.TryGet(out DisposalSubSystem disposal))
            {
                if (item.Dragged)
                {
                    item.ServerSetDrag(false, null);
                }

                disposal.ServerHold(item);
                _bulk.Add(item);
                TookIn();
                return true;
            }

            if (!Bin.AcceptsSize(item.SizeClass) || !_contents.AddItem(item))
            {
                return false;
            }

            TookIn();
            return true;
        }

        /// <summary>Server: a chute takes a crate or locker moving into it (/tg/ <c>delivery_chute/Bumped</c>).</summary>
        public bool ServerCatch(FurnitureParcel furniture)
        {
            if (!IsServerInitialized || !_chute || furniture == null || furniture.Stowed)
            {
                return false;
            }

            furniture.ServerStow();
            furniture.ServerCarry(transform.position);
            _freight.Add(furniture);
            TookIn();
            return true;
        }

        /// <summary>
        /// Server: what became of an item <paramref name="thrower"/> threw at it, for whoever is near and for them
        /// (/tg/ <c>hitby</c>).
        /// </summary>
        public void ServerSayThrown(string key, NetworkObject thrower, Item item)
        {
            if (thrower == null || !SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                return;
            }

            messages.Narrate(key, thrower, NetworkObject, item.NetworkObject, ActionVisibility.Public);
            // A public line never reaches its actor.
            messages.Narrate(key, null, thrower, item.NetworkObject, ActionVisibility.TargetOnly);
        }

        /// <summary>Server: the handle. It can't be pulled while the panel is open (/tg/).</summary>
        public void ServerSetHandle(bool down, NetworkObject actor)
        {
            if (!IsServerInitialized || Flushing || HandleDown == down || (down && _panelOpen))
            {
                return;
            }

            _rules.SetHandle(down);
            Say(down ? ActionMessageKeys.DisposalHandleDown : ActionMessageKeys.DisposalHandleUp, actor, null);
            Publish();
        }

        /// <summary>Server: the pump switch.</summary>
        public void ServerSetPump(bool on, NetworkObject actor)
        {
            if (!IsServerInitialized || Charging == on || (on && Full))
            {
                return;
            }

            _rules.SetPump(on);
            Say(on ? ActionMessageKeys.DisposalPumpOn : ActionMessageKeys.DisposalPumpOff, actor, null);
            Publish();
        }

        /// <summary>Server: everything inside, riders too, comes out on <paramref name="actor"/>'s side (/tg/ eject).</summary>
        public void ServerEject(NetworkObject actor)
        {
            if (!IsServerInitialized || !HasAnything)
            {
                return;
            }

            Vector3 way = actor != null ? actor.transform.position - transform.position : transform.forward;
            way.y = 0f;
            way = way.sqrMagnitude > 0.01f ? way.normalized : Vector3.forward;
            Vector3 side = Vector3.Cross(Vector3.up, way);

            foreach (Item item in Held)
            {
                Vector3 spot = transform.position + (way * ExitDistance)
                    + (side * UnityEngine.Random.Range(-0.3f, 0.3f)) + (way * UnityEngine.Random.Range(-0.1f, 0.15f));
                ItemLifecycle.ServerReleaseToWorld(item, spot,
                    Quaternion.Euler(0f, UnityEngine.Random.value * 360f, 0f), onSurface: true);
            }

            _bulk.Clear();
            LetOutFreight(way);
            foreach (GameObject rider in _riders.ToArray())
            {
                LetOut(rider);
            }

            Say(ActionMessageKeys.DisposalEject, actor, null);
            Publish();
        }

        /// <summary>Server: <paramref name="body"/> goes in: on its own, put there, or shoved.</summary>
        public bool ServerTryTakeIn(GameObject body)
        {
            // Open while a flush starts too: whatever is inside when it leaves goes with it (/tg/).
            // Refused before anything is done to it: a body stowed already keeps its seat and its drag.
            if (!IsServerInitialized || body == null || StowRegistry.IsStowed(body)
                || !SubSystems.TryGet(out DisposalSubSystem disposal))
            {
                return false;
            }

            if (body.TryGetComponent(out HumanoidBodyStateMachine state))
            {
                state.ServerGetOutOfSeat();
            }

            if (body.TryGetComponent(out BodyDraggable draggable) && draggable.Dragged)
            {
                draggable.ServerSetDrag(false, draggable.DraggerObject.transform);
            }

            if (!disposal.ServerStow(body, this))
            {
                return false;
            }

            _riders.Add(body);
            TookIn();
            return true;
        }

        /// <summary>Server: a rider climbs out, unless a flush has it.</summary>
        public void ServerTryLetOut(GameObject body)
        {
            if (!IsServerInitialized || Flushing || !_riders.Contains(body))
            {
                return;
            }

            LetOut(body);
            Say(ActionMessageKeys.DisposalClimbedOut, body.GetComponent<NetworkObject>(), null);
            Publish();
        }

        public bool Holds(GameObject body) => _riders.Contains(body);

        bool IShoveReceiver.ServerTryReceive(GameObject body, GameObject shover)
        {
            if (!ServerTryTakeIn(body))
            {
                return false;
            }

            // /tg/ trash_living: shoved in, a body lands floored, and can't climb straight back out.
            if (shover != null && body.TryGetComponent(out Ragdoll ragdoll))
            {
                ragdoll.ServerKnockdownAtLeast(ShoveRules.KnockdownSeconds, shover.transform.position);
            }

            if (shover != null && shover.TryGetComponent(out NetworkObject actor) && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Narrate(ActionMessageKeys.DisposalShoved, actor, body.GetComponent<NetworkObject>(), NetworkObject,
                    ActionVisibility.Public);
            }

            return true;
        }

        /// <summary>Server: a chute's doors open for what goes in or is about to, and shut again by themselves.</summary>
        public void ServerOpenDoors()
        {
            if (_chute && Time.time >= _doorsAgainAt && _doors.TryOpen(out float from))
            {
                _doorsAgainAt = Time.time + DoorsAgainSeconds;
                Bin.PlayChuteDoors(from);
            }
        }

        /// <summary>Something went in, silently (/tg/): a chute sends it on at once.</summary>
        private void TookIn()
        {
            if (_chute)
            {
                _doorsAgainAt = 0f;
                ServerOpenDoors();
                _rules.FlushNow();
            }

            Publish();
        }

        /// <summary>Server: the crates and lockers held come out onto the tile toward <paramref name="way"/>.</summary>
        private void LetOutFreight(Vector3 way)
        {
            foreach (FurnitureParcel furniture in _freight)
            {
                if (furniture != null)
                {
                    furniture.ServerLetOut(transform.position + way, way, 0f);
                }
            }

            _freight.Clear();
        }

        private void LetOut(GameObject body)
        {
            _riders.Remove(body);
            if (body == null || !SubSystems.TryGet(out DisposalSubSystem disposal))
            {
                return;
            }

            disposal.EndRide(body);
            Vector3 spot = FindExit(body);
            if (body.TryGetComponent(out Ragdoll ragdoll) && ragdoll.IsKnockedDown)
            {
                StowRegistry.Place(body, spot);
                return;
            }

            Vector3 away = spot - transform.position;
            away.y = 0f;
            BodyMover.ServerTeleport(body, spot, Quaternion.LookRotation(away.sqrMagnitude > 0.01f ? away : transform.forward));
        }

        /// <summary>The first spot round the unit with room to stand: ahead, either side, then behind.</summary>
        private Vector3 FindExit(GameObject body)
        {
            Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            int mask = StationBounds.WithoutCeiling(~0);
            Vector3[] ways = { forward, -right, right, -forward };
            foreach (Vector3 way in ways)
            {
                Vector3 spot = transform.position + (way * ExitDistance);
                bool blocked = Physics.OverlapCapsule(spot + (Vector3.up * 0.3f), spot + (Vector3.up * 1.6f), 0.25f, mask,
                        QueryTriggerInteraction.Ignore)
                    .Any(hit => !hit.transform.IsChildOf(transform) && !hit.transform.IsChildOf(body.transform));
                if (!blocked)
                {
                    return spot;
                }
            }

            return transform.position + (forward * ExitDistance);
        }

        private void Flush()
        {
            Item[] items = Held;
            foreach (Item item in items)
            {
                if (!_bulk.Contains(item))
                {
                    _contents.ServerForceRemoveItem(item);
                }
            }

            _bulk.Clear();
            GameObject[] riders = _riders.ToArray();
            _riders.Clear();
            FurnitureParcel[] freight = _freight.ToArray();
            _freight.Clear();
            if (SubSystems.TryGet(out DisposalSubSystem disposal))
            {
                disposal.ServerFlush(this, items, riders, _rules.Air.TakeAll(), freight);
            }
        }

        private void Publish()
        {
            State state = (_rules.Charging ? State.Charging : State.None)
                | (_rules.Full ? State.Full : State.None)
                | (_rules.Handle ? State.Handle : State.None)
                | (HasAnything ? State.Loaded : State.None)
                | (_rules.Flushing ? State.Flushing : State.None)
                | (_panelOpen ? State.Panel : State.None)
                | (HasPower ? State.None : State.NoPower);
            _state.Value = (byte)state;
            _pressure.Value = (byte)Mathf.RoundToInt(_rules.Charge01 * 100f);
            if (_power != null)
            {
                _power.IsIdle = !(_rules.Charging && !_rules.Full);
            }
        }

        /// <summary>A line everyone near hears.</summary>
        private void Say(string key, NetworkObject actor, NetworkObject item)
        {
            if (actor != null && actor.IsServerInitialized && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Narrate(key, actor, NetworkObject, item, ActionVisibility.Public);
            }
        }

        /// <summary>A line only <paramref name="actor"/> gets.</summary>
        private static void Warn(string key, NetworkObject actor, Item item)
        {
            if (actor != null && actor.IsServerInitialized && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Warn(key, actor, item: item != null ? item.NetworkObject : null);
            }
        }

        private bool Has(State flag) => ((State)_state.Value & flag) != 0;

        private void HandleSynced(byte previous, byte next, bool asServer) => StateChanged?.Invoke();

    }
}
