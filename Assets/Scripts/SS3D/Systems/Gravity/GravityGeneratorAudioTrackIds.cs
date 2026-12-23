namespace SS3D.Systems.Gravity
{
    /// <summary>
    /// <c>AssetDatabases.Sounds</c> clip ids for the gravity generator, all /tg/ clips (Sound Bible, "Machines &amp;
    /// engineering"). The recipe registers them (GravityContentPrefabRecipes).
    /// </summary>
    public static class GravityGeneratorAudioTrackIds
    {
        /// <summary>/tg/ <c>effects/alert.ogg</c>: every client, when the station's gravity changes.</summary>
        public const string Alert = "8f39cfb7152c47fdb7c5e7283aed119a";

        /// <summary>/tg/ <c>effects/empulse.ogg</c>: at the generator, while it charges or discharges.</summary>
        public const string Pulse = "150bc4c73c114dee81b2bab65981b7f3";

        /// <summary>/tg/ <c>machines/gravgen/grav_gen_start.ogg</c>: the hum starting as gravity comes on.</summary>
        public const string HumStart = "bfd9c5edf812466c83d5f9b026e9e24d";

        /// <summary>/tg/ <c>machines/gravgen/grav_gen_mid1.ogg</c>: the hum, looped while it gives gravity.</summary>
        public const string Hum = "9bd702f8d19f4d369d3421a925ac2412";

        /// <summary>/tg/ <c>machines/gravgen/grav_gen_end.ogg</c>: the hum dying as gravity goes.</summary>
        public const string HumEnd = "6029519bab3441f3a0b031cdb2b0b9a5";
    }
}
