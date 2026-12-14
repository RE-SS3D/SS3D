using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// How much deep liquid slows a body wading through it: a film not at all, belly deep (the catalog's
    /// <see cref="FloorLiquidCatalog.DeepestWadeLevel"/>) and deeper down to <see cref="FloorLiquidCatalog.DeepestWadeSpeed"/>
    /// (owner, 2026-12-11). The server reads the liquid it holds (<see cref="FloorLiquidHazards.LevelAt"/>), and a client the
    /// liquid it draws, which eases to the same: the owner's predicted walk and the server's agree once it has, and every
    /// client drawing the same pool slows its feet alike. Read off the drawn liquid alone, a dedicated server, which draws
    /// none, never slowed a wading body, so the owner was snapped forward and other clients' feet slid (review, 2026-12-14).
    /// </summary>
    public static class FloorLiquidWading
    {
        // Metres from the body's middle to the four points read, so it slows smoothly across a tile's edge.
        private const float Spread = 0.25f;

        /// <summary>
        /// Share of its speed a body at <paramref name="position"/> keeps, 1 on a dry or filmed floor: from the server's
        /// liquid when <paramref name="onServer"/>, else from the liquid this client draws.
        /// </summary>
        public static float SpeedFactor(Vector3 position, bool onServer)
        {
            FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
            FloorLiquidHazards server = onServer ? FloorLiquidHazards.Server : null;
            if (catalog == null || catalog.DeepestWadeLevel <= 0f || (server == null && !FloorLiquidView.HasAny))
            {
                return 1f;
            }

            float level = 0f;
            for (int corner = 0; corner < 4; corner++)
            {
                Vector3 point = position + new Vector3((corner & 1) == 0 ? Spread : -Spread, 0f, (corner & 2) == 0 ? Spread : -Spread);
                level += server != null ? server.LevelAt(point, catalog) : FloorLiquidView.LevelAt(point, catalog);
            }

            return SpeedFactorAt(catalog, level * 0.25f);
        }

        /// <summary>Share of its speed a body keeps in liquid standing <paramref name="level"/> metres over its film.</summary>
        public static float SpeedFactorAt(FloorLiquidCatalog catalog, float level)
        {
            return 1f - (1f - catalog.DeepestWadeSpeed) * Mathf.Clamp01(level / catalog.DeepestWadeLevel);
        }
    }
}
