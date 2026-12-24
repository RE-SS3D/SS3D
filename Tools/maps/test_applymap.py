"""Tests for putting a mapper's zip into the checkout (applymap.py).

Run: python3 -I -B Tools/maps/test_applymap.py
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
import applymap  # noqa: E402
import asset_ids  # noqa: E402
import manifest as maplist  # noqa: E402
import mapbase  # noqa: E402
import mapmodel  # noqa: E402
from test_mapmerge import area, git, item, station, tile  # noqa: E402

ENTRIES = [
    {"id": "station", "file": "Station.json", "name": "Test Station", "class": "station"},
    {"id": "old", "class": "retired"},
]
# The message for the mapper never uses Git words.
GIT_WORDS = re.compile(r"\b(base|rebase|ours|theirs|commit|branch|git|upstream|merge-base|conflict)\b", re.IGNORECASE)


ID = {name: tile(name, 0, 0)[1]["id"] for name in ("Firelock", "EmergencyBeacon", "Plenum", "DualGridSteelWall")}
ID["Crowbar"] = "crowbar-id"
ASSETS = applymap.Assets({name.lower(): (name, asset_id) for name, asset_id in ID.items()},
                         {"OldFirelock": "Firelock"})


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
    """A scratch repository holding maps.json and one official map, with applymap.py pointed at it."""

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
        for module, name, value in ((applymap, "REPO", self.root), (mapbase, "REPO", self.root),
                                    (applymap, "FOLDER", "maps")):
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

    def apply(self, text, file_name="Station.zip", **kwargs):
        return applymap.apply(zipped(text), file_name, assets=ASSETS, **kwargs)

    def elements(self, result, file_name="Station.json"):
        return mapmodel.decode_text(result.files[f"maps/{file_name}"].decode("utf8")).elements


class Applying(Repo):
    def test_a_copy_from_an_older_version_keeps_what_changed_since(self):
        self.commit(station(area(1, "Bar"), tile("Firelock", 4, 2)), "a firelock lands after the mapper started")
        result = self.apply(station(area(1, "Bar"), item("Crowbar", 2, 2)))
        self.assertEqual("updated", result.status)
        merged = self.elements(result)
        self.assertIn(("tile", 4, 2, "Firelock"), merged)
        self.assertEqual(["crowbar-id"], [value["id"] for key, value in merged.items() if key[0] == "item"])
        self.assertIn("+1 items", result.summary)
        self.assertIn(self.started[:10], result.notes[0])

    def test_uncommitted_edits_are_kept_so_zips_can_follow_each_other(self):
        first = self.apply(station(area(1, "Bar"), tile("Firelock", 4, 2)))
        applymap.write(first, self.root)
        second = self.elements(self.apply(station(area(1, "Bar"), tile("Firelock", 8, 8))))
        self.assertIn(("tile", 4, 2, "Firelock"), second)
        self.assertIn(("tile", 8, 8, "Firelock"), second)

    def turned_both_ways(self):
        self.commit(station(area(1, "Bar"), tile("Firelock", 2, 2)), "firelock")
        # The beacon keeps inference from mistaking the current version for the one the mapper started from.
        self.commit(station(area(1, "Bar"), tile("Firelock", 2, 2, 2), tile("EmergencyBeacon", 4, 4, 2)),
                    "turned east")
        return station(area(1, "Bar"), tile("Firelock", 2, 2, 4), item("Crowbar", 3, 3))

    def test_spots_both_changed_make_a_map_for_the_mapper_and_leave_the_checkout_alone(self):
        result = self.apply(self.turned_both_ways())
        self.assertEqual("spots", result.status)
        self.assertEqual({}, result.files)
        self.assertEqual("Spot 1: at 2, 2", result.spots[0].title)
        self.assertIn("The mapper: Firelock (facing south)", result.spots[0].facts)
        self.assertIn("Now: Firelock (facing east)", result.spots[0].facts)
        self.assertIn("Spot 1: at 2, 2", result.message)
        self.assertEqual([], GIT_WORDS.findall(result.message))

        name, data = result.download
        self.assertEqual("Station merged.zip", name)
        text = unzipped(data)
        found = chunks(text)
        spot = json.loads(found[applymap.CONFLICTS])["spots"][0]
        self.assertEqual((2, 2, True), (spot["x"], spot["z"], spot["hasCell"]))
        self.assertIn("Yours: Firelock (facing south)", spot["body"])
        current_bytes = (self.folder / "Station.json").read_bytes()
        self.assertEqual(hashlib.sha256(current_bytes).hexdigest(), json.loads(found["lineage"])["baseSha256"])
        self.assertEqual(2, mapmodel.decode_text(text).elements[("tile", 2, 2, "Firelock")]["dir"],
                         "the map keeps the current version")

        again = self.apply(text, "Station merged.zip")
        self.assertEqual("updated", again.status)
        official = chunks(again.files["maps/Station.json"].decode("utf8"))
        self.assertFalse(set(official) & set(applymap.DROPPED))

    def test_a_side_can_be_picked_per_spot(self):
        mapper = self.turned_both_ways()
        for takes, facing in (({"c1": "mapper"}, 4), ({"c1": "current"}, 2), ({"all": "mapper"}, 4)):
            with self.subTest(takes):
                result = self.apply(mapper, takes=takes)
                self.assertEqual("updated", result.status)
                self.assertEqual(facing, self.elements(result)[("tile", 2, 2, "Firelock")]["dir"])
        with self.assertRaisesRegex(applymap.Failed, "No spot is called c7"):
            self.apply(mapper, takes={"c7": "mapper"})

    def test_a_merged_zip_never_replaces_a_file(self):
        result = self.apply(self.turned_both_ways())
        paths = [applymap.write(result, self.root / "out").name for _ in range(2)]
        self.assertEqual(["Station merged.zip", "Station merged (2).zip"], paths)

    def test_a_copy_of_a_version_only_another_branch_has_asks_for_an_update(self):
        git(self.root, "checkout", "-q", "-b", "newer")
        newer = station(area(1, "Bar"), tile("Firelock", 4, 2))
        self.commit(newer, "newer")
        git(self.root, "checkout", "-q", "develop")
        lineage = {"baseId": "station", "baseSha256": hashlib.sha256(newer.encode("utf8")).hexdigest()}
        copy = applymap.with_chunks(station(area(1, "Bar"), tile("Firelock", 4, 2), tile("Firelock", 8, 8)),
                                    add={"lineage": lineage})
        with self.assertRaisesRegex(applymap.Failed, "Update your checkout"):
            self.apply(copy)

    def test_a_new_map_becomes_a_dev_map(self):
        result = self.apply(station(tile("Firelock", 2, 2)), new_name="Cargo Outpost")
        self.assertEqual("updated", result.status)
        listed = json.loads(result.files["maps/maps.json"])
        self.assertEqual({"id": "cargo-outpost", "file": "cargo-outpost.json", "name": "Cargo Outpost", "class": "dev"},
                         listed["maps"][1])
        saved = json.loads(result.files["maps/cargo-outpost.json"])
        self.assertEqual(asset_ids.SCHEMA_VERSION, saved["schemaVersion"])

    def test_refusals_say_what_to_do(self):
        def archive(**files):
            buffer = io.BytesIO()
            with zipfile.ZipFile(buffer, "w") as zipped_files:
                for name, text in files.items():
                    zipped_files.writestr(name.replace("_", "."), text)
            return buffer.getvalue()

        changed = zipped(station(tile("Firelock", 2, 2)))
        newer = json.loads(station(tile("Firelock", 2, 2)))
        newer["schemaVersion"] = asset_ids.SCHEMA_VERSION + 1
        header = {"schemaVersion": asset_ids.SCHEMA_VERSION, "envelopeType": "station-template"}
        empty = mapmodel.encode(header, ["tilemap"], {}, [], {})
        cases = (
            (b"hello", {}, "isn't a zip"),
            (archive(notes_txt="my map"), {}, "has no map in it"),
            (archive(a_json=station(), b_json=station()), {}, "holds 2 maps"),
            (zipped('{"mapName": "legacy"}'), {}, "click Save & Export"),
            (zipped(json.dumps(newer)), {}, "newer version of the game"),
            (zipped(empty), {}, "is empty"),
            (zipped(station(area(1, "Bar"))), {}, "no changes"),
            (changed, {"new_name": "Test Station"}, "already a map called"),
            (changed, {"choice": "Moon Station"}, "isn't an official map"),
        )
        for data, kwargs, expected in cases:
            with self.subTest(expected), self.assertRaises(applymap.Failed) as caught:
                applymap.apply(data, "Station.zip", assets=ASSETS, **kwargs)
            self.assertIn(expected, str(caught.exception))


class OlderMaps(unittest.TestCase):
    """Objects are found by id, then by name through the renames, as the game finds them."""

    def upgraded(self, *records):
        text, lost = applymap.upgrade(station(*records), ASSETS)
        return text, mapmodel.decode_text(text).elements, lost

    def test_a_renamed_object_and_one_without_an_id_get_todays_id_and_name(self):
        self.assertEqual(("Firelock", ID["Firelock"]), ASSETS.resolve("", "firelock"))
        self.assertEqual(("Firelock", ID["Firelock"]), ASSETS.resolve("", "OldFirelock"))
        self.assertEqual(("Firelock", ID["Firelock"]), ASSETS.resolve(ID["Firelock"], "Whatever"))
        self.assertIsNone(ASSETS.resolve("gone", "Gone"))

    def test_an_object_this_version_lacks_is_left_out_and_named(self):
        gone = item("Crowbar", 3, 3)
        gone[1].update({"id": "gone", "itemName": "SyndicateHardsuitHelmet"})
        _, elements, lost = self.upgraded(tile("Firelock", 2, 2), gone)
        self.assertEqual({"SyndicateHardsuitHelmet": 1}, dict(lost))
        self.assertFalse([key for key in elements if key[0] == "item"])
        self.assertIn(("tile", 2, 2, "Firelock"), elements)
        self.assertIn("SyndicateHardsuitHelmet (1)", applymap.lost_notes(lost)[0])

    def test_a_cell_left_without_objects_goes_too(self):
        gone = tile("Firelock", 2, 2)
        gone[1].update({"id": "gone", "tileObjectSOName": "Gone"})
        text, elements, lost = self.upgraded(gone, tile("Firelock", 4, 2))
        self.assertEqual({"Gone": 1}, dict(lost))
        self.assertIn(("tile", 4, 2, "Firelock"), elements)
        self.assertFalse([key for key in elements if key[:3] == ("tile", 2, 2) and key[3] != "Plenum"])
        self.assertNotIn("Gone", text)

    def test_todays_official_maps_need_no_upgrade(self):
        assets = applymap.Assets()
        self.assertEqual("AssemblyFrame", assets.renames["machineframe"])
        for entry in maplist.shipped(maplist.load()):
            text = (maplist.OFFICIAL / entry["file"]).read_text(encoding="utf8")
            with self.subTest(entry["id"]):
                upgraded, lost = applymap.upgrade(text, assets)
                self.assertFalse(lost)
                self.assertEqual(mapmodel.decode_text(text).elements, mapmodel.decode_text(upgraded).elements)


class Choosing(unittest.TestCase):
    def copy_with(self, lineage=None):
        copy = mapmodel.decode_text(station())
        if lineage:
            copy.elements[("chunk-raw", "lineage")] = {"baseId": lineage}
        return copy

    def test_the_lineage_beats_the_file_name_and_a_choice_beats_both(self):
        entries = ENTRIES + [{"id": "other", "file": "o.json", "name": "Other", "class": "dev"}]
        self.assertEqual("station", applymap.choose_map(self.copy_with("station"), entries, "", "Other")["id"])
        self.assertEqual("other", applymap.choose_map(self.copy_with("station"), entries, "Other", "")["id"])

    def test_a_copy_of_a_retired_map_must_come_as_a_new_map(self):
        with self.assertRaisesRegex(applymap.ChooseMap, "as a new map"):
            applymap.choose_map(self.copy_with("old"), ENTRIES)

    def test_without_lineage_the_file_name_decides(self):
        self.assertEqual("station", applymap.choose_map(self.copy_with(), ENTRIES, "", "Station")["id"])
        with self.assertRaises(applymap.ChooseMap):
            applymap.choose_map(self.copy_with(), ENTRIES, "", "my map")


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
                self.assertFalse(set(found) & set(applymap.DROPPED), "an official file never records these")


if __name__ == "__main__":
    unittest.main()
