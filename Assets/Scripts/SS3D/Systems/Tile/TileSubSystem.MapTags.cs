using System;
using FishNet.Object.Synchronizing;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// The loaded map's tags (<see cref="TileMap.Tags"/>) for clients: the server's map publishes them here, and each
    /// client copies them into its own map, so the build preview and the map editor library follow the map's wall set
    /// (<see cref="ExperimentalWallRules"/>).
    /// </summary>
    public partial class TileSubSystem
    {
        private readonly SyncVar<string> _syncedMapTags = new(string.Empty);

        /// <summary>Raised on the server and on clients when the loaded map's tags change.</summary>
        public event Action MapTagsChanged;

        /// <summary>Whether the loaded map carries <paramref name="tag"/> (server, or a client's synced copy).</summary>
        public bool HasMapTag(string tag) => _currentMap != null && _currentMap.Tags.Has(tag);

        /// <summary>Server, the map editor's New Map: empties the loaded map and puts it on the dual-grid walls.</summary>
        public void StartNewMap()
        {
            _currentMap.Clear();
            ClearMarkers();
            ExperimentalWallRules.UseDualGrid(_currentMap);
        }

        // NetworkObject first: IsServerInitialized reads an unchecked cache.
        internal bool IsSpawnedServer => NetworkObject != null && NetworkObject.IsSpawned && IsServerInitialized;

        protected override void OnAwake()
        {
            base.OnAwake();
            _syncedMapTags.OnChange += SyncMapTags;
        }

        /// <summary>From <see cref="CreateMap"/>: publish the server map's tags, and give a client's map the synced ones.</summary>
        private void WatchMapTags(TileMap map)
        {
            map.Tags.Changed += () => HandleMapTagsChanged(map);
            if (!IsSpawnedServer && !string.IsNullOrEmpty(_syncedMapTags.Value))
                map.Tags.SetJoined(_syncedMapTags.Value);
        }

        private void HandleMapTagsChanged(TileMap map)
        {
            if (map != _currentMap)
                return;

            if (IsSpawnedServer)
                _syncedMapTags.Value = map.Tags.Joined;

            MapTagsChanged?.Invoke();
        }

        private void SyncMapTags(string _, string joined, bool asServer)
        {
            // A host's map already holds the server's tags.
            if (asServer || IsSpawnedServer || _currentMap == null)
                return;

            _currentMap.Tags.SetJoined(joined);
        }
    }
}
