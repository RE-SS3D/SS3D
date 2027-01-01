namespace SS3D.Systems.Examine
{
    /// <summary>String-table keys for a gun's loaded rounds or an energy weapon's charges (examine.md §7).</summary>
    public static class ExamineWeaponKeys
    {
        public const string Rounds = "examine.weapon.rounds";
        public const string RoundsFallback = "Rounds: <k=amount>{0}</k>.";
        public const string RoundsEmpty = "examine.weapon.rounds_empty";
        public const string RoundsEmptyFallback = "Magazine <k=warn>empty</k>.";
        public const string Charge = "examine.weapon.charge";
        public const string ChargeFallback = "Charge: <k=amount>{0} shots</k>.";
        public const string ChargeEmpty = "examine.weapon.charge_empty";
        public const string ChargeEmptyFallback = "Charge <k=warn>empty</k>.";

        public const string Fuel = "examine.weapon.fuel";
        public const string FuelFallback = "Fuel: <k=amount>{0} pulses</k>.";

        public const string FireSemi = "examine.weapon.fire_semi";
        public const string FireSemiFallback = "Set to semi-auto.";
        public const string FireAuto = "examine.weapon.fire_auto";
        public const string FireAutoFallback = "Set to auto.";

        /// <summary>The debug double-barrel shotgun's barrels (<c>BreakActionShotgun</c>): live and spent shells in them.</summary>
        public const string Shells = "examine.weapon.shells";
        public const string ShellsFallback = "Shells: <k=amount>{0} live</k>, {1} spent.";
        public const string BrokenOpen = "examine.weapon.broken_open";
        public const string BrokenOpenFallback = "Broken <k=warn>open</k>.";

        /// <summary>The stun baton (<c>StunBaton</c>, combat.md §5): switched on or off, and its cell's charge.</summary>
        public const string BatonOn = "examine.weapon.baton_on";
        public const string BatonOnFallback = "It is <k=warn>switched on</k>.";
        public const string BatonOff = "examine.weapon.baton_off";
        public const string BatonOffFallback = "It is switched off.";
        public const string BatonCharge = "examine.weapon.baton_charge";
        public const string BatonChargeFallback = "It is <k=amount>{0}%</k> charged.";
        public const string BatonNoCell = "examine.weapon.baton_no_cell";
        public const string BatonNoCellFallback = "It has <k=warn>no power cell</k>.";

        /// <summary>A telescopic baton.</summary>
        public const string BatonExtended = "examine.weapon.baton_extended";
        public const string BatonExtendedFallback = "It is <k=warn>extended</k>.";
        public const string BatonCollapsed = "examine.weapon.baton_collapsed";
        public const string BatonCollapsedFallback = "It is collapsed.";

        public static readonly (string Key, string English)[] All =
        {
            (Rounds, RoundsFallback), (RoundsEmpty, RoundsEmptyFallback),
            (Charge, ChargeFallback), (ChargeEmpty, ChargeEmptyFallback), (Fuel, FuelFallback),
            (FireSemi, FireSemiFallback), (FireAuto, FireAutoFallback),
            (Shells, ShellsFallback), (BrokenOpen, BrokenOpenFallback),
            (BatonOn, BatonOnFallback), (BatonOff, BatonOffFallback),
            (BatonCharge, BatonChargeFallback), (BatonNoCell, BatonNoCellFallback),
            (BatonExtended, BatonExtendedFallback), (BatonCollapsed, BatonCollapsedFallback),
        };
    }
}
