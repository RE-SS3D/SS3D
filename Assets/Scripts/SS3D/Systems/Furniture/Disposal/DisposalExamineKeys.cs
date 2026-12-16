namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>A disposal unit's examine lines in the Examine string table, with their English text.</summary>
    public static class DisposalExamineKeys
    {
        public const string Ready = "examine.disposal.ready";
        public const string ReadyFallback = "It is pressurized.";
        public const string Pressurizing = "examine.disposal.pressurizing";
        public const string PressurizingFallback = "It is pressurizing.";
        public const string Off = "examine.disposal.off";
        public const string OffFallback = "Its pump is off.";
        public const string Loaded = "examine.disposal.loaded";
        public const string LoadedFallback = "Something is inside.";
        public const string Handle = "examine.disposal.handle";
        public const string HandleFallback = "Its handle is pulled.";

        /// <summary>Every line with its English text, for the string table seed.</summary>
        public static readonly (string Key, string Value)[] All =
        {
            (Ready, ReadyFallback), (Pressurizing, PressurizingFallback), (Off, OffFallback), (Loaded, LoadedFallback),
            (Handle, HandleFallback),
        };
    }
}
