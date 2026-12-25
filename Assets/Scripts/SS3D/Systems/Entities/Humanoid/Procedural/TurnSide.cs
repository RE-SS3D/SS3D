using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// Which way round the upper body turns to something behind it. The angle to a point behind flips between -180 and 180 as the
    /// body sways, which would throw the torso and head from one limit to the other. Behind, the side already taken is kept, or
    /// the side the body itself is turning to, so it does not arrive at the point having looked the wrong way round.
    /// </summary>
    internal struct TurnSide
    {
        /// <summary>A body turning at least this fast, degrees a second, says which way round it goes.</summary>
        private const float TurningRate = 30f;

        /// <summary>An angle that changes this much at once, degrees, is something new to turn to: the nearer way round.</summary>
        private const float NewTarget = 45f;

        private float _side;
        private float _last;

        /// <summary>+1 right, -1 left, 0 before anything was looked at.</summary>
        public float Side => _side;

        /// <summary>
        /// <paramref name="yaw"/> (degrees from the body's facing, positive right, -180 to 180) on the side to turn to.
        /// <paramref name="yawRate"/> is how fast the body turns, degrees a second.
        /// </summary>
        public float Keep(float yaw, float yawRate)
        {
            if (Mathf.Abs(Mathf.DeltaAngle(_last, yaw)) > NewTarget)
            {
                _side = 0f;
            }

            _last = yaw;
            if (_side != 0f && Mathf.Abs(yaw) > HeadLookRules.BehindYaw && Mathf.Abs(yawRate) > TurningRate)
            {
                _side = Mathf.Sign(yawRate);
            }

            return HeadLookRules.KeepSideBehind(yaw, ref _side);
        }

        public void Reset() => this = default;
    }
}
