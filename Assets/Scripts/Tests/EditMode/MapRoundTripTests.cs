using NUnit.Framework;
using SS3D.Data.Persistence;
using SS3D.Systems.Persistence;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// A load and save through this build changes no official map (map-lifecycle Phase 0): every chunk is read with
    /// its contributor's payload type and captured back through <see cref="PersistenceSubSystem.BuildEnvelope"/>,
    /// chunks no contributor reads are carried, and the result matches the file by <see cref="CanonicalMapJson"/>.
    /// The world in between is stood in for by the loaded payloads, so this guards the save format, not tile placement.
    /// </summary>
    public sealed class MapRoundTripTests
    {
        private const string OfficialMaps = "Builds/Game/Data/StationTemplates";

        private static IEnumerable<string> OfficialMapPaths() =>
            Directory.GetFiles(OfficialMaps, "*.json")
                .Where(path => !MapManifest.IsManifest(Path.GetFileNameWithoutExtension(path)))
                .OrderBy(path => path, System.StringComparer.Ordinal);

        [TestCaseSource(nameof(OfficialMapPaths))]
        public void OfficialMap_ReSavesCanonicallyUnchanged(string path)
        {
            string json = File.ReadAllText(path);

            string resaved = JsonUtility.ToJson(ReSave(JsonUtility.FromJson<PersistenceEnvelope>(json)));

            List<string> differences = CanonicalMapJson.Differences(json, resaved);
            Assert.IsEmpty(differences, $"{path} changed on re-save (file / re-saved):\n" + string.Join("\n", differences));
        }

        [Test]
        public void Comparison_IgnoresSaveTimeAndSpelling_ButCatchesChangedAndDroppedContent()
        {
            const string file = "{\"schemaVersion\":8,\"createdAt\":\"a\",\"gameVersion\":\"1\",\"chunks\":["
                + "{\"contributorId\":\"spawn-points\",\"payloadJson\":\"{\\\"records\\\":[{\\\"position\\\":{\\\"x\\\":-16}}]}\"},"
                + "{\"contributorId\":\"lineage\",\"payloadJson\":\"{}\"}]}";
            const string same = "{\"schemaVersion\":8,\"createdAt\":\"b\",\"gameVersion\":\"2\",\"chunks\":["
                + "{\"contributorId\":\"lineage\",\"payloadJson\":\"{}\"},"
                + "{\"contributorId\":\"spawn-points\",\"payloadJson\":\"{\\\"records\\\":[{\\\"position\\\":{\\\"x\\\":-16.0},\\\"jobName\\\":\\\"\\\"}]}\"}]}";
            const string moved = "{\"schemaVersion\":8,\"chunks\":["
                + "{\"contributorId\":\"spawn-points\",\"payloadJson\":\"{\\\"records\\\":[{\\\"position\\\":{\\\"x\\\":-15.0}}]}\"}]}";

            Assert.IsEmpty(CanonicalMapJson.Differences(file, same));
            List<string> differences = CanonicalMapJson.Differences(file, moved);
            Assert.AreEqual(2, differences.Count, string.Join("\n", differences));
            StringAssert.Contains("x: -16 / -15.0", differences[1]);
        }

        [Test]
        public void UnreadChunk_SurvivesLoadAndSave()
        {
            const string later = "{\"addedBy\":\"a newer build\",\"value\":3}";
            PersistenceEnvelope loaded = Template(
                Chunk(MapInfoPersistenceContributor.ContributorIdValue, "{\"tags\":[\"a\"]}"),
                Chunk("from-a-newer-build", later));

            PersistenceEnvelope saved = ReSave(loaded);

            Assert.AreEqual(new[] { MapInfoPersistenceContributor.ContributorIdValue, "from-a-newer-build" },
                saved.chunks.Select(chunk => chunk.contributorId).ToArray());
            Assert.AreEqual(later, saved.chunks[1].payloadJson, "an unread chunk is written back byte for byte");
        }

        [Test]
        public void TheLineageChunk_IsNotCarried_BecauseTheSubsystemWritesItIntoUserMapsOnly()
        {
            PersistenceEnvelope loaded = Template(Chunk(MapLineage.ContributorId, "{\"baseId\":\"firststation\"}"));
            CollectionAssert.IsEmpty(PersistenceSubSystem.UnreadChunks(loaded, StationContributors()));
        }

        [Test]
        public void UnreadChunks_LeavesOutChunksAContributorReads()
        {
            PersistenceEnvelope loaded = Template(
                Chunk(TileMapPersistenceContributor.ContributorIdValue, "{}"),
                Chunk("from-a-newer-build", "{}"),
                Chunk(PermissionsPersistenceContributor.ContributorIdValue, "{}"));

            List<PersistenceChunk> unread = PersistenceSubSystem.UnreadChunks(loaded, StationContributors());

            Assert.AreEqual(new[] { "from-a-newer-build", PermissionsPersistenceContributor.ContributorIdValue },
                unread.Select(chunk => chunk.contributorId).ToArray(), "a server-meta chunk in a station template is unread there");
        }

        [Test]
        public void ContributorChunk_WinsOverACarriedChunkWithTheSameId()
        {
            var contributor = new LoadedWorld(new MapInfoPersistenceContributor(() => null),
                new SavedMapInfoPayload { tags = new[] { "now" } });

            PersistenceEnvelope saved = PersistenceSubSystem.BuildEnvelope(PersistenceEnvelope.StationTemplateType,
                new IPersistenceContributor[] { contributor },
                new[] { Chunk(MapInfoPersistenceContributor.ContributorIdValue, "{\"tags\":[\"then\"]}") });

            Assert.AreEqual(1, saved.chunks.Count);
            StringAssert.Contains("now", saved.chunks[0].payloadJson);
        }

        /// <summary>
        /// The subsystem itself carries what it didn't read: a template loaded and saved keeps a newer build's chunk,
        /// and New Map (<see cref="PersistenceSubSystem.ForgetCarriedStationChunks"/>) drops it. The static tests above
        /// would stay green if the load stopped carrying.
        /// </summary>
        [Test]
        public void PersistenceSubSystem_CarriesAnUnreadChunkUntilNewMap()
        {
            string templateName = "carry-test-" + System.Guid.NewGuid().ToString("N");
            string storePath = PersistencePaths.UserMaps + "/" + templateName;
            var gameObject = new GameObject(templateName);
            try
            {
                PersistenceSubSystem persistence = gameObject.AddComponent<PersistenceSubSystem>();
                persistence.RegisterContributor(new LoadedWorld(new MapInfoPersistenceContributor(() => null), new SavedMapInfoPayload()));
                Assert.IsTrue(new EnvelopePersistenceStore().TrySave(storePath,
                    Template(Chunk("from-a-newer-build", "{\"kept\":true}")), true));

                Assert.IsTrue(persistence.LoadStationTemplate(templateName));
                StringAssert.Contains("from-a-newer-build", persistence.CaptureStationTemplateJson(templateName));

                persistence.ForgetCarriedStationChunks();
                StringAssert.DoesNotContain("from-a-newer-build", persistence.CaptureStationTemplateJson(templateName));
            }
            finally
            {
                Object.DestroyImmediate(gameObject);
                SS3D.Data.Management.LocalStorage.DeleteFile(storePath);
            }
        }

        private static PersistenceEnvelope ReSave(PersistenceEnvelope loaded)
        {
            List<IPersistenceContributor> contributors = StationContributors();
            List<PersistenceChunk> carried = PersistenceSubSystem.UnreadChunks(loaded, contributors);

            IEnumerable<IPersistenceContributor> world = contributors.Select(contributor =>
            {
                PersistenceChunk chunk = loaded.chunks.FirstOrDefault(candidate => candidate.contributorId == contributor.ContributorId);
                object payload = string.IsNullOrEmpty(chunk?.payloadJson) ? null : contributor.DeserializePayload(chunk.payloadJson);
                return (IPersistenceContributor)new LoadedWorld(contributor, payload);
            });

            return PersistenceSubSystem.BuildEnvelope(loaded.envelopeType, world, carried);
        }

        private static List<IPersistenceContributor> StationContributors() =>
            PersistenceSubSystem.CreateBuiltInContributors()
                .Where(contributor => contributor.Layer == PersistenceLayer.StationTemplate)
                .OrderBy(contributor => contributor.LoadOrder)
                .ToList();

        private static PersistenceEnvelope Template(params PersistenceChunk[] chunks) => new()
        {
            schemaVersion = PersistenceEnvelope.CurrentSchemaVersion,
            envelopeType = PersistenceEnvelope.StationTemplateType,
            chunks = chunks.ToList(),
        };

        private static PersistenceChunk Chunk(string id, string payloadJson) => new() { contributorId = id, payloadJson = payloadJson };

        /// <summary>A contributor whose world holds exactly what was loaded: Capture returns the loaded payload.</summary>
        private sealed class LoadedWorld : IPersistenceContributor
        {
            private readonly IPersistenceContributor _real;
            private readonly object _payload;

            public LoadedWorld(IPersistenceContributor real, object payload)
            {
                _real = real;
                _payload = payload;
            }

            public string ContributorId => _real.ContributorId;

            public PersistenceLayer Layer => _real.Layer;

            public int LoadOrder => _real.LoadOrder;

            public object Capture() => _payload;

            public object DeserializePayload(string payloadJson) => _real.DeserializePayload(payloadJson);

            public void Restore(object data, PersistenceContext context)
            {
            }
        }
    }
}
