namespace SS3D.Systems.Electricity
{
    public enum ApcBatteryState : byte
    {
        Charged = 0,
        Discharging = 1,
        Critical = 2,

        /// <summary>No power cell in the slot (electricity.md §4): the APC powers nothing.</summary>
        Missing = 3,

        /// <summary>Below full with the grid covering the room (/tg/ "Charging").</summary>
        Charging = 4,

        /// <summary>Below full and not filling: charging or the main breaker is off, or there is no grid (/tg/ "Not charging").</summary>
        NotCharging = 5,
    }
}
