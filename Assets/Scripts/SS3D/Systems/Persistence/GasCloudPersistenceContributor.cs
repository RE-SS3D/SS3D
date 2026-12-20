using SS3D.Core;
using SS3D.Data.Persistence;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor.Gases;
using System;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Persistence
{
    /// <summary>The clouds of gas placed in the map editor: where a round on this map starts with extra gas in the air.</summary>
    public sealed class GasCloudPersistenceContributor : IPersistenceContributor
    {
        public const string ContributorIdValue = "gas-clouds";

        public string ContributorId => ContributorIdValue;

        public PersistenceLayer Layer => PersistenceLayer.StationTemplate;

        public int LoadOrder => 117;

        public object DeserializePayload(string payloadJson) => JsonUtility.FromJson<SavedGasCloudChunkPayload>(payloadJson);

        public object Capture() => new SavedGasCloudChunkPayload
        {
            clouds = MapEditorGases.Current?.ServerClouds().ToArray() ?? Array.Empty<MapEditorGasCloud>(),
        };

        public void Restore(object data, PersistenceContext context)
        {
            if (data is not SavedGasCloudChunkPayload { clouds: not null } payload || MapEditorGases.Current == null)
                return;

            TileMap map = SubSystems.TryGet(out TileSubSystem tiles) ? tiles.CurrentMap : null;
            foreach (string unknown in MapEditorGases.Current.ServerLoadClouds(payload.clouds))
                map?.CountSkipped(unknown);
        }
    }
}
