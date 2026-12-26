using System.Linq;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Serializing;
using FishNet.Transporting;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The ragdoll pose stream (Documents/architecture/systems/body-network.md Phase 1), which replaced the 13 bone
    /// <c>NetworkTransform</c>s, each interpolated on its own clock against the root's.
    /// <para>
    /// The server simulates every ragdoll (Phase 5). It captures the root, the hips and every <see cref="RagdollPoseRig"/>
    /// bone after each tick while it simulates one, and sends it unreliably to every client, the body's owner included. A
    /// pose at rest stops sending, apart from one a second for a lost packet or a late joiner. Every client buffers the snapshots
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

        /// <summary>
        /// How long the shown collapse eases from where the body stood here onto the server's (seconds). An owner predicts its
        /// body a quarter second ahead, so a body blown along was floored 1 to 1.5 m from where it stood on its own screen,
        /// and jumped there (mppm:wind-door, 2026-12-14).
        /// </summary>
        private const float CollapseEaseSeconds = 0.25f;

        /// <summary>Further than this the root was placed, not predicted: the collapse shows where it is (metres).</summary>
        private const float MaxCollapseEaseMetres = 3f;

        private Vector3 _collapseOffset;
        private float _collapseEaseStart;
        private bool _collapseStarting;

        /// <summary>How far the shown pose sits from the data this frame while a collapse eases in (<see cref="CollapseEaseSeconds"/>).</summary>
        public Vector3 ShownCollapseOffset { get; private set; }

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

        // Every client.
        private bool _receiving;

        /// <summary>Whether this peer shows the ragdoll from received snapshots this frame.</summary>
        public bool IsShowingSnapshots { get; private set; }

        /// <summary>The tick the ragdoll is shown at while <see cref="IsShowingSnapshots"/>.</summary>
        public double ShownTick => RenderTick;

        /// <summary>How many bones a snapshot carries; tests and counters read it.</summary>
        public int BoneCount => _bones?.Length ?? 0;

        /// <summary>The body changed hands: the events still held apply now (<see cref="EventsOwnerChanged"/>).</summary>
        private void PoseOwnerChanged()
        {
            if (Cache())
            {
                EventsOwnerChanged();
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
                if (_ragdoll.IsRagdollPhase)
                {
                    Capture(ref _probe, _collapse);
                    BodySpawnCopy.WritePose(writer, _probe);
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
            if (!Cache() || !_poseBuffer.Sample(tick, ref _probe) || !BodyGridFrame.ToWorld(ref _probe))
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

        /// <summary>Server: after each tick, sends the pose if it moved, with the one before it if that was held back.</summary>
        private void PosePostTick()
        {
            bool simulating = IsServerInitialized && _ragdoll.IsRagdollPhase;
            if (simulating && !_sending)
            {
                // A new collapse: a new number, so receivers start a new timeline.
                _collapse++;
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

        /// <summary>
        /// Every client: shows the pose at the render tick while ragdolled here. Decided after this frame's events applied, so
        /// a collapse shows its pose the frame it applies, and a get-up's blend isn't overwritten the frame it starts.
        /// </summary>
        private void PoseUpdate()
        {
            bool receiving = _ragdoll.IsRagdollPhase && !IsServerInitialized;
            if (_receiving && !receiving)
            {
                // The bones keep the last pose shown: the get-up blends from it.
                _poseBuffer.Close();
            }

            _collapseStarting |= receiving && !_receiving;
            _receiving = receiving;
            IsShowingSnapshots = _receiving && _clockRunning && _poseBuffer.Count > 0 && _poseBuffer.Sample(RenderTick, ref _shown)
                && BodyGridFrame.ToWorld(ref _shown);
            if (!IsShowingSnapshots)
            {
                return;
            }

            if (_collapseStarting)
            {
                // The collapse starts from where the body stood here, then slides onto the server's pose.
                _collapseStarting = false;
                _collapseOffset = transform.position - _shown.RootPosition;
                _collapseOffset = _collapseOffset.magnitude <= MaxCollapseEaseMetres ? _collapseOffset : Vector3.zero;
                _collapseEaseStart = Time.time;
            }

            float left = 1f - Mathf.Clamp01((Time.time - _collapseEaseStart) / CollapseEaseSeconds);
            ShownCollapseOffset = _collapseOffset * left;
            ApplyPose(_shown, ShownCollapseOffset);
        }

        private void Capture(ref RagdollPoseSnapshot into, byte collapse)
        {
            into.Tick = TimeManager.Tick;
            into.Collapse = collapse;
            into.RootPosition = transform.position;
            into.RootRotation = transform.rotation;
            BodyGridFrame.ToGrid(ref into, _rider);
            into.HipsLocalPosition = _hips.localPosition;
            for (int i = 0; i < _bones.Length; i++)
            {
                into.BoneRotations[i] = _bones[i].localRotation;
            }
        }

        private void ApplyPose(in RagdollPoseSnapshot pose, Vector3 offset)
        {
            transform.SetPositionAndRotation(pose.RootPosition + offset, pose.RootRotation);
            _hips.localPosition = pose.HipsLocalPosition;
            for (int i = 0; i < _bones.Length; i++)
            {
                _bones[i].localRotation = pose.BoneRotations[i];
            }
        }

        private void SendPose(in RagdollPoseSnapshot snapshot)
        {
            RpcPose(snapshot);
            CountPoseSent(snapshot);
        }

        private void ReceivePose(RagdollPoseSnapshot snapshot)
        {
            if (this != null && Cache() && !IsServerInitialized)
            {
                _poseBuffer.Add(snapshot);
            }
        }

        [ObserversRpc(ExcludeServer = true)]
        private void RpcPose(RagdollPoseSnapshot snapshot, Channel channel = Channel.Unreliable) => ReceivePose(snapshot);

        /// <summary>Server: tallies the payload once for each peer it went to (<see cref="BodyNetworkCounters"/>).</summary>
        private void CountPoseSent(in RagdollPoseSnapshot snapshot)
        {
            int recipients = BodyNetworkCounters.Recipients(this, excludeOwner: false);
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
