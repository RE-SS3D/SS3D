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

        /// <summary>A liquid nobody knows by sight, by its colour.</summary>
        public const string Unknown = "examine.liquid.unknown";
        public const string UnknownFallback = "{0} liquid";

        /// <summary>Every key with its English text, for the table seed.</summary>
        public static readonly (string Key, string English)[] All =
        {
            (Splash, SplashFallback), (Puddle, PuddleFallback), (Pool, PoolFallback), (Dried, DriedFallback),
            (Prints, PrintsFallback), (Drips, DripsFallback), (Unknown, UnknownFallback),
        };
    }
}
