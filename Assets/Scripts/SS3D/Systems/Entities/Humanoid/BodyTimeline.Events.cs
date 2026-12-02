using FishNet.Connection;
using FishNet.Object;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The body's discrete changes (Documents/architecture/2026-12_body-network-state.md Decision 3): the server sends each
    /// reliably, stamped with its own tick, and applies it at once; a pure client holds it until the body's render tick
    /// reaches that tick, so it shows with the root and the pose of the same moment. The owner applies its own body's events
    /// on arrival: nothing of its body is shown behind a clock. All kinds share one queue, so two of the same tick apply in
    /// the order the server made them.
    /// <list type="bullet">
    /// <item><description>A one-shot with its hit direction (<see cref="HumanoidBodyStateMachine.ApplyOneShot"/>, S2a).</description></item>
    /// <item><description>The presentation with its knockdown push (<see cref="Ragdoll.ApplyPresentationEvent"/>, S2b).</description></item>
    /// <item><description>A drag's start, with the dragger and its hand, and its end (<see cref="BodyDraggable.ApplyDragEvent"/>, S2b).</description></item>
    /// </list>
    /// A late joiner gets none of the past events, only the current presentation and drag with its spawn, so it doesn't
    /// replay the last one-shot when it arrives.
    /// </summary>
    public sealed partial class BodyTimeline
    {
        private enum EventKind : byte
        {
            OneShot,
            Presentation,
            Drag,
        }

        /// <summary>A drag event's code for no dragger: the drag ended.</summary>
        private const uint NoDragger = uint.MaxValue;

        private readonly BodyEventQueue<(EventKind Kind, uint Code, byte Detail)> _events = new();
        private readonly ServerTickStream _serverTick = new();
        private HumanoidBodyStateMachine _body;
        private BodyDraggable _draggable;

        /// <summary>Server: the one-shot <paramref name="trigger"/> (a <see cref="TriggerCode"/>) happens now, from <paramref name="hitDirection"/>.</summary>
        [Server]
        public void ServerOneShot(uint trigger, byte hitDirection) => ServerEvent(EventKind.OneShot, trigger, hitDirection);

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

        private void ServerEvent(EventKind kind, uint code, byte detail, bool applyHere = true)
        {
            if (!Cache())
            {
                return;
            }

            if (applyHere)
            {
                ApplyEvent(kind, code, detail, snap: false);
            }

            RpcEvent(TimeManager.Tick, (byte)kind, code, detail);
        }

        /// <summary>Server: a joining peer gets the presentation the body has now, before the pose that shows it.</summary>
        private void EventsOnSpawn(NetworkConnection connection)
        {
            if (_ragdoll.Presentation != BodyPresentationState.Locomotion)
            {
                TargetPresentation(connection, _ragdoll.Presentation, _ragdoll.KnockdownPushCode);
            }

            if (_draggable != null && _draggable.Dragged)
            {
                TargetDrag(connection, (uint)_draggable.DraggerObject.ObjectId, (byte)_draggable.DraggerHand);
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

        [TargetRpc]
        private void TargetPresentation(NetworkConnection connection, BodyPresentationState presentation, byte push)
        {
            if (Cache())
            {
                ApplyEvent(EventKind.Presentation, (uint)presentation, push, snap: true);
            }
        }

        [TargetRpc]
        private void TargetDrag(NetworkConnection connection, uint dragger, byte hand)
        {
            if (Cache())
            {
                ApplyEvent(EventKind.Drag, dragger, hand, snap: true);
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
                    _draggable?.ApplyDragEvent(Dragger(code), (HandSide)detail);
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
            if (IsServer)
            {
                return NetworkManager.ServerManager.Objects.Spawned.TryGetValue(id, out NetworkObject onServer) ? onServer : null;
            }

            return NetworkManager.ClientManager.Objects.Spawned.TryGetValue(id, out NetworkObject spawned) ? spawned : null;
        }

        /// <summary>
        /// While a ragdoll's pose keeps arriving, it leads the clock: the server tick heard is held to its newest snapshot,
        /// so an owner's frame hitch makes the fall late on every watcher, not jerky. A pose this many ticks older than the
        /// server tick has gone quiet (a body at rest sends one a second), and the server tick leads again (ticks).
        /// </summary>
        private const uint PoseQuietTicks = 10;

        /// <summary>
        /// A pure client: the server tick heard last keeps the clock running whatever the body's own streams hold, so an event
        /// comes due even while a ragdoll at rest sends one pose a second (<see cref="PoseQuietTicks"/>).
        /// </summary>
        private void EventsBeforeClock()
        {
            if (IsServer)
            {
                _serverTick.Hear(0);
                return;
            }

            uint heard = TimeManager.LastPacketTick;
            bool poseFlowing = _poseBuffer.Count > 0 && _poseBuffer.NewestTick + PoseQuietTicks > heard;
            _serverTick.Hear(poseFlowing ? System.Math.Min(heard, _poseBuffer.NewestTick) : heard);
        }

        /// <summary>Everyone but the server and the owner: applies each event the render tick has reached.</summary>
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
