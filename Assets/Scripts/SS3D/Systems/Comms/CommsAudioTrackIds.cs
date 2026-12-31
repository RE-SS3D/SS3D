namespace SS3D.Systems.Comms
{
    /// <summary>
    /// <see cref="SS3D.Data.Generated.AssetDatabases.Sounds"/> clip ids for non-diegetic comms cues.
    /// </summary>
    public static class CommsAudioTrackIds
    {
        /// <summary>
        /// Generic station announcement chime, /tg/station's whole <c>misc/announce.ogg</c> (the owner's Sound Bible
        /// pick over SS3D's cut copy, <c>UI/Comms/Announce.ogg</c>) — always played before the banner for every
        /// announcement.
        /// </summary>
        public const string StationAnnounce = "fd8d38875eb44a4da47354aa57e831aa";

        /// <summary>
        /// Round-start welcome clip (SS14/tgstation welcome.ogg) — follow-up started with the
        /// banner after <see cref="StationAnnounce"/> ends.
        /// </summary>
        public const string StationWelcome = "352365062a1a4d5b855363d4c8d5f660";

        /// <summary>/tg/'s announcer: the emergency shuttle has been called. Follows <see cref="StationAnnounce"/>, as the welcome does.</summary>
        public const string ShuttleCalled = "c79fa93c3c814c8b8d16da32a6c097da";

        /// <summary>/tg/'s announcer: the emergency shuttle has docked.</summary>
        public const string ShuttleDocked = "54fc99419cdc4493aa28015b8d2c5574";

        /// <summary>/tg/'s announcer: the emergency shuttle has been recalled.</summary>
        public const string ShuttleRecalled = "1a2bcfcba1a14c5392a5250fe8159ad5";

        /// <summary>Whether a clip is the recorded announcer talking, which the station voice replaces, rather than an alarm.</summary>
        public static bool IsRecordedAnnouncer(string soundId) =>
            soundId is StationWelcome or ShuttleCalled or ShuttleDocked or ShuttleRecalled;
    }
}
