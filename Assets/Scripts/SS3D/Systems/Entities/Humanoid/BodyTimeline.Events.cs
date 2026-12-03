using FishNet.Connection;
using FishNet.Object;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The body's discrete changes (Documents/architecture/2026-12_body-network-state.md Decision 3): the server sends each
    /// reliably, stamped with the tick it holds the body at (<see cref="ServerBodyTick"/>), and applies it at once; a pure
    /// client holds it until the body's render tick reaches that tick, so it shows with the root and the pose of the same
    /// moment. The owner applies its own body's events
    /// on arrival: nothing of its body is shown behind a clock. All kinds share one queue, so two of the same tick apply in
    /// the order the server made them.
    /// <list type="bullet">
    /// <item><description>A one-shot with its hit direction (<see cref="HumanoidBodyStateMachine.ApplyOneShot"/>, S2a).</description></item>
    /// <item><description>The presentation with its knockdown push (<see cref="Ragdoll.ApplyPresentationEvent"/>, S2b).</description></item>
    /// <item><description>A drag's start, with the dragger and its hand, and its end (<see cref="BodyDraggable.ApplyDragEvent"/>, S2b).</description></item>
    /// <item><description>The packed body state, the injury weights and the procedural flag (<see cref="HumanoidBodyStateMachine"/>, S2c).</description></item>
    /// </list>
    /// A late joiner gets none of the past events, only the current state of each with its spawn (<see cref="EventsOnSpawn"/>),
    /// so it doesn't replay the last one-shot when it arrives.
    /// </summary>
    public sealed partial class BodyTimeline
    {
        private enum EventKind : byte
        {
            OneShot,
            Presentation,
            Drag,
            BodyState,
            Injury,
            Procedural,
        }

        /// <summary>A drag event's code for no dragger: the drag ended.</summary>
        private const uint NoDragger = uint.MaxValue;

        private readonly BodyEventQueue<(EventKind Kind, uint Code, byte Detail)> _events = new();
        private readonly ServerTickStream _serverTick = new();

        /// <summary>A drag's dragger this peer hasn't spawned yet (<see cref="NoDragger"/> for none), and its hand.</summary>
        private uint _pendingDragger = NoDragger;
        private HandSide _pendingDraggerHand;
        private HumanoidBodyStateMachine _body;
        private BodyDraggable _draggable;

        /// <summary>
        /// Server: the one-shot <paramref name="trigger"/> (a <see cref="TriggerCode"/>) happens now, from
        /// <paramref name="hitDirection"/>; at the tick the owner sent it if it is the <paramref name="ownerAction"/> being
        /// handled (<see cref="OwnerActionTick"/>).
        /// </summary>
        [Server]
        public void ServerOneShot(uint trigger, byte hitDirection, bool ownerAction) =>
            ServerEvent(EventKind.OneShot, trigger, hitDirection, tick: ownerAction ? OwnerActionTick : null);

        /// <summary>
        /// Server: tells the other peers the body's presentation became <paramref name="presentation"/>, pushed by
        /// <paramref name="push"/> (<see cref="KnockdownPush"/>). <see cref="Ragdoll.ServerSetPresentation"/> has applied it here.
        /// </summary>
        [Server]
        public void ServerPresentation(BodyPresentationState presentation, byte push) =>
            ServerEvent(EventKind.Presentation, (uint)presentation, push, applyHere: false);

        /// <summary>
        /// Server: <paramref name="dragger"/> starts dragging the body with <paramref name="hand"/>, or with null, the drag ends.
        /// Applied here too.
        /// </summary>
        [Server]
        public void ServerDrag(NetworkObject dragger, HandSide hand) =>
            ServerEvent(EventKind.Drag, dragger != null ? (uint)dragger.ObjectId : NoDragger, (byte)hand);

        /// <summary>Server: the packed body state became <paramref name="packed"/>; the state machine has applied it here.</summary>
        [Server]
        public void ServerBodyState(uint packed) => ServerEvent(EventKind.BodyState, packed, 0, applyHere: false);

        /// <summary>Server: the injury weights became <paramref name="code"/> (<see cref="HumanoidBodyStateMachine.InjuryCode"/>).</summary>
        [Server]
        public void ServerInjury(uint code) => ServerEvent(EventKind.Injury, code, 0, applyHere: false);

        /// <summary>Server: the procedural body draws this humanoid, or stops; the state machine has applied it here.</summary>
        [Server]
        public void ServerProceduralBody(bool on) => ServerEvent(EventKind.Procedural, on ? 1u : 0u, 0, applyHere: false);

        private void ServerEvent(EventKind kind, uint code, byte detail, bool applyHere = true, uint? tick = null)
        {
            if (!Cache())
            {
                return;
            }

            if (applyHere && tick.HasValue && !ProducesMotion && _clockRunning && tick.Value > RenderTick)
            {
                // An owner's action shows here with the root of its moment too, as on a watcher.
                _events.Add(tick.Value, (kind, code, detail));
            }
            else if (applyHere)
            {
                ApplyEvent(kind, code, detail, snap: false);
            }

            // Before the spawn, nobody watches yet: each peer gets the state with the spawn instead (EventsOnSpawn).
            if (!IsSpawned)
            {
                return;
            }

            RpcEvent(tick ?? ServerBodyTick, (byte)kind, code, detail);
        }

        /// <summary>
        /// Server: the tick it holds the body at, which its events are stamped with, so a watcher applies them at the root the
        /// server saw: the render tick for a body an owner moves (the server shows and acts on it there), now for one it moves
        /// itself.
        /// </summary>
        private uint ServerBodyTick => !ProducesMotion && _clockRunning ? (uint)System.Math.Round(RenderTick) : TimeManager.Tick;

        /// <summary>
        /// Server, inside an RPC from the owner: the tick its action was sent at, on the server's ticks, so a watcher shows it at
        /// the owner's root of that moment. The server's render tick would be early: the action can come ahead of the motion
        /// samples around it. The owner's packet tick is its own to send, so the mapped tick is held to
        /// <see cref="PoseRelayGuard.MaxLeadTicks"/> past the server's: watchers apply events in order, and one stamped far
        /// ahead would hold every later one of this body behind it.
        /// </summary>
        private uint OwnerActionTick =>
            !ProducesMotion && _packetOffset.TryMap(Owner.PacketTick.LastRemoteTick, TimeManager.Tick, out uint tick)
                ? tick
                : ServerBodyTick;

        /// <summary>
        /// Server: a joining peer gets the body's current state with its spawn, before the pose that shows it: what a new
        /// timeline starts from. Only what differs from a fresh body's state is sent.
        /// </summary>
        private void EventsOnSpawn(NetworkConnection connection)
        {
            if (connection.IsLocalClient)
            {
                return;
            }

            if (_body.ProceduralBodyOn)
            {
                TargetEvent(connection, (byte)EventKind.Procedural, 1, 0);
            }

            TargetEvent(connection, (byte)EventKind.BodyState, _body.PackedState, 0);
            if (_body.InjuryCode != 0)
            {
                TargetEvent(connection, (byte)EventKind.Injury, _body.InjuryCode, 0);
            }

            if (_ragdoll.Presentation != BodyPresentationState.Locomotion)
            {
                TargetEvent(connection, (byte)EventKind.Presentation, (uint)_ragdoll.Presentation, _ragdoll.KnockdownPushCode);
            }

            if (_draggable != null && _draggable.Dragged)
            {
                TargetEvent(connection, (byte)EventKind.Drag, (uint)_draggable.DraggerObject.ObjectId, (byte)_draggable.DraggerHand);
            }
        }

        [ObserversRpc(ExcludeServer = true)]
        private void RpcEvent(uint tick, byte kindCode, uint code, byte detail)
        {
            EventKind kind = (EventKind)kindCode;
            if (!Cache())
            {
                return;
            }

            if (IsOwner)
            {
                ApplyEvent(kind, code, detail, snap: false);
            }
            else
            {
                _events.Add(tick, (kind, code, detail));
            }
        }

        /// <summary>A joining peer's copy of the body's current state: applied at once, a ragdoll already lying.</summary>
        [TargetRpc]
        private void TargetEvent(NetworkConnection connection, byte kind, uint code, byte detail)
        {
            if (Cache())
            {
                ApplyEvent((EventKind)kind, code, detail, snap: true);
            }
        }

        private void ApplyEvent(EventKind kind, uint code, byte detail, bool snap)
        {
            switch (kind)
            {
                case EventKind.OneShot:
                    _body.ApplyOneShot(code, detail);
                    break;
                case EventKind.Presentation:
                    _ragdoll.ApplyPresentationEvent((BodyPresentationState)code, detail, snap);
                    break;
                case EventKind.Drag:
                    NetworkObject dragger = Dragger(code);
                    _pendingDragger = dragger == null ? code : NoDragger;
                    _pendingDraggerHand = (HandSide)detail;
                    _draggable?.ApplyDragEvent(dragger, (HandSide)detail);
                    break;
                case EventKind.BodyState:
                    _body.ApplyBodyStateEvent(code);
                    break;
                case EventKind.Injury:
                    _body.ApplyInjuryEvent(code);
                    break;
                case EventKind.Procedural:
                    _body.ApplyProceduralBodyEvent(code != 0);
                    break;
            }
        }

        /// <summary>The dragger a drag event names, as this peer has it spawned; null for none, or one it doesn't see.</summary>
        private NetworkObject Dragger(uint code)
        {
            if (code == NoDragger)
            {
                return null;
            }

            int id = (int)code;
            if (IsServerInitialized)
            {
                return NetworkManager.ServerManager.Objects.Spawned.TryGetValue(id, out NetworkObject onServer) ? onServer : null;
            }

            return NetworkManager.ClientManager.Objects.Spawned.TryGetValue(id, out NetworkObject spawned) ? spawned : null;
        }

        /// <summary>
        /// While a stream of the body's own keeps arriving (the ragdoll's pose, the motion), it leads the clock: the server tick
        /// heard is held to its newest data, so an owner's frame hitch makes the body late on every watcher, not jerky. A
        /// stream this many ticks older than the server tick has gone quiet (a body at rest sends one a second), and the
        /// server tick leads again (ticks).
        /// </summary>
        private const uint StreamQuietTicks = 10;

        /// <summary>
        /// The server tick, the last one heard on a pure client, keeps the clock running whatever the body's own streams hold:
        /// an event comes due even while they are quiet (<see cref="StreamQuietTicks"/>), and a remote player's body moves on
        /// the server between its owner's samples.
        /// </summary>
        private void EventsBeforeClock()
        {
            uint heard = IsServerInitialized ? TimeManager.Tick : TimeManager.LastPacketTick.LastRemoteTick;
            _serverTick.Hear(System.Math.Min(HeldTo(heard, _poseBuffer), HeldTo(heard, _motionBuffer)));
        }

        /// <summary>The server tick <paramref name="heard"/>, held to <paramref name="stream"/>'s newest while it flows.</summary>
        private static uint HeldTo(uint heard, IBodyTimelineStream stream) =>
            stream.Count > 0 && stream.NewestTick + StreamQuietTicks > heard ? System.Math.Min(heard, stream.NewestTick) : heard;

        /// <summary>
        /// The body changed owner: every event still held applies now, in order. An event that arrives later is newer, and
        /// whoever owns the body now applies its events on arrival, so one held from before must not land after it.
        /// </summary>
        private void EventsOwnerChanged()
        {
            while (_events.TryTakeAny(out (EventKind Kind, uint Code, byte Detail) next))
            {
                ApplyEvent(next.Kind, next.Code, next.Detail, snap: false);
            }
        }

        /// <summary>Everyone but the owner: applies each event the render tick has reached (on the server, an owner's held action).</summary>
        private void EventsUpdate()
        {
            // A late joiner can spawn the body before its dragger: the drag shows once the dragger has spawned here too.
            if (_pendingDragger != NoDragger && _draggable != null && Dragger(_pendingDragger) is NetworkObject dragger)
            {
                _pendingDragger = NoDragger;
                _draggable.ApplyDragEvent(dragger, _pendingDraggerHand);
            }

            (EventKind Kind, uint Code, byte Detail) next;
            while (_clockRunning ? _events.TryTake(RenderTick, out next) : _events.TryTakeAny(out next))
            {
                ApplyEvent(next.Kind, next.Code, next.Detail, snap: false);
            }
        }
    }
}
