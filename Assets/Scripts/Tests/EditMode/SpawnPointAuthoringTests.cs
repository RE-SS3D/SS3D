using NUnit.Framework;
using SS3D.Systems.Persistence;
using SS3D.Systems.Roles;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor;
using SS3D.Systems.Tile.MapEditor.Commands;
using SS3D.Systems.Tile.SpawnPoints;
using SS3D.UI.Lobby;
using UnityEngine;

namespace EditorTests
{
    public class SpawnPointAuthoringTests
    {
        [Test]
        public void SpawnPointRegistry_PlaceReplaceAndClear_RoundTripsPerTile()
        {
            var registry = new SpawnPointRegistry();
            var assistant = SpawnPointRecord.ForJob("Assistant", new Vector3(1f, 0f, 2f), Direction.East);
            Assert.IsTrue(registry.TryPlace(assistant));
            Assert.AreEqual(1, registry.Count);
            Assert.IsTrue(registry.TryGetAt(new Vector3(1f, 0f, 2f), out SpawnPointRecord loaded));
            Assert.AreEqual(SpawnPointKind.Job, loaded.Kind);
            Assert.AreEqual("Assistant", loaded.JobName);
            Assert.AreEqual(Direction.East, loaded.Direction);

            var security = SpawnPointRecord.ForJob("Security", new Vector3(1.2f, 0f, 2.1f), Direction.North);
            Assert.IsTrue(registry.TryPlace(security));
            Assert.AreEqual(1, registry.Count);
            Assert.IsTrue(registry.TryGetAt(new Vector3(1f, 0f, 2f), out SpawnPointRecord replaced));
            Assert.AreEqual("Security", replaced.JobName);

            Assert.IsTrue(registry.TryClearAt(new Vector3(1f, 0f, 2f), out SpawnPointRecord cleared));
            Assert.AreEqual("Security", cleared.JobName);
            Assert.AreEqual(0, registry.Count);
        }

        [Test]
        public void SavedSpawnPointChunk_JsonRoundTrip_PreservesJobAndAntag()
        {
            var payload = new SavedSpawnPointChunkPayload
            {
                records = new[]
                {
                    SavedSpawnPointRecord.FromRecord(
                        SpawnPointRecord.ForJob("Assistant", new Vector3(3f, 0f, 4f), Direction.South)),
                    SavedSpawnPointRecord.FromRecord(
                        SpawnPointRecord.ForAntagonist(
                            AntagonistSpawnCategory.NuclearOperatives,
                            new Vector3(5f, 0f, 6f),
                            Direction.West)),
                },
            };

            string json = JsonUtility.ToJson(payload);
            SavedSpawnPointChunkPayload deserialized = JsonUtility.FromJson<SavedSpawnPointChunkPayload>(json);
            Assert.AreEqual(2, deserialized.records.Length);

            var registry = new SpawnPointRegistry();
            registry.ReplaceAll(new[]
            {
                deserialized.records[0].ToRecord(),
                deserialized.records[1].ToRecord(),
            });

            Assert.AreEqual(2, registry.Count);
            Assert.IsTrue(registry.TryGetAt(new Vector3(3f, 0f, 4f), out SpawnPointRecord job));
            Assert.AreEqual("Assistant", job.JobName);
            Assert.IsTrue(registry.TryGetAt(new Vector3(5f, 0f, 6f), out SpawnPointRecord antag));
            Assert.AreEqual(SpawnPointKind.Antagonist, antag.Kind);
            Assert.AreEqual(AntagonistSpawnCategory.NuclearOperatives, antag.AntagonistCategory);
        }

        [Test]
        public void PatrolBeacon_SurvivesASave_WithItsNameAndNextStop()
        {
            SpawnPointRecord beacon = SpawnPointRecord.ForPatrolBeacon("Bar", "Kitchen", new Vector3(5f, 0f, 2f), Direction.South);
            string json = JsonUtility.ToJson(new SavedSpawnPointChunkPayload { records = new[] { SavedSpawnPointRecord.FromRecord(beacon) } });
            StringAssert.Contains("\"beaconName\":\"Bar\"", json);
            StringAssert.Contains("\"nextBeacon\":\"Kitchen\"", json);
            Assert.AreEqual(beacon, JsonUtility.FromJson<SavedSpawnPointChunkPayload>(json).records[0].ToRecord());
        }

