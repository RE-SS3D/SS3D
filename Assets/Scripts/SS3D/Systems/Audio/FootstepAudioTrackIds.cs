namespace SS3D.Systems.Audio
{
    /// <summary>
    /// <c>AssetDatabases.Sounds</c> clip ids for footfalls (audio.md §3), one set per floor and footwear, chosen by
    /// <see cref="FootstepSounds"/>. The clips are /tg/station's <c>sound/effects/footstep/</c>, under
    /// <c>Assets/Art/Sound/Entities/Humanoid/Footsteps/</c>; credits in Sound ATTRIBUTIONS.
    /// </summary>
    public static class FootstepAudioTrackIds
    {
        /// <summary>Shod on a tiled floor (/tg/ <c>floor1-5</c>).</summary>
        public static readonly string[] Floor =
        {
            "e2ba680916344029bdc1a66c9f35f626", // FootstepFloor1
            "a0f2dbb7371042cdbeb202925d41ab58", // FootstepFloor2
            "ecc7e17aa2784c07b80235b5c93926bd", // FootstepFloor3
            "adedb6266ddd466f9b456ed9002ff8e6", // FootstepFloor4
            "20802b6ab7584665836ceddcc49de44b", // FootstepFloor5
        };

        /// <summary>Shod on bare plating or the plenum (/tg/ <c>plating1-5</c>).</summary>
        public static readonly string[] Plating =
        {
            "3f0988d7c2404b81bf59aacf888d8fa9", // FootstepPlating1
            "23f36d84962c44b0bd8016a11d3486ce", // FootstepPlating2
            "3c87a4e61abe40feb9bc2ff712f42588", // FootstepPlating3
            "7b010872376b4bd585a97c8adcf45ada", // FootstepPlating4
            "5f4ea82687314991ba0a68d18b1632c1", // FootstepPlating5
        };

        /// <summary>Shod on wood (/tg/ <c>wood1-5</c>).</summary>
        public static readonly string[] Wood =
        {
            "0702e6490a794ddda8ae5c6c5897fd8c", // FootstepWood1
            "e6cffe9191e5446c9fd5ec28ec58ac02", // FootstepWood2
            "7e9aecbdf7aa4d3c9820a020ecdba92d", // FootstepWood3
            "6ec1ce0401fd4a60b99df6d5e84d3be4", // FootstepWood4
            "8726ad0df5784cb390fd310b73546e27", // FootstepWood5
        };

        /// <summary>Shod on carpet (/tg/ <c>carpet1-5</c>).</summary>
        public static readonly string[] Carpet =
        {
            "40e9a3aeede64c998e31d1834d8cf3d7", // FootstepCarpet1
            "61f20f2df1ed40f69c38499591122e0e", // FootstepCarpet2
            "1b07a46cac7b43e4a7f564615918abd7", // FootstepCarpet3
            "80949491490a41689ede28c4b665d95f", // FootstepCarpet4
            "2cf172343fdc43e6b155067a33da4992", // FootstepCarpet5
        };

        /// <summary>Shod on a catwalk or lattice (/tg/ <c>catwalk1-5</c>).</summary>
        public static readonly string[] Catwalk =
        {
            "72db844b14544e8cba6152a139dab0ce", // FootstepCatwalk1
            "f20f9b3773774ee1b29a59fb791e0580", // FootstepCatwalk2
            "181e790bcb17466f8d2f552d36834144", // FootstepCatwalk3
            "87976276ad9d40d8a211929157359e11", // FootstepCatwalk4
            "73aa17f9a2c947b786a4d553d5ef7ce8", // FootstepCatwalk5
        };

        /// <summary>Grass, shod or bare (/tg/ <c>grass1-4</c>).</summary>
        public static readonly string[] Grass =
        {
            "0408b455421f4086b5fb72841edc3767", // FootstepGrass1
            "2b42c96505db4ce9aca30db8eb9c05d0", // FootstepGrass2
            "4e5d2f796073421e9afde147ebe63268", // FootstepGrass3
            "d33116bd70f64ce48618ea34421d37ef", // FootstepGrass4
        };

        /// <summary>Dirt and sand, shod or bare (/tg/ <c>asteroid1-5</c>).</summary>
        public static readonly string[] Asteroid =
        {
            "04fec9698146478cacc61f44d81669f2", // FootstepAsteroid1
            "0636967a832145798efeec901f04ccae", // FootstepAsteroid2
            "1e61693b03894454a6acea0fe0cbe289", // FootstepAsteroid3
            "25fdf8aac0b3481a9870abda9b728b20", // FootstepAsteroid4
            "de8448d486884493af79cf2fdddfbeff", // FootstepAsteroid5
        };

        /// <summary>Bare feet on a hard floor: tile, plating, catwalk (/tg/ <c>hardbarefoot1-5</c>).</summary>
        public static readonly string[] HardBarefoot =
        {
            "62c553d19d774207bfaccd70adc5ff2b", // FootstepHardBarefoot1
            "fed19a541e274e3a98cabe25e0894f97", // FootstepHardBarefoot2
            "c9f3e332217448e499643a282d22563f", // FootstepHardBarefoot3
            "a4419d0d4fad45fcaf0b6d153380cdab", // FootstepHardBarefoot4
            "c8678b54006c4d5785459d1db6f5b1ca", // FootstepHardBarefoot5
        };

        /// <summary>Bare feet on wood (/tg/ <c>woodbarefoot1-5</c>).</summary>
        public static readonly string[] WoodBarefoot =
        {
            "e8824f8b66d84eb3b0bc9f80e333203b", // FootstepWoodBarefoot1
            "32238aa5df8c4f3b91abd97f3926549d", // FootstepWoodBarefoot2
            "be19bfd51e6d4c268a01205839206b58", // FootstepWoodBarefoot3
            "00f48a67ad864deea7680ee1be4f4382", // FootstepWoodBarefoot4
            "d777d59ecc3a4dc2a7a4369643033bdb", // FootstepWoodBarefoot5
        };

        /// <summary>Bare feet on carpet (/tg/ <c>carpetbarefoot1-5</c>).</summary>
        public static readonly string[] CarpetBarefoot =
        {
            "c21b2de4a5874c4d99439ffa32ac224d", // FootstepCarpetBarefoot1
            "43b51a81ffbd41a7b8deec849312fba6", // FootstepCarpetBarefoot2
            "b0fc40abcf2844399d8890a299d501bd", // FootstepCarpetBarefoot3
            "f44e4865b10e49b3bcf7a96674abb6d0", // FootstepCarpetBarefoot4
            "fec3f8ed5d3e4b1e88c5c6a821eef6d6", // FootstepCarpetBarefoot5
        };

        /// <summary>Magboots holding to the deck, on any floor (/tg/ <c>heavy1-2</c>, its heavy step).</summary>
        public static readonly string[] Heavy =
        {
            "ce082926e70d4168b14661a558634bb1", // FootstepHeavy1
            "507329d1ff02488e96d230a7d9c308af", // FootstepHeavy2
        };
    }
}
