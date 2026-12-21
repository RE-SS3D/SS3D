"""Tests for the map submission pipeline (submit.py) and its issue form.

Run: python3 -I -B Tools/maps/test_submit.py
"""

import contextlib
import hashlib
import io
import json
import pathlib
import re
import sys
import tempfile
import unittest
import zipfile

HERE = pathlib.Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import manifest as maplist  # noqa: E402
import mapbase  # noqa: E402
import mapmodel  # noqa: E402
import submit  # noqa: E402
from test_mapmerge import REPO, area, git, item, station, tile  # noqa: E402

MANIFEST = {"default": "station", "maps": [
    {"id": "station", "file": "Station.json", "name": "Test Station", "class": "station"},
    {"id": "old", "class": "retired"},
]}
# The Mapper's guide: the reply speaks of "your changes" and "changes made since you started", never Git.
GIT_WORDS = re.compile(r"\b(base|rebase|ours|theirs|commit|branch|git|upstream|merge-base|conflict)\b", re.IGNORECASE)


def zipped(text, name="Station"):
    buffer = io.BytesIO()
    with zipfile.ZipFile(buffer, "w") as archive:
        archive.writestr(f"{name}.json", text)
    return buffer.getvalue()


def chunks(text):
    return {chunk["contributorId"]: chunk["payloadJson"] for chunk in json.loads(text)["chunks"]}


def unzipped(data):
    with zipfile.ZipFile(io.BytesIO(data)) as archive:
        return archive.read(archive.namelist()[0]).decode("utf8")


class Repo(unittest.TestCase):
    """A scratch repository holding maps.json and one official map, with submit.py pointed at it."""

    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        self.root = pathlib.Path(self.dir.name)
        git(self.root, "init", "-q", "-b", "develop")
        self.folder = self.root / "maps"
        self.folder.mkdir()
        (self.folder / "maps.json").write_text(
            '{\n  "default": "station",\n  "maps": [\n'
            '    { "id": "station", "file": "Station.json", "name": "Test Station", "class": "station" },\n'
            '    { "id": "old", "class": "retired" }\n  ]\n}\n', encoding="utf8")
        self.started = self.commit(station(area(1, "Bar")), "base")
        self.patch = contextlib.ExitStack()
        for module, name, value in ((submit, "REPO", self.root), (mapbase, "REPO", self.root),
                                    (submit, "FOLDER", "maps"), (submit, "MANIFEST_PATH", "maps/maps.json")):
            self.patch.callback(setattr, module, name, getattr(module, name))
            setattr(module, name, value)

    def tearDown(self):
        self.patch.close()
        self.dir.cleanup()

    def commit(self, text, message):
        (self.folder / "Station.json").write_text(text, encoding="utf8")
        git(self.root, "add", "-A")
        git(self.root, "commit", "-q", "-m", message)
        return git(self.root, "rev-parse", "HEAD").stdout.strip()

    def submit(self, text, **kwargs):
        try:
            return submit.submit(zipped(text), "Station.zip", "develop", **kwargs)
        except submit.Rejected as error:
            return submit.rejected(str(error))

    def assert_plain(self, result):
        words = GIT_WORDS.findall(result.reply)
        self.assertEqual([], words, result.reply)


