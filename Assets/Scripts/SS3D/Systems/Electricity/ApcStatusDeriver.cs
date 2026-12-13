namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// Derives APC panel power/battery status from circuit load statistics.
    /// </summary>
    public static class ApcStatusDeriver
    {
        private const float CriticalBatteryThreshold = 0.15f;

        private const float FullBatteryThreshold = 0.999f;

        public static ApcPowerState DerivePowerState(CircuitStats stats)
        {
            if (stats.ApcCellMissing)
            {
                return ApcPowerState.Critical;
            }

            if (stats.TotalSupplyKw <= 0f && stats.ApcBatteryCharge <= CriticalBatteryThreshold)
            {
                return ApcPowerState.Critical;
            }

            if (stats.ApcBatteryCharge <= CriticalBatteryThreshold && !stats.GridMeetsLoad)
            {
                return ApcPowerState.Critical;
            }

            if (!stats.GridMeetsLoad || stats.BatteryDraining)
            {
                return ApcPowerState.Overload;
            }

            return ApcPowerState.Nominal;
        }

        /// <summary>
        /// Whether the APC's own panel is lit: it needs a cell (with none it powers nothing, not even itself) and something to
        /// draw on, the cell's charge or the grid.
        /// </summary>
        public static bool PanelPowered(bool broken, bool cellPresent, float storedKwh, float gridAvailableKw) =>
            !broken && cellPresent && (storedKwh > 0f || gridAvailableKw > 0f);

        public static ApcBatteryState DeriveBatteryState(CircuitStats stats)
        {
            if (stats.ApcCellMissing)
            {
                return ApcBatteryState.Missing;
            }

            if (stats.ApcBatteryCharge <= CriticalBatteryThreshold)
            {
                return ApcBatteryState.Critical;
            }

            if (stats.BatteryDraining)
            {
                return ApcBatteryState.Discharging;
            }

            if (stats.ApcBatteryCharge >= FullBatteryThreshold)
            {
                return ApcBatteryState.Charged;
            }

            return stats.GridAvailableKw > 0f ? ApcBatteryState.Charging : ApcBatteryState.NotCharging;
        }
    }
}
