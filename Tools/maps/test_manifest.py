"""Tests for manifest.py: the committed map list is valid, and a release ships exactly its stations and dev maps.

Run: python3 -I -B Tools/maps/test_manifest.py
"""
import hashlib
import json
import pathlib
import subprocess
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
    def test_ships_stations_and_dev_maps_to_the_official_folder(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = write_folder(tmp, [ALPHA, TEST, OLD], ["Alpha.json", "test.json"])
            data = pathlib.Path(tmp) / "Data"
            manifest.package(data, folder)
            self.assertEqual(["Alpha.json", "official.json", "test.json"],
                             sorted(path.name for path in (data / "Maps/Official").iterdir()))
            self.assertEqual([manifest.UPDATER_PLACEHOLDER], [path.name for path in (data / "StationTemplates").iterdir()],
                             "the user folder holds only the placeholder")
            official = json.loads((data / "Maps/Official/official.json").read_text(encoding="utf8"))
            alpha = next(entry for entry in official["maps"] if entry["id"] == "alpha")
            self.assertEqual(hashlib.sha256(b"{}").hexdigest(), alpha["sha256"])
            self.assertIn(alpha["sha256"], alpha["revisions"], "the shipped file is a known revision")
            self.assertEqual("alpha", official["default"])

    def test_ships_the_official_templates_beside_the_maps(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = write_folder(tmp, [ALPHA], ["Alpha.json"])
            (folder.parent / manifest.TEMPLATES_DIR).mkdir()
            (folder.parent / manifest.TEMPLATES_DIR / "Escape Shuttle.json").write_text("{}", encoding="utf8")
            data = pathlib.Path(tmp) / "Data"
            self.assertIn("Maps/Official/Templates/Escape Shuttle.json", manifest.package(data, folder))
            self.assertTrue((data / "Maps/Official/Templates/Escape Shuttle.json").is_file())

    def test_official_json_lists_every_revision_git_has_retired_maps_included(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = pathlib.Path(tmp)
            run = lambda *args: subprocess.run(["git", "-C", tmp, *args], check=True, capture_output=True)
            run("init", "-q")
            run("config", "user.email", "t@example.com")
            run("config", "user.name", "t")
            templates, legacy = root / "Data/StationTemplates", root / "Data/Tilemaps"
            templates.mkdir(parents=True)
            legacy.mkdir()
            (templates / manifest.MANIFEST).write_text(json.dumps({"default": "alpha", "maps": [ALPHA, OLD]}))
            for text in ("first", "second"):
                (templates / "Alpha.json").write_text(text)
                (legacy / "old.json").write_text("old " + text)
                run("add", "-A")
                run("commit", "-qm", text)
            (legacy / "old.json").unlink()
            run("commit", "-qam", "retire old")

            found = manifest.revisions(manifest.load(templates), templates)
            digest = lambda text: hashlib.sha256(text.encode()).hexdigest()
            self.assertEqual(sorted([digest("first"), digest("second")]), found["alpha"])
            self.assertEqual(sorted([digest("old first"), digest("old second")]), found["old"])

    def test_ships_the_placeholder_installed_updaters_require(self):
        # Updaters released before Maps/Official refuse a release without StationTemplates/ministation.json, and the
        # installed copy is the one that runs, so this file is what lets every existing install update.
        with tempfile.TemporaryDirectory() as tmp:
            manifest.package(tmp)
            placeholder = pathlib.Path(tmp) / manifest.USER_DIR / manifest.UPDATER_PLACEHOLDER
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
            self.assertEqual(sorted(names), sorted(path.relative_to(tmp).as_posix()
                                                   for path in pathlib.Path(tmp).rglob("*") if path.is_file()))
            self.assertNotIn("ministation", [entry.get("id") for entry in manifest.shipped(manifest.load())])


if __name__ == "__main__":
    unittest.main()
