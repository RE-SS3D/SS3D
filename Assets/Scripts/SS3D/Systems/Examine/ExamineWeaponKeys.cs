namespace SS3D.Systems.Examine
{
    /// <summary>String-table keys for a gun's loaded rounds or an energy weapon's charges (examine.md §7).</summary>
    public static class ExamineWeaponKeys
    {
        public const string Rounds = "examine.weapon.rounds";
        public const string RoundsFallback = "Rounds: {0}.";
        public const string RoundsEmpty = "examine.weapon.rounds_empty";
        public const string RoundsEmptyFallback = "Magazine <k=warn>empty</k>.";
        public const string Charge = "examine.weapon.charge";
        public const string ChargeFallback = "Charge: {0} shots.";
        public const string ChargeEmpty = "examine.weapon.charge_empty";
        public const string ChargeEmptyFallback = "Charge <k=warn>empty</k>.";

        public const string Fuel = "examine.weapon.fuel";
        public const string FuelFallback = "Fuel: {0} pulses.";

        public const string FireSemi = "examine.weapon.fire_semi";
        public const string FireSemiFallback = "Set to semi-auto.";
        public const string FireAuto = "examine.weapon.fire_auto";
        public const string FireAutoFallback = "Set to auto.";

        /// <summary>The debug double-barrel shotgun's barrels (<c>BreakActionShotgun</c>): live and spent shells in them.</summary>
        public const string Shells = "examine.weapon.shells";
        public const string ShellsFallback = "Shells: {0} live, {1} spent.";
        public const string BrokenOpen = "examine.weapon.broken_open";
        public const string BrokenOpenFallback = "Broken <k=warn>open</k>.";

        /// <summary>The stun baton (<c>StunBaton</c>, combat.md §5): switched on or off, and its cell's charge.</summary>
        public const string BatonOn = "examine.weapon.baton_on";
        public const string BatonOnFallback = "It is <k=warn>switched on</k>.";
        public const string BatonOff = "examine.weapon.baton_off";
        public const string BatonOffFallback = "It is switched off.";
        public const string BatonCharge = "examine.weapon.baton_charge";
        public const string BatonChargeFallback = "It is {0}% charged.";
        public const string BatonNoCell = "examine.weapon.baton_no_cell";
        public const string BatonNoCellFallback = "It has <k=warn>no power cell</k>.";

        public static readonly (string Key, string English)[] All =
        {
            (Rounds, RoundsFallback), (RoundsEmpty, RoundsEmptyFallback),
            (Charge, ChargeFallback), (ChargeEmpty, ChargeEmptyFallback), (Fuel, FuelFallback),
            (FireSemi, FireSemiFallback), (FireAuto, FireAutoFallback),
            (Shells, ShellsFallback), (BrokenOpen, BrokenOpenFallback),
            (BatonOn, BatonOnFallback), (BatonOff, BatonOffFallback),
            (BatonCharge, BatonChargeFallback), (BatonNoCell, BatonNoCellFallback),
        };
    }
}
