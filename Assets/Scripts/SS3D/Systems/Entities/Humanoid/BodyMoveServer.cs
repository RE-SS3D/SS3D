using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Shuttles;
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

        /// <summary>Whether the last <see cref="Take"/> stood in for a missing input (<see cref="BodyInputCounters"/>).</summary>
        public bool LastWasStandIn { get; private set; }

        public void Reset()
        {
            _last = default;
            _missingSeconds = 0f;
            HasInput = false;
            LastWasStandIn = false;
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
                LastWasStandIn = false;
                return input;
            }

            _last.SetTick(_last.GetTick() + 1);
            _last.MotionTick++;
            input = _last;
            LastWasStandIn = true;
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
        private uint _lastStamp;

        /// <summary>The owner changed: its ticks may run on different offsets. The last stamp stays, as watchers keep the samples they hold.</summary>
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

        /// <summary>
        /// The tick the server sends the body's next sample on: never before the last one it gave. A quicker packet shrinks the
        /// owner's offset (<see cref="OwnerTickOffset"/>), which puts the next steps back before ones already sent: every peer, the
        /// server too, would go on drawing the body where the older step left it until the ticks caught up. Held on the last tick
        /// instead, each replaces the one there (<see cref="BodyMotionBuffer.Add"/>) and shows at once.
        /// </summary>
        /// <param name="ownerTick">The motion tick of the owner's input the step ran; null for a body the server moves itself.</param>
        /// <param name="madeAt">The tick that input was made on, on the server's ticks: what its aim is looked up at, never held.</param>
        public uint NextStamp(uint? ownerTick, uint serverTick, out uint madeAt)
        {
            madeAt = serverTick;
            if (ownerTick.HasValue)
            {
                MotionOffset.TryMap(ownerTick.Value, serverTick, out uint motionTick);
                madeAt = Stamp(motionTick, serverTick);
            }

            _lastStamp = System.Math.Max(madeAt, _lastStamp);
            return _lastStamp;
        }

        public bool TryCapture(Component body, BodyMotionBuffer ownerMotion, HumanoidBodyStateMachine state, GridRider rider, uint serverTick,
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

            uint tick = NextStamp(ownerTick, serverTick, out uint madeAt);
            if (!ownerMotion.Sample(madeAt, out sample))
            {
                sample = state.MotionNow(madeAt);
            }

            // The owner may have made it on another grid than the server's step has the body on.
            BodyGridFrame.ToWorld(ref sample);

            sample.Tick = tick;
            sample.RootPosition = _living.transform.position;
            sample.RootRotation = _living.transform.rotation;
            BodyGridFrame.ToGrid(ref sample, rider);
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
