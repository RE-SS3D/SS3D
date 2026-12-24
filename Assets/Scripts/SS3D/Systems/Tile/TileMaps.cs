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

        /// <summary>Where the middle of <paramref name="tile"/> is in the world now; a shuttle's moves with it.</summary>
        public static Vector3 CentreOf(TileCoord tile)
        {
            Vector3 position = new(tile.Grid.x, 0f, tile.Grid.y);
            TileMap map = MapWithId(tile.MapId);
            return map != null ? map.Frame.ToWorld(position) : position;
        }

        /// <summary>The map <paramref name="placed"/> is registered on; the station for null or a ghost. Null when it isn't there.</summary>
        public static TileMap MapOf(PlacedTileObject placed) => MapWithId(placed != null ? placed.MapId : TileMapRegistry.StationId);

        /// <summary>The map with <paramref name="mapId"/>, or null when there is none.</summary>
        public static TileMap MapWithId(int mapId) =>
            SubSystems.TryGet(out TileSubSystem tiles) && tiles.Maps.TryGet(mapId, out TileMap map) ? map : null;

        /// <summary>Tells a tile's own map that its runtime state changed (a door opened or closed).</summary>
        public static void NotifyTileStateChanged(TileCoord tile)
        {
            TileMap map = MapWithId(tile.MapId);
            if (map != null)
                map.NotifyTileStateChanged(new Vector3(tile.Grid.x, 0f, tile.Grid.y));
        }
    }
}
