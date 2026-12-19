"""Tests for manifest.py: the committed map list is valid, and a release ships exactly its stations and dev maps.

Run: python3 -I -B Tools/maps/test_manifest.py
"""
import json
import pathlib
import sys
import tempfile
import unittest

HERE = pathlib.Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import manifest  # noqa: E402


def write_folder(root, entries, files, default="alpha"):
    folder = pathlib.Path(root) / "official"
    folder.mkdir()
    (folder / manifest.MANIFEST).write_text(json.dumps({"default": default, "maps": entries}), encoding="utf8")
    for name in files:
        (folder / name).write_text("{}", encoding="utf8")
    return folder


ALPHA = {"id": "alpha", "file": "Alpha.json", "name": "Alpha", "class": "station"}
TEST = {"id": "test", "file": "test.json", "name": "Test", "class": "dev"}
OLD = {"id": "old", "class": "retired"}


class CommittedManifest(unittest.TestCase):
    def test_has_no_problems(self):
        self.assertEqual([], manifest.problems())

    def test_ships_the_two_official_stations(self):
        stations = sorted(e["id"] for e in manifest.shipped(manifest.load()) if e["class"] == "station")
        self.assertEqual(["classic-ministation", "firststation"], stations)


class Problems(unittest.TestCase):
    def test_a_valid_folder_has_none(self):
        with tempfile.TemporaryDirectory() as tmp:
            self.assertEqual([], manifest.problems(write_folder(tmp, [ALPHA, TEST, OLD], ["Alpha.json", "test.json"])))

    def test_a_map_file_without_an_entry_fails(self):
        with tempfile.TemporaryDirectory() as tmp:
            found = manifest.problems(write_folder(tmp, [ALPHA], ["Alpha.json", "stray.json"]))
            self.assertEqual(1, len(found))
            self.assertIn("stray.json has no entry", found[0])

    def test_an_entry_without_its_file_fails(self):
        with tempfile.TemporaryDirectory() as tmp:
            self.assertIn("test: test.json is not in official/",
                          manifest.problems(write_folder(tmp, [ALPHA, TEST], ["Alpha.json"])))

    def test_the_shared_bad_manifest_yields_exactly_its_expected_problems(self):
        # MapManifestTests.Problems_MatchTheSharedBadManifest reads the same file, so both checkers keep the same rules.
        bad = json.loads((HERE / "testdata" / "bad_manifest.json").read_text(encoding="utf8"))
        files = {e["file"] for e in bad["maps"] if e.get("class") in ("station", "dev") and e.get("file", "").endswith(".json")}
        with tempfile.TemporaryDirectory() as tmp:
            folder = write_folder(tmp, bad["maps"], sorted(files - {manifest.MANIFEST}), default=bad["default"])
            self.assertEqual(bad["expected"], manifest.problems(folder))

    def test_the_default_must_be_a_station(self):
        with tempfile.TemporaryDirectory() as tmp:
            found = manifest.problems(write_folder(tmp, [ALPHA, TEST], ["Alpha.json", "test.json"], default="test"))
            self.assertEqual(['default "test" is not a station in the list'], found)


class Package(unittest.TestCase):
    def test_ships_stations_dev_maps_and_the_manifest_only(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = write_folder(tmp, [ALPHA, TEST, OLD], ["Alpha.json", "test.json"])
            data = pathlib.Path(tmp) / "Data"
            manifest.package(data, folder)
            self.assertEqual(["Alpha.json", "maps.json", manifest.UPDATER_PLACEHOLDER, "test.json"],
                             sorted(path.name for path in (data / "StationTemplates").iterdir()))

    def test_ships_the_placeholder_installed_updaters_require(self):
        # Update_SS3D.ps1 and update_ss3d.py refuse a release without StationTemplates/ministation.json, and the
        # installed copy is the one that runs, so this file is what lets every existing install update.
        for updater in ("Builds/Update_SS3D.ps1", "Builds/update_ss3d.py"):
            self.assertIn("Game/Data/StationTemplates/ministation.json",
                          (manifest.REPO / updater).read_text(encoding="utf8"), updater)
        with tempfile.TemporaryDirectory() as tmp:
            manifest.package(tmp)
            placeholder = pathlib.Path(tmp) / "StationTemplates" / manifest.UPDATER_PLACEHOLDER
            self.assertLessEqual(placeholder.stat().st_size, 4096, "MapManifest.IsPlaceholder reads up to 4 KB")
            self.assertIn('"ss3dPlaceholder"', placeholder.read_text(encoding="utf8"))

    def test_refuses_an_invalid_folder(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = write_folder(tmp, [ALPHA], ["Alpha.json", "stray.json"])
            with self.assertRaises(SystemExit):
                manifest.package(pathlib.Path(tmp) / "Data", folder)
            self.assertFalse((pathlib.Path(tmp) / "Data").exists())

    def test_the_committed_maps_package(self):
        with tempfile.TemporaryDirectory() as tmp:
            names = manifest.package(tmp)
            self.assertEqual(sorted(names), sorted(path.name for path in (pathlib.Path(tmp) / "StationTemplates").iterdir()))
            self.assertNotIn("ministation", [entry.get("id") for entry in manifest.shipped(manifest.load())])


if __name__ == "__main__":
    unittest.main()
