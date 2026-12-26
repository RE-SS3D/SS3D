using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// How often a room full of tobacco smoke makes a body cough (smoking.md §6a): not at all while the haze is thin, and more
    /// often the thicker it gets. It is only a cough: the smoke in the air doesn't hurt. A tank on internals keeps it out; a mask
    /// alone filters nothing (armor.md §3).
    /// </summary>
    internal static class SmokeCough
    {
        /// <summary>Moles of smoke in a tile from which people cough: several times what shows.</summary>
        public const float FromMoles = 0.3f;

        /// <summary>Moles from which it gets no worse.</summary>
        public const float WorstMoles = 0.8f;

        /// <summary>Seconds between coughs on average, where it starts and at its worst.</summary>
        public const float FirstEverySeconds = 40f;
        public const float WorstEverySeconds = 10f;

        /// <summary>Someone hooked on nicotine is used to it, and coughs this much as often. /tg/ spares its smokers altogether.</summary>
        public const float UsedToIt = 0.5f;

        /// <summary>Coughs a second, on average, in air with this much smoke to a tile.</summary>
        public static float PerSecond(float moles, bool isHooked)
        {
            if (moles < FromMoles)
            {
                return 0f;
            }

            float often = Mathf.Lerp(1f / FirstEverySeconds, 1f / WorstEverySeconds, Mathf.InverseLerp(FromMoles, WorstMoles, moles));
            return isHooked ? often * UsedToIt : often;
        }

        /// <summary>Server: the moles of smoke in the tile a body stands in; none where no air is simulated.</summary>
        public static float MolesAt(Vector3 position)
        {
            if (!SubSystems.TryGet(out AtmosSubSystem atmos) || atmos.Simulation == null
                || !SubSystems.TryGet(out TileSubSystem tiles) || tiles.CurrentMap == null)
            {
                return 0f;
            }

            TileCoord coord = tiles.QueryService.WorldToTile(position, tiles.CurrentMap.MapId);
            return atmos.Simulation.TryGetGasMoles(coord, AtmosConstants.TobaccoSmoke, out float moles) ? moles : 0f;
        }
    }
}
