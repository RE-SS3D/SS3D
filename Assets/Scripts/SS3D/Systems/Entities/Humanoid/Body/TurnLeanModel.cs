using SS3D.Systems.Shuttles;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The lean's arithmetic, apart from Unity objects so it can be tested: from where the body is each frame, how
    /// far it banks into the turn it is taking (roll) and leans with its speed and acceleration (pitch). Both follow
    /// their target on a damped spring. <see cref="HumanoidTurnLean"/> applies the result to the skeleton.
    /// </summary>
    public sealed class TurnLeanModel
    {
        /// <summary>A jump farther than this in one frame is a teleport, not movement.</summary>
        public const float TeleportDistance = 1.5f;

        public float TurnBankPerAccel = 1.1f;
        public float MaxTurnBank = 11f;
        public float BankFromSpeed = 1.6f;

        /// <summary>
        /// Turning slower than this (degrees per second of the path's heading) is going straight. Frame-to-frame
        /// jitter in a straight run reads as tiny turns; without this the bank twitches left and right.
        /// </summary>
        public float TurnDeadZone = 25f;

        public float PitchPerAccel = 0.45f;
        public float PitchPerSpeed = 1.1f;
        public float MaxLeanPitch = 10f;

        /// <summary>
        /// The most the body leans back when braking, and how much of the braking counts. A run stops in under a
        /// tenth of a second, which reads as a huge deceleration; leaning back from all of it overshot badly.
        /// </summary>
        public float MaxBrakePitch = 3f;
        public float BrakePitchScale = 0.25f;

        public float Frequency = 3.2f;

        /// <summary>The bank's spring overshoots a little, which reads as weight.</summary>
        public float RollDamping = 0.8f;

        /// <summary>The pitch's spring is critically damped: a stop settles without rocking back past upright.</summary>
        public float PitchDamping = 1f;

        /// <summary>Smoothing (per second) of the measured velocity, acceleration and turn rate.</summary>
        public float VelocitySmoothing = 12f;
        public float AccelSmoothing = 8f;
        public float TurnSmoothing = 6f;

        private Vector3 _lastPosition;
        private Vector3 _velocity;
        private Vector3 _accel;
        private float _lastHeading;
        private float _headingRate;
        private bool _hasHeading;
        private bool _hasPosition;
        private float _pitchVelocity;
        private float _rollVelocity;

        /// <summary>Forward lean in degrees (positive leans forward).</summary>
        public float Pitch { get; private set; }

        /// <summary>Bank in degrees (positive rolls toward the body's left).</summary>
        public float Roll { get; private set; }

        public void Reset()
        {
            _hasPosition = false;
            _hasHeading = false;
            _velocity = _accel = Vector3.zero;
            _headingRate = 0f;
            Pitch = Roll = _pitchVelocity = _rollVelocity = 0f;
        }

        /// <summary>Settles to upright at once (lying down, ragdolled), keeping the movement history.</summary>
        public void Settle() => Pitch = Roll = _pitchVelocity = _rollVelocity = 0f;

        /// <summary>The moving grid under the body took it along: it leans into its own moves only.</summary>
        public void Carry(in GridShift shift)
        {
            _lastPosition = shift.Point(_lastPosition);
            _velocity = shift.Direction(_velocity);
            _accel = shift.Direction(_accel);
            _lastHeading += shift.Degrees;
        }

        /// <summary>One frame: the body is at <paramref name="position"/> facing <paramref name="forward"/>.</summary>
        public void Step(Vector3 position, Vector3 forward, float dt)
        {
            if (dt <= 0f)
            {
                return;
            }

            Measure(position, dt);

            Vector3 flatVelocity = Vector3.ProjectOnPlane(_velocity, Vector3.up);
            float speed = flatVelocity.magnitude;
            Vector3 flatForward = Vector3.ProjectOnPlane(forward, Vector3.up).normalized;
            float forwardAccel = Vector3.Dot(_accel, flatForward);
            float forwardSpeed = Vector3.Dot(flatVelocity, flatForward);

            // Centripetal acceleration from the curve of the path: v × ω. Leaning into the turn rolls toward its
            // centre, so a fast, sharp turn leans hard and a gentle or slow one barely at all.
            float lateral = speed * EffectiveTurnRate * Mathf.Deg2Rad;
            float speedFactor = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(BankFromSpeed, BankFromSpeed * 2f, speed));
            float targetRoll = Mathf.Clamp(-lateral * TurnBankPerAccel * speedFactor, -MaxTurnBank, MaxTurnBank);

            float accelPitch = forwardAccel * PitchPerAccel * (forwardAccel < 0f ? BrakePitchScale : 1f);
            float targetPitch = Mathf.Clamp(accelPitch + (forwardSpeed * PitchPerSpeed), -MaxBrakePitch, MaxLeanPitch);

            float step = Mathf.Min(dt, 1f / 20f);
            float roll = Roll;
            float pitch = Pitch;
            Spring(ref roll, ref _rollVelocity, targetRoll, RollDamping, step);
            Spring(ref pitch, ref _pitchVelocity, targetPitch, PitchDamping, step);
            Roll = roll;
            Pitch = pitch;
        }

        private void Measure(Vector3 position, float dt)
        {
            if (!_hasPosition || (position - _lastPosition).sqrMagnitude > TeleportDistance * TeleportDistance)
            {
                _lastPosition = position;
                _velocity = _accel = Vector3.zero;
                _hasPosition = true;
                _hasHeading = false;
                return;
            }

            Vector3 raw = (position - _lastPosition) / dt;
            _lastPosition = position;
            Vector3 previous = _velocity;
            _velocity = Vector3.Lerp(_velocity, raw, 1f - Mathf.Exp(-VelocitySmoothing * dt));
            Vector3 accel = Vector3.ProjectOnPlane((_velocity - previous) / dt, Vector3.up);
            _accel = Vector3.Lerp(_accel, accel, 1f - Mathf.Exp(-AccelSmoothing * dt));

            // How fast the path itself curves (deg/s), not how fast the body spins to face somewhere: turning to face
            // an interaction while standing shouldn't throw a lean.
            Vector3 flat = Vector3.ProjectOnPlane(_velocity, Vector3.up);
            float rate = 0f;
            if (flat.sqrMagnitude > 0.25f)
            {
                float heading = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
                if (_hasHeading)
                {
                    rate = Mathf.DeltaAngle(_lastHeading, heading) / dt;
                }

                _lastHeading = heading;
                _hasHeading = true;
            }
            else
            {
                _hasHeading = false;
            }

            _headingRate = Mathf.Lerp(_headingRate, Mathf.Clamp(rate, -400f, 400f), 1f - Mathf.Exp(-TurnSmoothing * dt));
        }

        /// <summary>The turn rate past the dead zone, easing in so a gentle curve still banks a little.</summary>
        public float EffectiveTurnRate => Mathf.Sign(_headingRate) * Mathf.Max(0f, Mathf.Abs(_headingRate) - TurnDeadZone);

        /// <summary>Semi-implicit damped spring, sub-stepped so it stays stable at low frame rates.</summary>
        private void Spring(ref float x, ref float v, float target, float damping, float dt)
        {
            float w = 2f * Mathf.PI * Frequency;
            int steps = Mathf.CeilToInt(dt / (1f / 120f));
            float h = dt / steps;
            for (int i = 0; i < steps; i++)
            {
                float a = (w * w * (target - x)) - (2f * damping * w * v);
                v += a * h;
                x += v * h;
            }
        }
    }
}
