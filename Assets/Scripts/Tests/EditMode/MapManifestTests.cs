using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SS3D.Data.Persistence;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The official map list (<c>StationTemplates/maps.json</c>, 2026-12_map-lifecycle.md Phase 1) agrees with the files
    /// beside it, and the game classifies maps by it. Tools/maps/test_manifest.py checks the same list for packaging.
    /// </summary>
    public sealed class MapManifestTests
    {
        private const string OfficialFolder = "Builds/Game/Data/StationTemplates";

        private const string Sample = @"{
            ""default"": ""alpha"",
            ""maps"": [
                { ""id"": ""alpha"", ""file"": ""Alpha.json"", ""name"": ""Alpha Station"", ""class"": ""station"" },
                { ""id"": ""test"", ""file"": ""test.json"", ""name"": ""Test"", ""class"": ""dev"" },
                { ""id"": ""old"", ""class"": ""retired"" }
            ]
        }";

        private static MapManifest Committed() =>
            MapManifest.Parse(File.ReadAllText(Path.Combine(OfficialFolder, MapManifest.FileName + ".json")));

        [Test]
        public void CommittedManifest_IsValid_AndEveryShippedFileExists()
        {
            MapManifest manifest = Committed();
            List<string> problems = manifest.Problems().ToList();
            foreach (MapManifestEntry entry in manifest.maps.Where(entry => entry.Class is MapClass.Station or MapClass.Dev))
            {
                if (!File.Exists(Path.Combine(OfficialFolder, entry.file)))
                    problems.Add($"{entry.id}: {entry.file} is missing");
            }

            Assert.IsEmpty(problems, string.Join("\n", problems));
        }

        [Test]
        public void CommittedManifest_HasTheTwoOfficialStations_AndClassicMiniStationIsTheDefault()
        {
            MapManifest manifest = Committed();
            CollectionAssert.AreEquivalent(new[] { "classic-ministation", "firststation" },
                manifest.maps.Where(entry => entry.Class == MapClass.Station).Select(entry => entry.id));
            Assert.AreEqual("classic-ministation", manifest.DefaultTemplate);
        }

        [Test]
        public void EveryCommittedMapFile_HasAnEntry()
        {
            // Tracked files only: a developer's own saved maps sit untracked in the same folder.
            if (!TryListTrackedMaps(out List<string> tracked))
                Assert.Ignore("git is not available; Tools/maps/test_manifest.py checks this in CI");

            MapManifest manifest = Committed();
            string[] unlisted = tracked
                .Select(Path.GetFileNameWithoutExtension)
                .Where(name => !MapManifest.IsManifest(name) && manifest.Find(name) == null)
                .ToArray();
            Assert.IsEmpty(unlisted, "map files with no maps.json entry; add them as dev (or station), or move them out");
        }

        [Test]
        public void Classify_OrdersStationsDevMapsThenUserMaps_AndSkipsTheManifest()
        {
            IReadOnlyList<MapListing> listings = MapManifest.Parse(Sample)
                .Classify(new[] { "zeta", "test", "maps", "Alpha", "old", "beta" });

            CollectionAssert.AreEqual(new[] { "Alpha", "test", "beta", "old", "zeta" }, listings.Select(map => map.Name));
            CollectionAssert.AreEqual(new[] { MapClass.Station, MapClass.Dev, MapClass.User, MapClass.User, MapClass.User },
                listings.Select(map => map.Class));
            Assert.AreEqual("Alpha Station", listings[0].Label, "an official map shows its display name");
            Assert.AreEqual("beta", listings[2].Label, "a user map shows its file name");
        }

        [Test]
        public void ClassOf_MatchesTheFileName_AndAKeptCopyOfARetiredMapIsAUserMap()
        {
            MapManifest manifest = MapManifest.Parse(Sample);
            Assert.AreEqual(MapClass.Station, manifest.ClassOf("alpha"), "file names match regardless of case");
            Assert.AreEqual(MapClass.Dev, manifest.ClassOf("test"));
            Assert.AreEqual(MapClass.User, manifest.ClassOf("old"));
            Assert.AreEqual(MapClass.User, manifest.ClassOf("Alpha Station"), "a display name is not a file");
        }

        [Test]
        public void Problems_NameEachBrokenEntry()
        {
            MapManifest manifest = MapManifest.Parse(@"{ ""default"": ""test"", ""maps"": [
                { ""id"": ""Upper"", ""file"": ""u.json"", ""name"": ""U"", ""class"": ""station"" },
                { ""id"": ""test"", ""file"": ""test.json"", ""name"": ""Test"", ""class"": ""dev"" },
                { ""id"": ""test"", ""file"": ""t2.json"", ""name"": ""T"", ""class"": ""dev"" },
                { ""id"": ""odd"", ""file"": ""o.json"", ""name"": ""O"", ""class"": ""official"" },
                { ""id"": ""gone"", ""file"": ""g.json"", ""class"": ""retired"" },
                { ""id"": ""self"", ""file"": ""maps.json"", ""name"": ""S"", ""class"": ""dev"" } ] }");

            string problems = string.Join("\n", manifest.Problems());
            StringAssert.Contains("\"Upper\" must be lowercase", problems);
            StringAssert.Contains("\"test\" is listed twice", problems);
            StringAssert.Contains("class \"official\"", problems);
            StringAssert.Contains("gone: a retired map has no file", problems);
            StringAssert.Contains("self: maps.json is the manifest's own name", problems);
            StringAssert.Contains("default \"test\" is not a station", problems);
        }

        [Test]
        public void AMissingOrBrokenManifest_MakesEveryMapAUserMap()
        {
            foreach (string json in new[] { null, "", "not json" })
            {
                MapManifest manifest = MapManifest.Parse(json);
                Assert.AreEqual(MapClass.User, manifest.ClassOf("Firststation"));
                Assert.IsNull(manifest.DefaultTemplate);
            }
        }

        [Test]
        public void TheUpdaterPlaceholder_IsNotAMap_AndAMapIsNotAPlaceholder()
        {
            string folder = Path.Combine(Path.GetTempPath(), "ss3d-placeholder-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                // Tools/maps/manifest.py PLACEHOLDER_TEXT, as a release ships it in StationTemplates/ministation.json.
                string placeholder = Path.Combine(folder, "ministation.json");
                File.WriteAllText(placeholder, "{\"ss3dPlaceholder\": \"ministation is retired.\"}");
                Assert.IsTrue(MapManifest.IsPlaceholder(placeholder));

                string map = Path.Combine(OfficialFolder, "classic-ministation.json");
                Assert.IsFalse(MapManifest.IsPlaceholder(map), "a real map is listed");
                Assert.IsFalse(MapManifest.IsPlaceholder(Path.Combine(folder, "missing.json")));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Test]
        public void DevMaps_ListOnlyWhenShown_OrWhenSelected()
        {
            bool original = DevMapsPreference.Show;
            try
            {
                var dev = new MapListing { Name = "test", Label = "Test", Class = MapClass.Dev };
                var user = new MapListing { Name = "mine", Label = "mine", Class = MapClass.User };
                DevMapsPreference.Show = false;
                Assert.IsFalse(DevMapsPreference.Lists(dev));
                Assert.IsTrue(DevMapsPreference.Lists(dev, selected: "TEST"), "the selected map stays in the list");
                Assert.IsTrue(DevMapsPreference.Lists(user));
                DevMapsPreference.Show = true;
                Assert.IsTrue(DevMapsPreference.Lists(dev));
            }
            finally
            {
                DevMapsPreference.Show = original;
            }
        }

        private static bool TryListTrackedMaps(out List<string> files)
        {
            files = new List<string>();
            try
            {
                using Process git = Process.Start(new ProcessStartInfo("git", $"ls-files -- \"{OfficialFolder}/*.json\"")
                {
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                });
                if (git == null)
                    return false;
                string output = git.StandardOutput.ReadToEnd();
                git.WaitForExit();
                if (git.ExitCode != 0)
                    return false;
                files.AddRange(output.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0)
                    .Where(line => !line.Substring(OfficialFolder.Length + 1).Contains('/')));
                return true;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                return false;
            }
        }
    }
}
