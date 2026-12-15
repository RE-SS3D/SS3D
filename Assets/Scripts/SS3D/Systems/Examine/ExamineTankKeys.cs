namespace SS3D.Systems.Examine
{
    /// <summary>
    /// String-table keys for gas tank lines on examine (armor.md §6).
    /// </summary>
    public static class ExamineTankKeys
    {
        public const string Fill = "examine.tank.fill";

        public const string FillFallback = "Tank: {0}% full.";

        public const string FillLow = "examine.tank.fill_low";

        public const string FillLowFallback = "Tank: {0}% full, <k=warn>low</k>.";

        /// <summary>Fill fraction below which the tank line reads as low.</summary>
        public const float LowFraction = 0.25f;

        public const string Burst = "examine.tank.burst";
        public const string BurstFallback = "The casing is ruptured and empty.";

        public const string Leaking = "examine.tank.leaking";
        public const string LeakingFallback = "Gas is hissing out of the damaged casing.";

        public const string Dented = "examine.tank.dented";
        public const string DentedFallback = "The casing is dented.";

        public const string Overpressurized = "examine.tank.overpressurized";
        public const string OverpressurizedFallback = "The pressure gauge is deep in the red!";
    }
}
