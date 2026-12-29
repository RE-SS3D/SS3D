using SS3D.Core;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The end of a body's movement step, on the owner and the server: no step ends on the far side of a glass pane. A pane is
    /// thinner than a body, so a crate a belt drives into someone against one would press them out through it.
    /// </summary>
    internal static class PaneStep
    {
        /// <summary>How far back into its own tile a body that went through is put, metres.</summary>
        private const float Back = 0.05f;

        /// <summary>Puts <paramref name="root"/> back beside <paramref name="from"/>, where its step began, if a pane stands between.</summary>
        public static void Hold(Transform root, Vector3 from, ref BodyMoveState move)
        {
            Vector3 to = root.position;
            TileCoord here = TileMaps.TileUnder(from);
            TileCoord next = TileMaps.TileUnder(to);
            if (here.MapId != next.MapId || here.Grid == next.Grid || !SubSystems.TryGet(out TileSubSystem tiles)
                || IsOpen(tiles.QueryService, here.MapId, here.Grid, next.Grid))
            {
                return;
            }

            Vector3 centre = TileMaps.CentreOf(here);
            Vector3 back = Vector3.MoveTowards(from, new Vector3(centre.x, from.y, centre.z), Back);
            BodyMover.Place(root, new Vector3(back.x, to.y, back.z), root.rotation);
            move.Position = root.position;
        }

        /// <summary>Straight on through one side, or round either corner to a tile diagonally off, as <see cref="TileCrossing.IsOpen"/>.</summary>
        private static bool IsOpen(ITileQueryService query, int map, Vector2Int from, Vector2Int to)
        {
            if (from.x == to.x || from.y == to.y)
            {
                return !TileCrossing.IsSealed(query, map, from, to);
            }

            Vector2Int across = new(to.x, from.y);
            Vector2Int along = new(from.x, to.y);
            return (!TileCrossing.IsSealed(query, map, from, across) && !TileCrossing.IsSealed(query, map, across, to))
                || (!TileCrossing.IsSealed(query, map, from, along) && !TileCrossing.IsSealed(query, map, along, to));
        }
    }
}
