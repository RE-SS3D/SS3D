using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// How far a ghost's loose ectoplasm trails its body, apart from Unity objects so it can be tested. A follower
    /// point hangs off the ghost on an underdamped spring: it falls behind when the ghost sets off, swings past when
    /// it stops and wobbles back to rest. A second spring does the same for the ghost's heading, so turning on the
    /// spot swings the arms and tail too. <see cref="GhostSway"/> bends the bones by it and hands it to the
    /// <c>SS3D/Ghost</c> shader, which wobbles the vertices.
    /// </summary>
    public sealed class GhostInertiaModel
    {
        /// <summary>A jump farther than this in one frame is a teleport (ghost jump, respawn), not movement.</summary>
        public const float TeleportDistance = 3f;

        /// <summary>The longest step the springs integrate at once; longer frames are split.</summary>
        private const float MaxSubstep = 1f / 120f;

        /// <summary>The trail's spring, in Hz. Low and loose: a ghost is light and drifts.</summary>
        public float Frequency = 1.6f;

        /// <summary>Below 1 the trail overshoots when the ghost stops, which is the wobble.</summary>
        public float Damping = 0.3f;

        /// <summary>The trail never hangs farther than this behind the ghost (metres).</summary>
        public float MaxLag = 0.6f;

        public float YawFrequency = 1.8f;
        public float YawDamping = 0.35f;

        /// <summary>The heading's trail is clamped to this many degrees.</summary>
        public float MaxYawLag = 60f;

        /// <summary>How fast <see cref="Energy"/> rises toward a new wobble and decays after it (per second).</summary>
        public float EnergyRise = 10f;
        public float EnergyDecay = 1.5f;

        private Vector3 _follower;
        private Vector3 _followerVelocity;
        private Vector3 _position;
        private float _followerYaw;
        private float _followerYawVelocity;
        private float _yaw;
        private bool _hasPosition;

        /// <summary>From the ghost to its trailing follower, in world space (metres). Points behind a moving ghost.</summary>
        public Vector3 Lag => _follower - _position;

        /// <summary>How fast the trail is swinging (m/s of the follower relative to the ghost).</summary>
        public Vector3 LagVelocity { get; private set; }

        /// <summary>Degrees the follower's heading trails the ghost's, about world up (positive is counter-clockwise from above).</summary>
        public float YawLag => Mathf.DeltaAngle(_yaw, _followerYaw);

        /// <summary>0..1: how hard the ghost is wobbling. Rises quickly with movement and dies down slowly after it.</summary>
        public float Energy { get; private set; }

        /// <summary>Starts over at <paramref name="position"/> with nothing trailing.</summary>
        public void Reset(Vector3 position, float yawDegrees)
        {
            _position = position;
            _follower = position;
            _followerVelocity = Vector3.zero;
            _yaw = yawDegrees;
            _followerYaw = yawDegrees;
            _followerYawVelocity = 0f;
            LagVelocity = Vector3.zero;
            Energy = 0f;
            _hasPosition = true;
        }

        /// <summary>Advances the springs to where the ghost is now (<paramref name="position"/>, heading <paramref name="yawDegrees"/>).</summary>
        public void Step(Vector3 position, float yawDegrees, float deltaTime)
        {
            if (!_hasPosition || (position - _position).sqrMagnitude > TeleportDistance * TeleportDistance)
            {
                Reset(position, yawDegrees);
                return;
            }

            if (deltaTime <= 0f)
            {
                return;
            }

            Vector3 previousLag = Lag;
            Vector3 startPosition = _position;
            float startYaw = _yaw;
            float yawTurn = Mathf.DeltaAngle(startYaw, yawDegrees);
            int substeps = Mathf.Max(1, Mathf.CeilToInt(deltaTime / MaxSubstep));
            float dt = deltaTime / substeps;
            float omega = 2f * Mathf.PI * Frequency;
            float yawOmega = 2f * Mathf.PI * YawFrequency;

            for (int i = 1; i <= substeps; i++)
            {
                // The ghost moves evenly through the frame, so the spring sees a smooth target.
                float share = (float)i / substeps;
                _position = Vector3.Lerp(startPosition, position, share);
                _yaw = startYaw + (yawTurn * share);

                Vector3 accel = (omega * omega * (_position - _follower)) - (2f * Damping * omega * _followerVelocity);
                _followerVelocity += accel * dt;
                _follower += _followerVelocity * dt;

                float yawError = Mathf.DeltaAngle(_followerYaw, _yaw);
                float yawAccel = (yawOmega * yawOmega * yawError) - (2f * YawDamping * yawOmega * _followerYawVelocity);
                _followerYawVelocity += yawAccel * dt;
                _followerYaw += _followerYawVelocity * dt;
            }

            _position = position;
            _yaw = yawDegrees;
            ClampTrail((position - startPosition) / deltaTime, yawTurn / deltaTime);

            LagVelocity = (Lag - previousLag) / deltaTime;

            float target = Mathf.Clamp01(Mathf.Max(
                (Lag.magnitude + (LagVelocity.magnitude * 0.25f)) / MaxLag,
                Mathf.Abs(YawLag) / MaxYawLag));
            float rate = target > Energy ? EnergyRise : EnergyDecay;
            Energy = Mathf.Lerp(Energy, target, 1f - Mathf.Exp(-rate * deltaTime));
        }

        /// <summary>
        /// Holds the trail within its limits. The velocity that would carry it farther out is dropped, so a ghost
        /// flying flat out drags a steady trail rather than one that fights the clamp. Velocities are taken relative
        /// to the ghost's own (<paramref name="ghostVelocity"/>, <paramref name="ghostYawRate"/>).
        /// </summary>
        private void ClampTrail(Vector3 ghostVelocity, float ghostYawRate)
        {
            Vector3 lag = Lag;
            float length = lag.magnitude;
            if (length > MaxLag)
            {
                Vector3 direction = lag / length;
                _follower = _position + (direction * MaxLag);
                float outward = Vector3.Dot(_followerVelocity - ghostVelocity, direction);
                if (outward > 0f)
                {
                    _followerVelocity -= direction * outward;
                }
            }

            float yawLag = YawLag;
            if (Mathf.Abs(yawLag) > MaxYawLag)
            {
                float side = Mathf.Sign(yawLag);
                _followerYaw = _yaw + (side * MaxYawLag);
                float outward = (_followerYawVelocity - ghostYawRate) * side;
                if (outward > 0f)
                {
                    _followerYawVelocity -= outward * side;
                }
            }
        }
    }
}
