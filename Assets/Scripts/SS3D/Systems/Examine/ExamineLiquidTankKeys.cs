namespace SS3D.Systems.Examine
{
    /// <summary>
    /// String-table keys for damageable liquid storage tanks and dispensers on examine.
    /// </summary>
    public static class ExamineLiquidTankKeys
    {
        public const string TapOpen = "examine.liquid_tank.tap_open";
        public const string TapOpenFallback = "Its tap is open.";

        public const string Leaking = "examine.liquid_tank.leaking";
        public const string LeakingFallback = "Liquid is pouring out of punctures in the casing.";

        public const string Dented = "examine.liquid_tank.dented";
        public const string DentedFallback = "The casing is dented.";

        public const string Ruptured = "examine.liquid_tank.ruptured";
        public const string RupturedFallback = "The casing has ruptured and is empty.";
    }
}
