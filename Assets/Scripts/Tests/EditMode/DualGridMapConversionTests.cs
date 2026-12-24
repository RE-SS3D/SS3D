using NUnit.Framework;
using SS3D.Data.Persistence;
using SS3D.Systems.Persistence;
using SS3D.Systems.Tile;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    public sealed class DualGridMapConversionTests
    {
        private static readonly Dictionary<string, string> Ids = new()
        {
            { DualGridMapConversion.SteelWall, "steel-id" },
            { DualGridMapConversion.GlassWall, "glass-id" },
            { DualGridMapConversion.ReinforcedSteelWall, "reinforced-steel-id" },
            { DualGridMapConversion.ReinforcedGlassWall, "reinforced-glass-id" },
        };

        [Test]
        public void ClassicWalls_BecomeDualGrid_WindowsGlass_ReinforcedStayReinforced()
        {
            PersistenceEnvelope source = Template(
                Placed("SteelWall", Direction.West, "classic-steel", new SavedSetupEntry("wallPanels", "{\"sides\":256}")),
                Placed("SteelWallReinforced", Direction.South, "classic-reinforced"),
                Placed("SteelWindow", Direction.East, "classic-window"),
                Placed("SteelWindowReinforced", Direction.North, "classic-window-reinforced"),
                Placed("Airlock", Direction.East, "airlock"));

            PersistenceEnvelope copy = DualGridMapConversion.Convert(source, "station-dualgrid", Ids, out Dictionary<string, int> converted);
            SavedPlacedTileObject[] placed = Placed(copy);

            Assert.AreEqual(new[]
                {
                    "DualGridSteelWall", "DualGridSteelWallReinforced", "DualGridSteelWindow", "DualGridSteelWindowReinforced", "Airlock",
                },
                placed.Select(record => record.tileObjectSOName).ToArray());
            Assert.AreEqual(new[] { "steel-id", "reinforced-steel-id", "glass-id", "reinforced-glass-id", "airlock" },
                placed.Select(record => record.id).ToArray());
            Assert.AreEqual(new[] { Direction.East, Direction.North, Direction.East, Direction.North, Direction.East },
                placed.Select(record => record.dir).ToArray(), "Dual-grid walls face North or East; others keep their facing");
            Assert.AreEqual("wallPanels", placed[0].setup.Single().key, "Wall panels carry over");
            Assert.AreEqual(4, converted.Values.Sum());
            Assert.AreEqual("station-dualgrid", JsonUtility.FromJson<SavedTileMap>(Chunk(copy, "tilemap").payloadJson).mapName);
        }

        [Test]
        public void Copy_IsTaggedAfterTheTileMap_AndKeepsOtherTags()
        {
            PersistenceEnvelope untagged = Template(Placed("SteelWall", Direction.North, "classic-steel"));
            PersistenceEnvelope copy = DualGridMapConversion.Convert(untagged, "copy", Ids, out _);

            Assert.AreEqual(MapInfoPersistenceContributor.ContributorIdValue, copy.chunks[1].contributorId);
            CollectionAssert.AreEqual(new[] { ExperimentalWallRules.MapTag }, Tags(copy));

            untagged.chunks.Add(new PersistenceChunk
            {
                contributorId = MapInfoPersistenceContributor.ContributorIdValue,
                payloadJson = JsonUtility.ToJson(new SavedMapInfoPayload { tags = new[] { "other" } }),
            });
            PersistenceEnvelope again = DualGridMapConversion.Convert(untagged, "copy", Ids, out _);
            CollectionAssert.AreEqual(new[] { "other", ExperimentalWallRules.MapTag }, Tags(again));
            Assert.AreEqual(1, again.chunks.Count(chunk => chunk.contributorId == MapInfoPersistenceContributor.ContributorIdValue));
        }

        [Test]
        public void Source_IsLeftAsItWas()
        {
            PersistenceEnvelope source = Template(Placed("SteelWall", Direction.West, "classic-steel"));
            string before = JsonUtility.ToJson(source);

            DualGridMapConversion.Convert(source, "copy", Ids, out _);

            Assert.AreEqual(before, JsonUtility.ToJson(source));
        }

        [Test]
        public void MissingId_SavesByNameAlone()
        {
            PersistenceEnvelope copy = DualGridMapConversion.Convert(Template(Placed("SteelWall", Direction.North, "classic-steel")),
                "copy", new Dictionary<string, string>(), out _);

            Assert.AreEqual(string.Empty, Placed(copy).Single().id, "An empty id loads by name; the classic one would load a classic wall");
        }

        // Guards: a player's old map opens on the dual-grid walls, and a map already on them isn't rebuilt
        [Test]
        public void ForLoading_ConvertsAnUntaggedMap_AndReturnsOthersAsTheyAre()
        {
            PersistenceEnvelope old = Template(Placed("SteelWall", Direction.North, "classic-steel"));

            PersistenceEnvelope loaded = DualGridMapConversion.ForLoading(old, "mine");

            Assert.AreEqual(DualGridMapConversion.SteelWall, Placed(loaded).Single().tileObjectSOName);
            CollectionAssert.AreEqual(new[] { ExperimentalWallRules.MapTag }, Tags(loaded));
            Assert.AreSame(loaded, DualGridMapConversion.ForLoading(loaded, "mine"), "already converted");

            PersistenceEnvelope noTiles = new() { chunks = new List<PersistenceChunk>() };
            Assert.AreSame(noTiles, DualGridMapConversion.ForLoading(noTiles, "empty"));
        }

        // Guards: the classic walls are retired (owner, 2026-12-24), so no official map may come back with them
        [Test]
        public void OfficialMaps_StandOnDualGridWalls()
        {
            string[] paths = Directory.GetFiles("Builds/Game/Data/StationTemplates", "*.json")
                .Where(path => MapManifest.Load().Find(Path.GetFileNameWithoutExtension(path)) != null).ToArray();
            Assert.IsNotEmpty(paths);
            foreach (string path in paths)
            {
                PersistenceEnvelope map = JsonUtility.FromJson<PersistenceEnvelope>(File.ReadAllText(path));
                CollectionAssert.Contains(Tags(map), ExperimentalWallRules.MapTag, path);
                Assert.IsFalse(Placed(map).Any(placed => ExperimentalWallRules.IsClassicWall(placed.tileObjectSOName)), path);
            }
        }

        private static SavedPlacedTileObject Placed(string name, Direction dir, string id, params SavedSetupEntry[] setup) =>
            new() { tileObjectSOName = name, dir = dir, id = id, setup = setup };

        private static PersistenceEnvelope Template(params SavedPlacedTileObject[] objects)
        {
            SavedTileMap map = new()
            {
                mapName = "station",
                savedChunkList = new[]
                {
                    new SavedTileChunk
                    {
                        savedTiles = objects.Select((record, x) =>
                            (ISavedTileLocation)new SavedTileSingleLocation(record, new Vector2Int(x, 0), TileLayer.Turf)).ToArray(),
                    },
                },
            };

            return new PersistenceEnvelope
            {
                schemaVersion = PersistenceEnvelope.CurrentSchemaVersion,
                envelopeType = PersistenceEnvelope.StationTemplateType,
                chunks = new List<PersistenceChunk>
                {
                    new() { contributorId = TileMapPersistenceContributor.ContributorIdValue, payloadJson = JsonUtility.ToJson(map) },
                    new() { contributorId = "areas", payloadJson = "{}" },
                },
            };
        }

        private static PersistenceChunk Chunk(PersistenceEnvelope envelope, string id) => envelope.chunks.Single(chunk => chunk.contributorId == id);

        private static SavedPlacedTileObject[] Placed(PersistenceEnvelope envelope) =>
            JsonUtility.FromJson<SavedTileMap>(Chunk(envelope, TileMapPersistenceContributor.ContributorIdValue).payloadJson)
                .savedChunkList.SelectMany(chunk => chunk.savedTiles).SelectMany(tile => tile.GetPlacedObjects()).ToArray();

        private static string[] Tags(PersistenceEnvelope envelope) =>
            JsonUtility.FromJson<SavedMapInfoPayload>(Chunk(envelope, MapInfoPersistenceContributor.ContributorIdValue).payloadJson).tags;
    }
}
