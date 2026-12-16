namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// <c>AssetDatabases.Sounds</c> clip ids for the disposal network. The outlet's buzz and hiss and the pipe's clang are
    /// the project's own sounds standing in for /tg/'s <c>warning-buzzer</c>, <c>hiss</c> and <c>clang</c>.
    /// </summary>
    public static class DisposalAudioTrackIds
    {
        /// <summary>/tg/station <c>sound/machines/disposalflush.ogg</c>, at the unit as it flushes.</summary>
        public const string Flush = "09ad8913c71d4afdaa1fbd3e20db5243";

        /// <summary>Something goes into a unit (a rustle).</summary>
        public const string Insert = "687334f343a743f0ac6dff82fd196a8c";

        /// <summary>The outlet, as something arrives.</summary>
        public const string OutletBuzz = "3e1e6f04e14f4bb69f2a3ecc46b23b8a";

        /// <summary>The outlet, as it throws it out.</summary>
        public const string OutletHiss = "9e20dd86d8d44470aa52099283e79620";

        /// <summary>A rider knocking about in the pipes.</summary>
        public const string Clang = "9bf1997d46a044feb11c0809399c7f47";
    }
}
