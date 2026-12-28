using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SS3D.Data.Persistence;
using SS3D.Systems.Tile.MapEditor.UI;
using SS3D.UI.Lobby;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// Official and user map storage (2026-12_map-lifecycle.md Phase 2): which file a map name means, where a save goes,
    /// and how a picker labels a user's copy of an official map. Runs against a temporary Data folder.
    /// </summary>
    public sealed class StationMapsTests
    {
        private const string Official = "/Official";
        private const string User = "/User";

        private const string Manifest = @"{
            ""default"": ""alpha"",
            ""maps"": [
                { ""id"": ""alpha"", ""file"": ""Alpha.json"", ""name"": ""Alpha Station"", ""class"": ""station"" },
                { ""id"": ""test"", ""file"": ""test.json"", ""name"": ""Test"", ""class"": ""dev"" },
                { ""id"": ""old"", ""class"": ""retired"" }
            ]
        }";

        private string _root;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "ss3d-station-maps-" + Guid.NewGuid().ToString("N"));
            Write(Official + "/Alpha.json", "official alpha");
            Write(Official + "/test.json", "official test");
            Write(Official + "/stray.json", "saved in the editor before user maps had a folder");
            Write(Official + "/maps.json", Manifest);
            Write(User + "/mine.json", "my map");
            Write(User + "/ministation.json", "{\"ss3dPlaceholder\": \"ministation is retired.\"}");
            Write(PersistencePaths.LegacyTilemaps + "/legacy.json", "an old map");
        }

        [TearDown]
        public void TearDown() => Directory.Delete(_root, true);

        [Test]
        public void OfficialTemplates_ComeWithTheOfficialMapsInARelease_AndFromTheRepoInABuildThatIsntPackaged()
        {
            Assert.AreEqual("/Templates", PersistencePaths.OfficialTemplatesIn(_root, isEditor: false));

            Write(PersistencePaths.PlayerOfficialMaps + "/official.json", "{}");
            Assert.AreEqual(PersistencePaths.PlayerOfficialMaps + "/Templates", PersistencePaths.OfficialTemplatesIn(_root, isEditor: false));
            Assert.AreEqual("/Templates", PersistencePaths.OfficialTemplatesIn(_root, isEditor: true));
        }

        private StationMaps Maps(bool copyOnWrite = true) =>
            new(_root, Official, User, copyOnWrite, MapManifest.Parse(Manifest));

        private void Write(string storePath, string text)
        {
            string path = _root + storePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text);
        }

        private static string Sha256(string text)
        {
            using var sha = System.Security.Cryptography.SHA256.Create();
            return string.Concat(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(text)).Select(b => b.ToString("x2")));
        }

        /// <summary>A user map file whose lineage says it was copied from <paramref name="baseId"/> at <paramref name="baseSha"/>.</summary>
        private void WriteCopy(string name, string baseId, string baseSha)
        {
            var envelope = new PersistenceEnvelope { schemaVersion = PersistenceEnvelope.CurrentSchemaVersion, envelopeType = PersistenceEnvelope.StationTemplateType };
            envelope.chunks.Add(MapLineage.Of(baseId, baseSha, "0.0.0").ToChunk());
            Write(User + "/" + name + ".json", JsonUtility.ToJson(envelope));
        }

        [Test]
        public void AName_IsTheOfficialMapFirst_AndUserPrefixPicksTheUserMap()
        {
            WriteCopy("Alpha", "alpha", Sha256("official alpha"));
            StationMaps maps = Maps();

            Assert.IsTrue(maps.TryResolve("alpha", out StationMapFile official), "a manifest id, any case");
            Assert.IsTrue(official.IsOfficial);
            Assert.AreEqual("Alpha", official.Reference);
            Assert.AreEqual(Official + "/Alpha", official.StorePath);

            Assert.IsTrue(maps.TryResolve("user:Alpha", out StationMapFile copy));
            Assert.IsFalse(copy.IsOfficial);
            Assert.AreEqual("user:Alpha", copy.Reference, "a user map sharing an official name keeps the prefix");
            Assert.AreEqual(User + "/Alpha", copy.StorePath);

            Assert.IsTrue(maps.TryResolve("mine", out StationMapFile mine));
            Assert.AreEqual("mine", mine.Reference, "a user map with its own name needs no prefix");
            Assert.IsTrue(maps.TryResolve("stray", out StationMapFile stray), "an unlisted file in the official folder is a user map");
            Assert.IsFalse(stray.IsOfficial);
            Assert.IsTrue(maps.TryResolve("legacy", out StationMapFile legacy));
            Assert.AreEqual(PersistencePaths.LegacyTilemaps + "/legacy", legacy.StorePath);

            Assert.IsFalse(maps.TryResolve("ministation", out _), "the updater placeholder is not a map");
            Assert.IsFalse(maps.TryResolve("maps", out _), "the manifest is not a map");
            Assert.IsFalse(maps.TryResolve("user:test", out _), "no user map of that name");
        }

        [Test]
        public void Files_ListsOfficialThenUserMaps_WithoutTheManifestOrThePlaceholder()
        {
            WriteCopy("Alpha", "alpha", Sha256("official alpha"));
            CollectionAssert.AreEquivalent(new[] { "Alpha", "test", "user:Alpha", "mine", "stray", "legacy" },
                Maps().Files().Select(file => file.Reference));
        }

        [Test]
        public void SavingAnOfficialMap_WritesTheUsersCopyInAPlayerBuild_AndTheFileInTheEditor()
        {
            StationMapFile player = Maps(copyOnWrite: true).SaveTarget("Alpha");
            Assert.IsFalse(player.IsOfficial);
            Assert.AreEqual("user:Alpha", player.Reference);
            Assert.AreEqual(User + "/Alpha", player.StorePath);

            StationMapFile editor = Maps(copyOnWrite: false).SaveTarget("Alpha");
            Assert.IsTrue(editor.IsOfficial, "programmers edit and commit official maps in the Unity Editor");
            Assert.AreEqual(Official + "/Alpha", editor.StorePath);

            Assert.AreEqual(User + "/legacy", Maps().SaveTarget("legacy").StorePath, "a legacy map is saved into the user folder");
            Assert.AreEqual(Official + "/stray", Maps().SaveTarget("stray").StorePath, "a user map is saved where it is");
            StationMapFile fresh = Maps().SaveTarget("fresh");
            Assert.AreEqual("fresh", fresh.Reference);
            Assert.AreEqual(User + "/fresh", fresh.StorePath);
        }

        [Test]
        public void AUsersCopy_IsLabelledAsSuch_AndSaysWhenTheOfficialMapChanged()
        {
            WriteCopy("Alpha", "alpha", Sha256("official alpha"));
            WriteCopy("quicksave_1", "alpha", Sha256("an older alpha"));
            IReadOnlyList<MapListing> listings = Maps().Listings();

            CollectionAssert.AreEqual(new[] { MapClass.Station, MapClass.Dev }, listings.Take(2).Select(listing => listing.Class));
            Assert.AreEqual("Alpha Station", listings[0].Label);
            Assert.AreEqual("Alpha Station — your copy", Label(listings, "user:Alpha"));
            Assert.AreEqual("quicksave_1 — your copy of Alpha Station · based on an older official version", Label(listings, "quicksave_1"));
            Assert.AreEqual("mine", Label(listings, "mine"), "a map with no lineage shows its name");
            Assert.IsTrue(listings.Where(listing => listing.Name != "Alpha" && listing.Name != "test").All(listing => listing.Class == MapClass.User));
        }

        [Test]
        public void TheOfficialHash_IsTheReleaseManifestsWhenItHasOne()
        {
            Assert.AreEqual(Sha256("official alpha"), Maps().OfficialSha256("alpha"), "hashed from the file without official.json");
            MapManifest release = MapManifest.Parse(Manifest.Replace(@"""class"": ""station""", @"""class"": ""station"", ""sha256"": ""abc"""));
            Assert.AreEqual("abc", new StationMaps(_root, Official, User, true, release).OfficialSha256("alpha"));
            Assert.IsNull(Maps().OfficialSha256("old"), "a retired map has no file");
        }

        [Test]
        public void OnlyUserMaps_AreDeletedOrRenamed()
        {
            StationMaps maps = Maps();
            Assert.IsFalse(maps.TryDelete("Alpha"));
            Assert.IsTrue(File.Exists(_root + Official + "/Alpha.json"));
            Assert.IsFalse(maps.TryRename("Alpha", "Beta"));
            Assert.IsFalse(maps.TryRename("mine", "legacy"), "the new name is taken");

            Assert.IsTrue(maps.TryRename("mine", "ours"));
            Assert.IsTrue(File.Exists(_root + User + "/ours.json"));
            Assert.IsTrue(maps.TryDelete("ours"));
            Assert.IsFalse(File.Exists(_root + User + "/ours.json"));
        }

        [Test]
        public void Lineage_RoundTripsThroughItsChunk()
        {
            var envelope = new PersistenceEnvelope();
            Assert.IsNull(MapLineage.From(envelope));
            envelope.chunks.Add(MapLineage.Of("firststation", "ab12", "0.26.3").ToChunk());
            MapLineage lineage = MapLineage.From(envelope);
            Assert.AreEqual("firststation", lineage.baseId);
            Assert.AreEqual("ab12", lineage.baseSha256);
            Assert.AreEqual("0.26.3", lineage.baseGameVersion);
            Assert.AreEqual(MapLineage.ContributorId, envelope.chunks[0].contributorId);
        }

        [Test]
        public void ReferencesRead_AsTheMapAMessageNames()
        {
            Assert.IsTrue(StationMaps.IsUserReference("user:Firststation"));
            Assert.AreEqual("Firststation", StationMaps.NameOf("user:Firststation"));
            Assert.AreEqual("Firststation", StationMaps.NameOf("Firststation"));
            Assert.AreEqual("your copy of \"Firststation\"", StationMaps.Describe("user:Firststation"));
            Assert.AreEqual("\"mine\"", StationMaps.Describe("mine"));
            Assert.AreEqual("Firststation (your copy)", StationMaps.Title("user:Firststation"));
            Assert.AreEqual("mine", StationMaps.Title("mine"));
            Assert.AreEqual("", StationMaps.Title(null));
        }

        [Test]
        public void TheLobbysPicker_NeverShowsTheUserPrefix()
        {
            MapListing[] maps =
            {
                new() { Name = "Firststation", Label = "Firststation", Class = MapClass.Station },
                new() { Name = "user:Firststation", Label = "Firststation — your copy", Class = MapClass.User },
            };
            Assert.AreEqual("Firststation (official)", LobbyServerSettingsView.MapLabel(maps, "Firststation"));
            Assert.AreEqual("Firststation — your copy", LobbyServerSettingsView.MapLabel(maps, "user:Firststation"));
            Assert.AreEqual("gone (your copy)", LobbyServerSettingsView.MapLabel(maps, "user:gone"));
        }

        [Test]
        public void TheSaveNameField_ShowsThePlainName_AndStillSavesOverTheCopy()
        {
            var viewModel = new MapEditorViewModel { SaveMapName = "user:Firststation" };
            var name = new MapEditorSaveName(viewModel, () => { });
            Assert.AreEqual("Firststation", name.Field.value);
            Assert.AreEqual("user:Firststation", name.Reference, "in the Unity Editor the plain name is the official map");

            name.Pick("mine");
            Assert.AreEqual("mine", name.Field.value);
            Assert.AreEqual("mine", name.Reference);

            Assert.AreEqual("user:Firststation", MapEditorSaveName.FromTyped("Firststation", "user:Firststation"));
            Assert.AreEqual("Firststation 2", MapEditorSaveName.FromTyped("Firststation 2", "user:Firststation"));
        }

        private static string Label(IEnumerable<MapListing> listings, string name) =>
            listings.Single(listing => listing.Name == name).Label;
    }
}
