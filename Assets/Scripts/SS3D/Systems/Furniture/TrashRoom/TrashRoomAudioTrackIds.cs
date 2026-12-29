namespace SS3D.Systems.Furniture.TrashRoom
{
    /// <summary><c>AssetDatabases.Sounds</c> clip ids for the trash room's machines.</summary>
    public static class TrashRoomAudioTrackIds
    {
        /// <summary>/tg/station <c>sound/machines/lever/lever_start.ogg</c>: a conveyor lever thrown over.</summary>
        public const string Lever = "5c1e7a90b3d24f68a7e2c4d19f60ab31";

        /// <summary>/tg/station <c>sound/machines/blastdoor.ogg</c>: a blast door opening or shutting.</summary>
        public const string BlastDoor = "8f42d6b17ca34e0f9b51e3a7d2c86054";
    }

    /// <summary>Clips other machines brought in, played by the trash room's.</summary>
    internal static class MachineSounds
    {
        /// <summary>/tg/station <c>sound/machines/ping.ogg</c>.</summary>
        public const string Ping = "9a9c018cb648483fbd461526d38d5d41";

        /// <summary>/tg/station <c>sound/machines/buzz/buzz-sigh.ogg</c>.</summary>
        public const string BuzzSigh = "3e1e6f04e14f4bb69f2a3ecc46b23b8a";

        /// <summary>/tg/station <c>sound/machines/click.ogg</c>, a button.</summary>
        public const string Click = "d33a6569f4704e6c8a05c4f7162a315f";

        /// <summary>/tg/station <c>sound/items/tools/welder.ogg</c>, the recycler grinding.</summary>
        public const string Welder = "d51c22cac1214820a6ccfe7c58a858c6";

        /// <summary>/tg/station <c>sound/effects/splat.ogg</c>.</summary>
        public const string Splat = "bbc50505d2224753aabe5f1dc915dcb1";
    }
}
