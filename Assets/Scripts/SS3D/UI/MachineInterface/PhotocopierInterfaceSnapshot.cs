namespace SS3D.UI.MachineInterface
{
    /// <summary>What a photocopier's window shows. The forms themselves are on every client (<c>BlankForms</c>).</summary>
    public struct PhotocopierInterfaceSnapshot
    {
        public string InterfaceId;

        public string Subtitle;

        /// <summary>The name of the sheet in the tray; empty when there is none.</summary>
        public string Original;

        public bool HasToner;

        public byte TonerPercent;

        public ushort Sheets;

        public ushort MaxSheets;

        public byte Copies;

        /// <summary>Sheets the job under way still has to make, of <see cref="JobSize"/>; zero when idle.</summary>
        public byte JobLeft;

        public byte JobSize;
    }
}
