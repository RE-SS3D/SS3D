namespace SS3D.Systems.Health
{
    /// <summary>
    /// <see cref="SS3D.Data.Generated.AssetDatabases.Sounds"/> clip ids for health feel one-shots
    /// (gasp/choke, scream, blood wet). Positional via <c>AudioSubSystem</c>.
    /// </summary>
    public static class HealthAudioTrackIds
    {
        public static readonly string[] Choke =
        {
            "af894a169f7d4c48a994fb179522120a",
            "df444e0d1e054fc2adf0962a9fff737b",
            "1def14b96f674142b91b19ef80f8936d",
        };

        public const string MaleGasp = "138d84b5a26140d3903b878f1b001564";

        /// <summary>
        /// /tg/'s <c>malescream_1-5.ogg</c>, the owner's Sound Bible pick. Its female screams wait for bodies to have a
        /// sex; until then every body screams with these.
        /// </summary>
        public static readonly string[] MaleScreams =
        {
            "45c1506f1e834e18a6d5c6d7c303e158", "f9690e937c3f4e9794f5766defdad855", "3b151916f15245869fa75d73f8183d56",
            "2ae8c9b7d11b49338963b17297a51420", "438527d8ca84466eb86e7e3996aae557",
        };

        /// <summary>/tg/'s <c>bodyfall1-4.ogg</c>: a body falling over.</summary>
        public static readonly string[] BodyFall =
        {
            "c1126d8c673a43efbcd04c025fcb8bae", "ae4cf1e820954a4d89ec9ad7ebf16ad5", "78b23eb8868346bdb19dcd51031379f3",
            "da7a7d7edebc4f8a8f8c0c494dc35139",
        };

        /// <summary>/tg/'s <c>thudswoosh.ogg</c>: helping someone up.</summary>
        public const string HelpUp = "27c4891cb4354e5ba0d58da8058e82ed";

        public const string Blood1 = "d6baab8c168a439ba6e13e00d7941e2e";

        public const string Splat = "bbc50505d2224753aabe5f1dc915dcb1";
    }
}
