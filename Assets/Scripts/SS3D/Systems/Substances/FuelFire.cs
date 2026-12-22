namespace SS3D.Systems.Substances
{
    /// <summary>
    /// The floor's fuel fire as it is tuned (2026-12_matter-model.md Decisions 95, 97), in batches of a litre:
    /// <c>ReagentRegistryGenerator</c> writes <c>Recipe_FuelFire</c> with these, and a floor with no ledger burns by them. A
    /// running server reads the recipe.
    /// </summary>
    public static class FuelFire
    {
        public const float OxygenPerLitre = 8f;

        /// <summary>What a litre's carbon dioxide brought at a flame's 1,000 K, before the fire had an energy of its own.</summary>
        public const float JoulesPerLitre = 21500f;

        /// <summary>A pool burns at its surface: litres past these on a tile make its fire last longer, not burn faster.</summary>
        public const float SurfaceLitres = 1f;

        // A film burns for some seconds, a deep pool for minutes.
        public const float LitresPerSecond = 0.04f;
        public const float SharePerSecond = 0.06f;

        public static readonly ReactionRate Rate = new(float.NegativeInfinity, float.PositiveInfinity, SharePerSecond, LitresPerSecond, 1f, 0f);
    }
}
