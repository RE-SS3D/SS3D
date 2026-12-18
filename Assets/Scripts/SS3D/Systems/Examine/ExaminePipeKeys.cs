namespace SS3D.Systems.Examine
{
    /// <summary>Examine lines for a gas pipe in trouble (atmospherics.md §8).</summary>
    public static class ExaminePipeKeys
    {
        public const string Straining = "examine.pipe.straining";
        public const string StrainingFallback = "It <k=danger>creaks</k> under the pressure.";

        public const string Ruptured = "examine.pipe.ruptured";
        public const string RupturedFallback = "It has <k=danger>burst open</k>. A welder could close it.";

        public static readonly (string Key, string Value)[] All =
        {
            (Straining, StrainingFallback),
            (Ruptured, RupturedFallback),
        };
    }
}
