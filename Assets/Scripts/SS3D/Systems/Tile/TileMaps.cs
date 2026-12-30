using SS3D.Core;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>Which map a thing is on, the station's or a shuttle's, and its tile there.</summary>
    public static class TileMaps
    {
        /// <summary>
        /// The tile under a world position on the grid it stands over (<see cref="ITileQueryService.WorldToTile(Vector3)"/>),
        /// for code that holds no query service. With no tile system, the station's.
        /// </summary>
        public static TileCoord TileUnder(Vector3 world) =>
            SubSystems.TryGet(out TileSubSystem tiles) && tiles.QueryService != null
                ? tiles.QueryService.WorldToTile(world)
                : TileCoord.At(world, TileMapRegistry.StationId);

        /// <summary>The tile a built part stands on, on the grid it hangs under; loose things ask <see cref="TileUnder"/>.</summary>
        public static TileCoord TileOf(Transform part) =>
            SubSystems.TryGet(out TileSubSystem tiles) && tiles.Maps.TryGetHolding(part, out TileMap map)
                ? TileCoord.At(map.Frame.ToMap(part.position), map.MapId)
                : TileCoord.At(part.position, TileMapRegistry.StationId);

        /// <summary>The frame of the grid <paramref name="part"/> hangs under; the world's for anything else.</summary>
        public static MapFrame FrameHolding(Transform part) =>
            SubSystems.TryGet(out TileSubSystem tiles) && tiles.Maps.TryGetHolding(part, out TileMap map) ? map.Frame : default;

        /// <summary>Where the middle of <paramref name="tile"/> is in the world now; a shuttle's moves with it.</summary>
        public static Vector3 CentreOf(TileCoord tile)
        {
            return FrameOf(tile.MapId).ToWorld(tile.Centre);
        }

        /// <summary><see cref="CentreOf(TileCoord)"/> at the world height <paramref name="height"/>; decks are level.</summary>
        public static Vector3 CentreOf(TileCoord tile, float height)
        {
            Vector3 centre = CentreOf(tile);
            return new Vector3(centre.x, height, centre.z);
        }

        /// <summary>Where the middle of <paramref name="placed"/>'s own tile is in the world now.</summary>
        public static Vector3 CentreOf(PlacedTileObject placed) => CentreOf(new TileCoord(placed.MapId, placed.WorldOrigin));

        /// <summary>The map <paramref name="placed"/> is registered on; the station for null or a ghost. Null when it isn't there.</summary>
        public static TileMap MapOf(PlacedTileObject placed) => MapWithId(placed != null ? placed.MapId : TileMapRegistry.StationId);

        /// <summary>
        /// The map <paramref name="loose"/>, which was dragged or carried since it was placed, stands on now: the one with floor
        /// under it, else (over space) the one it is registered on still. What is bolted down stays on its own.
        /// </summary>
        public static TileMap MapUnder(PlacedTileObject loose)
        {
            TileMap own = MapOf(loose);
            if (loose == null || (loose.TryGetComponent(out IFloorAnchor anchor) && anchor.Anchored) || !SubSystems.TryGet(out TileSubSystem tiles))
                return own;

            Vector3 at = loose.transform.position;
            if (tiles.Maps.TryGetUnder(at, out TileMap deck))
                return deck;

            TileMap station = MapWithId(TileMapRegistry.StationId);
            return station != null && TileMapRegistry.HasFloor(station, at) ? station : own;
        }

        /// <summary>The map with <paramref name="mapId"/>, or null when there is none.</summary>
        public static TileMap MapWithId(int mapId) =>
            SubSystems.TryGet(out TileSubSystem tiles) && tiles.Maps.TryGet(mapId, out TileMap map) ? map : null;

        /// <summary>Where the map with <paramref name="mapId"/> lies in the world; the world itself for one that isn't there.</summary>
        public static MapFrame FrameOf(int mapId)
        {
            TileMap map = MapWithId(mapId);
            return map != null ? map.Frame : default;
        }

        /// <summary>
        /// Where a position in a map's own coordinates is on this peer's <see cref="TileChart"/>. It moves when the chart is laid
        /// out again (<see cref="TileChart.Version"/>).
        /// </summary>
        public static Vector3 OnChart(int mapId, Vector3 position) =>
            SubSystems.TryGet(out TileSubSystem tiles) ? tiles.Maps.Chart.Place(mapId, position) : position;

        /// <summary>Tells a tile's own map that its runtime state changed (a door opened or closed).</summary>
        public static void NotifyTileStateChanged(TileCoord tile)
        {
            TileMap map = MapWithId(tile.MapId);
            if (map != null)
                map.NotifyTileStateChanged(tile.Centre);
        }
    }
}
