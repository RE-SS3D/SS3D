namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// <c>AssetDatabases.Sounds</c> clip ids for the fuel generator: /tg/'s generator <c>looping_sound</c>, the owner's
    /// Sound Bible pick. <see cref="FuelPowerGenerator"/> plays the start, then running clips one after another, then
    /// the end when it's switched off.
    /// </summary>
    public static class FuelGeneratorAudioTrackIds
    {
        /// <summary>/tg/ <c>generator_start.ogg</c>.</summary>
        public const string Start = "6e036ce862e34cb081f410254b1a69da";

        /// <summary>/tg/ <c>generator_mid1-3.ogg</c>, picked at random for each stretch of running.</summary>
        public static readonly string[] Running =
        {
            "b777f652bb9f4e809e57eea3994e2430", "a464739d4a4d46dca6274f6f8df9f173", "db45711f5b084e90b784a322f2186f85",
        };

        /// <summary>/tg/ <c>generator_end.ogg</c>.</summary>
        public const string End = "3b4524f0705e40c8b203dff310ed88a8";
    }
}
