namespace SS3D.Systems.Examine
{
    /// <summary>
    /// String-table keys for gas tank lines on examine (armor.md §6).
    /// </summary>
    public static class ExamineTankKeys
    {
        public const string Fill = "examine.tank.fill";

        public const string FillFallback = "Tank: <k=amount>{0}%</k> full.";

        public const string FillLow = "examine.tank.fill_low";

        public const string FillLowFallback = "Tank: <k=warn>{0}%</k> full, <k=warn>low</k>.";

        /// <summary>Fill fraction below which the tank line reads as low.</summary>
        public const float LowFraction = ExamineText.LowFraction;

        public const string Burst = "examine.tank.burst";
        public const string BurstFallback = "The casing is <k=danger>ruptured</k> and empty.";

        public const string Leaking = "examine.tank.leaking";
        public const string LeakingFallback = "Gas is <k=danger>hissing</k> out of the damaged casing.";

        public const string Dented = "examine.tank.dented";
        public const string DentedFallback = "The casing is <k=warn>dented</k>.";

        public const string Overpressurized = "examine.tank.overpressurized";
        public const string OverpressurizedFallback = "The pressure gauge is <k=danger>deep in the red</k>!";
    }
}
