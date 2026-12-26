using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Canisters
{
    /// <summary>Which tile's air a gas vessel gives to.</summary>
    public static class VesselAir
    {
        /// <summary>
        /// The tile <paramref name="position"/> is on, or the nearest open one beside it when that is a wall's: a vessel pressed
        /// against a wall can be over the wall's tile, and gas let into a wall stays trapped there.
        /// </summary>
        public static TileCoord TileFor(AtmosSimulation air, TileCoord on, Vector3 position)
        {
            if (!IsBlocked(air, on))
                return on;

            // A shuttle's tiles are counted in its own coordinates.
            position = TileMaps.FrameOf(on.MapId).ToMap(position);
            TileCoord best = on;
            float nearest = float.PositiveInfinity;
            for (int x = -1; x <= 1; x++)
            {
                for (int z = -1; z <= 1; z++)
                {
                    TileCoord beside = new(on.MapId, on.Grid.x + x, on.Grid.y + z);
                    float distance = (new Vector2(position.x, position.z) - beside.Grid).sqrMagnitude;
                    if (distance < nearest && air.TryGetCellIndex(beside, out _) && !IsBlocked(air, beside))
                    {
                        nearest = distance;
                        best = beside;
                    }
                }
            }

            return best;
        }

        private static bool IsBlocked(AtmosSimulation air, TileCoord tile) =>
            air.TryGetCellIndex(tile, out int index) && air.CellMeta[index].State == AtmosCellState.Blocked;
    }
}
