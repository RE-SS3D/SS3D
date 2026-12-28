namespace SS3D.Systems.Atmospherics
{
    /// <summary><c>AssetDatabases.Sounds</c> clip ids for atmospherics. Ids are the Unity audio asset GUIDs.</summary>
    public static class AtmosAudioTrackIds
    {
        /// <summary>
        /// /tg/station <c>sound/effects/space_wind.ogg</c>: air rushing past a body the wind pushes, as /tg/'s
        /// <c>experience_pressure_difference</c> plays it.
        /// </summary>
        public const string SpaceWind = "6332096317244daf836b3c7fc514960b";

        /// <summary>An overclocked vent's fan giving out: /tg/'s <c>meteorimpact.ogg</c>, as breaking metal sounds elsewhere.</summary>
        public const string VentFanBreak = "a7208e38d5164ba2b94f461458bc489a";

        /// <summary>About the clip's length (1.97 s): a body pushed for longer hears it again, not on top of itself.</summary>
        public const float SpaceWindSeconds = 2f;
    }
}
