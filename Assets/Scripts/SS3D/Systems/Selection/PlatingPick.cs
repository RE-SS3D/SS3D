using SS3D.Core;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Selection
{
    /// <summary>
    /// Plating is a grate over a metre of pit: through its holes the pick reaches the plating of a tile further from the
    /// camera. The cursor means the grate it is on, so a plating pick goes to the tile where the cursor crosses floor
    /// height. Only plating is swapped for plating: an item or a pipe seen down a hole stays the pick.
    /// </summary>
    internal static class PlatingPick
    {
        public static Selectable Resolve(Selectable picked, Camera camera)
        {
            if (camera == null || picked == null)
            {
                return picked;
            }

            PlacedTileObject seen = picked.GetComponentInParent<PlacedTileObject>();
            if (seen == null || seen.Layer != TileLayer.Plenum)
            {
                return picked;
            }

            Vector3 pointed = TileHelper.GetPointedPosition(true, camera);
            TileCoord tile = TileSubSystem.TileUnder(pointed);
            if (tile == new TileCoord(seen.MapId, seen.WorldOrigin)
                || !SubSystems.TryGet(out TileSubSystem tiles) || tiles.CurrentMap == null
                || !tiles.QueryService.TryGetOccupant(tile, TileLayer.Plenum, Direction.North, out ITileOccupant occupant)
                || occupant is not PlacedTileObject under)
            {
                return picked;
            }

            Selectable pointedAt = under.GetComponentInChildren<Selectable>();
            return pointedAt != null ? pointedAt : picked;
        }
    }
}
