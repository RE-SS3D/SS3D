namespace SS3D.Systems.Electricity
{
    public struct CircuitStats
    {
        public float TotalSupplyKw;

        /// <summary>
        /// Grid headroom available to the APC before the last area draw, in kW.
        /// </summary>
        public float GridAvailableKw;

        public float TotalDemandKw;

        public float ApcBatteryCharge;

        /// <summary>The APC has no power cell, or none that holds charge.</summary>
        public bool ApcCellMissing;

        public float LightingLoadKw;

        public float EquipmentLoadKw;

        public float EnvironmentLoadKw;

        public bool GridMeetsLoad;

        public bool BatteryDraining;
    }
}
