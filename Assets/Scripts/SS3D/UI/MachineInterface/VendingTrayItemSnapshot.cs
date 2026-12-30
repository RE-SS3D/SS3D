namespace SS3D.UI.MachineInterface
{
    public struct VendingTrayItemSnapshot
    {
        /// <summary>What a click on it sends back, so that it can't take what has moved into its place meanwhile.</summary>
        public int Id;

        public string Name;

        public string ItemId;
    }
}
