using FishNet.Object;
using SS3D.Systems.Entities.Humanoid.Body;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The body's discrete changes (Documents/architecture/2026-12_body-network-state.md Decision 3): the server sends each
    /// reliably, stamped with its own tick, and applies it at once; a pure client holds it until the body's render tick
    /// reaches that tick, so it shows with the root and the pose of the same moment. The owner applies its own body's events
    /// on arrival: nothing of its body is shown behind a clock.
    /// <list type="bullet">
    /// <item><description>A one-shot with its hit direction (<see cref="HumanoidBodyStateMachine.ApplyOneShot"/>, S2a).</description></item>
    /// </list>
    /// A late joiner gets none of the past ones, so it doesn't replay the last one-shot when it arrives.
    /// </summary>
    public sealed partial class BodyTimeline
    {
        private readonly BodyEventQueue<(uint Trigger, byte HitDirection)> _oneShots = new();
        private readonly ServerTickStream _serverTick = new();
        private HumanoidBodyStateMachine _body;

        /// <summary>Server: the one-shot <paramref name="trigger"/> (a <see cref="TriggerCode"/>) happens now, from <paramref name="hitDirection"/>.</summary>
        [Server]
        public void ServerOneShot(uint trigger, byte hitDirection)
        {
            if (!Cache())
            {
                return;
            }

            _body.ApplyOneShot(trigger, hitDirection);
            RpcOneShot(TimeManager.Tick, trigger, hitDirection);
        }

        [ObserversRpc(ExcludeServer = true)]
        private void RpcOneShot(uint tick, uint trigger, byte hitDirection)
        {
            if (!Cache())
            {
                return;
            }

            if (IsOwner)
            {
                _body.ApplyOneShot(trigger, hitDirection);
            }
            else
            {
                _oneShots.Add(tick, (trigger, hitDirection));
            }
        }

        /// <summary>
        /// A pure client: the server tick heard last keeps the clock running while no stream of the body's own holds data. A
        /// collapse's pose takes over, so its first snapshot starts the clock as it did alone (Phase 1): the presentation that
        /// shows it isn't on the clock yet (S2b).
        /// </summary>
        private void EventsBeforeClock() => _serverTick.Hear(IsServer || _poseBuffer.Count > 0 ? 0u : TimeManager.LastPacketTick);

        /// <summary>Everyone but the server and the owner: applies each event the render tick has reached.</summary>
        private void EventsUpdate()
        {
            (uint Trigger, byte HitDirection) oneShot;
            while (_clockRunning ? _oneShots.TryTake(RenderTick, out oneShot) : _oneShots.TryTakeAny(out oneShot))
            {
                _body.ApplyOneShot(oneShot.Trigger, oneShot.HitDirection);
            }
        }
    }
}
