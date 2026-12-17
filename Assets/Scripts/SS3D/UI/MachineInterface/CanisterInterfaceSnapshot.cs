namespace SS3D.UI.MachineInterface
{
    /// <summary>What a gas canister's panel shows (gas-canisters.plan.md).</summary>
    public struct CanisterInterfaceSnapshot
    {
        public int MachineObjectId;

        public string InterfaceId;

        public string ModelLabel;

        public string DeviceTitle;

        public string Subtitle;

        public byte Scenario;

        public bool ValveOpen;

        public float ReleasePressureKpa;

        public float TankPressureKpa;

        /// <summary>The pressure the casing can hold now; damage lowers it.</summary>
        public float LimitKpa;

        public float RoomPressureKpa;

        public float ReleaseFlow;

        public float LeakFlow;

        public byte Holes;

        /// <summary>The gases inside with their shares, e.g. "O₂ 21% · N₂ 79%"; empty when there are none.</summary>
        public string Contents;
    }
}
