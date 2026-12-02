using SS3D.Data.Persistence;
using SS3D.Systems.Tile;
using System;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Persistence
{
    /// <summary>
    /// The station template's <c>map-info</c> chunk: the map's tags (<see cref="TileMap.Tags"/>, e.g.
    /// <see cref="ExperimentalWallRules.MapTag"/>). Restored after the tile map (whose load clears the tags), so a
    /// template without the chunk loads untagged. Older builds skip the chunk and drop it if they save over the map.
    /// </summary>
    public sealed class MapInfoPersistenceContributor : IPersistenceContributor
    {
        public const string ContributorIdValue = "map-info";

        private readonly Func<TileSubSystem> _tileSubSystemProvider;

        public MapInfoPersistenceContributor(Func<TileSubSystem> tileSubSystemProvider)
        {
            _tileSubSystemProvider = tileSubSystemProvider;
        }

        public string ContributorId => ContributorIdValue;

        public PersistenceLayer Layer => PersistenceLayer.StationTemplate;

        // After the tile map (0), whose load clears the tags.
        public int LoadOrder => 5;

        public object DeserializePayload(string payloadJson) => JsonUtility.FromJson<SavedMapInfoPayload>(payloadJson);

        public object Capture()
        {
            TileMap map = _tileSubSystemProvider()?.CurrentMap;
            return new SavedMapInfoPayload
            {
                tags = map != null ? map.Tags.All.ToArray() : Array.Empty<string>(),
            };
        }

        public void Restore(object data, PersistenceContext context)
        {
            TileMap map = _tileSubSystemProvider()?.CurrentMap;
            if (map != null && data is SavedMapInfoPayload payload)
                map.Tags.Set(payload.tags);
        }
    }

    [Serializable]
    public sealed class SavedMapInfoPayload
    {
        public string[] tags = Array.Empty<string>();
    }
}
