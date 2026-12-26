using System.Linq;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// A floor buffer's dry wipe (cleaning.md §4a, /tg/ <c>tile.wash(CLEAN_SCRUB)</c>): as a mop with nothing on it, but a floor
    /// that is wet with water or lube stays wet, for that is no mess.
    /// </summary>
    public static class FloorBuffing
    {
        /// <summary>
        /// Server: cleans the floor tile under <paramref name="point"/>, and the walls and doorways beside it, and leaves them
        /// dry, but for a pool or a film that is mainly water or lube: only the stains go from that. False where there is no floor.
        /// </summary>
        public static bool ServerBuff(FloorLiquidSubSystem liquids, Vector3 point)
        {
            FloorLiquidTiles tiles = liquids.ServerTiles;
            FloorLiquidKinds kinds = FloorLiquidKinds.Current;
            TileCoord under = FloorLiquidView.TileUnder(point);
            if (tiles == null || kinds == null || !tiles.HasFloor(under) || !FloorLiquidGround.TryFloorUnder(point, out float floorY))
            {
                return false;
            }

            liquids.ServerWipe(MopEdges.Around(under).Append(under).ToLookup(tile => StaysWet(liquids, tiles, kinds, tile, floorY)), floorY);
            return true;
        }

        /// <summary>The water or lube that <paramref name="tile"/> is mainly wet with, or 0.</summary>
        private static int StaysWet(FloorLiquidSubSystem liquids, FloorLiquidTiles tiles, FloorLiquidKinds kinds, TileCoord tile, float height)
        {
            Vector3 middle = new(tile.Grid.x, height, tile.Grid.y);
            FloorLiquidMix wet = tiles.LitresAt(tile) > 0f || !liquids.ServerTryFilm(middle, out FloorLiquidMix film) ? tiles.MixAt(tile) : film;
            return WetFloor.IsOnlyWet(kinds.Traits, wet) ? wet.Main : 0;
        }
    }
}
