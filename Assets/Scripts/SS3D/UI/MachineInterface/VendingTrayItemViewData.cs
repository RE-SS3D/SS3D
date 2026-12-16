namespace SS3D.UI.MachineInterface
{
    public sealed class VendingTrayItemViewData
    {
        public int TrayIndex { get; set; }

        public string Name { get; set; } = string.Empty;

        public string ItemId { get; set; } = string.Empty;

        public bool Locked { get; set; }
    }
}
