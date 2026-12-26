using System.Collections.Generic;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor.Liquids;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// A floor buffer's dry wipe (cleaning.md §4a, /tg/ <c>tile.wash(CLEAN_SCRUB)</c>): as a mop with nothing on it, but a floor
    /// that is wet with water or lube stays wet, for that is no mess.
    /// </summary>
    public sealed partial class FloorLiquidSubSystem
    {
        /// <summary>
        /// Server: cleans the floor tile under <paramref name="point"/> and leaves it dry, but for a pool or a film that is mainly
        /// water or lube: only the stains go from that. False where there is no floor.
        /// </summary>
        public bool ServerBuff(Vector3 point)
        {
            if (!IsServerInitialized || FloorLiquidKinds.Current == null || !TryGetTiles(out FloorLiquidTiles tiles, out TileSubSystem tileSystem))
            {
                return false;
            }

            TileCoord tile = tileSystem.QueryService.WorldToTile(point);
            FloorLiquidMix wet = tiles.LitresAt(tile) > 0f || !ServerTryFilm(point, out FloorLiquidMix film) ? tiles.MixAt(tile) : film;
            if (!WetFloor.IsOnlyWet(FloorLiquidKinds.Current.Traits, wet))
            {
                return ServerMop(point, 0f, null, 0f);
            }

            if (!tiles.HasFloor(tile) || !FloorLiquidGround.TryFloorUnder(point, out float floorY))
            {
                return false;
            }

            if (_marks != null)
            {
                _marks.Wipe(tile.Grid, wet.Main);
            }

            List<TileCoord> clean = MopEdges.Around(tile);
            foreach (TileCoord edge in clean)
            {
                TryWipe(new Vector3(edge.Grid.x, floorY, edge.Grid.y), MatterAccount.Structure, out _, out _, out _, out _);
            }

            ObserversMopped(clean.ToArray(), floorY);
            ObserversBuffed(tile, floorY);
            return true;
        }

        /// <summary>The pool stays on screen, what a machine drew on the tile on its own goes.</summary>
        [FishNet.Object.ObserversRpc]
        private void ObserversBuffed(TileCoord tile, float floorY) => Mopped?.Invoke(tile.Grid, floorY);
    }
}
