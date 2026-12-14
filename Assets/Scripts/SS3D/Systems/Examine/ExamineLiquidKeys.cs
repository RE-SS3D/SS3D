namespace SS3D.Systems.Examine
{
    /// <summary>String-table keys for the line a floor gets on examine while liquid lies on it (cleaning.md §2).</summary>
    public static class ExamineLiquidKeys
    {
        public const string Splash = "examine.liquid.splash";
        public const string SplashFallback = "There's a splash of {0} on it.";

        public const string Puddle = "examine.liquid.puddle";
        public const string PuddleFallback = "There's a puddle of {0} on it.";

        public const string Pool = "examine.liquid.pool";
        public const string PoolFallback = "There's a pool of {0} on it.";

        public const string Dried = "examine.liquid.dried";
        public const string DriedFallback = "There's dried {0} on it.";

        public const string Prints = "examine.liquid.prints";
        public const string PrintsFallback = "There are footprints in {0} on it.";

        public const string Drips = "examine.liquid.drips";
        public const string DripsFallback = "There are drips of {0} on it.";

        /// <summary>A tile still wet from mopping, or a mop ready to do one.</summary>
        public const string Wet = "examine.liquid.wet";
        public const string WetFallback = "It's wet.";

        /// <summary>A mop, dry or wet with something that isn't water.</summary>
        public const string Dry = "examine.liquid.dry";
        public const string DryFallback = "It's dry.";
        public const string Soaked = "examine.liquid.soaked";
        public const string SoakedFallback = "It's soaked in {0} liquid.";

        /// <summary>A tile mopped with something else.</summary>
        public const string Smeared = "examine.liquid.smeared";
        public const string SmearedFallback = "It's smeared with {0}.";

        /// <summary>A liquid nobody knows by sight, by its colour.</summary>
        public const string Unknown = "examine.liquid.unknown";
        public const string UnknownFallback = "{0} liquid";

        /// <summary>Every key with its English text, for the table seed.</summary>
        public static readonly (string Key, string English)[] All =
        {
            (Splash, SplashFallback), (Puddle, PuddleFallback), (Pool, PoolFallback), (Dried, DriedFallback),
            (Prints, PrintsFallback), (Drips, DripsFallback), (Wet, WetFallback), (Dry, DryFallback), (Soaked, SoakedFallback),
            (Smeared, SmearedFallback), (Unknown, UnknownFallback),
        };
    }
}
