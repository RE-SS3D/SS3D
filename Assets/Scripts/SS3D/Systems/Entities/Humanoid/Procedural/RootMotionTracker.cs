using SS3D.Systems.Shuttles;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// How the root moves, read from where it is each frame, whatever moves it: its smoothed planar velocity, how fast it
    /// turns and how fast its path curves.
    /// </summary>
    internal sealed class RootMotionTracker
    {
        private const float TeleportDistance = 2f;
        /// <summary>
        /// A root moving across the floor faster than this in one frame was placed, not walked (a teleport, a respawn, a network snap):
        /// the feet re-plant under it instead of the gait reading a burst of speed.
        /// </summary>
        private const float TeleportSpeed = 12f;

        private bool _hasLastRoot;
        private Vector3 _lastRootPosition;
        private float _lastRootYaw;
        private Vector3 _velocity;
        private Vector3 _velocitySmoothing;
        private float _yawRate;
        private float _yawRateSmoothing;
        private float _velocityTurnRate;
        private float _velocityTurnSmoothing;

        /// <summary>Smoothed planar velocity of the root, m/s.</summary>
        public Vector3 Velocity => _velocity;

        /// <summary>Smoothed turn rate of the root's facing, degrees per second (positive turns right).</summary>
        public float YawRate => _yawRate;

        /// <summary>How fast the way the root travels is turning, degrees per second: its path's curve, whatever it faces.</summary>
        public float VelocityTurnRate => _velocityTurnRate;

        /// <summary>The next frame has no move to read: the root is wherever it is then.</summary>
        public void Forget() => _hasLastRoot = false;

        /// <summary>The body moved the root itself: the next frame's move is read from here.</summary>
        public void MovedTo(Vector3 position, float yaw)
        {
            _lastRootPosition = position;
            _lastRootYaw = yaw;
        }

        /// <summary>The moving grid under the body took it along: that is no move of its own.</summary>
        public void Carry(in GridShift shift)
        {
            _lastRootPosition = shift.Point(_lastRootPosition);
            _lastRootYaw += shift.Degrees;
            _velocity = shift.Direction(_velocity);
            _velocitySmoothing = shift.Direction(_velocitySmoothing);
        }

        /// <summary>
        /// Reads the root's move over the frame. False when there is none to read (the first frame) or the root was placed
        /// rather than moved: it then stands still there, and the body re-plants under it.
        /// </summary>
        public bool Track(Vector3 position, float yaw, float dt)
        {
            // Across the floor only: the controller drops the root a whole stair step in one frame.
            Vector3 step = position - _lastRootPosition;
            float moved = new Vector2(step.x, step.z).magnitude;
            if (!_hasLastRoot || step.magnitude > TeleportDistance || moved > TeleportSpeed * dt)
            {
                _hasLastRoot = true;
                _lastRootPosition = position;
                _lastRootYaw = yaw;
                _velocity = Vector3.zero;
                _yawRate = 0f;
                _velocityTurnRate = 0f;
                return false;
            }

            Vector3 rawVelocity = (position - _lastRootPosition) / dt;
            rawVelocity.y = 0f;
            Vector3 previousVelocity = _velocity;
            _velocity = Vector3.SmoothDamp(_velocity, rawVelocity, ref _velocitySmoothing, 0.05f, Mathf.Infinity, dt);
            float rawTurn = previousVelocity.sqrMagnitude > 0.09f && _velocity.sqrMagnitude > 0.09f
                ? Vector3.SignedAngle(previousVelocity, _velocity, Vector3.up) / dt
                : 0f;
            _velocityTurnRate = Mathf.SmoothDamp(_velocityTurnRate, rawTurn, ref _velocityTurnSmoothing, 0.1f, Mathf.Infinity, dt);
            float rawYawRate = Mathf.DeltaAngle(_lastRootYaw, yaw) / dt;
            _yawRate = Mathf.SmoothDamp(_yawRate, rawYawRate, ref _yawRateSmoothing, 0.08f, Mathf.Infinity, dt);

            _lastRootPosition = position;
            _lastRootYaw = yaw;
            return true;
        }
    }
}
