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

        /// <summary>
        /// What the APC's screen on the wall shows of its cell, which the server syncs. <see cref="ApcBatteryState.Missing"/> is a
        /// dead panel (<see cref="PanelPowered"/>). <paramref name="mayCharge"/>: both the main breaker and the charge mode are on.
        /// <paramref name="tookCharge"/>: the grid put something in it at the last tick, which spare supply alone doesn't say.
        /// </summary>
        public static ApcBatteryState DeriveCellState(bool panelPowered, float charge, bool mayCharge, bool tookCharge)
        {
            if (!panelPowered)
            {
                return ApcBatteryState.Missing;
            }

            if (!mayCharge)
            {
                return ApcBatteryState.NotCharging;
            }

            return charge >= FullCharge ? ApcBatteryState.Charged
                : tookCharge ? ApcBatteryState.Charging : ApcBatteryState.NotCharging;
        }

        /// <summary>The panel's word for the cell: the wall screen's <paramref name="cellState"/>, or that the room is draining it.</summary>
        public static ApcBatteryState DeriveBatteryState(CircuitStats stats, ApcBatteryState cellState)
        {
            if (stats.ApcCellMissing)
            {
                return ApcBatteryState.Missing;
            }

            return stats.BatteryDraining ? ApcBatteryState.Discharging : cellState;
        }
    }
}
