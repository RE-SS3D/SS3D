using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// How much deep liquid slows a body wading through it: a film not at all, belly deep (the catalog's
    /// <see cref="FloorLiquidCatalog.DeepestWadeLevel"/>) and deeper down to <see cref="FloorLiquidCatalog.DeepestWadeSpeed"/>
    /// (owner, 2026-12-11). Read from the liquid this client draws, where the body moves: its owner slows it, and every client
    /// drawing the same pool slows its feet alike.
    /// </summary>
    public static class FloorLiquidWading
    {
        // Metres from the body's middle to the four points read, so it slows smoothly across a tile's edge.
        private const float Spread = 0.25f;

        /// <summary>Share of its speed a body at <paramref name="position"/> keeps, 1 on a dry or filmed floor.</summary>
        public static float SpeedFactor(Vector3 position)
        {
            FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
            if (catalog == null || catalog.DeepestWadeLevel <= 0f || !FloorLiquidView.HasAny)
            {
                return 1f;
            }

            float level = FloorLiquidView.LevelAt(position + new Vector3(Spread, 0f, Spread), catalog)
                          + FloorLiquidView.LevelAt(position + new Vector3(-Spread, 0f, Spread), catalog)
                          + FloorLiquidView.LevelAt(position + new Vector3(Spread, 0f, -Spread), catalog)
                          + FloorLiquidView.LevelAt(position + new Vector3(-Spread, 0f, -Spread), catalog);
            return SpeedFactorAt(catalog, level * 0.25f);
        }

        /// <summary>Share of its speed a body keeps in liquid standing <paramref name="level"/> metres over its film.</summary>
        public static float SpeedFactorAt(FloorLiquidCatalog catalog, float level)
        {
            return 1f - (1f - catalog.DeepestWadeSpeed) * Mathf.Clamp01(level / catalog.DeepestWadeLevel);
        }
    }
}