        [Test]
        public void DeliveryBeacon_SurvivesASave_WithItsNameAndSide()
        {
            SpawnPointRecord beacon = SpawnPointRecord.ForDeliveryBeacon("Cargo Bay", new Vector3(5f, 0f, 2f), Direction.West);
            string json = JsonUtility.ToJson(new SavedSpawnPointChunkPayload { records = new[] { SavedSpawnPointRecord.FromRecord(beacon) } });
            Assert.AreEqual(beacon, JsonUtility.FromJson<SavedSpawnPointChunkPayload>(json).records[0].ToRecord());
        }

        [Test]
        public void EvacDock_SurvivesASave_AndTheEditorCommand()
        {
            SpawnPointRecord dock = SpawnPointRecord.ForEvacDock(new Vector3(-12f, 0f, 13f), Direction.North);
            Assert.AreEqual(dock, JsonUtility.FromJson<SavedSpawnPointRecord>(JsonUtility.ToJson(SavedSpawnPointRecord.FromRecord(dock))).ToRecord());

            string key = new PlaceSpawnPointCommand(dock, false, default).ToDto().AssetName;
            Assert.AreEqual(dock, MapEditorSpawnCatalog.ToRecord(key, dock.Position, dock.Direction));
            Assert.AreEqual("Evac Dock", MapEditorSpawnCatalog.DisplayName(key));
        }

        [Test]
        public void CargoDock_SurvivesASave_AndTheEditorCommand()
        {
            SpawnPointRecord dock = SpawnPointRecord.ForCargoDock(new Vector3(-22f, 0f, -23f), Direction.South);
            Assert.AreEqual(dock, JsonUtility.FromJson<SavedSpawnPointRecord>(JsonUtility.ToJson(SavedSpawnPointRecord.FromRecord(dock))).ToRecord());

            string key = new PlaceSpawnPointCommand(dock, false, default).ToDto().AssetName;
            Assert.AreEqual(dock, MapEditorSpawnCatalog.ToRecord(key, dock.Position, dock.Direction));
            Assert.AreEqual("Cargo Dock", MapEditorSpawnCatalog.DisplayName(key));
        }

        [Test]
        public void ASaveFromBeforeBeacons_LoadsWithNoBeaconFields()
        {
            // Schema 6: a crew spawn with no beaconName or nextBeacon keys at all.
            const string old = "{\"records\":[{\"kind\":0,\"jobName\":\"Janitor\",\"antagonistCategory\":0,\"creatureId\":\"\","
                + "\"position\":{\"x\":1.0,\"y\":0.0,\"z\":2.0},\"direction\":0}]}";
            SpawnPointRecord record = JsonUtility.FromJson<SavedSpawnPointChunkPayload>(old).records[0].ToRecord();
            Assert.AreEqual(SpawnPointRecord.ForJob("Janitor", new Vector3(1f, 0f, 2f), Direction.North), record);
            Assert.AreEqual(string.Empty, record.BeaconName);
            Assert.AreEqual(string.Empty, record.NextBeacon);
        }

        [Test]
        public void CreatureMarker_SurvivesASave_AndTheEditorCommand()
        {
            SpawnPointRecord carp = SpawnPointRecord.ForCreature("carp", new Vector3(3f, 0f, 4f), Direction.East);
            string json = JsonUtility.ToJson(SavedSpawnPointRecord.FromRecord(carp));
            Assert.AreEqual(carp, JsonUtility.FromJson<SavedSpawnPointRecord>(json).ToRecord());

            string key = new PlaceSpawnPointCommand(carp, false, default).ToDto().AssetName;
            Assert.AreEqual(carp, MapEditorSpawnCatalog.ToRecord(key, carp.Position, carp.Direction));
            Assert.AreEqual("Space Carp", MapEditorSpawnCatalog.DisplayName(key));
            Assert.IsTrue(MapEditorSandboxRules.IsDeniedAsset(key), "Sandbox players can't let carp loose");
            Assert.IsFalse(MapEditorSpawnCatalog.IsSpawnKey(MapEditorSpawnCatalog.EncodeCreature("nosuchthing")));
        }

