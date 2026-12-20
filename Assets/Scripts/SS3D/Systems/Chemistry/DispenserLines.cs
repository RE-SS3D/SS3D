namespace SS3D.Systems.Chemistry
{
    /// <summary>
    /// The dispenser's lines, said to the one pressing its taps only. Keys in the Examine table's <c>action.</c> range, as
    /// <c>PourLines</c>'s: {2} the vessel named, {3} the amount.
    /// </summary>
    public static class DispenserLines
    {
        /// <summary>"You dispense {3} into the {2}."</summary>
        public const string Dispensed = "action.dispense";

        /// <summary>"The dispenser needs a moment to recharge."</summary>
        public const string Drained = "action.dispenser_drained";
    }
}
