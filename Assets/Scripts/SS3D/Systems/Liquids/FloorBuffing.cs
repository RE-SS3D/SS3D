using SS3D.Systems.Cleaning;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// A floor buffer's dry wipe (cleaning.md §4a, /tg/ <c>tile.wash(CLEAN_SCRUB)</c>): as a mop with nothing on it, but a floor
    /// that is wet with water or lube stays wet, for that is no mess.
    /// </summary>
    public static class FloorBuffing
    {
        /// <summary>
        /// Server: cleans the floor tile under <paramref name="point"/> and leaves it dry, but for a pool or a film that is mainly
        /// water or lube: only the stains go from that. False where there is no floor.
        /// </summary>
        public static bool ServerBuff(FloorLiquidSubSystem liquids, Vector3 point)
        {
            FloorLiquidTiles tiles = liquids.ServerTiles;
            FloorLiquidKinds kinds = FloorLiquidKinds.Current;
            if (tiles == null || kinds == null)
            {
                return false;
            }

            TileCoord tile = FloorLiquidView.TileUnder(point);
            FloorLiquidMix wet = tiles.LitresAt(tile) > 0f || !liquids.ServerTryFilm(point, out FloorLiquidMix film) ? tiles.MixAt(tile) : film;
            if (!WetFloor.IsOnlyWet(kinds.Traits, wet))
            {
                return liquids.ServerMop(point, 0f, null, 0f);
            }

            if (!tiles.HasFloor(tile) || !FloorLiquidGround.TryFloorUnder(point, out float floorY))
            {
                return false;
            }

            liquids.ServerWipeMarks(tile, floorY, wet.Main);
            return true;
        }
    }
}
