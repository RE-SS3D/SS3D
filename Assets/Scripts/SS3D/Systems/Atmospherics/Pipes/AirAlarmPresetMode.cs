namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// What an air alarm tells its room's vents and scrubbers to do: /tg/'s <c>air_alarm_modes.dm</c>, without the two only
    /// an emagged alarm offers (Flood and Vent Siphon). Maps store the number, so keep each one's.
    /// </summary>
    public enum AirAlarmPresetMode : byte
    {
        Filtering = 0,
        Panic = 1,
        Refill = 2,
        Off = 3,
        Contaminated = 4,
        Draught = 5,
        Cycle = 6,
        Siphon = 7,
    }
}
