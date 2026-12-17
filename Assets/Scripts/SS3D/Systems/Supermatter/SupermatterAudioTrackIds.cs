namespace SS3D.Systems.Supermatter
{
    /// <summary>
    /// <c>AssetDatabases.Sounds</c> clip ids for the engine's server-played sounds, /tg/station imports under
    /// <c>Assets/Art/Sound/Furniture/Machines/Supermatter/</c> (CC-BY-SA-3.0, see <c>ATTRIBUTIONS.md</c>). The crystal's
    /// hum, alarms and arc zap are clips on <see cref="SupermatterCrystalView"/> instead.
    /// </summary>
    public static class SupermatterAudioTrackIds
    {
        /// <summary>/tg/ <c>emitter.ogg</c>: an emitter firing.</summary>
        public const string EmitterShot = "db90883f5ddc44f2b9f7641d052ca372";

        /// <summary>/tg/ <c>effects/supermatter.ogg</c>: something touching the crystal and turning to ash.</summary>
        public const string Consume = "0a63c3a10d74ab92ebbf3f622571dd83";
    }
}
