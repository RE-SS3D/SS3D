using FishNet.Connection;
using FishNet.Object;
using FishNet.Transporting;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The motion stream (Documents/architecture/2026-12_body-network-state.md Phase 2, S3): the aim, the gait velocity and
    /// the movement input, which replaced five <c>HumanoidBodyStateMachine</c> SyncVars and their owner RPCs.
    /// <para>
    /// The producer, the owner or the server for a body no one owns, sends a <see cref="BodyMotionSample"/> unreliably after
    /// each tick it changed, with the one before it when that was held back, and one a second anyway for a lost packet. An
    /// owner's goes through the server, which takes it at once (gameplay reads the newest aim), puts it on its own ticks
    /// (<see cref="OwnerTickOffset"/>) and passes it on. Every other peer buffers it (<see cref="BodyMotionBuffer"/>) and
    /// shows it at the body's render tick. A late joiner gets the newest with its spawn.
    /// </para>
    /// </summary>
    public sealed partial class BodyTimeline
    {
        private readonly BodyMotionBuffer _motionBuffer = new();
        private readonly OwnerTickOffset _motionOffset = new();
        private BodyMotionSample _motionCapture;
        private BodyMotionSample _motionPrevious;
        private BodyMotionSample _motionSent;
        private bool _hasMotionSent;
        private bool _motionSkipped;
        private uint _serverMotionTick;

        /// <summary>Whether this peer produces the body's motion: its owner, or the server for a body no one owns.</summary>
        private bool ProducesMotion => IsOwner || (IsServer && !Owner.IsValid);

        /// <summary>Server: the owner changed, so its ticks may run on a different offset.</summary>
        public override void OnOwnershipServer(NetworkConnection previousOwner)
        {
            base.OnOwnershipServer(previousOwner);
            _motionOffset.Reset();
            _hasMotionSent = false;
        }

        /// <summary>The producer: after each tick, sends the motion if it changed, with the one before it if that was held back.</summary>
        private void MotionPostTick()
        {
            if (!ProducesMotion)
            {
                return;
            }

            _motionCapture = _body.MotionNow(TimeManager.Tick);
            bool keyframe = !_hasMotionSent || _motionCapture.Tick - _motionSent.Tick >= KeyframeTicks;
            bool changed = !_hasMotionSent || _motionCapture.Differs(_motionSent);
            if (keyframe || changed)
            {
                if (_motionSkipped && _hasMotionSent)
                {
                    SendMotion(_motionPrevious);
                }

                SendMotion(_motionCapture);
                _motionSent = _motionCapture;
                _hasMotionSent = true;
                _motionSkipped = false;
                if (changed && !IsServer)
                {
                    // The owner's own body shows what it sends: what the server's echo used to bring back.
                    _body.ApplyMotion(_motionCapture);
                }
            }
            else
            {
                _motionSkipped = true;
            }

            _motionPrevious = _motionCapture;
        }

        private void SendMotion(in BodyMotionSample sample)
        {
            if (IsServer)
            {
                RpcMotion(sample);
            }
            else
            {
                CmdMotion(sample);
            }
        }

        /// <summary>The owner's motion: the server takes it, puts it on its own ticks and passes it on.</summary>
        [ServerRpc]
        private void CmdMotion(BodyMotionSample sample, Channel channel = Channel.Unreliable)
        {
            if (!Cache() || !_body.ServerAcceptMotion(ref sample))
            {
                return;
            }

            sample.Tick = _motionOffset.ToServerTick(sample.Tick, TimeManager.Tick);
            if (sample.Tick >= _serverMotionTick)
            {
                // Gameplay reads the newest: a late packet doesn't turn the aim back.
                _serverMotionTick = sample.Tick;
                _body.ApplyMotion(sample);
            }

            RpcRelayMotion(sample);
        }

        [ObserversRpc(ExcludeServer = true)]
        private void RpcMotion(BodyMotionSample sample, Channel channel = Channel.Unreliable) => ReceiveMotion(sample);

        [ObserversRpc(ExcludeOwner = true, ExcludeServer = true)]
        private void RpcRelayMotion(BodyMotionSample sample, Channel channel = Channel.Unreliable) => ReceiveMotion(sample);

        [TargetRpc]
        private void TargetMotion(NetworkConnection connection, BodyMotionSample sample) => ReceiveMotion(sample);

        private void ReceiveMotion(BodyMotionSample sample)
        {
            if (this != null && Cache() && !ProducesMotion)
            {
                _motionBuffer.Add(sample);
            }
        }

        /// <summary>Server: a joining peer gets the newest motion with the body.</summary>
        private void MotionOnSpawn(NetworkConnection connection)
        {
            if (!connection.IsLocalClient && connection != Owner)
            {
                TargetMotion(connection, _body.MotionNow(TimeManager.Tick));
            }
        }

        /// <summary>Everyone but the producer and the server: shows the motion at the render tick.</summary>
        private void MotionUpdate()
        {
            if (!IsServer && !ProducesMotion && _clockRunning && _motionBuffer.Sample(RenderTick, out BodyMotionSample shown))
            {
                _body.ApplyMotion(shown);
            }
        }
    }
}