        [Test]
        public void EveryPaletteCreature_IsInTheNpcCatalog_AndTheOtherWayRound()
        {
            CollectionAssert.AreEquivalent(
                System.Linq.Enumerable.Select(SS3D.Systems.Npc.NpcCatalog.Instance.Entries, entry => entry.Id),
                System.Linq.Enumerable.Select(MapEditorSpawnCatalog.Creatures, creature => creature.Id));
        }

        [Test]
        public void ACreatureRowShowsItsCatalogIcon_OrTheTabsPiranha()
        {
            MapEditorIconsSo icons = UnityEditor.AssetDatabase.LoadAssetAtPath<MapEditorIconsSo>(
                "Assets/Content/Systems/UI/MapEditor/MapEditorIcons.asset");
            UnityEngine.UIElements.VectorImage tabIcon = icons.GetSubcategoryIcon(MapEditorSubcategory.Creatures);
            Assert.IsNotNull(tabIcon);
            int ownIcons = 0;
            foreach ((string id, string _) in MapEditorSpawnCatalog.Creatures)
            {
                UnityEngine.UIElements.VectorImage own = SS3D.Systems.Npc.NpcCatalog.Instance.IconFor(id);
                ownIcons += own != null ? 1 : 0;
                Assert.AreSame(own != null ? own : tabIcon, icons.GetSpawnIcon(MapEditorSpawnCatalog.EncodeCreature(id)).vectorImage, id);
            }

            Assert.Greater(ownIcons, 0, "the recipes give the pets and rats their own glyphs");
        }

        [Test]
        public void AJobRowShowsItsCharacterWindowSymbol_AndOperativesTheSyndicates()
        {
            MapEditorIconsSo icons = UnityEditor.AssetDatabase.LoadAssetAtPath<MapEditorIconsSo>(
                "Assets/Content/Systems/UI/MapEditor/MapEditorIcons.asset");
            LobbyAssetCatalog lobby = Resources.Load<LobbyAssetCatalog>(LobbyAssetPaths.ResourcesCatalogName);
            foreach (string job in MapEditorSpawnCatalog.DefaultJobNames)
            {
                Assert.IsTrue(lobby.TryGetJobIcon(JobRoster.IconIdOf(job), out Sprite symbol), job);
                Assert.IsNotNull(symbol, job);
                Assert.AreSame(symbol, icons.GetSpawnIcon(MapEditorSpawnCatalog.EncodeJob(job)).sprite, job);
            }

            Sprite operatives = icons.GetSpawnIcon(
                MapEditorSpawnCatalog.EncodeAntagonist(AntagonistSpawnCategory.NuclearOperatives)).sprite;
            Assert.IsNotNull(operatives);
            Assert.AreEqual(MapEditorIconsSo.Paths.SpawnNuclearOperatives, UnityEditor.AssetDatabase.GetAssetPath(operatives));
        }

        [Test]
        public void ACreatureMarker_IsNeverACrewSpawn()
        {
            var registry = new SpawnPointRegistry();
            registry.TryPlace(SpawnPointRecord.ForCreature("carp", Vector3.zero, Direction.North));
            Assert.IsFalse(registry.TryGetAnyCrewSpawn(out _));

            registry.TryPlace(SpawnPointRecord.ForJob("Assistant", new Vector3(5f, 0f, 0f), Direction.North));
            Assert.IsTrue(registry.TryGetAnyCrewSpawn(out Vector3 crew));
            Assert.AreEqual(5f, crew.x);
        }

