using SS3D.Systems.Health;

namespace SS3D.Systems.Comms.Emotes
{
    /// <summary>How much of an emote one viewer gets.</summary>
    public enum EmoteNotice : byte
    {
        Nothing,

        /// <summary>A voice through a wall: "Someone laughs."</summary>
        Unnamed,
        Full,
    }

    /// <summary>
    /// Who gets an emote (comms.md §5a), decided on each viewer's own client as speech is. Seeing the body is enough; so is
    /// hearing a heard one clearly. One that is only half heard and not seen says what was done but not by whom. Pure.
    /// </summary>
    public static class EmotePerception
    {
        /// <param name="isSelf">The viewer did it.</param>
        /// <param name="isAware">The viewer is conscious.</param>
        /// <param name="isSeen">The body is in sight and in reach.</param>
        /// <param name="heard">How well it is heard; <see cref="AudibilityTier.Inaudible"/> for a silent one.</param>
        public static EmoteNotice Judge(bool isSelf, bool isAware, bool isSeen, AudibilityTier heard)
        {
            if (isSelf)
            {
                return EmoteNotice.Full;
            }

            if (!isAware)
            {
                return EmoteNotice.Nothing;
            }

            if (isSeen || heard == AudibilityTier.Clear)
            {
                return EmoteNotice.Full;
            }

            return heard == AudibilityTier.Muffled ? EmoteNotice.Unnamed : EmoteNotice.Nothing;
        }

        /// <summary>A viewer in this health takes in what is around them. Not a matter of hearing: the deaf still see a wave.</summary>
        public static bool IsAware(HealthSnapshot health) =>
            health.State != HealthState.Dead && !health.IsCardiacArrest && health.IsConscious;
    }
}
