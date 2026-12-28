namespace SS3D.Systems.Atmospherics.Pipes
{
    public static class AtmosPortConstants
    {
        /// <summary>Rated vent throughput under ideal differential (moles/s total mixture).</summary>
        public const float VentRatedFlowMolesPerSecond = 100f;

        /// <summary>
        /// Highest pressure a vent can be set to, and the room pressure it can't push against (kPa): /tg/'s
        /// <c>ATMOS_PUMP_MAX_PRESSURE</c>, 50 atm. It was 200 with no source, which shut every vent of an overheated engine.
        /// </summary>
        public const int VentMaxPressureKpa = 5066;

        /// <summary>
        /// What overclocking wears off a vent's fan each second (percent): /tg/'s <c>fan_damage_rate</c>, half a point of a
        /// hundred every half second, so a fan lasts a minute and forty seconds.
        /// </summary>
        public const float VentOverclockWearPerSecond = 1f;

        /// <summary>Seconds a screwdriver takes over a broken fan (/tg/).</summary>
        public const float VentFanRepairSeconds = 10f;

        /// <summary>One step of a vent's pressure settings (kPa), as in /tg/'s vent panel; a typed number can be any.</summary>
        public const int VentStepKpa = 10;

        /// <summary>Rated scrubber throughput for filtered gases (moles/s).</summary>
        public const float ScrubberRatedFlowMolesPerSecond = 60f;

        /// <summary>Rated throughput of a chamber intake (moles/s), matching the pump that follows it.</summary>
        public const float AirIntakeRatedFlowMolesPerSecond = 100f;

        /// <summary>Backpressure differential at which port flow tapers to zero (kPa).</summary>
        public const float PortMaxDifferentialKpa = 101.325f;

        /// <summary>Rated gas pump throughput under ideal differential (moles/s total mixture).</summary>
        public const float PumpRatedFlowMolesPerSecond = 100f;

        /// <summary>Motor stall threshold — no flow above this differential (kPa).</summary>
        public const float PumpMaxDifferentialKpa = 450f;

        /// <summary>Starting target of a pressure pump (kPa): room pressure, for an engineer to raise.</summary>
        public const int PumpDefaultTargetKpa = 101;

        /// <summary>Scrubber flow rate setting outside a panic.</summary>
        public const int ScrubberNormalFlowRate = 5;

        /// <summary>Highest scrubber flow rate setting.</summary>
        public const int ScrubberMaxFlowRate = 10;

        /// <summary>
        /// The share of its tile's tobacco smoke a scrubber takes each tick at its normal flow (smoking.md §6a): in a small room
        /// one halves the smoke every minute and a half or so once nobody smokes in it.
        /// </summary>
        public const float ScrubberSmokeShare = 0.05f;

        /// <summary>Moles of smoke too thin to see, which a scrubber takes whole, so that it comes to rest.</summary>
        public const float ScrubberSmokeTraceMoles = 0.01f;

        /// <summary>Starting set rate of a volume pump (L/s).</summary>
        public const int VolumePumpDefaultLitresPerSecond = 500;

        /// <summary>Highest set rate of a volume pump (L/s).</summary>
        public const int VolumePumpMaxLitresPerSecond = 2000;

        /// <summary>Starting flow rate of a filter (L/s).</summary>
        public const int FilterDefaultLitresPerSecond = 500;

        /// <summary>
        /// Highest flow rate of a filter (L/s), a volume pump's, as in /tg/ where both share <c>MAX_TRANSFER_RATE</c>. At
        /// /tg/'s own 200 a filter passed a fifth of a pump's flow of hot gas, because a pipe here holds 500 L to /tg/'s 70.
        /// </summary>
        public const int FilterMaxLitresPerSecond = VolumePumpMaxLitresPerSecond;

        /// <summary>One step of a filter's flow rate (L/s).</summary>
        public const int FilterStepLitresPerSecond = 50;

        /// <summary>Most moles a filter passes a second, whatever its flow rate.</summary>
        public const float FilterRatedFlowMolesPerSecond = 100f;

        /// <summary>Pressure at which a filter calls an outlet full and stops (kPa).</summary>
        public const float FilterOutletLimitKpa = 4500f;

        /// <summary>Most moles a mixer passes a second.</summary>
        public const float MixerRatedFlowMolesPerSecond = 100f;

        /// <summary>
        /// Highest target outlet pressure of a pump or mixer (kPa): /tg/'s <c>MAX_OUTPUT_PRESSURE</c>, the same as a
        /// filter's full outlet. It was 9000 with no source (owner, 2026-12-13).
        /// </summary>
        public const int MaxTargetPressureKpa = 4500;

        /// <summary>A mixer's starting share from inlet 1 (percent).</summary>
        public const int MixerDefaultInlet1Percent = 50;

        /// <summary>Moles at or below which a mixer counts an inlet as dry.</summary>
        public const float MixerDryMoles = 0.001f;

        /// <summary>Rated injector throughput under ideal differential (moles/s total mixture).</summary>
        public const float InjectorRatedFlowMolesPerSecond = 50f;

        /// <summary>Share of the pressure gap an open valve closes each tick.</summary>
        public const float ValveEqualiseFraction = 0.5f;

        /// <summary>Moles a tick below which a device counts as idle, so a settled valve goes quiet.</summary>
        public const float FlowingMolesThreshold = 0.001f;
    }
}