        [Test]
        public void PlaceAndClearSpawnPointCommands_AreInvertible()
        {
            var registry = new SpawnPointRegistry();
            var ctx = new MapEditorCommandContext(null, null, null)
            {
                SpawnPoints = registry,
            };

            SpawnPointRecord record = SpawnPointRecord.ForJob("Security", new Vector3(2f, 0f, 2f), Direction.North);
            var place = new PlaceSpawnPointCommand(record, hadPrevious: false, previous: default);
            place.Apply(ctx);
            Assert.AreEqual(1, registry.Count);

            place.Revert(ctx);
            Assert.AreEqual(0, registry.Count);

            place.Apply(ctx);
            bool had = registry.TryGetAt(record.Position, out SpawnPointRecord previous);
            var clear = new ClearSpawnPointCommand(record.Position, had, previous);
            clear.Apply(ctx);
            Assert.AreEqual(0, registry.Count);

            clear.Revert(ctx);
            Assert.AreEqual(1, registry.Count);
            Assert.IsTrue(registry.TryGetAt(record.Position, out SpawnPointRecord restored));
            Assert.AreEqual("Security", restored.JobName);
        }

        [Test]
        public void MapEditorSpawnCatalog_EncodesAndDecodesJobAndAntagKeys()
        {
            string jobKey = MapEditorSpawnCatalog.EncodeJob("Assistant");
            Assert.IsTrue(MapEditorSpawnCatalog.TryDecode(
                jobKey, out SpawnPointKind jobKind, out string jobName, out _));
            Assert.AreEqual(SpawnPointKind.Job, jobKind);
            Assert.AreEqual("Assistant", jobName);

            string antagKey = MapEditorSpawnCatalog.EncodeAntagonist(AntagonistSpawnCategory.Traitor);
            Assert.IsTrue(MapEditorSpawnCatalog.TryDecode(
                antagKey, out SpawnPointKind antagKind, out _, out AntagonistSpawnCategory category));
            Assert.AreEqual(SpawnPointKind.Antagonist, antagKind);
            Assert.AreEqual(AntagonistSpawnCategory.Traitor, category);
        }

        [Test]
        public void ContributorLoadOrder_SpawnPointsLoadAfterAreas()
        {
            var spawn = new SpawnPointPersistenceContributor(() => null);
            var areas = new AreaPersistenceContributor(() => null, () => null);
            Assert.Greater(spawn.LoadOrder, areas.LoadOrder);
            Assert.AreEqual("spawn-points", spawn.ContributorId);
        }

        // Bug report 3: a Doctor spawned on the first marker (Security) instead of a Doctor marker.
        [Test]
        public void TryGetJobSpawn_PicksTheJobsMarker_NotTheFirstMarker()
        {
            var registry = new SpawnPointRegistry();
            registry.TryPlace(SpawnPointRecord.ForJob("Security", new Vector3(-25f, 0f, 6f), Direction.North));
            registry.TryPlace(SpawnPointRecord.ForAntagonist(
                AntagonistSpawnCategory.NuclearOperatives, new Vector3(-8f, 0f, -59f), Direction.North));
            registry.TryPlace(SpawnPointRecord.ForJob("Doctor", new Vector3(21f, 0f, -6f), Direction.North));
            registry.TryPlace(SpawnPointRecord.ForJob("Doctor", new Vector3(21f, 0f, -3f), Direction.North));

            Assert.IsTrue(registry.TryGetJobSpawn("Doctor", 0, out Vector3 first));
            Assert.AreEqual(new Vector3(21f, 0f, -6f), first);
            Assert.IsTrue(registry.TryGetJobSpawn("Doctor", 1, out Vector3 second));
            Assert.AreEqual(new Vector3(21f, 0f, -3f), second);
            Assert.IsTrue(registry.TryGetJobSpawn("Doctor", 2, out Vector3 wrapped));
            Assert.AreEqual(first, wrapped);
        }

        [Test]
        public void TryGetJobSpawn_JobWithoutMarker_ReturnsFalse()
        {
            var registry = new SpawnPointRegistry();
            registry.TryPlace(SpawnPointRecord.ForJob("Security", new Vector3(-25f, 0f, 6f), Direction.North));

            Assert.IsFalse(registry.TryGetJobSpawn("Doctor", 0, out _));
            Assert.IsFalse(registry.TryGetJobSpawn(null, 0, out _));
        }
    }
}
