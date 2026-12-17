namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// What an inline device's panel sets. A valve only opens and closes, so it has no set point.
    /// </summary>
    public enum PumpRegulation : byte
    {
        OutletPressure,
        Volume,
        None,

        /// <summary>A freezer or heater: the set point is a target temperature (K), on the pump's panel.</summary>
        Temperature,
    }
}
