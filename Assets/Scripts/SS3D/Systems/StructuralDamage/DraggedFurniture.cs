using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Tile;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// Where dragged furniture really stands. A tile object keeps its tile registration while it is dragged
    /// (Documents/architecture/systems/dragging.md), so a lookup by tile still finds it where it was placed; a blast must
    /// hit it where it is.
    /// </summary>
    public static class DraggedFurniture
    {
        /// <summary>The tile <paramref name="placed"/> is registered on, which is where the map clears it from.</summary>
        public static TileCoord HomeTile(PlacedTileObject placed) => new(placed.MapId, placed.WorldOrigin);

        /// <summary>Whether <paramref name="placed"/> has been dragged off the tile it is registered on.</summary>
        public static bool IsAway(ITileQueryService query, PlacedTileObject placed) =>
            placed.TryGetComponent(out Draggable _) && StandingTile(query, placed) != HomeTile(placed);

        /// <summary>Adds the furniture dragged onto <paramref name="coord"/> from another tile.</summary>
        public static void CollectVisitors(ITileQueryService query, TileCoord coord, List<PlacedTileObject> into)
        {
            IReadOnlyList<Draggable> all = SceneRegistry<Draggable>.All;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].TryGetComponent(out PlacedTileObject placed) && StandingTile(query, placed) == coord
                    && HomeTile(placed) != coord)
                {
                    into.Add(placed);
                }
            }
        }

        /// <summary>
        /// Every piece of furniture dragged off its home tile, by the tile it stands on: <see cref="CollectVisitors"/>
        /// for a whole blast at once, which otherwise walks every draggable for each tile it reaches.
        /// </summary>
        public static void IndexVisitors(ITileQueryService query, Dictionary<TileCoord, List<PlacedTileObject>> into)
        {
            IReadOnlyList<Draggable> all = SceneRegistry<Draggable>.All;
            for (int i = 0; i < all.Count; i++)
            {
                if (!all[i].TryGetComponent(out PlacedTileObject placed))
                    continue;

                TileCoord standing = StandingTile(query, placed);
                if (standing == HomeTile(placed))
                    continue;

                if (!into.TryGetValue(standing, out List<PlacedTileObject> visitors))
                {
                    visitors = new List<PlacedTileObject>(1);
                    into[standing] = visitors;
                }

                visitors.Add(placed);
            }
        }

        private static TileCoord StandingTile(ITileQueryService query, PlacedTileObject placed) =>
            query.WorldToTile(placed.transform.position, placed.MapId);
    }
}
