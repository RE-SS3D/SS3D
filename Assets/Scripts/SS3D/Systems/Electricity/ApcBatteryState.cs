namespace SS3D.Systems.Electricity
{
    public enum ApcBatteryState : byte
    {
        Charged = 0,
        Discharging = 1,
        Critical = 2,

        /// <summary>No power cell in the slot (electricity.md §4): the APC powers nothing.</summary>
        Missing = 3,
    }
}
