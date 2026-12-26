using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Health;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Smoking
{
    /// <summary>Server: whether a small flame burns in the air somewhere (/tg/ <c>check_oxygen</c>).</summary>
    internal static class SmokeAirCheck
    {
        /// <summary>True with enough oxygen, and where the station has no air simulated.</summary>
        public static bool CanBurnAt(Vector3 position)
        {
            if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.CurrentMap == null
                || !SubSystems.TryGet(out AtmosSubSystem atmos) || atmos.Simulation == null)
            {
                return true;
            }

            TileCoord coord = tiles.QueryService.WorldToTile(position, tiles.CurrentMap.MapId);
            if (!atmos.Simulation.TryGetCellDebugInfo(coord, out AtmosCellDebugInfo cell))
            {
                return true;
            }

            return cell.State != AtmosCellState.Vacuum && AtmosAreaSampler.TrySampleTile(coord, atmos.Simulation, out AtmosAreaSample air)
                && HealthEnvironmentExposure.OxygenPartialPressureKpa(air.OxygenMoleFraction, air.AveragePressureKpa)
                    > HealthConstants.OxygenPartialPressureUnbreathableKpa;
        }
    }
}
