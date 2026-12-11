using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The way a held light points while its holder looks at a spot, followed as angles and not as the spot (the owner,
    /// 2026-12-05: the flashlight "did snap into an inversed rotation, it should be smoothed out, almost the same thing as
    /// the head turning"). The same cure as the head's: a spot that goes round behind the body, smoothed as a point, sweeps
    /// through it, and the clamped yaw jumps from one limit to the other. So the yaw keeps the side it was on while the spot
    /// is behind (<see cref="HeadLookRules.KeepSideBehind"/>), and the angles follow at a capped speed
    /// (<see cref="HeadLookRules.Follow"/>): a spot that goes round the back is one capped turn, not a snap. Pure state; the
    /// hand's aim (<c>HumanoidLightAim</c>) and the lamp's (<c>HandheldLightVisuals</c>) each keep one.
    /// </summary>
    public sealed class LightAimFollower
    {
        /// <summary>A spot nearer the light than this, horizontally, metres, leaves the yaw where it is: its bearing swings with every pixel.</summary>
        public const float MinSteerDistance = 0.2f;

        private float _yaw;
        private float _pitch;
        private float _side;
        private bool _has;

        /// <summary>Forgets where the light pointed: the next <see cref="Follow"/> starts at the spot's own angles.</summary>
        public void Reset()
        {
            _has = false;
            _side = 0f;
        }

        /// <summary>
        /// One frame: the unit direction the light points toward <paramref name="spot"/> from <paramref name="from"/>, within
        /// <paramref name="maxYaw"/> either side of the flat <paramref name="forward"/> and between <paramref name="maxDown"/>
        /// and <paramref name="maxUp"/> degrees of pitch, its angles closing <paramref name="rate"/> per second of what is left
        /// and never turning faster than <paramref name="maxSpeed"/> degrees a second.
        /// </summary>
        public Vector3 Follow(Vector3 from, Vector3 spot, Vector3 forward, float maxYaw, float maxDown, float maxUp,
            float rate, float maxSpeed, float dt)
        {
            HeadLookRules.LightAngles(from, spot, forward, out float rawYaw, out float rawPitch);
            Vector3 flat = spot - from;
            flat.y = 0f;
            bool steers = flat.sqrMagnitude >= MinSteerDistance * MinSteerDistance;
            float wantYaw = !steers && _has ? _yaw : Mathf.Clamp(HeadLookRules.KeepSideBehind(rawYaw, ref _side), -maxYaw, maxYaw);
            float wantPitch = Mathf.Clamp(rawPitch, -maxDown, maxUp);
            if (!_has)
            {
                _yaw = wantYaw;
                _pitch = wantPitch;
                _has = true;
            }
            else
            {
                _yaw = HeadLookRules.Follow(_yaw, wantYaw, rate, maxSpeed, dt);
                _pitch = HeadLookRules.Follow(_pitch, wantPitch, rate, maxSpeed, dt);
            }

            return HeadLookRules.DirectionAt(forward, _yaw, _pitch);
        }
    }
}
