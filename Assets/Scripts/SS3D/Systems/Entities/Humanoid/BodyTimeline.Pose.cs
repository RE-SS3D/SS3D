using System.Linq;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Serializing;
using FishNet.Transporting;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The ragdoll pose stream (Documents/architecture/2026-12_body-network-state.md Phase 1), which replaced the 13 bone
    /// <c>NetworkTransform</c>s, each interpolated on its own clock against the root's.
    /// <para>
    /// The physics authority (<see cref="Ragdoll.IsRagdollPhysicsAuthority"/>) captures the root, the hips and every
    /// <see cref="RagdollPoseRig"/> bone after each tick while it simulates a ragdoll, and sends it unreliably: an owner
    /// through the server, which keeps a copy and relays it, the server straight to the observers. A pose at rest stops
    /// sending, apart from one a second for a lost packet or a late joiner. Every other peer buffers the snapshots
    /// (<see cref="RagdollPoseBuffer"/>) and writes the pose at the body's render tick to the root and the bones each frame;
    /// the bones stay kinematic there.
    /// </para>
    /// <para>
    /// Edges: nothing is shown until the presentation says ragdoll here (<see cref="Ragdoll.IsRagdollPhase"/>); snapshots
    /// that come first wait in the buffer. When it ends, the bones keep the last pose shown, which the get-up blends from,
    /// and the buffer ignores the rest of that collapse. A late joiner gets the newest pose with its spawn.
    /// </para>
    /// </summary>
    public sealed partial class BodyTimeline
    {
        /// <summary>A pose at rest is sent again this often anyway (ticks).</summary>
        private const int KeyframeTicks = 30;

        /// <summary>The server numbers its collapses with the top bit set, an owner without, so the two never look alike.</summary>
        private const byte ServerCollapseBit = 0x80;

        private Transform _hips;
        private Transform[] _bones;
        private RagdollPoseBuffer _poseBuffer;
        private RagdollPoseSnapshot _capture;
        private RagdollPoseSnapshot _previousCapture;
        private RagdollPoseSnapshot _lastSent;
        private RagdollPoseSnapshot _shown;
        private RagdollPoseSnapshot _probe;

        // Authority.
        private bool _sending;
        private bool _hasPrevious;
        private bool _hasLastSent;
        private bool _skipped;
        private byte _collapse;

        // Everyone else.
        private bool _receiving;

        // The server, relaying an owner's pose onto its own ticks.
        private readonly OwnerPoseRelay _ownerPose = new();

        /// <summary>Whether this peer shows the ragdoll from received snapshots this frame.</summary>
        public bool IsShowingSnapshots { get; private set; }

        /// <summary>The tick the ragdoll is shown at while <see cref="IsShowingSnapshots"/>.</summary>
        public double ShownTick => RenderTick;

        /// <summary>How many bones a snapshot carries; tests and counters read it.</summary>
        public int BoneCount => _bones?.Length ?? 0;

        /// <summary>
        /// The body changed hands: a reconnected owner, or a new one, numbers its collapses from the start again, so the
        /// collapse this peer closed last may be its next (a body knocked down, reconnected and knocked down again froze
        /// standing for everyone else). Its ticks may run on a different offset too. The events still held apply now
        /// (<see cref="EventsOwnerChanged"/>).
        /// </summary>
        private void PoseOwnerChanged()
        {
            if (!Cache())
            {
                return;
            }

            EventsOwnerChanged();
            _poseBuffer.ForgetClosed();
            if (IsServerInitialized)
            {
                _ownerPose.Reset();
            }
        }

        public override void OnOwnershipClient(NetworkConnection prevOwner)
        {
            base.OnOwnershipClient(prevOwner);
            PoseOwnerChanged();
        }

        /// <summary>Server: a joining peer gets the body's state, newest motion and pose with the spawn (<see cref="BodySpawnCopy"/>).</summary>
        public override void WritePayload(NetworkConnection connection, Writer writer)
        {
            base.WritePayload(connection, writer);
            if (IsServerInitialized && connection.IsValid && Cache())
            {
                EventsOnSpawn(connection, writer);
                MotionOnSpawn(connection, writer);
                if (_ragdoll.IsRagdollPhase && (connection != Owner || _ragdoll.IsRagdollPhysicsAuthority()))
                {
                    if (_ragdoll.IsRagdollPhysicsAuthority())
                    {
                        Capture(ref _probe, _sending ? _collapse : (byte)(_collapse | ServerCollapseBit));
                        BodySpawnCopy.WritePose(writer, _probe);
                    }
                    else if (_poseBuffer.TryGetNewest(out RagdollPoseSnapshot newest))
                    {
                        BodySpawnCopy.WritePose(writer, newest);
                    }
                }
            }

            BodySpawnCopy.WriteEnd(writer);
        }

        public override void ReadPayload(NetworkConnection connection, Reader reader)
        {
            base.ReadPayload(connection, reader);
            _spawnCopy.Read(reader);
        }

        /// <summary>A joining peer applies its copy once every component of the body has started (a ragdoll already lying).</summary>
        public override void OnStartClient()
        {
            base.OnStartClient();
            if (Cache())
            {
                _spawnCopy.Apply((kind, code, detail) => ApplyEvent((EventKind)kind, code, detail, snap: true), ReceiveMotion,
                    ReceivePose);
            }
        }

        /// <summary>
        /// The world position the received data puts the hips at, at <paramref name="tick"/>: what a peer showing the
        /// ragdoll should show then. False with no data. For <c>mppm:ragdoll-observer</c>'s hips check.
        /// </summary>
        public bool TryGetDataHips(double tick, out Vector3 hips)
        {
            hips = default;
            if (!Cache() || !_poseBuffer.Sample(tick, ref _probe))
            {
                return false;
            }

            Matrix4x4 root = Matrix4x4.TRS(_probe.RootPosition, _probe.RootRotation, transform.lossyScale);
            Matrix4x4 armatureInRoot = transform.worldToLocalMatrix * _hips.parent.localToWorldMatrix;
            hips = (root * armatureInRoot).MultiplyPoint3x4(_probe.HipsLocalPosition);
            return true;
        }

        private bool CachePose()
        {
            if (_poseBuffer != null)
            {
                return true;
            }

            Animator animator = GetComponent<Animator>();
            Transform[] parts = GetComponentsInChildren<RagdollPart>(true).Select(part => part.transform).ToArray();
            _hips = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Hips) : null;
            if (_hips == null && parts.Length > 0)
            {
                _hips = parts[0];
            }

            if (_hips == null)
            {
                return false;
            }

            _bones = RagdollPoseRig.Bones(_hips, parts);
            _poseBuffer = new RagdollPoseBuffer(_bones.Length);
            _capture = RagdollPoseSnapshot.WithBones(_bones.Length);
            _previousCapture = RagdollPoseSnapshot.WithBones(_bones.Length);
            _lastSent = RagdollPoseSnapshot.WithBones(_bones.Length);
            _shown = RagdollPoseSnapshot.WithBones(_bones.Length);
            _probe = RagdollPoseSnapshot.WithBones(_bones.Length);
            return true;
        }

        /// <summary>Authority: after each tick, sends the pose if it moved, with the one before it if that was held back.</summary>
        private void PosePostTick()
        {
            bool simulating = _ragdoll.IsRagdollPhase && _ragdoll.IsRagdollPhysicsAuthority();
            if (simulating && !_sending)
            {
                // A new collapse: a new number, so receivers start a new timeline.
                _collapse = (byte)(((_collapse + 1) & ~ServerCollapseBit) | (IsServerInitialized ? ServerCollapseBit : 0));
                _hasPrevious = false;
                _hasLastSent = false;
                _skipped = false;
            }

            _sending = simulating;
            if (!simulating)
            {
                return;
            }

            Capture(ref _capture, _collapse);
            bool keyframe = !_hasLastSent || _capture.Tick - _lastSent.Tick >= KeyframeTicks;
            if (keyframe || _capture.Differs(_lastSent))
            {
                if (_skipped && _hasPrevious)
                {
                    // The last held-back pose first, so the motion starts from there and not a second ago.
                    SendPose(_previousCapture);
                }

                SendPose(_capture);
                _lastSent.CopyFrom(_capture);
                _hasLastSent = true;
                _skipped = false;
            }
            else
            {
                _skipped = true;
            }

            _previousCapture.CopyFrom(_capture);
            _hasPrevious = true;
        }

        /// <summary>Before the clock moves: a ragdoll that ended here closes its stream.</summary>
        private void PoseBeforeClock()
        {
            bool receiving = _ragdoll.IsRagdollPhase && !_ragdoll.IsRagdollPhysicsAuthority();
            if (_receiving && !receiving)
            {
                // The bones keep the last pose shown: the get-up blends from it.
                _poseBuffer.Close();
            }

            _receiving = receiving;
        }

        /// <summary>Everyone but the authority: shows the pose at the render tick while ragdolled here.</summary>
        private void PoseUpdate()
        {
            IsShowingSnapshots = _receiving && _clockRunning && _poseBuffer.Count > 0 && _poseBuffer.Sample(RenderTick, ref _shown);
            if (IsShowingSnapshots)
            {
                ApplyPose(_shown);
            }
        }

        private void Capture(ref RagdollPoseSnapshot into, byte collapse)
        {
            into.Tick = TimeManager.Tick;
            into.Collapse = collapse;
            into.RootPosition = transform.position;
            into.RootRotation = transform.rotation;
            into.HipsLocalPosition = _hips.localPosition;
            for (int i = 0; i < _bones.Length; i++)
            {
                into.BoneRotations[i] = _bones[i].localRotation;
            }
        }

        private void ApplyPose(in RagdollPoseSnapshot pose)
        {
            transform.SetPositionAndRotation(pose.RootPosition, pose.RootRotation);
            _hips.localPosition = pose.HipsLocalPosition;
            for (int i = 0; i < _bones.Length; i++)
            {
                _bones[i].localRotation = pose.BoneRotations[i];
            }
        }

        private void SendPose(in RagdollPoseSnapshot snapshot)
        {
            if (IsServerInitialized)
            {
                RpcPose(snapshot);
                CountPoseSent(snapshot, excludeOwner: false);
            }
            else
            {
                CmdPose(snapshot);
            }
        }

        private void ReceivePose(RagdollPoseSnapshot snapshot)
        {
            if (this != null && Cache() && !_ragdoll.IsRagdollPhysicsAuthority())
            {
                _poseBuffer.Add(snapshot);
            }
        }

        /// <summary>
        /// The owner's pose: the server puts it on its own ticks, keeps it and passes it on. Dropped unless the owner simulates
        /// the ragdoll, and when <see cref="OwnerPoseRelay"/> finds it too frequent or too far ahead of the server's tick.
        /// </summary>
        [ServerRpc]
        private void CmdPose(RagdollPoseSnapshot snapshot, Channel channel = Channel.Unreliable)
        {
            if (!Cache() || !_ragdoll.IsRagdollPhase || _ragdoll.IsRagdollPhysicsAuthority()
                || !_ownerPose.TryRestamp(ref snapshot, TimeManager.Tick))
            {
                return;
            }

            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            ReceivePose(snapshot);
            RpcRelayPose(snapshot);
            CountPoseSent(snapshot, excludeOwner: true);
            BodyNetworkCounters.AddUpdateTime(this, System.Diagnostics.Stopwatch.GetTimestamp() - started);
        }

        [ObserversRpc(ExcludeServer = true)]
        private void RpcPose(RagdollPoseSnapshot snapshot, Channel channel = Channel.Unreliable) => ReceivePose(snapshot);

        [ObserversRpc(ExcludeOwner = true, ExcludeServer = true)]
        private void RpcRelayPose(RagdollPoseSnapshot snapshot, Channel channel = Channel.Unreliable) => ReceivePose(snapshot);

        /// <summary>Server: tallies the payload once for each peer it went to (<see cref="BodyNetworkCounters"/>).</summary>
        private void CountPoseSent(in RagdollPoseSnapshot snapshot, bool excludeOwner)
        {
            int recipients = BodyNetworkCounters.Recipients(this, excludeOwner);
            if (recipients > 0)
            {
                PooledWriter writer = WriterPool.Retrieve();
                writer.WriteRagdollPoseSnapshot(snapshot);
                BodyNetworkCounters.AddBytes(this, BodyNetworkCounters.Channel.RagdollPose, writer.Length * recipients);
                writer.Store();
            }
        }

        /// <summary>Server: the same for a motion sample.</summary>
        private void CountMotionSent(in BodyMotionSample sample, bool excludeOwner)
        {
            int recipients = BodyNetworkCounters.Recipients(this, excludeOwner);
            if (recipients > 0)
            {
                PooledWriter writer = WriterPool.Retrieve();
                writer.WriteBodyMotionSample(sample);
                BodyNetworkCounters.AddBytes(this, BodyNetworkCounters.Channel.Motion, writer.Length * recipients);
                writer.Store();
            }
        }
    }
}
