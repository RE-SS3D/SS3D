namespace SS3D.UI.MachineInterface
{
    public struct AirAlarmDeviceSnapshot
    {
        public string Id;

        public string Name;

        public byte Kind;

        public bool Powered;

        public float TargetKpa;

        public float RoomKpa;

        /// <summary>NaN with no line.</summary>
        public float LineKpa;

        public bool FilterO2;

        public bool FilterN2;

        public bool FilterCo2;

        public bool FilterToxins;

        public bool ChecksRoom;

        public bool ChecksLine;

        public int LineMinimumKpa;

        public bool Overclocked;

        public int FanWearPercent;

        public bool FanBroken;

        public bool Siphons;

        public bool Wide;

        public int FlowRate;
    }
}
