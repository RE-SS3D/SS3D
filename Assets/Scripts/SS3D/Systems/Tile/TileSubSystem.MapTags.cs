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
        [SyncVar(OnChange = nameof(SyncMapTags))]
        private string _syncedMapTags = string.Empty;

        /// <summary>Raised on the server and on clients when the loaded map's tags change.</summary>
        public event Action MapTagsChanged;

        /// <summary>Whether the loaded map carries <paramref name="tag"/> (server, or a client's synced copy).</summary>
        public bool HasMapTag(string tag) => _currentMap != null && _currentMap.Tags.Has(tag);

        // NetworkObject first: IsServer reads an unchecked cache.
        private bool IsSpawnedServer => NetworkObject != null && NetworkObject.IsSpawned && IsServer;

        /// <summary>From <see cref="CreateMap"/>: publish the server map's tags, and give a client's map the synced ones.</summary>
        private void WatchMapTags(TileMap map)
        {
            map.Tags.Changed += () => HandleMapTagsChanged(map);
            if (!IsSpawnedServer && !string.IsNullOrEmpty(_syncedMapTags))
                map.Tags.SetJoined(_syncedMapTags);
        }

        private void HandleMapTagsChanged(TileMap map)
        {
            if (map != _currentMap)
                return;

            if (IsSpawnedServer)
                _syncedMapTags = map.Tags.Joined;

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
