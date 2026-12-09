namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// <c>AssetDatabases.Sounds</c> clip ids for structural impacts, breaks and blasts. SS14 and /tg/station (<c>TG/</c>)
    /// imports live under <c>Assets/Art/Sound/World/Destruction/</c>; see <c>Assets/Art/Sound/ATTRIBUTIONS.md</c>.
    /// </summary>
    public static class StructuralAudioTrackIds
    {
        /// <summary>Melee or console hit on metal. Bullets use <see cref="SS3D.Systems.Combat.CombatAudioTrackIds.SurfaceHit"/>.</summary>
        public static readonly string[] MetalHit =
        {
            "3cd350866d2be174584b9acd88c39bc6", // MetalHit1
            "8614cc03edfb35140ba2913d0d94ac4f", // MetalHit2
            "02bde19c53af4ddea8d833976eca87a5", // MediumHitMetalThin1
            "99b6fe945b3d41a687620ea39eb32905", // MediumHitMetalThin2
            "02e4d9a5316845c3be50ed367526ac13", // MediumHitMetalThin3
            "d2fff2d63bc34d3bb7407aebe5cc1b2c", // MediumHitMetalThin4
        };

        /// <summary>Any hit on wood.</summary>
        public static readonly string[] WoodHit =
        {
            "d1c05c1962e46d24bb24a817c61de9e9", // WoodHit1
            "d0b0c2f8856a493d831028f0ad3d7494", // MediumHitWood1
            "56126974866f48b99e877c2dce55c732", // LightHitWood1
            "1da3ce1baa4a46e880201d11cbf8bdb8", // LightHitWood2
        };

        /// <summary>Any hit on glass.</summary>
        public static readonly string[] GlassHit =
        {
            "c2142bd97a284ee88e0f105e3a5335aa", // GlassSmack
            "e419f0cf22a6495ba65f56984409fc81", // GlassCrack1
            "fadcc24c2f0c4c19ae7f947e88e2a43c", // GlassCrack2
            "9a421338a7be4a6ba77db18a9f4235fb", // TG/GlassKnock
            "2bca2e4f45a94ebd817c5b5dc9daa7ef", // TG/GlassHit
        };

        /// <summary>Metal reaching Cracked.</summary>
        public static readonly string[] MetalStrain =
        {
            "c66e7198be8142ee85ed6c3036e46f31", // MetalScrape1
            "49853a177a1a49f797716bd4c961b130", // MetalScrape2
            "68ac856568434c6a9f97656677a5f3cb", // MetalScrape3
        };

        /// <summary>Wood reaching Cracked. Played slowed down, so a short destroy clip reads as a split.</summary>
        public static readonly string[] WoodStrain =
        {
            "d9ab3676b04e41bab6fb14f27f944b70", // WoodDestroy2
        };

        /// <summary>Glass reaching Cracked.</summary>
        public static readonly string[] GlassStrain =
        {
            "8e623d69668e4e8cbc64709b0a02e404", // GlassCrack3
            "2cf5001237114264acdf0aa8816e2b88", // GlassCrack4
        };

        /// <summary>Metal destroyed: /tg/'s <c>meteorimpact.ogg</c>, which replaced SS3D's CC-BY-NC metal breaks.</summary>
        public static readonly string[] MetalBreak =
        {
            "a7208e38d5164ba2b94f461458bc489a", // TG/MeteorImpact
        };

        /// <summary>Wood destroyed.</summary>
        public static readonly string[] WoodBreak =
        {
            "acd027ef3a7648988dd0131584febc69", // WoodDestroy1
            "d9ab3676b04e41bab6fb14f27f944b70", // WoodDestroy2
            "d0d3707dffd54598850cff1a1ed816ce", // WoodDestroy3
        };

        /// <summary>Glass destroyed.</summary>
        public static readonly string[] GlassBreak =
        {
            "a7191e2464b64ea883457da2eb42380b", // WindowShatter1
            "d1063b244ff841eca979fad35804f753", // WindowShatter2
            "4ef1d3a941de438eac17c7fc1c6a97c2", // WindowShatter3
            "4a092faaadec491bba178c453d9c643b", // TG/GlassBr1
            "b5afbc2453e74739a9bfc2123470ec3f", // TG/GlassBr2
            "699d075b1a2b4000be76432ffb2f9cef", // TG/GlassBr3
        };

        /// <summary>Steel wreckage landing.</summary>
        public static readonly string[] WreckageThud =
        {
            "b1d98477f9954f8eb513a936a7b9f130", // MetalThud1
            "162e1f57358040ce8f4c850d1ae74bb5", // MetalThud2
            "ad24268af0904c68851b7d487c65fdae", // MetalThud3
        };

        /// <summary>A small blast (minibomb), heard from close by. One is picked at random per blast.</summary>
        public static readonly string[] BlastSmall =
        {
            "a583ecd799d040728b40947e8e4287d1", // MinibombExplosion (SS14 explosion_small1)
            "a320b9fb4ed255f388a483ffff0c5ad6", // ExplosionSmall2
            "3a5984a0303a4ec9d96d5b1ace85452e", // ExplosionSmall3
        };

        /// <summary>The boom, heard from close by. One is picked at random per blast.</summary>
        public static readonly string[] BlastNear =
        {
            "e5c9231c45bb4b72855d681a0f9460ff", // Explosion1
            "87cae4686f7544f0860cee2540184b44", // Explosion2
            "086672233efd437d804c137a3a8b91e8", // Explosion3
            "e00666a785ce61efebb3b9ef5c73cf2e", // Explosion4
            "48d53dbaa801ee2e2a58b85c940cac6c", // Explosion5
            "96a94c7fb5eac356b85970cfa0acf5c6", // Explosion6
            "3d623a2657684836a1eb47a19683c415", // TG/Explosion1
            "b77a6c422e45480e92d9267504554398", // TG/Explosion2
            "bb36644931f44187857697076f657a80", // TG/Explosion3
        };

        /// <summary>
        /// The rumble heard from far away instead of a quieter boom, for a blast of any size: /tg/'s
        /// <c>explosionfar.ogg</c>, its <c>far_sound</c>.
        /// </summary>
        public const string BlastFar = "cb801fd0603645639a66102f8c8444e8"; // TG/ExplosionFar

        /// <summary>
        /// A big blast's echo through the hull, heard past the rumble's reach: /tg/'s <c>explosion_distant.ogg</c>, its
        /// <c>echo_sound</c>.
        /// </summary>
        public const string BlastEcho = "e0faaaf351ea4e02bc3a0e9899328ed8"; // TG/ExplosionDistant
    }
}
