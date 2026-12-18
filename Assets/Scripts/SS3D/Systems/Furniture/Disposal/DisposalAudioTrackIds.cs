namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary><c>AssetDatabases.Sounds</c> clip ids for the disposal network.</summary>
    public static class DisposalAudioTrackIds
    {
        /// <summary>/tg/station <c>sound/machines/disposalflush.ogg</c>, at the unit as it flushes.</summary>
        public const string Flush = "09ad8913c71d4afdaa1fbd3e20db5243";

        /// <summary>Something goes into a unit (a rustle).</summary>
        public const string Insert = "687334f343a743f0ac6dff82fd196a8c";

        /// <summary>/tg/station <c>sound/machines/warning-buzzer.ogg</c>, at the outlet as something arrives.</summary>
        public const string OutletBuzz = "bc6fd285243667f4cbfd3fc80a7d515f";

        /// <summary>/tg/station <c>sound/machines/hiss.ogg</c>, at the outlet as it throws it out.</summary>
        public const string OutletHiss = "eb07ef99597f0154f979c23a749b3ad3";

        /// <summary>/tg/station <c>sound/effects/clang.ogg</c>, a rider knocking about in the pipes.</summary>
        public const string Clang = "9b05554d202efd04baabc1f031d8f37e";
    }
}
