namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// Connection-row copy derived from real power state, replacing invented node/port ids.
    /// </summary>
    public static class MachineStatusLine
    {
        public const string GridFeedOk = "WIRED · POWER NET · GRID FEED";
        public const string NoGridFeed = "WIRED · POWER NET · NO GRID FEED";
        public const string Powered = "WIRED · POWER NET";
        public const string Unpowered = "NO POWER";
        public const string PipeNet = "PIPE NET";
        public const string AtmosNet = "ATMOS NET";
        public const string NoZone = "NO ZONE";

        /// <summary>APC / SMES: whether the grid is currently feeding the device.</summary>
        public static string GridFeed(bool hasFeed) => hasFeed ? GridFeedOk : NoGridFeed;

        /// <summary>Air alarm: whether it has a room to watch. The room's name is in the subtitle, since the header's chip only fits short, fixed text.</summary>
        public static string Zone(bool hasRoom) => hasRoom ? AtmosNet : NoZone;

        /// <summary>Plain consumers: whether the device has power.</summary>
        public static string Power(bool powered) => powered ? Powered : Unpowered;
    }
}
