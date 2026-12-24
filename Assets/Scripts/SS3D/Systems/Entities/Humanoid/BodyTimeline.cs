using System.Diagnostics;
using FishNet.Object;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Shuttles;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The one component that replicates a humanoid body's state (Documents/architecture/systems/body-network.md
    /// Decision 1), and the body's one render clock on every peer that doesn't produce that state (<see cref="BodyRenderClock"/>,
    /// Decision 2). Each kind of state is a stream on the same clock, in its own partial file:
    /// <list type="bullet">
    /// <item><description>the ragdoll pose, one snapshot a tick (<c>BodyTimeline.Pose.cs</c>, Phase 1).</description></item>
    /// <item><description>discrete changes as tick-stamped events (<c>BodyTimeline.Events.cs</c>, Phase 2).</description></item>
    /// <item><description>the root, the aim, the gait velocity and the movement input, every tick they change (<c>BodyTimeline.Motion.cs</c>, Phase 2).</description></item>
    /// </list>
    /// Runs before anything that reads the root or the bones.
    /// </summary>
    [DefaultExecutionOrder(1)]
    public sealed partial class BodyTimeline : NetworkBehaviour
    {
        private Ragdoll _ragdoll;
        private BodyRenderClock _clock;
        private GridRider _rider;

        /// <summary>Whether the clock has something to show this frame.</summary>
        private bool _clockRunning;

        /// <summary>The tick this peer shows the body at; meaningful while any stream holds data.</summary>
        public double RenderTick => _clock?.RenderTick ?? 0;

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

        private bool Cache()
        {
            if (_ragdoll != null)
            {
                return true;
            }

            _ragdoll = GetComponent<Ragdoll>();
            _body = GetComponent<HumanoidBodyStateMachine>();
            _draggable = GetComponent<BodyDraggable>();
            if (_ragdoll == null || _body == null || !CachePose())
            {
                _ragdoll = null;
                return false;
            }

            _rider = GridRider.Of(gameObject);
            _clock = new BodyRenderClock();
            _clock.Add(_poseBuffer);
            _clock.Add(_motionBuffer);
            _clock.Add(_serverTick);
            return true;
        }

        /// <summary>The producer: after each tick, sends what changed on each stream.</summary>
        private void OnPostTick()
        {
            if (!IsSpawned || !Cache())
            {
                return;
            }

            long started = Stopwatch.GetTimestamp();
            if (IsServerInitialized && (!Owner.IsValid || _ragdoll.IsRagdollPhase))
            {
                _rider.ServerFollowLoose();
            }

            PosePostTick();
            MotionPostTick();
            if (IsServerInitialized)
            {
                BodyNetworkCounters.AddUpdateTime(this, Stopwatch.GetTimestamp() - started);
            }
        }

        /// <summary>Everyone else: moves the clock on and shows each stream at its tick.</summary>
        private void Update()
        {
            if (!IsSpawned || !Cache())
            {
                return;
            }

            long started = Stopwatch.GetTimestamp();
            EventsBeforeClock();
            _clock.Delay = IsServerInitialized ? BodyRenderClock.ServerDelayTicks : BodyRenderClock.DelayTicks;
            _clockRunning = _clock.Advance(Time.deltaTime, TimeManager.TickRate);
            EventsUpdate();
            MotionUpdate();
            PoseUpdate();
            if (IsServerInitialized)
            {
                BodyNetworkCounters.AddUpdateTime(this, Stopwatch.GetTimestamp() - started);
                BodyNetworkCounters.Tick(NetworkManager);
            }
        }
    }
}
