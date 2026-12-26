using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Health;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Smoking
{
    /// <summary>Server: whether a small flame burns in the air somewhere (/tg/ <c>check_oxygen</c>), and the smoke it leaves there.</summary>
    internal static class SmokeAirCheck
    {
        /// <summary>True with enough oxygen, and where the station has no air simulated.</summary>
        public static bool CanBurnAt(Vector3 position)
        {
            if (!TryGetTile(position, out AtmosSubSystem atmos, out TileCoord coord)
                || !atmos.Simulation.TryGetCellDebugInfo(coord, out AtmosCellDebugInfo cell))
            {
                return true;
            }

            return cell.State != AtmosCellState.Vacuum && AtmosAreaSampler.TrySampleTile(coord, atmos.Simulation, out AtmosAreaSample air)
                && HealthEnvironmentExposure.OxygenPartialPressureKpa(air.OxygenMoleFraction, air.AveragePressureKpa)
                    > HealthConstants.OxygenPartialPressureUnbreathableKpa;
        }

        /// <summary>Puts <paramref name="moles"/> of tobacco smoke in the air there, for the room to fill with (smoking.md §6a).</summary>
        public static void GiveSmoke(Vector3 position, float moles)
        {
            if (moles > 0f && TryGetTile(position, out AtmosSubSystem atmos, out TileCoord coord))
            {
                atmos.LedgerSite.GiveGasNow(coord, AtmosConstants.TobaccoSmoke, moles, 0f, MatterAccount.Fire);
            }
        }

        private static bool TryGetTile(Vector3 position, out AtmosSubSystem atmos, out TileCoord coord)
        {
            coord = default;
            if (!SubSystems.TryGet(out atmos) || atmos.Simulation == null
                || !SubSystems.TryGet(out TileSubSystem tiles) || tiles.CurrentMap == null)
            {
                return false;
            }

            coord = tiles.QueryService.WorldToTile(position, tiles.CurrentMap.MapId);
            return true;
        }
    }
}
