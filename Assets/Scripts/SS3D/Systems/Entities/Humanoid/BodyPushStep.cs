using SS3D.Systems.Atmospherics;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Outside pushes in the movement step (Documents/architecture/systems/body-network.md, Phase 4, P4.4): the float
    /// and its coast, wind, and a blast's shove. All of it is <see cref="BodyMoveState"/>, so the reconcile carries it. The
    /// server's step decides floating from its own map and takes each new push at a tick; the owner steps on from what the
    /// last reconcile brought, reads its wind from its atmos atlas, and sees a new shove about a round trip late (Decision 22). Pure,
    /// so EditMode tests it (<c>BodyPushStepTests</c>).
    /// </summary>
    public static class BodyPushStep
    {
        /// <summary>How quickly a shove on a body dies away, per second.</summary>
        public const float ShoveDecayRate = 5f;

        /// <summary>A shove slower than this (m/s) stops.</summary>
        public const float ShoveRestSpeed = 0.1f;

        /// <summary>
        /// Server: floating or not, from its map. Entering the float, the body coasts with the walk it left the floor with,
        /// or else with the coast it already carries (a ragdoll's drift at the get-up); on support the coast stops.
        /// </summary>
        public static void SetFloating(ref BodyMoveState state, bool floating, Vector3 walkVelocity)
        {
            if (!floating)
            {
                state.Floating = false;
                state.CoastVelocity = Vector3.zero;
                return;
            }

            if (!state.Floating)
            {
                state.CoastVelocity = ResolveCoastVelocity(walkVelocity, state.CoastVelocity);
            }

            state.Floating = true;
        }

        /// <summary>The coast on entering the float: a walk's velocity wins; otherwise the one already carried.</summary>
        public static Vector3 ResolveCoastVelocity(Vector3 walk, Vector3 carried) =>
            walk.sqrMagnitude > 0.0001f ? walk : carried;

        /// <summary>Eases the felt wind toward <paramref name="target"/>, as <see cref="AtmosWind.Follow"/> does for loose bodies.</summary>
        public static void FollowWind(ref BodyMoveState state, Vector3 target, float deltaTime)
        {
            state.Wind = AtmosWind.Follow(state.Wind, target, deltaTime);
            if (target == Vector3.zero && state.Wind.sqrMagnitude < 0.0001f)
            {
                state.Wind = Vector3.zero;
            }
        }

        /// <summary>
        /// The move this tick from the shove (and, on an upright body, the wind's <see cref="AtmosWind.UprightPush"/>, held to a
        /// share of the walk it braces against, <see cref="AtmosWind.BracedPush"/>); then the shove dies away a tick, at
        /// <paramref name="decayRate"/> per second (<see cref="ShoveDecayRate"/> when not given; slower on a rolling seat).
        /// </summary>
        public static Vector3 TakePush(ref BodyMoveState state, bool withWind, float deltaTime, float decayRate = ShoveDecayRate)
        {
            Vector3 push = ((withWind ? AtmosWind.BracedPush(AtmosWind.UprightPush(state.Wind), state.Brace) : Vector3.zero) + state.Shove) * deltaTime;
            state.Shove *= Mathf.Exp(-decayRate * deltaTime);
            if (state.Shove.sqrMagnitude < ShoveRestSpeed * ShoveRestSpeed)
            {
                state.Shove = Vector3.zero;
            }

            return push;
        }

        /// <summary>
        /// One floating tick: grabbing on within reach (<see cref="ZeroGravityRules.TractionStep"/>), then the wind as drag on
        /// the coast (<see cref="ZeroGravityRules.FloatingWindImpulse"/>). Returns the move: the coast and the shove.
        /// </summary>
        public static Vector3 Float(ref BodyMoveState state, Vector3 pushDirection, bool inReach, float walkSpeed,
            float walkAcceleration, float runSpeed, float deltaTime)
        {
            pushDirection.y = 0f;
            if (pushDirection.sqrMagnitude > 1e-8f || state.CoastVelocity.sqrMagnitude > 0.0001f)
            {
                state.CoastVelocity = ZeroGravityRules.TractionStep(state.CoastVelocity, pushDirection, inReach, walkSpeed,
                    walkAcceleration, deltaTime);
            }

            if (state.Wind != Vector3.zero)
            {
                state.CoastVelocity = ZeroGravityRules.AddImpulse(state.CoastVelocity,
                    ZeroGravityRules.FloatingWindImpulse(state.Wind, state.CoastVelocity, deltaTime), runSpeed);
            }

            return state.CoastVelocity * deltaTime + TakePush(ref state, false, deltaTime);
        }

        /// <summary>
        /// One floating tick on a jetpack: the wind drags the coast along as it does a drifting body, then the thrust and
        /// the stabilizers work on it (<see cref="ZeroGravityRules.JetpackStep"/>): <paramref name="throttle"/> is where the
        /// keys push, length 0–1, and no grabbing on is needed. Returns the move: the coast and the shove, as
        /// <see cref="Float"/> does.
        /// </summary>
        public static Vector3 Thrust(ref BodyMoveState state, Vector3 throttle, float topSpeed, float thrust, float deltaTime)
        {
            if (state.Wind != Vector3.zero)
            {
                state.CoastVelocity = ZeroGravityRules.AddImpulse(state.CoastVelocity,
                    ZeroGravityRules.FloatingWindImpulse(state.Wind, state.CoastVelocity, deltaTime), topSpeed);
            }

            state.CoastVelocity = ZeroGravityRules.JetpackStep(state.CoastVelocity, throttle, topSpeed, thrust, deltaTime);
            return state.CoastVelocity * deltaTime + TakePush(ref state, false, deltaTime);
        }
    }

    /// <summary>
    /// Server: pushes that arrived between steps (a blast's shove, a throw's recoil), taken by the body's next step at its
    /// tick (P4.4).
    /// </summary>
    public sealed class ServerBodyPushes
    {
        private Vector3 _shove;
        private bool _hasShove;
        private Vector3 _coastImpulse;
        private Vector3 _addedShove;
        private float _addedShoveCap;
        private float _seatSpin;

        /// <summary>A blast's shove: the body's shove becomes this, as the last blast wins.</summary>
        public void Shove(Vector3 velocity)
        {
            _shove = velocity;
            _hasShove = true;
        }

        /// <summary>A change to the coast; it lands only on a floating body.</summary>
        public void CoastImpulse(Vector3 impulse) => _coastImpulse += impulse;

        /// <summary>
        /// A rolling seat's push (an extinguisher's spray, a chair's bump): adds to the shove the body has, the sum held to
        /// <paramref name="cap"/> m/s, and kicks the seat's spin by <paramref name="spin"/> degrees a second.
        /// </summary>
        public void AddSeatPush(Vector3 velocity, float cap, float spin)
        {
            _addedShove += velocity;
            _addedShoveCap = Mathf.Max(_addedShoveCap, cap);
            _seatSpin += spin;
        }

        public void Reset()
        {
            _shove = Vector3.zero;
            _hasShove = false;
            _coastImpulse = Vector3.zero;
            _addedShove = Vector3.zero;
            _addedShoveCap = 0f;
            _seatSpin = 0f;
        }

        /// <summary>Puts what arrived into <paramref name="state"/>, after its floating is decided; coasts cap at <paramref name="maxCoast"/>.</summary>
        public void ApplyTo(ref BodyMoveState state, float maxCoast)
        {
            if (_hasShove)
            {
                state.Shove = _shove;
            }

            if (_addedShove != Vector3.zero)
            {
                state.Shove = Vector3.ClampMagnitude(state.Shove + _addedShove, Mathf.Max(_addedShoveCap, state.Shove.magnitude));
            }

            if (_seatSpin != 0f)
            {
                state.SeatSpin = Mathf.Clamp(state.SeatSpin + _seatSpin, -SeatRules.SpinMaxRate, SeatRules.SpinMaxRate);
            }

            if (state.Floating && _coastImpulse != Vector3.zero)
            {
                state.CoastVelocity = ZeroGravityRules.AddImpulse(state.CoastVelocity, _coastImpulse, maxCoast);
            }

            Reset();
        }
    }
}
