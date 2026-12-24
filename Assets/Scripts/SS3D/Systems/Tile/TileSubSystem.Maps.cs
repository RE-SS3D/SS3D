using Coimbra;
using SS3D.Core;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>The maps beside the station (<see cref="CurrentMap"/>), one per shuttle.</summary>
    public partial class TileSubSystem
    {
        private readonly TileMapRegistry _maps = new();

        /// <summary>Every map in play, the station's too. To find a thing's map, ask <see cref="TileMaps"/>.</summary>
        internal TileMapRegistry Maps => _maps;

        public bool TryGetMap(int mapId, out TileMap map) => _maps.TryGet(mapId, out map);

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
            {
                map.Clear();
                RemoveWreckageOf(mapId);
            }

            TileRelocation.LetGo(map);
            _maps.Remove(mapId);
            map.gameObject.Dispose(true);
        }

        protected override void OnDestroyed()
        {
            base.OnDestroyed();
            _maps.Chart.Unpublish();
        }
    }
}
