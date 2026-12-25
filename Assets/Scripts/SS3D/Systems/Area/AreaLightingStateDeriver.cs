using SS3D.Systems.Electricity;

namespace SS3D.Systems.Area
{
    public static class AreaLightingStateDeriver
    {
        public static AreaLightingState Derive(CircuitStats stats, ApcControlFlags channels, bool lightingSwitchOn = true)
        {
            if (!lightingSwitchOn)
            {
                return AreaLightingState.Dark;
            }

            bool lightingEnabled = (channels & ApcControlFlags.Lighting) != 0;
            if (!lightingEnabled)
            {
                return AreaLightingState.Dark;
            }

            // As in /tg/, a room running on its APC's cell looks as it always does. When the cell runs low the APC cuts the
            // Lighting channel (ApcLoadShedding), and each fixture falls back to its own emergency cell.
            if (stats.GridMeetsLoad || stats.TotalSupplyKw >= stats.LightingLoadKw || stats.ApcBatteryCharge > 0f)
            {
                return AreaLightingState.Normal;
            }

            return AreaLightingState.Dark;
        }

        /// <summary>A room with no APC to light it: dark, unless it needs no power, where only the wall switch counts.</summary>
        public static AreaLightingState WithoutApc(AreaRecord room) =>
            room.NeedsNoPower && room.LightingSwitchOn ? AreaLightingState.Normal : AreaLightingState.Dark;

        /// <summary>
        /// Whether the area's machines are running: the Equipment channel is on, and either the grid covers
        /// the load or the APC's cell has charge. A low cell cuts the channel first (ApcLoadShedding).
        /// </summary>
        public static bool DeriveEquipmentPowered(CircuitStats stats, ApcControlFlags channels) =>
            (channels & ApcControlFlags.Equipment) != 0
            && ((stats.TotalSupplyKw > 0f && stats.GridMeetsLoad) || stats.ApcBatteryCharge > 0f);
    }
}
