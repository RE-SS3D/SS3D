namespace SS3D.UI.MachineInterface
{
    /// <summary>What a disposal unit's window shows (design disposal.md §2). It does not list the contents.</summary>
    public struct DisposalUnitInterfaceSnapshot
    {
        public int MachineObjectId;

        public string InterfaceId;

        public string Subtitle;

        public bool Charging;

        public bool Full;

        public bool HandleDown;

        public bool Loaded;

        public bool Flushing;

        public byte PressurePercent;

        public bool PanelOpen;
    }
}
