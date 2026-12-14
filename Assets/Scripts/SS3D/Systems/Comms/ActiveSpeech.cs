namespace SS3D.Systems.Comms
{
    /// <summary>One line in a speaker's bubble stack on <see cref="LocalSpeechBubbleController"/>: speech, or an action line.</summary>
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

        /// <summary><see cref="CrowdCapRanker"/> tier; speech entries are 0.</summary>
        public int Tier;

        /// <summary>An action line that is body language (the point): drawn as a speech chip with the gesture's icon.</summary>
        public bool Gesture;

        /// <summary>A dead chat line over a ghost: shown to whoever got it, never garbled by distance.</summary>
        public bool Dead;

        /// <summary>The line took the place of its speaker's typing dots, so it pops out of them.</summary>
        public bool FromDots;
    }
}
