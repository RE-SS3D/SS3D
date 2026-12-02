using FishNet.Connection;
using FishNet.Object;
using SS3D.Systems.Entities.Humanoid.Body;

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
    /// </list>
    /// A late joiner gets none of the past events, only the current presentation with its spawn, so it doesn't replay the
    /// last one-shot when it arrives.
    /// </summary>
    public sealed partial class BodyTimeline
    {
        private enum EventKind : byte
        {
            OneShot,
            Presentation,
        }

        private readonly BodyEventQueue<(EventKind Kind, uint Code, byte Detail)> _events = new();
        private readonly ServerTickStream _serverTick = new();
        private HumanoidBodyStateMachine _body;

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
            }
        }

        /// <summary>
        /// A pure client: the server tick heard last keeps the clock running whatever the body's own streams hold, so an event
        /// comes due even while a ragdoll at rest sends one pose a second. A collapse starts at its presentation event's tick
        /// and its pose follows from there, so the pose doesn't need the clock to restart for it.
        /// </summary>
        private void EventsBeforeClock() => _serverTick.Hear(IsServer ? 0u : TimeManager.LastPacketTick);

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
