namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// Derives APC panel power/battery status from circuit load statistics.
    /// </summary>
    public static class ApcStatusDeriver
    {
        /// <summary>From here down the cell is nearly empty.</summary>
        public const float CriticalCharge = 0.15f;

        /// <summary>From here up it counts as full.</summary>
        public const float FullCharge = 0.999f;

        public static ApcPowerState DerivePowerState(CircuitStats stats)
        {
            if (stats.ApcCellMissing)
            {
                return ApcPowerState.Critical;
            }

            if (stats.TotalSupplyKw <= 0f && stats.GridAvailableKw <= 0f && stats.ApcBatteryCharge <= CriticalCharge)
            {
                return ApcPowerState.Critical;
            }

            if (stats.ApcBatteryCharge <= CriticalCharge && !stats.GridMeetsLoad)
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

        /// <summary>What the cell is doing. <paramref name="mayCharge"/>: both the main breaker and the charge mode are on.</summary>
        public static ApcBatteryState DeriveBatteryState(CircuitStats stats, bool mayCharge = true)
        {
            if (stats.ApcCellMissing)
            {
                return ApcBatteryState.Missing;
            }

            if (stats.BatteryDraining)
            {
                return ApcBatteryState.Discharging;
            }

            if (!mayCharge)
            {
                return ApcBatteryState.NotCharging;
            }

            if (stats.ApcBatteryCharge >= FullCharge)
            {
                return ApcBatteryState.Charged;
            }

            return stats.GridAvailableKw > 0f ? ApcBatteryState.Charging : ApcBatteryState.NotCharging;
        }
    }
}
