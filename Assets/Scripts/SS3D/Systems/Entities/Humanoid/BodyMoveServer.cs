using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Server: an owner's inputs as the step uses them. One that is late (or unusable) is stood in for by the last, without
    /// its drift and get-up, so a lost packet costs a small correction rather than a stop. After <see cref="RepeatSeconds"/>
    /// with none, the keys count as let go: a client that froze or dropped stops walking (it still falls, coasts and feels the
    /// wind), where it would otherwise run on until its connection timed out.
    /// </summary>
    public sealed class ServerMoveInputs
    {
        /// <summary>How long the last input is repeated before its keys count as let go: a lost packet or two at 150 ms.</summary>
        public const float RepeatSeconds = 0.25f;

        private BodyMoveReplicate _last;
        private float _missingSeconds;

        /// <summary>Whether any input came from the owner yet.</summary>
        public bool HasInput { get; private set; }

        public void Reset()
        {
            _last = default;
            _missingSeconds = 0f;
            HasInput = false;
        }

        /// <summary>
        /// The input to step: <paramref name="input"/> made safe when the owner sent it, else the last one again, a tick on in
        /// both its counters (as the owner would have made it: FishNet's estimate for a missing input can run ahead of the
        /// owner's), with its keys let go once inputs have been missing for longer than <see cref="RepeatSeconds"/>
        /// (<paramref name="tickDelta"/> each).
        /// </summary>
        public BodyMoveReplicate Take(BodyMoveReplicate input, bool created, float tickDelta)
        {
            if (created && input.Sanitize())
            {
                _last = input;
                _missingSeconds = 0f;
                HasInput = true;
                return input;
            }

            _last.SetTick(_last.GetTick() + 1);
            _last.MotionTick++;
            input = _last;
            input.Flags &= ~(BodyMoveFlags.Drift | BodyMoveFlags.GetUp);
            _missingSeconds += tickDelta;
            if (_missingSeconds > RepeatSeconds)
            {
                input.Intent = Vector3.zero;
                input.Flags &= ~BodyMoveFlags.Run;
            }

            return input;
        }
    }

    /// <summary>
    /// Server: when it takes what an owner reports at a get-up. The owner simulates the ragdoll until Phase 5, so only it knows
    /// how fast the body drifted (<see cref="BodyMoveFlags.Drift"/>) and where its get-up left the root
    /// (<see cref="BodyMoveFlags.GetUp"/>): the server starts its own get-up from its copy of the pose, which the owner's
    /// ragdoll has moved on from by the time the owner hears of it (0.2 m in <c>mppm:ragdoll-observer</c>). The server takes
    /// either while the body lies ragdolled or gets up, or for <see cref="GraceSeconds"/> after, each once a window, and the
    /// root at most <see cref="MaxRootMetres"/> from its own. No other root the owner reports is taken: since P4.5 the server's
    /// step alone moves an owned body. Pure, so EditMode tests it (<c>BodyMoveNetTests</c>).
    /// </summary>
    public sealed class GetUpWindow
    {
        /// <summary>How long after the ragdoll and its get-up the server still takes a drift: the owner hears of the get-up late.</summary>
        public const float GraceSeconds = 1.5f;

        /// <summary>The furthest an owner's get-up root may be from the server's (metres).</summary>
        public const float MaxRootMetres = 1.5f;

        private float _until = float.NegativeInfinity;
        private bool _rootTaken;
        private bool _driftTaken;

        /// <summary>The body lies ragdolled or is getting up now (<paramref name="now"/>, seconds).</summary>
        public void Open(float now)
        {
            if (!IsOpen(now))
            {
                _rootTaken = false;
                _driftTaken = false;
            }

            _until = Mathf.Max(_until, now + GraceSeconds);
        }

        public void Reset()
        {
            _until = float.NegativeInfinity;
            _rootTaken = false;
            _driftTaken = false;
        }

        /// <summary>Whether the body lay ragdolled, or got up, within <see cref="GraceSeconds"/>.</summary>
        public bool IsOpen(float now) => now < _until;

        /// <summary>Whether the server takes a drift the owner reports at <paramref name="now"/>: once a window, like the root.</summary>
        public bool TakeDrift(float now)
        {
            if (_driftTaken || !IsOpen(now))
            {
                return false;
            }

            _driftTaken = true;
            return true;
        }

        /// <summary>Whether the server takes the owner's get-up root <paramref name="reported"/> over its own <paramref name="server"/>.</summary>
        public bool TakeRoot(Vector3 reported, Vector3 server, float now)
        {
            if (_rootTaken || !IsOpen(now) || (reported - server).magnitude > MaxRootMetres)
            {
                return false;
            }

            _rootTaken = true;
            return true;
        }
    }

    /// <summary>
    /// Server: the Downed fall's root motion for a body an owner steps (P4.5, Decision 23). The server's animator plays the
    /// fall, each frame's travel adds up here, and the body's next step moves its controller by it, so walls stop it and the
    /// reconcile brings the owner the result.
    /// </summary>
    public sealed class ServerRootMotion
    {
        private Vector3 _pending;

        public void Add(Vector3 delta) => _pending += delta;

        /// <summary>The travel since the last step, cleared.</summary>
        public Vector3 Take()
        {
            Vector3 taken = _pending;
            _pending = Vector3.zero;
            return taken;
        }
    }

    /// <summary>
    /// Server, for a body its owner steps: the motion sample watchers get, and the owner's ticks on the server's. The root is
    /// where the server's step left it; the aim, gait and intent are what the owner sent for the tick it made that input on
    /// (<see cref="BodyMoveReplicate.MotionTick"/>, mapped by <see cref="MotionOffset"/>), so both show at one tick. The owner
    /// writes that tick itself, so it is held to at most <see cref="MaxLagTicks"/> behind the server's (and, like every mapped
    /// tick, <see cref="OwnerTickOffset.MaxLeadTicks"/> ahead): one stuck in the past would stamp the server's root there, and
    /// watchers and late joiners would see the body stand still while the server walks it.
    /// </summary>
    public sealed class ServerStepMotion
    {
        /// <summary>How far the owner's motion ticks (its <c>TimeManager.Tick</c>) run behind the server's.</summary>
        public readonly OwnerTickOffset MotionOffset = new();

        /// <summary>How far the owner's packet ticks (its <c>LocalTick</c>) run behind the server's, for its inputs and actions.</summary>
        public readonly OwnerTickOffset PacketOffset = new();

        private HumanoidLivingController _living;
        private bool _livingCached;

        /// <summary>The owner changed: its ticks may run on different offsets.</summary>
        public void Reset()
        {
            MotionOffset.Reset();
            PacketOffset.Reset();
        }

        /// <summary>
        /// The furthest a stepped root is stamped behind the server's tick: a second, as far as a mapped tick may lead
        /// (<see cref="OwnerTickOffset.MaxLeadTicks"/>). An honest owner's runs a queue behind (11 ticks seen under load, where a
        /// tighter bound put the root off its aim); a stuck one shows the root a second late, still moving.
        /// </summary>
        public const uint MaxLagTicks = OwnerTickOffset.MaxLeadTicks;

        /// <summary>The tick a step that ran the owner's input of <paramref name="motionTick"/> (on the server's) is stamped with.</summary>
        public static uint Stamp(uint motionTick, uint serverTick) =>
            serverTick > MaxLagTicks ? System.Math.Max(motionTick, serverTick - MaxLagTicks) : motionTick;

        public bool TryCapture(Component body, BodyMotionBuffer ownerMotion, HumanoidBodyStateMachine state, uint serverTick,
            out BodyMotionSample sample)
        {
            sample = default;
            if (!_livingCached)
            {
                body.TryGetComponent(out _living);
                _livingCached = true;
            }

            if (_living == null || !_living.TakeServerStep(out uint ownerTick))
            {
                return false;
            }

            MotionOffset.TryMap(ownerTick, serverTick, out uint motionTick);
            uint tick = Stamp(motionTick, serverTick);
            if (!ownerMotion.Sample(tick, out sample))
            {
                sample = state.MotionNow(tick);
            }

            sample.Tick = tick;
            sample.RootPosition = _living.transform.position;
            sample.RootRotation = _living.transform.rotation;
            return true;
        }

        /// <summary>
        /// Shows the body's root at the render tick: written on a watcher; on the server drawn over the stepped root, which the
        /// next step starts from again (<see cref="HumanoidLivingController.DrawServerRoot"/>).
        /// </summary>
        public static void ShowRoot(Component body, bool server, Vector3 position, Quaternion rotation)
        {
            if (!server)
            {
                body.transform.SetPositionAndRotation(position, rotation);
            }
            else if (body.TryGetComponent(out HumanoidLivingController living))
            {
                living.DrawServerRoot(position, rotation);
            }
        }
    }
}
