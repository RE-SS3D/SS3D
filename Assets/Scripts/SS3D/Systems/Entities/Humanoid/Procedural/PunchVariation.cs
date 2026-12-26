using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// How one punch differs from the last (the owner, 2026-12-08: "randomize a bit the punch, how quick it punches and the
    /// animation curve too"), picked from a number for the punch, so the same number always gives the same punch. That number mixes the punch's
    /// count with this peer's copy of the body, so peers may each show a different variation of the same punch. The strike
    /// still lands when the server resolves the hit: only how the take is played toward it and away from it changes.
    /// </summary>
    public readonly struct PunchVariation
    {
        /// <summary>
        /// The windup's ease at full variety lies between the inverse of this and this. Little, as a fist lands in 0.1 s: held back
        /// more (1.3 and up), it crosses most of its way in one frame, and at 1.12 with the elbow tucked right in the elbow jumps.
        /// </summary>
        public const float MaxWindupEase = 1.1f;

        /// <summary>The follow-through's speed at full variety lies this share either side of the setting's.</summary>
        public const float FollowThroughSpread = 0.25f;

        /// <summary>Furthest the elbow flares out or tucks in at full variety, degrees about the line from shoulder to fist.</summary>
        public const float MaxElbowFlare = 20f;

        /// <summary>Furthest the fist rolls at full variety, degrees about the punch's line.</summary>
        public const float MaxFistRoll = 15f;

        /// <summary>Every punch alike: the take as it was keyed.</summary>
        public static readonly PunchVariation None = new(1f, 1f, 0f, 0f);

        public PunchVariation(float windupEase, float followThroughScale, float elbowFlare, float fistRoll)
        {
            WindupEase = windupEase;
            FollowThroughScale = followThroughScale;
            ElbowFlare = elbowFlare;
            FistRoll = fistRoll;
        }

        /// <summary>
        /// The windup's ease: the take's time before the strike runs as the clock's share of it to this power. Above 1 the fist
        /// hangs back and snaps out late; below 1 it draws back at once and drives out slower.
        /// </summary>
        public float WindupEase { get; }

        /// <summary>The follow-through plays this many times as fast as the setting says.</summary>
        public float FollowThroughScale { get; }

        /// <summary>Degrees the elbow turns about the line from shoulder to fist, flaring it out one way and tucking it in the other.</summary>
        public float ElbowFlare { get; }

        /// <summary>Degrees the fist rolls about the punch's line.</summary>
        public float FistRoll { get; }

        /// <summary>The variation for punch <paramref name="seed"/>, scaled by <paramref name="variety"/> (0 to 1; 0 is <see cref="None"/>).</summary>
        public static PunchVariation For(int seed, float variety)
        {
            variety = Mathf.Clamp01(variety);
            uint state = Hash(unchecked((uint)seed));
            float ease = Spread(ref state);
            float follow = Spread(ref state);
            float flare = Spread(ref state);
            float roll = Spread(ref state);
            return new PunchVariation(
                Mathf.Pow(MaxWindupEase, ease * variety),
                1f + (follow * variety * FollowThroughSpread),
                flare * variety * MaxElbowFlare,
                roll * variety * MaxFistRoll);
        }

        /// <summary>
        /// The take's time for the action clock's <paramref name="time"/>: eased before the strike at <paramref name="strike"/>,
        /// as it is from there on, so the strike lands on the clock's.
        /// </summary>
        public float Warp(float time, float strike)
        {
            if (time <= 0f || strike <= 0f || time >= strike)
            {
                return time;
            }

            return strike * Mathf.Pow(time / strike, WindupEase);
        }

        /// <summary>The next value from <paramref name="state"/>, -1 to 1.</summary>
        private static float Spread(ref uint state)
        {
            state = Hash(unchecked(state + 0x9E3779B9u));
            return ((state >> 8) * (2f / 16777215f)) - 1f;
        }

        /// <summary>An integer hash that spreads neighbouring numbers far apart (lowbias32).</summary>
        private static uint Hash(uint x)
        {
            unchecked
            {
                x ^= x >> 16;
                x *= 0x7FEB352Du;
                x ^= x >> 15;
                x *= 0x846CA68Bu;
                x ^= x >> 16;
                return x;
            }
        }
    }
}