class Pipeline(Repo):
    def test_a_copy_from_an_older_version_merges_cleanly_into_a_pr(self):
        self.commit(station(area(1, "Bar"), tile("Firelock", 4, 2)), "a firelock lands after the mapper started")
        result = self.submit(station(area(1, "Bar"), item("Crowbar", 2, 2)), choice="Test Station")
        self.assertEqual("clean", result.status, result.reply)
        self.assert_plain(result)
        merged = mapmodel.decode_text(result.files["maps/Station.json"].decode("utf8")).elements
        self.assertIn(("tile", 4, 2, "Firelock"), merged)
        self.assertIn(("item", mapmodel.tables().asset_of(item("Crowbar", 2, 2)[1]), 200, 50, 200), merged)
        self.assertIn("+1 items", result.reply)
        self.assertIn(self.started[:10], result.pr_body)

    def test_spots_both_changed_come_back_as_a_loadable_map_listing_them(self):
        self.commit(station(area(1, "Bar"), tile("Firelock", 2, 2)), "firelock")
        # The beacon keeps inference from mistaking the current version for the one the mapper started from.
        current = self.commit(station(area(1, "Bar"), tile("Firelock", 2, 2, 2), tile("EmergencyBeacon", 4, 4, 2)),
                              "turned east")
        mapper = station(area(1, "Bar"), tile("Firelock", 2, 2, 4), item("Crowbar", 3, 3))
        result = self.submit(mapper, choice="Test Station")
        self.assertEqual("conflicts", result.status, result.reply)
        self.assert_plain(result)
        self.assertIn("Spot 1: at 2, 2", result.reply)
        self.assertIn("Yours: Firelock (facing south)", result.reply)
        self.assertIn("Now: Firelock (facing east)", result.reply)
        self.assertEqual({}, result.files, "no PR while a spot is open")

        name, data = result.download
        self.assertEqual("Station merged.zip", name)
        text = unzipped(data)
        found = chunks(text)
        spot = json.loads(found[submit.CONFLICTS])["spots"][0]
        self.assertEqual((2, 2, True), (spot["x"], spot["z"], spot["hasCell"]))
        current_bytes = (self.folder / "Station.json").read_bytes()
        self.assertEqual(hashlib.sha256(current_bytes).hexdigest(), json.loads(found["lineage"])["baseSha256"])
        merged = mapmodel.decode_text(text).elements
        self.assertEqual(2, merged[("tile", 2, 2, "Firelock")]["dir"], "the map keeps the current version")
        self.assertEqual(current, git(self.root, "rev-parse", "HEAD").stdout.strip())

        again = self.submit(text)
        self.assertEqual("clean", again.status, again.reply)
        official = again.files["maps/Station.json"].decode("utf8")
        self.assertNotIn(submit.CONFLICTS, chunks(official))
        self.assertNotIn("lineage", chunks(official))

    def test_a_maintainer_can_pick_a_side_per_spot(self):
        self.commit(station(area(1, "Bar"), tile("Firelock", 2, 2)), "firelock")
        self.commit(station(area(1, "Bar"), tile("Firelock", 2, 2, 2)), "turned east")
        mapper = station(area(1, "Bar"), tile("Firelock", 2, 2, 4))
        self.started = None
        result = self.submit(mapper, choice="Test Station", takes={"c1": "yours"})
        self.assertEqual("clean", result.status, result.reply)
        merged = mapmodel.decode_text(result.files["maps/Station.json"].decode("utf8")).elements
        self.assertEqual(4, merged[("tile", 2, 2, "Firelock")]["dir"])
        self.assertIn("c1=yours", result.pr_body)

    def test_a_new_map_becomes_a_dev_map(self):
        result = self.submit(station(tile("Firelock", 2, 2)), new_name="Cargo Outpost")
        self.assertEqual("clean", result.status, result.reply)
        self.assert_plain(result)
        listed = json.loads(result.files["maps/maps.json"])
        self.assertEqual({"id": "cargo-outpost", "file": "cargo-outpost.json", "name": "Cargo Outpost", "class": "dev"},
                         listed["maps"][1])
        self.assertIn("maps/cargo-outpost.json", result.files)

    def test_rejections_say_what_to_do(self):
        cases = {
            "not a zip": (b"hello", "isn't a zip"),
            "empty zip": (None, "no map in it"),
            "two maps": (None, "holds 2 maps"),
            "not a map": (zipped('{"mapName": "legacy"}'), "can't be read"),
            "no changes": (zipped(station(area(1, "Bar"))), "no changes"),
            "taken name": (None, "already a map called"),
            "unknown map": (None, "isn't one of the official maps"),
        }
        buffer = io.BytesIO()
        with zipfile.ZipFile(buffer, "w") as archive:
            archive.writestr("a.json", station())
            archive.writestr("b.json", station())
        cases["two maps"] = (buffer.getvalue(), cases["two maps"][1])
        buffer = io.BytesIO()
        with zipfile.ZipFile(buffer, "w") as archive:
            archive.writestr("notes.txt", "my map")
        cases["empty zip"] = (buffer.getvalue(), cases["empty zip"][1])
        for case, (data, expected) in cases.items():
            with self.subTest(case):
                kwargs = {"new_name": "Test Station"} if case == "taken name" else \
                    {"choice": "Moon Station"} if case == "unknown map" else {"choice": "Test Station"}
                data = data if data is not None else zipped(station(tile("Firelock", 2, 2)))
                try:
                    result = submit.submit(data, "Station.zip", "develop", **kwargs)
                except submit.Rejected as error:
                    result = submit.rejected(str(error))
                self.assertEqual("rejected", result.status, result.reply)
                self.assertIn(expected, result.reply)
                self.assert_plain(result)


