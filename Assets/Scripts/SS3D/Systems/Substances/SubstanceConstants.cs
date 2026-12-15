namespace SS3D.Systems.Substances
{
    public static class SubstanceConstants
    {
        /// <summary>Default pour / transfer chunk in milliliters.</summary>
        public const float DefaultTransferVolumeMl = 25f;

        /// <summary>~20 °C room temperature when atmos is unavailable.</summary>
        public const float DefaultAmbientKelvin = 293.15f;

        /// <summary>
        /// Heat a flash-freeze takes per mL in the container, from the contents and as much again from the cell's air: 100 mL
        /// chills a standard room cell by about 9 K and its own water by about 45 K.
        /// </summary>
        public const float FlashFreezeJoulesPerMl = 200f;

        /// <summary>Kelvin of the flame a container's contents catch at: as hot as a spark (/tg/'s <c>hotspot_expose(1000)</c>).</summary>
        public const float FlameKelvin = 1000f;

        /// <summary>Volumes below this are treated as empty for a reagent entry.</summary>
        public const float VolumeEpsilonMl = 0.001f;

        /// <summary>Relative ratio tolerance for exact recipe match.</summary>
        public const float RecipeRatioEpsilon = 0.05f;

        /// <summary>Near-miss: same reagents present, ratio within this relative error of recipe.</summary>
        public const float NearMissRatioEpsilon = 0.35f;
    }
}
