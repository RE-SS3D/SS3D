using SS3D.Systems.Atmospherics;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The air one body feels, on the server: the latest atmos sample, held for <see cref="AtmosWind.HoldSeconds"/>;
    /// the <see cref="Felt"/> wind eased toward it; whether a gust floors the body (<see cref="WindFooting"/>); and when
    /// it next hears the rush of air. <see cref="Ragdoll"/> applies what this decides to the body. Pure, so EditMode
    /// tests it (<c>BodyWindTests</c>).
    /// </summary>
    public sealed class BodyWind
    {
        private WindFooting _footing;
        private Vector3 _target;
        private float _expires;
        private float _nextRush = float.NegativeInfinity;

        /// <summary>The wind the body feels now, eased toward the held sample.</summary>
        public Vector3 Felt { get; private set; }

        /// <summary>Whether <paramref name="wind"/> is strong enough to touch a body at all.</summary>
        public static bool Blows(Vector3 wind) => wind.sqrMagnitude >= AtmosWind.MinSpeed * AtmosWind.MinSpeed;

        /// <summary>
        /// What the server's <see cref="Ragdoll.ServerApplyWind"/> holds from <paramref name="sample"/>: nothing below
        /// <see cref="AtmosWind.MinSpeed"/> or while boots hold. The owner's step predicts its wind with this.
        /// </summary>
        public static Vector3 TargetFrom(Vector3 sample, bool anchored) => anchored || !Blows(sample) ? Vector3.zero : sample;

        /// <summary>The held sample at <paramref name="now"/>, or none once it has run out.</summary>
        public Vector3 TargetAt(float now) => now < _expires ? _target : Vector3.zero;

        /// <summary>
        /// True when a body in <paramref name="wind"/> hears the rush of air now, as /tg/'s
        /// <c>experience_pressure_difference</c> plays <c>space_wind.ogg</c>. At most once per
        /// <see cref="AtmosAudioTrackIds.SpaceWindSeconds"/>, so a held gust doesn't stack copies of the clip.
        /// </summary>
        public bool TakeRush(Vector3 wind, float now)
        {
            if (!Blows(wind) || now < _nextRush)
            {
                return false;
            }

            _nextRush = now + AtmosAudioTrackIds.SpaceWindSeconds;
            return true;
        }

        /// <summary>True when this sample floors the body (<see cref="WindFooting.KnocksDown"/>).</summary>
        public bool KnocksDown(Vector3 wind, float now, bool knockedDown, bool floating) =>
            _footing.KnocksDown(wind.magnitude, now, knockedDown, floating);

        /// <summary>Holds <paramref name="wind"/> as the body's target until the next sample is due.</summary>
        public void Hold(Vector3 wind, float now)
        {
            _target = wind;
            _expires = now + AtmosWind.HoldSeconds;
        }

        /// <summary>Eases <see cref="Felt"/> toward the held sample; false when the air is still and nothing moved.</summary>
        public bool Ease(float seconds, float now)
        {
            Vector3 target = TargetAt(now);
            if (target == Vector3.zero && Felt == Vector3.zero)
            {
                return false;
            }

            Felt = AtmosWind.Follow(Felt, target, seconds);
            if (target == Vector3.zero && Felt.sqrMagnitude < 0.0001f)
            {
                Felt = Vector3.zero;
            }

            return true;
        }
    }
}
