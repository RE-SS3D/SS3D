using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEngine;

namespace SS3D.Systems.Screens
{
    /// <summary>
    /// A point that follows another on a spring. The spring's <see cref="SpringShape.Response"/> says where it sits while the
    /// target moves steadily: ahead of it above 2, on it at 2, behind it below. When the target stops it carries on a little
    /// and settles back on it. The farther it is stretched the harder it holds, so a fast target never gets more than a set
    /// distance from it. <see cref="CameraFollow"/> looks at this point.
    /// <para>
    /// While the view turns (<see cref="Turn"/>) it comes in to the target, so the camera turns about what it follows with that
    /// in the middle, and stretches again once the turn is over.
    /// </para>
    /// </summary>
    public struct ElasticFollow
    {
        /// <summary>A target that moves this far in one frame was put there, not walked there: the point goes with it at once.</summary>
        public const float TeleportMeters = 3f;

        /// <summary>A view turning at least this fast, degrees per second, holds the target right in the middle.</summary>
        private const float CenteredTurnRate = 30f;
        // How fast the point comes in when a turn starts and is let out again when it ends, per second.
        private const float CenterRate = 14f;
        private const float ReleaseRate = 3f;

        private SecondOrderVector _spring;
        private Vector3 _target;
        /// <summary>How far in the turn holds the point: 0 leaves the spring's stretch as it is, 1 puts the point on the target.</summary>
        private float _centering;

        /// <summary>Whether the point has followed anything since it was made or last <see cref="Restart"/>ed.</summary>
        public bool Following { get; private set; }

        /// <summary>Forgets the motion so far: the next <see cref="Step"/> starts on its target, at rest.</summary>
        public void Restart() => Following = false;

        /// <summary>
        /// Tells the point how far the view turned this frame, before its <see cref="Step"/>. The stretch turns with the view,
        /// so the target keeps its place on screen instead of swinging across it, while the point comes in to the target.
        /// </summary>
        /// <param name="degrees">The turn about the vertical axis.</param>
        /// <param name="dt">Seconds it took.</param>
        public void Turn(float degrees, float dt)
        {
            if (dt <= 0f)
            {
                return;
            }

            _spring.Turn(Quaternion.Euler(0f, degrees, 0f), _target);
            float turning = Mathf.Clamp01(Mathf.Abs(degrees) / (dt * CenteredTurnRate));
            float rate = turning > _centering ? CenterRate : ReleaseRate;
            _centering = Mathf.Lerp(_centering, turning, 1f - Mathf.Exp(-rate * dt));
        }

        /// <summary>Moves the point on by a frame and returns it.</summary>
        /// <param name="target">Where the followed point is this frame.</param>
        /// <param name="maxStretch">The farthest the point is ever left from the target, in metres.</param>
        /// <param name="shape">The spring.</param>
        /// <param name="dt">Seconds since the last step.</param>
        public Vector3 Step(Vector3 target, float maxStretch, SpringShape shape, float dt)
        {
            if (!Following || (target - _target).sqrMagnitude > TeleportMeters * TeleportMeters)
            {
                _spring.Reset(target);
                Following = true;
            }

            _target = target;
            return target + (Soften(_spring.Update(target, dt, shape) - target, maxStretch) * (1f - _centering));
        }

        /// <summary>
        /// The spring's stretch as shown: as it is while small, levelling off at <paramref name="max"/>. A hard limit would
        /// show as a hitch when the point hits it and when it comes off it.
        /// </summary>
        private static Vector3 Soften(Vector3 stretch, float max)
        {
            float length = stretch.magnitude;
            if (length < 0.0001f || max <= 0f)
            {
                return max <= 0f ? Vector3.zero : stretch;
            }

            return stretch * (max * (float)System.Math.Tanh(length / max) / length);
        }
    }
}
