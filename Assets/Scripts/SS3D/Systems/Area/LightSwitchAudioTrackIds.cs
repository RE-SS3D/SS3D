namespace SS3D.Systems.Area
{
    /// <summary>`AssetDatabases.Sounds` clip ids for the wall light switch (audio.md §3).</summary>
    public static class LightSwitchAudioTrackIds
    {
        /// <summary>SS3D's switch click; a bulb seating in its socket still plays it.</summary>
        public const string Click = "2a746820b0ba427db91369a66632bf9f";

        /// <summary>/tg/station <c>magin.ogg</c>: the switch turning the room's lights on (the owner's Sound Bible pick).</summary>
        public const string On = "44a1afe1cad849a6bad1b64ecb055b0d";

        /// <summary>/tg/station <c>magout.ogg</c>: the switch turning them off.</summary>
        public const string Off = "3643be6f952d471f84e9cddcd06b8506";
    }
}
