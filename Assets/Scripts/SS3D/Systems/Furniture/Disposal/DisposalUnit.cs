using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Electricity;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Shoving;
using SS3D.Systems.Examine;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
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
    /// </summary>
    [RequireComponent(typeof(DisposalBin))]
    public sealed class DisposalUnit : NetworkActor, IShoveReceiver, IItemDropReceiver, IExamineContentProvider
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
            NoPower = 64,
        }

        /// <summary>A step longer than this is taken in parts, so what it passes happens in order.</summary>
        private const float MaxStepSeconds = 0.5f;

        /// <summary>How far in front of the unit's middle things and bodies come out, m.</summary>
        private const float ExitDistance = 0.8f;

        [SerializeField] private AttachedContainer _contents;

        private readonly SyncVar<byte> _state = new();
        private readonly SyncVar<byte> _pressure = new();
        private readonly DisposalUnitRules _rules = new();
        private readonly List<GameObject> _riders = new();
        private IDisposalRoom _room;
        private DisposalBin _bin;
        private DisposalPowerConsumer _power;
        private bool _started;

        /// <summary>The replicated state changed (every peer).</summary>
        public event Action StateChanged;

        public DisposalBin Bin => _bin != null ? _bin : _bin = GetComponent<DisposalBin>();

        public AttachedContainer Contents => _contents;

        public bool Charging => Has(State.Charging);

        public bool Full => Has(State.Full);

        public bool HandleDown => Has(State.Handle);

        public bool Loaded => Has(State.Loaded);

        public bool Flushing => Has(State.Flushing);

        /// <summary>The pressure gauge, 0 to 100.</summary>
        public int PressurePercent => _pressure.Value;

        /// <summary>No power reaches it: the pump stands still and the window is dark, but a flush still works (/tg/).</summary>
        public bool Unpowered => Has(State.NoPower);

        private bool HasAnything => (_contents != null && _contents.ItemCount > 0) || _riders.Count > 0;

        /// <summary>Server: whether the pump has power.</summary>
        private bool HasPower => PowerGate.IsPowered(_power, NullConsumerPolicy.Allow);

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
            if (GetComponentInChildren<DisposalMouth>() == null)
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

                // A unit on a pipe starts ready, as /tg/'s mapped ones do; one with no pipe starts switched off.
                _started = true;
                if (disposal.HasPipeUnder(Bin))
                {
                    _rules.StartReady();
                }

                Publish();
                return;
            }

            ServerAdvance(Time.deltaTime);
        }

        /// <summary>Server: <paramref name="seconds"/> pass for the unit.</summary>
        public void ServerAdvance(float seconds)
        {
            if (!IsServerInitialized)
            {
                return;
            }

            _riders.RemoveAll(rider => rider == null);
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
                }
            }

            Publish();
        }

        /// <summary>Whether <paramref name="inventory"/> may put things in and take them out (the unit's lock, when it has one).</summary>
        public bool HasAccess(HumanInventory inventory)
        {
            AirLockAccessGate gate = Bin.AccessGate;
            if (gate == null)
            {
                return true;
            }

            AccessMask required = gate.ResolveRequiredAccess();
            if (required.IsNone)
            {
                return true;
            }

            return inventory != null && SubSystems.TryGet(out IdAccessSubSystem idAccess)
                && idAccess.CheckAccess(inventory, required, gate.AuthLogDevice).Passed;
        }

        /// <summary>
        /// Server: <paramref name="item"/> goes in, from the hand or slot it is in. A trash bag empties into the unit and
        /// stays where it is (cleaning.md §5). On a refusal nothing moves, and <paramref name="actor"/> is told why.
        /// </summary>
        public bool ServerTryInsert(Item item, NetworkObject actor)
        {
            if (!IsServerInitialized || item == null || _contents == null)
            {
                return false;
            }

            HumanInventory inventory = actor != null ? actor.GetComponent<HumanInventory>() : null;
            if (!HasAccess(inventory))
            {
                Tell(ActionMessageKeys.DisposalLocked, actor, item);
                return false;
            }

            if (item.TryGetComponent(out TrashBag bag) && bag.Contents != null && !bag.Contents.Empty)
            {
                Dump(bag.Contents, item, actor);
                return true;
            }

            if (!Bin.AcceptsSize(item.SizeClass) || !_contents.CanContainItem(item))
            {
                Tell(ActionMessageKeys.DisposalWontFit, actor, item);
                return false;
            }

            AttachedContainer from = item.Container;
            if (from != null)
            {
                if (!from.CanRemoveItem(item))
                {
                    Tell(ActionMessageKeys.DisposalStuck, actor, item);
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

                Tell(ActionMessageKeys.DisposalWontFit, actor, item);
                return false;
            }

            DisposalEffects.Play(DisposalAudioTrackIds.Insert, transform.position);
            Say(ActionMessageKeys.DisposalInsert, actor, item.NetworkObject);
            Publish();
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

            if (!HasAccess(actor != null ? actor.GetComponent<HumanInventory>() : null))
            {
                Tell(ActionMessageKeys.DisposalLocked, actor, item);
                return;
            }

            Dump(storage, item, actor);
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

            DisposalEffects.Play(DisposalAudioTrackIds.Insert, transform.position);
            Say(ActionMessageKeys.DisposalEmptyBag, actor, holder.NetworkObject);
            Publish();
        }

        /// <summary>Server: a thrown item dropped into the unit's mouth.</summary>
        public bool ServerCatch(Item item)
        {
            if (!IsServerInitialized || item == null || _contents == null || item.Container != null
                || !Bin.AcceptsSize(item.SizeClass) || Bin.AccessGate != null || !_contents.AddItem(item))
            {
                return false;
            }

            DisposalEffects.Play(DisposalAudioTrackIds.Insert, transform.position);
            Publish();
            return true;
        }

        /// <summary>Server: the handle.</summary>
        public void ServerSetHandle(bool down, NetworkObject actor)
        {
            if (!IsServerInitialized || Flushing || HandleDown == down)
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

            if (!HasAccess(actor != null ? actor.GetComponent<HumanInventory>() : null))
            {
                Tell(ActionMessageKeys.DisposalLocked, actor, null);
                return;
            }

            Vector3 way = actor != null ? actor.transform.position - transform.position : transform.forward;
            way.y = 0f;
            way = way.sqrMagnitude > 0.01f ? way.normalized : Vector3.forward;
            Vector3 side = Vector3.Cross(Vector3.up, way);

            foreach (Item item in _contents.Items.Where(item => item != null).ToArray())
            {
                Vector3 spot = transform.position + (way * ExitDistance)
                    + (side * UnityEngine.Random.Range(-0.3f, 0.3f)) + (way * UnityEngine.Random.Range(-0.1f, 0.15f));
                ItemLifecycle.ServerReleaseToWorld(item, spot,
                    Quaternion.Euler(0f, UnityEngine.Random.value * 360f, 0f), onSurface: true);
            }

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
            DisposalEffects.Play(DisposalAudioTrackIds.Insert, transform.position);
            Publish();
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

            if (shover != null && shover.TryGetComponent(out NetworkObject actor) && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Narrate(ActionMessageKeys.DisposalShoved, actor, body.GetComponent<NetworkObject>(), NetworkObject,
                    ActionVisibility.Public);
            }

            return true;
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
            Item[] items = _contents != null ? _contents.Items.Where(item => item != null).ToArray() : Array.Empty<Item>();
            foreach (Item item in items)
            {
                _contents.ServerForceRemoveItem(item);
            }

            GameObject[] riders = _riders.ToArray();
            _riders.Clear();
            if (SubSystems.TryGet(out DisposalSubSystem disposal))
            {
                disposal.ServerFlush(this, items, riders, _rules.Air.TakeAll());
            }
        }

        private void Publish()
        {
            State state = (_rules.Charging ? State.Charging : State.None)
                | (_rules.Full ? State.Full : State.None)
                | (_rules.Handle ? State.Handle : State.None)
                | (HasAnything ? State.Loaded : State.None)
                | (_rules.Flushing ? State.Flushing : State.None)
                | (HasPower ? State.None : State.NoPower);
            _state.Value = (byte)state;
            _pressure.Value = (byte)Mathf.RoundToInt(_rules.Charge01 * 100f);
            if (_power != null)
            {
                _power.isIdle = !(_rules.Charging && !_rules.Full);
            }
        }

        /// <summary>A line everyone near hears.</summary>
        private void Say(string key, NetworkObject actor, NetworkObject item)
        {
            if (actor != null && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Narrate(key, actor, NetworkObject, item, ActionVisibility.Public);
            }
        }

        /// <summary>A line only <paramref name="actor"/> gets.</summary>
        private static void Tell(string key, NetworkObject actor, Item item)
        {
            if (actor != null && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Narrate(key, actor, actor, item != null ? item.NetworkObject : null, ActionVisibility.TargetOnly);
            }
        }

        private bool Has(State flag) => ((State)_state.Value & flag) != 0;

        private void HandleSynced(byte previous, byte next, bool asServer) => StateChanged?.Invoke();

        void IExamineContentProvider.AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (sections == null)
            {
                return;
            }

            (string key, string fallback) = Full ? (DisposalExamineKeys.Ready, DisposalExamineKeys.ReadyFallback)
                : Charging ? (DisposalExamineKeys.Pressurizing, DisposalExamineKeys.PressurizingFallback)
                : (DisposalExamineKeys.Off, DisposalExamineKeys.OffFallback);
            sections.Add(new ExamineSection(ExamineText.Get(key, fallback)));
            if (Loaded)
            {
                sections.Add(new ExamineSection(ExamineText.Get(DisposalExamineKeys.Loaded, DisposalExamineKeys.LoadedFallback)));
            }

            if (HandleDown)
            {
                sections.Add(new ExamineSection(ExamineText.Get(DisposalExamineKeys.Handle, DisposalExamineKeys.HandleFallback)));
            }
        }
    }
}
