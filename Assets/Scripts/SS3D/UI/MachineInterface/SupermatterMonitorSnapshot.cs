namespace SS3D.UI.MachineInterface
{
    /// <summary>One named part of a headline number, already in the unit the monitor shows.</summary>
    public struct SupermatterMonitorFactor
    {
        public string Name;

        public float Value;
    }

    /// <summary>
    /// What the supermatter monitor shows (electricity.md §2, /tg/ <c>sm_ui_data</c>). Factor values are in
    /// display units: integrity in %/s, internal energy in MeV/s, arc power in W, the limit in K, the waste
    /// multiplier as a plain factor. Built by <see cref="SupermatterMonitorSnapshotBuilder"/>.
    /// </summary>
    public struct SupermatterMonitorSnapshot
    {
        public int MachineObjectId;

        public string InterfaceId;

        public string ModelLabel;

        public string Subtitle;

        /// <summary>The console's area has power; without it the screen is dark.</summary>
        public bool Powered;

        /// <summary>A crystal is in range; without one the panel says so.</summary>
        public bool HasCrystal;

        /// <summary>A <see cref="SS3D.Systems.Supermatter.SupermatterStatus"/>.</summary>
        public byte Status;

        public float IntegrityPercent;

        public float InternalEnergy;

        /// <summary>Arc power (W), the high-energy bonus included.</summary>
        public float ArcPowerWatts;

        public float Moles;

        public float TemperatureKelvin;

        public float TemperatureLimitKelvin;

        public float WasteMultiplier;

        /// <summary>Seconds left on the delamination countdown; below 0 when none runs.</summary>
        public float CountdownSeconds;

        public SupermatterMonitorFactor[] IntegrityFactors;

        public SupermatterMonitorFactor[] EnergyFactors;

        public SupermatterMonitorFactor[] ArcFactors;

        public SupermatterMonitorFactor[] LimitFactors;

        public SupermatterMonitorFactor[] WasteFactors;

        public GasPanelRow[] Gases;

        /// <summary>Each gas's share of the absorbed mix, in <see cref="Gases"/> order.</summary>
        public float[] Fractions;
    }
}
