using FishNet.Connection;
using FishNet.Object;
using FishNet.Serializing;
using FishNet.Transporting;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The motion stream (Documents/architecture/systems/body-network.md Phase 2, S3 and S4; Phase 4, P4.2 and P4.7): the
    /// root, the aim, the gait velocity and the movement input. The producer (the owner, without the root:
    /// <see cref="BodyOwnerMotion"/>; or the server for a body no one owns) sends a sample unreliably after each tick it changed,
    /// with the one before it if held back, and one a second anyway. The server takes an owner's at once for gameplay (melee and
    /// throws read the newest aim) and puts it on its own ticks (<see cref="OwnerTickOffset"/>); watchers get the root the
    /// server's step reached with the owner's aim of the same tick (<see cref="ServerStepMotion"/>). Every peer but the producer
    /// buffers it (<see cref="BodyMotionBuffer"/>) and shows it at the body's render tick, the server too for all but the root,
    /// which its step owns. While the body is a ragdoll the pose stream places the root instead. A late joiner gets the newest.
    /// </summary>
    public sealed partial class BodyTimeline
    {
        private readonly BodyMotionBuffer _motionBuffer = new();
        /// <summary>Server, for a body an owner steps: the owner's samples, for the aim of each tick it steps.</summary>
        private readonly BodyMotionBuffer _ownerMotion = new();
        private readonly ServerStepMotion _serverStep = new();
        private BodyMotionSample _motionCapture;
        private BodyMotionSample _motionPrevious;
        private BodyMotionSample _motionSent;
        private bool _hasMotionSent;
        private bool _motionSkipped;
        private uint _serverMotionTick;

        /// <summary>Whether this peer produces the body's motion: its owner, or the server for a body no one owns.</summary>
        private bool ProducesMotion => IsOwner || (IsServerInitialized && !Owner.IsValid);

        /// <summary>Server: the owner changed, so its ticks may run on a different offset, and it counts collapses afresh.</summary>
        public override void OnOwnershipServer(NetworkConnection previousOwner)
        {
            base.OnOwnershipServer(previousOwner);
            PoseOwnerChanged();
            _serverStep.Reset();
            _motionBuffer.Clear();
            _ownerMotion.Clear();
            _serverMotionTick = 0;
            _hasMotionSent = false;
        }

        /// <summary>
        /// After each tick, the producer sends the motion if it changed, with the one before it if that was held back. The
        /// server sends the root its own step reached for a body an owner steps (Phase 4, P4.2).
        /// </summary>
        private void MotionPostTick()
        {
            if (ProducesMotion)
            {
                _motionCapture = CaptureMotion(TimeManager.Tick);
            }
            else if (!IsServerInitialized || !_serverStep.TryCapture(this, _ownerMotion, _body, _rider, TimeManager.Tick, out _motionCapture))
            {
                return;
            }

            // Kept across a change of owner: watchers keep the samples they hold.
            if (IsServerInitialized) _motionCapture.Tick = ServerStepMotion.NotBefore(_motionCapture.Tick, _motionPrevious.Tick);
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
                if (changed && !IsServerInitialized)
                {
                    // The owner's own body shows what it sends: what the server's echo used to bring back.
                    BodyMotionSample own = _motionCapture;
                    BodyGridFrame.ToWorld(ref own);
                    _body.ApplyMotion(own);
                }
            }
            else
            {
                _motionSkipped = true;
            }

            _motionPrevious = _motionCapture;
        }

        /// <summary>The producer's motion now: what the body means to do, and on the server the root as it stands.</summary>
        private BodyMotionSample CaptureMotion(uint tick)
        {
            BodyMotionSample sample = _body.MotionNow(tick);
            sample.RootPosition = IsServerInitialized ? transform.position : default;
            sample.RootRotation = IsServerInitialized ? transform.rotation : UnityEngine.Quaternion.identity;
            BodyGridFrame.ToGrid(ref sample, _rider);
            return sample;
        }

        private void SendMotion(in BodyMotionSample sample)
        {
            if (IsServerInitialized)
            {
                RpcMotion(sample);
                ReceiveMotion(sample);
                CountMotionSent(sample, excludeOwner: !ProducesMotion);
            }
            else
            {
                CmdMotion(BodyOwnerMotion.Of(sample));
            }
        }

        /// <summary>The owner's motion, without a root: the server takes it and puts it on its own ticks.</summary>
        [ServerRpc]
        private void CmdMotion(BodyOwnerMotion motion, Channel channel = Channel.Unreliable)
        {
            if (!Cache() || !_body.ServerAcceptMotion(motion, out BodyMotionSample sample))
            {
                return;
            }

            sample.Tick = _serverStep.MotionOffset.ToServerTick(sample.Tick, TimeManager.Tick);
            _serverStep.PacketOffset.ToServerTick(Owner.PacketTick.LastRemoteTick, TimeManager.Tick);
            if (sample.Tick >= _serverMotionTick)
            {
                // Gameplay reads the newest: a late packet doesn't turn the aim back.
                _serverMotionTick = sample.Tick;
                BodyMotionSample newest = sample;
                BodyGridFrame.ToWorld(ref newest);
                _body.ApplyMotion(newest);
            }

            _ownerMotion.Add(sample);
        }

        [ObserversRpc(ExcludeServer = true)]
        private void RpcMotion(BodyMotionSample sample, Channel channel = Channel.Unreliable) => ReceiveMotion(sample);

        private void ReceiveMotion(BodyMotionSample sample)
        {
            if (this != null && Cache() && !ProducesMotion)
            {
                _motionBuffer.Add(sample);
            }
        }

        /// <summary>Server: a joining peer gets the newest motion with the body.</summary>
        private void MotionOnSpawn(NetworkConnection connection, Writer writer)
        {
            if (connection.IsLocalClient || connection == Owner)
            {
                return;
            }

            BodyMotionSample newest = CaptureMotion(TimeManager.Tick);
            if (!ProducesMotion && _motionBuffer.Count > 0)
            {
                _motionBuffer.Sample(_motionBuffer.NewestTick, out newest);
            }

            BodySpawnCopy.WriteMotion(writer, newest);
        }

        /// <summary>
        /// Everyone but the producer: shows the motion at the render tick. The server shows it too, while gameplay there
        /// keeps the newest (<see cref="CmdMotion"/>).
        /// </summary>
        private void MotionUpdate()
        {
            if (ProducesMotion || !_clockRunning || !_motionBuffer.Sample(RenderTick, out BodyMotionSample shown) || !BodyGridFrame.ToWorld(ref shown))
            {
                return;
            }

            if (!_ragdoll.IsRagdollPhase)
            {
                // A ragdoll's root comes with its pose. On the server the step owns the root and puts it back before each step.
                ServerStepMotion.ShowRoot(this, IsServerInitialized, shown.RootPosition, shown.RootRotation);
            }

            if (IsServerInitialized)
            {
                _body.ShowMotion(shown);
            }
            else
            {
                _body.ApplyMotion(shown);
            }
        }
    }
}
