namespace SS3D.Systems.Examine
{
    /// <summary>
    /// String-table keys for substance container lines on examine (chemistry §7, §11: free diegetic
    /// properties only — how full, how much it pours, temperature by touch, visible colour). Every line is fine print.
    /// </summary>
    public static class ExamineSubstanceKeys
    {
        public const string Empty = "examine.substance.empty";
        public const string EmptyFallback = "Empty.";

        // How full it is, as a share of what it holds: a 5 L bucket with 100 mL is a splash, not "a large amount".
        public const string FillSplash = "examine.substance.fill.splash";
        public const string FillSplashFallback = "It holds just a splash.";
        public const string FillQuarter = "examine.substance.fill.quarter";
        public const string FillQuarterFallback = "It's about a quarter full.";
        public const string FillHalf = "examine.substance.fill.half";
        public const string FillHalfFallback = "It's about half full.";
        public const string FillThreeQuarters = "examine.substance.fill.three_quarters";
        public const string FillThreeQuartersFallback = "It's about three-quarters full.";
        public const string FillNearlyFull = "examine.substance.fill.nearly_full";
        public const string FillNearlyFullFallback = "It's nearly full.";
        public const string FillFull = "examine.substance.fill.full";
        public const string FillFullFallback = "It's full.";

        // A broken bottle: its own name, and /tg/'s broken_bottle description.
        public const string BrokenName = "examine.substance.broken.name";
        public const string BrokenNameFallback = "{0} (broken)";
        public const string BrokenDescription = "examine.substance.broken.description";
        public const string BrokenDescriptionFallback = "A bottle with a sharp broken bottom.";

        public const string PoursAtATime = "examine.substance.pours";
        public const string PoursAtATimeFallback = "Pours {0} at a time.";

        public const string Feels = "examine.substance.feels";
        public const string FeelsFallback = "Feels {0}.";

        public const string TempFrozen = "examine.substance.temp.frozen";
        public const string TempFrozenFallback = "frosted / bitterly cold";
        public const string TempCold = "examine.substance.temp.cold";
        public const string TempColdFallback = "cold";
        public const string TempCool = "examine.substance.temp.cool";
        public const string TempCoolFallback = "cool";
        public const string TempWarm = "examine.substance.temp.warm";
        public const string TempWarmFallback = "warm";
        public const string TempHot = "examine.substance.temp.hot";
        public const string TempHotFallback = "hot";
        public const string TempScalding = "examine.substance.temp.scalding";
        public const string TempScaldingFallback = "<k=danger>scalding</k>";

        public const string Looks = "examine.substance.looks";
        public const string LooksFallback = "The liquid looks {0}.";

        public const string ColorClear = "examine.substance.color.clear";
        public const string ColorClearFallback = "clear";
        public const string ColorMurky = "examine.substance.color.murky";
        public const string ColorMurkyFallback = "murky";
        public const string ColorRed = "examine.substance.color.red";
        public const string ColorRedFallback = "reddish";
        public const string ColorOrange = "examine.substance.color.orange";
        public const string ColorOrangeFallback = "orange";
        public const string ColorYellow = "examine.substance.color.yellow";
        public const string ColorYellowFallback = "yellow";
        public const string ColorGreen = "examine.substance.color.green";
        public const string ColorGreenFallback = "green";
        public const string ColorBlue = "examine.substance.color.blue";
        public const string ColorBlueFallback = "blue";
        public const string ColorPurple = "examine.substance.color.purple";
        public const string ColorPurpleFallback = "purple";

        public const string Labelled = "examine.substance.labelled";
        public const string LabelledFallback = "Labelled “{0}”.";

        /// <summary>Every key with its English text, for the table seed.</summary>
        public static readonly (string Key, string English)[] All =
        {
            (Empty, EmptyFallback),
            (FillSplash, FillSplashFallback), (FillQuarter, FillQuarterFallback), (FillHalf, FillHalfFallback),
            (FillThreeQuarters, FillThreeQuartersFallback), (FillNearlyFull, FillNearlyFullFallback), (FillFull, FillFullFallback),
            (BrokenName, BrokenNameFallback), (BrokenDescription, BrokenDescriptionFallback),
            (PoursAtATime, PoursAtATimeFallback),
            (Labelled, LabelledFallback),
            (Feels, FeelsFallback),
            (TempFrozen, TempFrozenFallback), (TempCold, TempColdFallback), (TempCool, TempCoolFallback),
            (TempWarm, TempWarmFallback), (TempHot, TempHotFallback), (TempScalding, TempScaldingFallback),
            (Looks, LooksFallback),
            (ColorClear, ColorClearFallback), (ColorMurky, ColorMurkyFallback), (ColorRed, ColorRedFallback),
            (ColorOrange, ColorOrangeFallback), (ColorYellow, ColorYellowFallback), (ColorGreen, ColorGreenFallback),
            (ColorBlue, ColorBlueFallback), (ColorPurple, ColorPurpleFallback),
        };
    }
}
