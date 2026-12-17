namespace SS3D.Systems.Atmospherics.Canisters
{
    /// <summary>
    /// <c>AssetDatabases.Sounds</c> clip ids for gas canisters. The hiss loop is
    /// <see cref="SS3D.Systems.Audio.AmbientLoopTrackIds.GasHiss"/>; credits in <c>Assets/Art/Sound/ATTRIBUTIONS.md</c>.
    /// </summary>
    public static class CanisterAudioTrackIds
    {
        /// <summary>SS14 Effects/spray.ogg, the sound /tg/'s <c>canister_break()</c> plays.</summary>
        public const string Burst = "2d2a1eba08b1401fbe8b45360a72e164";

        /// <summary>/tg/ <c>effects/creak</c>: the long groan a casing gives as it comes under strain.</summary>
        public static readonly string[] Groans =
        {
            "7c0f5a1e9b6d4f0c8a3e2d1b5f6a7c81",
            "7c0f5a1e9b6d4f0c8a3e2d1b5f6a7c82",
            "7c0f5a1e9b6d4f0c8a3e2d1b5f6a7c83",
        };

        /// <summary>/tg/ <c>effects/structure_stress</c>, what its large tanks play while overpressure breaks them.</summary>
        public static readonly string[] Pops =
        {
            "7c0f5a1e9b6d4f0c8a3e2d1b5f6a7c91",
            "7c0f5a1e9b6d4f0c8a3e2d1b5f6a7c92",
            "7c0f5a1e9b6d4f0c8a3e2d1b5f6a7c93",
        };
    }
}
