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
    }
}
