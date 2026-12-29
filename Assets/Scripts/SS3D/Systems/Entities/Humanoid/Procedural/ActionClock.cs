using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// An action's time as the game plays a swing (<c>AnimationOrchestrator.BeginSwingTempo</c>): the windup is stretched
    /// so the strike lands when the server resolves the hit, within <see cref="MeleeSwingAnimation"/>'s clamp. A weapon's
    /// follow-through plays at <see cref="ProceduralBodySettings.SwingFollowThroughRate"/> (the Animator plays it at natural
    /// speed), and a punch's at <see cref="ProceduralBodySettings.PunchFollowThroughRate"/>.
    /// </summary>
    public static class ActionClock
    {
        /// <summary>The fastest a reach's take plays up to its contact: faster reads as a twitch.</summary>
        public const float MaxReachRate = 2.5f;

        /// <summary>How far into its windup the Punch take has the fist drawn back: its frame 5 of the 7 to the strike.</summary>
        public const float PunchCocked = 5f / 7f;

        /// <summary>
        /// The windup's playback rate for a strike <paramref name="strikeTime"/> into the action and a weapon windup of
        /// <paramref name="windupSeconds"/> (0 or less: natural speed).
        /// </summary>
        public static float WindupRate(float strikeTime, float windupSeconds)
        {
            if (windupSeconds <= 0f || strikeTime <= 0f)
            {
                return 1f;
            }

            return Mathf.Clamp(strikeTime / windupSeconds, MeleeSwingAnimation.MinWindupRate, MeleeSwingAnimation.MaxWindupRate);
        }

        /// <summary>
        /// The rate interaction <paramref name="clip"/>'s take plays at up to its contact, <paramref name="contactTime"/> into it. A
        /// reach (<see cref="InteractionAnimation.UsesReachIk"/>) is sped up so the hand gets there when the server lands it, sooner
        /// than the take's own contact (<see cref="InteractionAnimation.ReachPace"/>); the rest play at natural speed.
        /// <paramref name="landsIn"/>: seconds until the server lands it, when another take shows it (a floor bend's, on a walking
        /// body); 0 for the clip's own.
        /// </summary>
        public static float ReachRate(float contactTime, int clip, float landsIn = 0f)
        {
            return InteractionAnimation.UsesReachIk(clip)
                ? Mathf.Min(MaxReachRate, WindupRate(contactTime, landsIn > 0f ? landsIn : InteractionAnimation.ContactSeconds(clip)))
                : 1f;
        }

        /// <summary>
        /// Seconds a reach blends in over, eased: half as long again as its take's <paramref name="blendIn"/>, as an eased blend is
        /// that much faster in its middle, and always over before the contact <paramref name="contactSeconds"/> in.
        /// </summary>
        public static float ReachBlendIn(float blendIn, float contactSeconds) => Mathf.Min(blendIn * 1.5f, contactSeconds * 0.9f);

        /// <summary>
        /// Seconds a swing blends in over: its take's <paramref name="blendIn"/>, cut short so the whole blow shows as it lands,
        /// <paramref name="strikeSeconds"/> in. A <paramref name="punch"/> takes all of its short windup: blended in sooner, the
        /// hips it throws forward stop with a jerk.
        /// </summary>
        public static float SwingBlendIn(float blendIn, float strikeSeconds, bool punch = false) =>
            Mathf.Min(blendIn, punch ? strikeSeconds : strikeSeconds * 0.8f);

        /// <summary>
        /// The punch take's time for the action clock's <paramref name="time"/>: the fist is cocked by
        /// <paramref name="drawShare"/> of the windup and drives in over the rest. The take itself cocks it for
        /// <see cref="PunchCocked"/> of the way, which at a fist's 0.1 s left one frame to cross to the target in.
        /// </summary>
        public static float PunchTime(float time, float strikeTime, float drawShare)
        {
            if (time <= 0f || strikeTime <= 0f || time >= strikeTime || drawShare <= 0f)
            {
                return time;
            }

            float share = time / strikeTime;
            return strikeTime * (share < drawShare
                ? share / drawShare * PunchCocked
                : Mathf.Lerp(PunchCocked, 1f, (share - drawShare) / (1f - drawShare)));
        }

        /// <summary>
        /// The action time after <paramref name="deltaTime"/> real seconds from <paramref name="time"/>: at
        /// <paramref name="windupRate"/> until <paramref name="strikeTime"/>, at <paramref name="followRate"/> after (a frame
        /// that passes the strike is split there).
        /// </summary>
        public static float Advance(float time, float deltaTime, float strikeTime, float windupRate, float followRate = 1f)
        {
            if (time < strikeTime && windupRate > 0f)
            {
                float untilStrike = (strikeTime - time) / windupRate;
                if (deltaTime < untilStrike)
                {
                    return time + (deltaTime * windupRate);
                }

                deltaTime -= untilStrike;
                time = strikeTime;
            }

            return time + (deltaTime * followRate);
        }

        /// <summary>
        /// Holds a blow at its contact: <paramref name="time"/> has just passed <paramref name="strikeTime"/> at
        /// <paramref name="followRate"/> and goes back to it for <paramref name="pauseSeconds"/>, less what already went by.
        /// Returns the seconds left to hold.
        /// </summary>
        public static float PauseAtStrike(ref float time, float strikeTime, float followRate, float pauseSeconds)
        {
            float past = followRate > 0f ? Mathf.Max(0f, time - strikeTime) / followRate : 0f;
            time = strikeTime + (Mathf.Max(0f, past - pauseSeconds) * followRate);
            return Mathf.Max(0f, pauseSeconds - past);
        }
    }
}