class Choosing(unittest.TestCase):
    def copy_with(self, lineage=None):
        copy = mapmodel.decode_text(station())
        if lineage:
            copy.elements[("chunk-raw", "lineage")] = {"baseId": lineage}
        return copy

    def test_the_lineage_overrules_the_form_and_says_so(self):
        manifest = {"maps": MANIFEST["maps"] + [{"id": "other", "file": "o.json", "name": "Other", "class": "dev"}]}
        entry, note = submit.choose_map(self.copy_with("station"), manifest, "Other")
        self.assertEqual("station", entry["id"])
        self.assertIn('was made from "Test Station"', note)

    def test_a_copy_of_a_retired_map_must_come_as_a_new_map(self):
        with self.assertRaises(submit.Rejected):
            submit.choose_map(self.copy_with("old"), MANIFEST, "")
        self.assertEqual((None, ""), submit.choose_map(self.copy_with("old"), MANIFEST, submit.NEW_MAP))

    def test_without_lineage_or_choice_the_file_name_decides(self):
        self.assertEqual("station", submit.choose_map(self.copy_with(), MANIFEST, "", "Station")[0]["id"])
        with self.assertRaises(submit.Rejected):
            submit.choose_map(self.copy_with(), MANIFEST, "", "my map")


class IssueForm(unittest.TestCase):
    FORM = REPO / submit.FORM

    def test_the_form_lists_the_shipped_maps_and_a_new_map(self):
        text = self.FORM.read_text(encoding="utf8")
        options = re.search(r"label: Which map did you build on\?.*?options:\n((?:[ ]+- [^\n]*\n)+)", text, re.S).group(1)
        names = [line.strip()[2:] for line in options.splitlines()]
        shipped = [entry["name"] for entry in maplist.shipped(maplist.load())]
        self.assertEqual(shipped + [submit.NEW_MAP], names, "keep the form's options in step with maps.json")

    def test_the_form_has_the_labels_submit_reads(self):
        text = self.FORM.read_text(encoding="utf8")
        for label in (submit.FORM_MAP, submit.FORM_NAME, submit.FORM_CHANGES, submit.FORM_FILE):
            self.assertIn(f"label: {label}\n", text)

    def test_a_rendered_form_parses_and_the_newest_zip_is_found(self):
        body = ("### Which map did you build on?\n\nFirststation\n\n### Name of your new map\n\n_No response_\n\n"
                "### What did you change?\n\nBigger medbay\n\n### Your map\n\n"
                "[Firststation.zip](https://github.com/user-attachments/files/123/Firststation.zip)\n")
        form = submit.parse_form(body)
        self.assertEqual("Firststation", form[submit.FORM_MAP])
        self.assertEqual("", form[submit.FORM_NAME])
        self.assertEqual(["https://github.com/user-attachments/files/123/Firststation.zip"], submit.attachments(body))


class OfficialMaps(unittest.TestCase):
    def test_no_official_map_carries_a_lineage_or_a_spot_list(self):
        for path in sorted(maplist.OFFICIAL.glob("*.json")):
            if path.name == maplist.MANIFEST:
                continue
            try:
                found = chunks(path.read_text(encoding="utf8"))
            except (KeyError, ValueError):
                continue  # the updater placeholder
            with self.subTest(path.name):
                self.assertFalse(set(found) & set(submit.DROPPED), "an official file never records these")


if __name__ == "__main__":
    unittest.main()
