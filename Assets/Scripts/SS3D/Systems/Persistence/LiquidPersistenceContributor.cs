using SS3D.Core;
using SS3D.Data.Persistence;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor.Liquids;
using System;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Persistence
{
    /// <summary>The balls of liquid placed in the map editor: where a round on this map starts with a spill.</summary>
    public sealed class LiquidPersistenceContributor : IPersistenceContributor
    {
        public const string ContributorIdValue = "liquids";

        public string ContributorId => ContributorIdValue;

        public PersistenceLayer Layer => PersistenceLayer.StationTemplate;

        public int LoadOrder => 116;

        public object DeserializePayload(string payloadJson) => JsonUtility.FromJson<SavedLiquidChunkPayload>(payloadJson);

        public object Capture() => new SavedLiquidChunkPayload
        {
            balls = MapEditorLiquids.Current?.ServerBalls().ToArray() ?? Array.Empty<MapEditorLiquidBall>(),
        };

        public void Restore(object data, PersistenceContext context)
        {
            if (data is not SavedLiquidChunkPayload { balls: not null } payload || MapEditorLiquids.Current == null)
                return;

            TileMap map = SubSystems.TryGet(out TileSubSystem tiles) ? tiles.CurrentMap : null;
            foreach (string unknown in MapEditorLiquids.Current.ServerLoadBalls(payload.balls))
                map?.CountSkipped(unknown);
        }
    }
}
