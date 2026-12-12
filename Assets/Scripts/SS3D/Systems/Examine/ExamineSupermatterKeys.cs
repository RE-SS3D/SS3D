namespace SS3D.Systems.Examine
{
    /// <summary>Examine lines for the supermatter crystal (supermatter-engine.plan.md, electricity.md §8).</summary>
    public static class ExamineSupermatterKeys
    {
        public const string Inactive = "examine.supermatter.inactive";
        public const string InactiveFallback = "It sits dark and still.";

        public const string Calm = "examine.supermatter.calm";
        public const string CalmFallback = "It glows a steady gold and hums softly.";

        public const string Bright = "examine.supermatter.bright";
        public const string BrightFallback = "It <k=warn>blazes</k>, and the hum fills the room.";

        public const string Hot = "examine.supermatter.hot";
        public const string HotFallback = "Heat shimmers around it.";

        public const string Cracked = "examine.supermatter.cracked";
        public const string CrackedFallback = "Hairline <k=warn>cracks</k> run through it.";

        public const string Fracturing = "examine.supermatter.fracturing";
        public const string FracturingFallback = "Deep <k=danger>fractures</k> split it, shedding sparks.";

        public const string Delaminating = "examine.supermatter.delaminating";
        public const string DelaminatingFallback = "It is <k=danger>tearing itself apart</k>.";

        public const string Headache = "examine.supermatter.headache";
        public const string HeadacheFallback = "You get headaches just from looking at it.";

        public static readonly (string Key, string Value)[] All =
        {
            (Inactive, InactiveFallback),
            (Calm, CalmFallback),
            (Bright, BrightFallback),
            (Hot, HotFallback),
            (Cracked, CrackedFallback),
            (Fracturing, FracturingFallback),
            (Delaminating, DelaminatingFallback),
            (Headache, HeadacheFallback),
        };
    }
}
