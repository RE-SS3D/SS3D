using SS3D.Systems.Comms.Emotes;

namespace SS3D.Systems.Comms
{
    /// <summary>One line in a speaker's bubble stack on <see cref="LocalSpeechBubbleController"/>.</summary>
    internal struct ActiveSpeech
    {
        public string Text;
        public SpeechMode Mode;
        public float StartTime;
        public float ExpiryTime;
        public int GarbleSeed;
        public AudibilityTier CurrentTier;

        /// <summary>The tier the line was heard at when it arrived; it never shows clearer than this.</summary>
        public AudibilityTier HeardTier;

        /// <summary>A dead chat line over a ghost: shown to whoever got it, never garbled by distance.</summary>
        public bool Dead;

        /// <summary>The line took the place of its speaker's typing dots, so it pops out of them.</summary>
        public bool FromDots;

        /// <summary>The emote this line is, or null for speech. An emote shows while its body is seen or heard, never garbled.</summary>
        public EmoteDefinition Emote;

        /// <summary>The emote could be heard, not only seen.</summary>
        public bool IsVoiced;

        /// <summary>Who an emote's line names, settled when it arrived; null for speech, which looks its speaker up.</summary>
        public string Name;

        /// <summary>Only heard, through a wall: nothing on the line says whose it is.</summary>
        public bool IsUnnamed;
    }
}
