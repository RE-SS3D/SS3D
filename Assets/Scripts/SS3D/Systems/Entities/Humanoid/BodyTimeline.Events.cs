using FishNet.Connection;
using FishNet.Object;
using FishNet.Serializing;
using SS3D.Core.Behaviours;
using SS3D.Systems.Entities.Grabbing;
using SS3D.Systems.Entities.Humanoid.Body;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The body's discrete changes (Documents/architecture/systems/body-network.md Decision 3): the server sends each
    /// reliably, stamped with the tick it holds the body at (<see cref="ServerBodyTick"/>), and applies it at once; a pure
    /// client holds it until the body's render tick reaches that tick, so it shows with the root and the pose of the same
    /// moment. The owner applies its own body's events
    /// on arrival, except its presentation and whatever arrives while one is held (Decision 27). All kinds share one queue, so two of the same tick apply in
    /// the order the server made them.
    /// <list type="bullet">
    /// <item><description>A one-shot with its hit direction (<see cref="HumanoidBodyStateMachine.ApplyOneShot"/>, S2a).</description></item>
    /// <item><description>The presentation with its knockdown push (<see cref="Ragdoll.ApplyPresentationEvent"/>, S2b).</description></item>
    /// <item><description>A drag's start, with the dragger and its grip (<see cref="GrabGrip"/>), each change of the grip, and its end (<see cref="BodyDraggable.ApplyDragEvent"/>, S2b).</description></item>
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
        private readonly BodySpawnCopy _spawnCopy = new();

        private HumanoidBodyStateMachine _body;
        private BodyDraggable _draggable;

        /// <summary>
        /// Server: the one-shot <paramref name="trigger"/> (a <see cref="TriggerCode"/>) happens now, from
        /// <paramref name="hitDirection"/>; at the tick the owner sent it if it is the <paramref name="ownerAction"/> being
        /// handled (<see cref="OwnerActionTick"/>).
        /// </summary>
        public void ServerOneShot(uint trigger, byte hitDirection, bool ownerAction)
        {
            if (this.RefuseOnClient()) return;
            ServerEvent(EventKind.OneShot, trigger, hitDirection, tick: ownerAction ? OwnerActionTick : null);
        }

        /// <summary>
        /// Server: tells the other peers the body's presentation became <paramref name="presentation"/>, pushed by
        /// <paramref name="push"/> (<see cref="KnockdownPush"/>). <see cref="Ragdoll.ServerSetPresentation"/> has applied it here.
        /// </summary>
        public void ServerPresentation(BodyPresentationState presentation, byte push)
        {
            if (this.RefuseOnClient()) return;
            ServerEvent(EventKind.Presentation, (uint)presentation, push, applyHere: false);
        }

        /// <summary>
        /// Server: <paramref name="dragger"/> starts dragging the body with <paramref name="hand"/>, or with null, the drag ends.
        /// Applied here too.
        /// </summary>
        public void ServerDrag(NetworkObject dragger, GrabGrip grip)
        {
            if (this.RefuseOnClient()) return;
            ServerEvent(EventKind.Drag, dragger != null ? (uint)dragger.ObjectId : NoDragger, grip.Packed);
        }

        /// <summary>Server: the packed body state became <paramref name="packed"/>; the state machine has applied it here.</summary>
        public void ServerBodyState(uint packed)
        {
            if (this.RefuseOnClient()) return;
            ServerEvent(EventKind.BodyState, packed, 0, applyHere: false);
        }

        /// <summary>Server: the injury weights became <paramref name="code"/> (<see cref="HumanoidBodyStateMachine.InjuryCode"/>).</summary>
        public void ServerInjury(uint code)
        {
            if (this.RefuseOnClient()) return;
            ServerEvent(EventKind.Injury, code, 0, applyHere: false);
        }

        /// <summary>Server: the procedural body draws this humanoid, or stops; the state machine has applied it here.</summary>
        public void ServerProceduralBody(bool on)
        {
            if (this.RefuseOnClient()) return;
            ServerEvent(EventKind.Procedural, on ? 1u : 0u, 0, applyHere: false);
        }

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
        /// <see cref="OwnerTickOffset.MaxLeadTicks"/> past the server's: watchers apply events in order, and one stamped far
        /// ahead would hold every later one of this body behind it.
        /// </summary>
        private uint OwnerActionTick =>
            !ProducesMotion && _serverStep.PacketOffset.TryMap(Owner.PacketTick.LastRemoteTick, TimeManager.Tick, out uint tick)
                ? tick
                : ServerBodyTick;

        /// <summary>
        /// Server: a joining peer gets the body's current state with its spawn, before the pose that shows it: what a new
        /// timeline starts from. Only what differs from a fresh body's state is sent.
        /// </summary>
        private void EventsOnSpawn(NetworkConnection connection, Writer writer)
        {
            if (connection.IsLocalClient)
            {
                return;
            }

            if (_body.ProceduralBodyOn)
            {
                BodySpawnCopy.WriteEvent(writer, (byte)EventKind.Procedural, 1, 0);
            }

            BodySpawnCopy.WriteEvent(writer, (byte)EventKind.BodyState, _body.PackedState, 0);
            if (_body.InjuryCode != 0)
            {
                BodySpawnCopy.WriteEvent(writer, (byte)EventKind.Injury, _body.InjuryCode, 0);
            }

            if (_ragdoll.Presentation != BodyPresentationState.Locomotion)
            {
                BodySpawnCopy.WriteEvent(writer, (byte)EventKind.Presentation, (uint)_ragdoll.Presentation, _ragdoll.KnockdownPushCode);
            }

            if (_draggable != null && _draggable.Dragged)
            {
                BodySpawnCopy.WriteEvent(writer, (byte)EventKind.Drag, (uint)_draggable.DraggerObject.ObjectId, _draggable.Grip.Packed);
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

            // The owner applies its own body's events at once, except the presentation: the server's ragdoll pose shows the
            // collapse and the get-up here at the render tick, as on a watcher, so the change waits for it (Decision 27).
            // Anything after a held one waits behind it, so a drag or a one-shot never shows before the fall it follows.
            if (IsOwner && kind != EventKind.Presentation && _events.Count == 0)
            {
                ApplyEvent(kind, code, detail, snap: false);
            }
            else
            {
                _events.Add(tick, (kind, code, detail));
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
                    _draggable?.ApplyDragEvent(code == NoDragger ? BodyDraggable.NoDragger : (int)code, GrabGrip.Unpack(detail));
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

        /// <summary>The body changed owner: every held event applies now, so none lands after a newer one the new owner applies.</summary>
        private void EventsOwnerChanged()
        {
            while (_events.TryTakeAny(out (EventKind Kind, uint Code, byte Detail) next))
            {
                ApplyEvent(next.Kind, next.Code, next.Detail, snap: false);
            }
        }

        /// <summary>Applies each held event the render tick has reached: a watcher's, the owner's presentation, the server's owner actions.</summary>
        private void EventsUpdate()
        {
            (EventKind Kind, uint Code, byte Detail) next;
            while (_clockRunning ? _events.TryTake(RenderTick, out next) : _events.TryTakeAny(out next))
            {
                ApplyEvent(next.Kind, next.Code, next.Detail, snap: false);
            }
        }
    }
}
