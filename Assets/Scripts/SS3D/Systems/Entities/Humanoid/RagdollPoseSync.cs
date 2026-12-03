using System.Diagnostics;
using System.Linq;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Serializing;
using FishNet.Transporting;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Sends a ragdoll's whole pose as one message per tick and shows it on every other peer at one render tick
    /// (Documents/architecture/2026-12_body-network-state.md Phase 1). Replaced the 13 bone <c>NetworkTransform</c>s, each
    /// interpolated on its own clock against the root's.
    /// <para>
    /// The physics authority (<see cref="Ragdoll.IsRagdollPhysicsAuthority"/>) captures the root, the hips and every
    /// <see cref="RagdollPoseRig"/> bone after each tick while it simulates a ragdoll, and sends it unreliably: an owner
    /// through the server, which keeps a copy and relays it, the server straight to the observers. A pose at rest stops
    /// sending, apart from one a second for a lost packet or a late joiner. Every other peer buffers the snapshots
    /// (<see cref="RagdollPoseBuffer"/>) and writes the interpolated pose to the root and the bones each frame, after the
    /// root's own <c>NetworkTransform</c> and before anything that reads the bones; the bones stay kinematic there.
    /// </para>
    /// <para>
    /// Edges: nothing is shown until the presentation says ragdoll here (<see cref="Ragdoll.IsRagdollPhase"/>); snapshots
    /// that come first wait in the buffer. When it ends, the bones keep the last pose shown, which the get-up blends from,
    /// and the buffer ignores the rest of that collapse. A late joiner gets the newest pose with its spawn.
    /// </para>
    /// </summary>
    [DefaultExecutionOrder(1)]
    public sealed class RagdollPoseSync : NetworkBehaviour
    {
        /// <summary>A pose at rest is sent again this often anyway (ticks).</summary>
        private const int KeyframeTicks = 30;

        /// <summary>The server numbers its collapses with the top bit set, an owner without, so the two never look alike.</summary>
        private const byte ServerCollapseBit = 0x80;

        private Ragdoll _ragdoll;
        private Transform _hips;
        private Transform[] _bones;
        private RagdollPoseBuffer _buffer;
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

        // Server, relaying an owner's pose.
        private readonly PoseRelayGuard _relayGuard = new();

        /// <summary>Whether this peer shows the ragdoll from received snapshots this frame.</summary>
        public bool IsShowingSnapshots { get; private set; }

        /// <summary>The tick the ragdoll is shown at while <see cref="IsShowingSnapshots"/>.</summary>
        public double ShownTick => _buffer?.RenderTick ?? 0;

        /// <summary>How many bones a snapshot carries; tests and counters read it.</summary>
        public int BoneCount => _bones?.Length ?? 0;

        public override void OnStartNetwork()
        {
            base.OnStartNetwork();
            Cache();
            TimeManager.OnPostTick += OnPostTick;
        }

        public override void OnStopNetwork()
        {
            if (TimeManager != null)
            {
                TimeManager.OnPostTick -= OnPostTick;
            }

            base.OnStopNetwork();
        }

        /// <summary>
        /// A reconnected owner, or a new one, numbers its collapses from the start again: the collapse this peer closed last
        /// may be its next (a body knocked down, reconnected and knocked down again froze standing for everyone else).
        /// </summary>
        public override void OnOwnershipServer(NetworkConnection prevOwner)
        {
            base.OnOwnershipServer(prevOwner);
            if (Cache())
            {
                _buffer.ForgetClosed();
                _relayGuard.Reset();
            }
        }

        /// <inheritdoc cref="OnOwnershipServer"/>
        public override void OnOwnershipClient(NetworkConnection prevOwner)
        {
            base.OnOwnershipClient(prevOwner);
            if (Cache())
            {
                _buffer.ForgetClosed();
            }
        }

        /// <summary>Server: a joining peer gets the newest pose with the body, not up to a second later.</summary>
        public override void OnSpawnServer(NetworkConnection connection)
        {
            base.OnSpawnServer(connection);
            if (!Cache() || !_ragdoll.IsRagdollPhase || (connection == Owner && !_ragdoll.IsRagdollPhysicsAuthority()))
            {
                return;
            }

            if (_ragdoll.IsRagdollPhysicsAuthority())
            {
                Capture(ref _probe, _sending ? _collapse : (byte)(_collapse | ServerCollapseBit));
                TargetPose(connection, _probe);
            }
            else if (_buffer.TryGetNewest(out RagdollPoseSnapshot newest))
            {
                TargetPose(connection, newest);
            }
        }

        /// <summary>
        /// The world position the received data puts the hips at, at <paramref name="tick"/>: what a peer showing the
        /// ragdoll should show then. False with no data. For <c>mppm:ragdoll-observer</c>'s hips check.
        /// </summary>
        public bool TryGetDataHips(double tick, out Vector3 hips)
        {
            hips = default;
            if (!Cache() || !_buffer.Sample(tick, ref _probe))
            {
                return false;
            }

            Matrix4x4 root = Matrix4x4.TRS(_probe.RootPosition, _probe.RootRotation, transform.lossyScale);
            Matrix4x4 armatureInRoot = transform.worldToLocalMatrix * _hips.parent.localToWorldMatrix;
            hips = (root * armatureInRoot).MultiplyPoint3x4(_probe.HipsLocalPosition);
            return true;
        }

        private bool Cache()
        {
            if (_ragdoll != null)
            {
                return true;
            }

            _ragdoll = GetComponent<Ragdoll>();
            Animator animator = GetComponent<Animator>();
            Transform[] parts = GetComponentsInChildren<RagdollPart>(true).Select(part => part.transform).ToArray();
            _hips = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Hips) : null;
            if (_hips == null && parts.Length > 0)
            {
                _hips = parts[0];
            }

            if (_ragdoll == null || _hips == null)
            {
                _ragdoll = null;
                return false;
            }

            _bones = RagdollPoseRig.Bones(_hips, parts);
            _buffer = new RagdollPoseBuffer(_bones.Length);
            _capture = RagdollPoseSnapshot.WithBones(_bones.Length);
            _previousCapture = RagdollPoseSnapshot.WithBones(_bones.Length);
            _lastSent = RagdollPoseSnapshot.WithBones(_bones.Length);
            _shown = RagdollPoseSnapshot.WithBones(_bones.Length);
            _probe = RagdollPoseSnapshot.WithBones(_bones.Length);
            return true;
        }

        /// <summary>Authority: after each tick, sends the pose if it moved, with the one before it if that was held back.</summary>
        private void OnPostTick()
        {
            if (!IsSpawned || !Cache())
            {
                return;
            }

            long started = Stopwatch.GetTimestamp();
            bool simulating = _ragdoll.IsRagdollPhase && _ragdoll.IsRagdollPhysicsAuthority();
            if (simulating && !_sending)
            {
                // A new collapse: a new number, so receivers start a new timeline.
                _collapse = (byte)(((_collapse + 1) & ~ServerCollapseBit) | (IsServer ? ServerCollapseBit : 0));
                _hasPrevious = false;
                _hasLastSent = false;
                _skipped = false;
            }

            _sending = simulating;
            if (simulating)
            {
                Capture(ref _capture, _collapse);
                bool keyframe = !_hasLastSent || _capture.Tick - _lastSent.Tick >= KeyframeTicks;
                if (keyframe || _capture.Differs(_lastSent))
                {
                    if (_skipped && _hasPrevious)
                    {
                        // The last held-back pose first, so the motion starts from there and not a second ago.
                        Send(_previousCapture);
                    }

                    Send(_capture);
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

            if (IsServer)
            {
                BodyNetworkCounters.AddUpdateTime(this, Stopwatch.GetTimestamp() - started);
            }
        }

        /// <summary>Everyone but the authority: shows the pose at this frame's render tick while ragdolled here.</summary>
        private void Update()
        {
            if (!IsSpawned || !Cache())
            {
                return;
            }

            long started = Stopwatch.GetTimestamp();
            bool receiving = _ragdoll.IsRagdollPhase && !_ragdoll.IsRagdollPhysicsAuthority();
            if (_receiving && !receiving)
            {
                // The bones keep the last pose shown: the get-up blends from it.
                _buffer.Close();
            }

            _receiving = receiving;
            IsShowingSnapshots = receiving && _buffer.Advance(Time.deltaTime, TimeManager.TickRate)
                && _buffer.Sample(_buffer.RenderTick, ref _shown);
            if (IsShowingSnapshots)
            {
                Apply(_shown);
            }

            if (IsServer)
            {
                BodyNetworkCounters.AddUpdateTime(this, Stopwatch.GetTimestamp() - started);
                BodyNetworkCounters.Tick(NetworkManager);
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

        private void Apply(in RagdollPoseSnapshot pose)
        {
            transform.SetPositionAndRotation(pose.RootPosition, pose.RootRotation);
            _hips.localPosition = pose.HipsLocalPosition;
            for (int i = 0; i < _bones.Length; i++)
            {
                _bones[i].localRotation = pose.BoneRotations[i];
            }
        }

        private void Send(in RagdollPoseSnapshot snapshot)
        {
            if (IsServer)
            {
                RpcPose(snapshot);
                CountSent(snapshot, excludeOwner: false);
            }
            else
            {
                CmdPose(snapshot);
            }
        }

        private void Receive(RagdollPoseSnapshot snapshot)
        {
            if (this != null && Cache() && !_ragdoll.IsRagdollPhysicsAuthority())
            {
                _buffer.Add(snapshot);
            }
        }

        /// <summary>
        /// The owner's pose: the server keeps it and passes it on. Dropped unless the owner simulates the ragdoll, and when
        /// <see cref="PoseRelayGuard"/> finds it too frequent or too far ahead of the server's tick.
        /// </summary>
        [ServerRpc]
        private void CmdPose(RagdollPoseSnapshot snapshot, Channel channel = Channel.Unreliable)
        {
            if (!Cache() || !_ragdoll.IsRagdollPhase || _ragdoll.IsRagdollPhysicsAuthority()
                || !_relayGuard.Accept(TimeManager.Tick, snapshot.Tick))
            {
                return;
            }

            long started = Stopwatch.GetTimestamp();
            Receive(snapshot);
            RpcRelayPose(snapshot);
            CountSent(snapshot, excludeOwner: true);
            BodyNetworkCounters.AddUpdateTime(this, Stopwatch.GetTimestamp() - started);
        }

        [ObserversRpc(ExcludeServer = true)]
        private void RpcPose(RagdollPoseSnapshot snapshot, Channel channel = Channel.Unreliable) => Receive(snapshot);

        [ObserversRpc(ExcludeOwner = true, ExcludeServer = true)]
        private void RpcRelayPose(RagdollPoseSnapshot snapshot, Channel channel = Channel.Unreliable) => Receive(snapshot);

        [TargetRpc]
        private void TargetPose(NetworkConnection connection, RagdollPoseSnapshot snapshot) => Receive(snapshot);

        /// <summary>Server: tallies the payload once for each peer it went to (<see cref="BodyNetworkCounters"/>).</summary>
        private void CountSent(in RagdollPoseSnapshot snapshot, bool excludeOwner)
        {
            int recipients = 0;
            foreach (NetworkConnection observer in Observers)
            {
                if (!observer.IsLocalClient && !(excludeOwner && observer == Owner))
                {
                    recipients++;
                }
            }

            if (recipients == 0)
            {
                return;
            }

            PooledWriter writer = WriterPool.GetWriter();
            writer.WriteRagdollPoseSnapshot(snapshot);
            int bytes = writer.Length;
            writer.Store();
            BodyNetworkCounters.AddBytes(this, BodyNetworkCounters.Channel.RagdollPose, bytes * recipients);
        }
    }
}
