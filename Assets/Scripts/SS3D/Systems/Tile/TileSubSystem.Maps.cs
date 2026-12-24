using Coimbra;
using SS3D.Core;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>The maps beside the station (<see cref="CurrentMap"/>), one per shuttle.</summary>
    public partial class TileSubSystem
    {
        private readonly TileMapRegistry _maps = new();

        public bool TryGetMap(int mapId, out TileMap map) => _maps.TryGet(mapId, out map);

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
            SubSystems.TryGet(out TileSubSystem tiles) && tiles._maps.TryGetHolding(part, out TileMap map)
                ? TileCoord.At(map.Frame.ToMap(part.position), map.MapId)
                : TileCoord.At(part.position, TileMapRegistry.StationId);

        /// <summary>The map <paramref name="placed"/> is registered on; the station for null or a ghost. Null when it isn't there.</summary>
        public static TileMap MapOf(PlacedTileObject placed) => MapWithId(placed != null ? placed.MapId : TileMapRegistry.StationId);

        /// <summary>The map with <paramref name="mapId"/>, or null when there is none.</summary>
        public static TileMap MapWithId(int mapId)
        {
            if (!SubSystems.TryGet(out TileSubSystem tiles))
                return null;

            if (mapId == TileMapRegistry.StationId)
                return tiles.CurrentMap;

            return tiles.TryGetMap(mapId, out TileMap map) ? map : null;
        }

        /// <summary>Tells a tile's own map that its runtime state changed (a door opened or closed).</summary>
        public static void NotifyTileStateChanged(TileCoord tile)
        {
            TileMap map = MapWithId(tile.MapId);
            if (map != null)
                map.NotifyTileStateChanged(new Vector3(tile.Grid.x, 0f, tile.Grid.y));
        }

        /// <summary>On the server and each client: an empty map in <paramref name="root"/>'s frame. The server chooses the id.</summary>
        public TileMap AddMap(int mapId, string mapName, Transform root)
        {
            TileMap map = TileMap.Create(mapName, mapId, new MapFrame(root));
            map.transform.SetParent(root, false);
            _maps.Add(map);
            _maps.FlushClientPlaced(map);
            return map;
        }

        /// <summary>Takes a map out of play. On the server its tiles and items go with it; on a client they despawn by themselves.</summary>
        public void RemoveMap(int mapId)
        {
            if (mapId == TileMapRegistry.StationId || !_maps.TryGet(mapId, out TileMap map))
                return;

            if (IsSpawnedServer)
                map.Clear();

            _maps.Remove(mapId);
            map.gameObject.Dispose(true);
        }
    }
}
