"""Tests for the map diff and merge tools (mapmodel, mapdiff, mapmerge, mapbase, prcheck).

Run: python3 -I -B Tools/maps/test_mapmerge.py
The history replays need the commits they name; a shallow clone skips them.
"""

import hashlib
import json
import lzma
import os
import pathlib
import re
import subprocess
import sys
import tempfile
import unittest

HERE = pathlib.Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import mapbase  # noqa: E402
import mapdiff  # noqa: E402
import mapmerge  # noqa: E402
import mapmodel  # noqa: E402
import prcheck  # noqa: E402

REPO = HERE.parents[1]
OFFICIAL = REPO / "Builds/Game/Data/StationTemplates"
TABLE = mapmodel.tables()
IDS = {asset["name"]: asset_id for asset_id, asset in TABLE.assets.items()}
SCHEMA = max(entry for entry in TABLE.introduced.values())
GIT_ENV = {**os.environ, "GIT_CONFIG_GLOBAL": os.devnull, "GIT_CONFIG_NOSYSTEM": "1",
           "GIT_AUTHOR_NAME": "t", "GIT_AUTHOR_EMAIL": "t@t", "GIT_COMMITTER_NAME": "t", "GIT_COMMITTER_EMAIL": "t@t"}


def tile(name, x, y, direction=0, **extra):
    layer = TABLE.assets[IDS[name]]["layer"]
    record = {"id": IDS[name], "tileObjectSOName": name, "origin": {"x": x % 16, "y": y % 16}, "dir": direction,
              "setup": [], "yaw": 0.0, **extra}
    key = ("tile", x, y, layer) + ((direction,) if layer in TABLE.wall_mount else ())
    return key, record


def item(name, x, z, **extra):
    record = {"id": IDS.get(name, ""), "itemName": name, "worldPosition": {"x": x, "y": 0.5, "z": z},
              "rotation": {"x": 0.0, "y": 0.0, "z": 0.0, "w": 1.0}, "setup": [], **extra}
    return ("item", TABLE.asset_of(record), round(x * 100), 50, round(z * 100)), record


def area(area_id, name, **extra):
    return ("area", area_id), {"id": area_id, "displayName": name, "parentTag": "", "ambienceProfileId": "", **extra}


def station(*entries, schema=SCHEMA, created="2026-12-01T00:00:00Z", floors=()):
    """A map file's text: a room of floor and walls at 0..5 plus entries ((key, record) pairs)."""
    elements = {("chunk", 0, 0): {"originPosition": {"x": 0.0, "y": 0.0, "z": 0.0}},
                ("field", "tilemap", "mapName"): "UnnamedMap", ("field", "areas", "authored"): True}
    for x in range(6):
        for y in range(6):
            key, record = tile("DualGridSteelWall" if x in (0, 5) or y in (0, 5) else "Plenum", x, y)
            elements[key] = record
    for key, value in floors:
        elements[key] = value
    for key, record in entries:
        elements[key] = record
    envelope = {"schemaVersion": schema, "envelopeType": "station-template", "createdAt": created, "gameVersion": "t"}
    return mapmodel.encode(envelope, ["tilemap", "areas", "spawn-points"], elements, list(elements), {})


def decode(text):
    return mapmodel.decode_text(text)


def merged(base, ours, theirs, **kwargs):
    return mapmerge.merge(decode(base), decode(ours), decode(theirs), **kwargs)


def without_room(elements):
    return {key: value for key, value in elements.items() if key[0] in ("tile", "item", "area", "floor")}


class Codec(unittest.TestCase):
    def test_every_official_map_round_trips(self):
        for path in sorted(OFFICIAL.glob("*.json")):
            if path.name == "maps.json":
                continue
            with self.subTest(path.name):
                station_map = mapmodel.decode(path)
                again = decode(mapmodel.encode(station_map.envelope, station_map.contributors, station_map.elements,
                                               list(station_map.elements), station_map.layout))
                self.assertEqual(mapmodel.content_hash(station_map), mapmodel.content_hash(again))

    def test_no_official_map_loses_a_field(self):
        # The tilemap's chunk and location records are built by hand, so a field the codec doesn't know would vanish.
        def content(text):
            chunks = {chunk["contributorId"]: json.loads(chunk["payloadJson"]) for chunk in json.loads(text)["chunks"]}
            payload = chunks[mapmodel.TILEMAP]
            refs = {ref.pop("rid"): json.dumps(ref, sort_keys=True) for ref in payload.pop("references")["RefIds"]}
            for chunk in payload["savedChunkList"]:
                chunk["savedTiles"] = sorted(refs[saved["rid"]] for saved in chunk["savedTiles"])
            payload["savedChunkList"] = [{k: v for k, v in chunk.items() if v != []} for chunk in payload["savedChunkList"]]
            return chunks

        for path in sorted(OFFICIAL.glob("*.json")):
            if path.name == "maps.json":
                continue
            with self.subTest(path.name):
                text = path.read_text(encoding="utf8")
                station_map = mapmodel.decode_text(text)
                again = mapmodel.encode(station_map.envelope, station_map.contributors, station_map.elements,
                                        list(station_map.elements), station_map.layout)
                before, after = content(text), content(again)
                self.assertEqual(before.keys(), after.keys())
                for contributor in before:
                    # Not assertEqual: its diff of a whole station takes minutes.
                    self.assertTrue(before[contributor] == after[contributor], f"{contributor} changed")

    def test_a_wall_mount_cell_keeps_each_side(self):
        text = station(tile("EmergencyBeacon", 2, 2, 0), tile("FireExtinguisherCabinet", 2, 2, 4))
        keys = [key for key in decode(text).elements if key[0] == "tile" and key[3] == "WallMountHigh"]
        self.assertEqual([("tile", 2, 2, "WallMountHigh", 0), ("tile", 2, 2, "WallMountHigh", 4)], sorted(keys))
        payload = json.loads(json.loads(text)["chunks"][0]["payloadJson"])
        cardinal = [ref for ref in payload["references"]["RefIds"] if ref["type"]["class"] == mapmodel.CARDINAL]
        self.assertEqual(1, len(cardinal), "one location record holds both sides, as TileChunk.Save writes it")

    def test_an_unknown_asset_keys_by_its_id(self):
        key, record = tile("Plenum", 3, 3)
        record = {**record, "id": "feedfacefeedfacefeedfacefeedface", "tileObjectSOName": "Gone"}
        elements = decode(station(((key[0], 3, 3, "?x"), record))).elements
        self.assertIn(("tile", 3, 3, "?feedfacefeedfacefeedfacefeedface"), elements)

    def test_a_legacy_tilemap_is_refused(self):
        with self.assertRaises(mapmodel.MapError):
            decode(json.dumps({"mapName": "old", "savedChunkList": []}))


class Diff(unittest.TestCase):
    def test_the_save_time_and_build_are_no_change(self):
        a, b = station(created="2026-01-01T00:00:00Z"), station(created="2026-02-02T00:00:00Z")
        self.assertEqual([], mapdiff.diff(decode(a), decode(b)))

    def test_a_renamed_prefab_is_no_change(self):
        key, record = tile("Firelock", 2, 2)
        renamed = {**record, "tileObjectSOName": "OldFirelockName"}
        self.assertEqual([], mapdiff.diff(decode(station((key, record))), decode(station((key, renamed)))))

    def test_an_empty_string_equals_a_missing_field(self):
        key, record = area(3, "Bar")
        self.assertEqual([], mapdiff.diff(decode(station((key, record))),
                                          decode(station((key, {**record, "beaconName": ""})))))

    def test_a_moved_item_is_one_change(self):
        old, new = station(item("Crowbar", 2.0, 2.0)), station(item("Crowbar", 3.4, 2.5))
        found = mapdiff.diff(decode(old), decode(new))
        self.assertEqual(1, len(found))
        self.assertEqual("changed", mapdiff.verb(found[0][1], found[0][2]))
        self.assertEqual("1 items changed", mapdiff.summary(found))

    def test_summary_counts_by_kind(self):
        found = mapdiff.diff(decode(station()), decode(station(tile("Firelock", 2, 2), item("Crowbar", 2, 2))))
        self.assertEqual("+1 tile objects, +1 items", mapdiff.summary(found))

    def test_an_evac_dock_is_named(self):
        self.assertEqual("evac dock", mapdiff.label(("spawn", 0, 0), {"kind": 4}))


class Merge(unittest.TestCase):
    def test_edits_in_different_rooms_combine(self):
        base = station()
        result = merged(base, station(tile("Firelock", 1, 2)), station(tile("EmergencyBeacon", 4, 4, 2)))
        self.assertTrue(result.clean)
        self.assertEqual(mapmodel.content_hash(decode(station(tile("Firelock", 1, 2), tile("EmergencyBeacon", 4, 4, 2)))),
                         mapmodel.content_hash(decode(result.text)))

    def test_the_same_change_on_both_sides_is_taken_once(self):
        edit = station(tile("Firelock", 1, 2))
        result = merged(station(), edit, edit)
        self.assertTrue(result.clean)
        self.assertEqual(mapmodel.content_hash(decode(edit)), mapmodel.content_hash(decode(result.text)))

    def test_different_changes_to_one_spot_conflict_and_take_picks_a_side(self):
        base = station(tile("Firelock", 2, 2))
        ours = station(tile("Firelock", 2, 2, 2))
        theirs = station()
        result = merged(base, ours, theirs)
        self.assertEqual(["c1"], [c.id for c in result.conflicts])
        self.assertIn(("tile", 2, 2, "Firelock"), result.elements, "the merged map keeps ours by default")
        result = merged(base, ours, theirs, takes={"c1": "theirs"})
        self.assertNotIn(("tile", 2, 2, "Firelock"), decode(result.text).elements)

    def test_records_merge_field_by_field(self):
        key, record = area(4, "Medical")
        result = merged(station((key, record)), station((key, {**record, "displayName": "Medbay"})),
                        station((key, {**record, "ambienceProfileId": "medical"})))
        self.assertTrue(result.clean)
        self.assertEqual(("Medbay", "medical"), (result.elements[key]["displayName"], result.elements[key]["ambienceProfileId"]))

    def test_one_field_both_changed_is_a_conflict_naming_it(self):
        key, record = area(4, "Medical")
        result = merged(station((key, record)), station((key, {**record, "parentTag": "Medical"})),
                        station((key, {**record, "parentTag": "Hallways", "ambienceProfileId": "medical"})))
        self.assertEqual(["parentTag"], result.conflicts[0].fields)
        self.assertEqual("medical", result.elements[key]["ambienceProfileId"], "the other fields still merge")

    def test_the_same_new_area_id_with_different_records_conflicts(self):
        result = merged(station(), station(area(9, "Bar")), station(area(9, "Brig")))
        self.assertEqual([("area", 9)], [c.key for c in result.conflicts])

    def test_an_item_one_side_removed_and_the_other_made_furniture_conflicts(self):
        crate_item = item("SupplyCrate", 2.1, 2.9)
        result = merged(station(crate_item), station(), station(tile("SupplyCrate", 2, 3)))
        self.assertEqual(1, len(result.conflicts))
        self.assertNotIn(("tile", 2, 3, "FurnitureTop"), result.elements, "ours removed it")
        result = merged(station(crate_item), station(), station(tile("SupplyCrate", 2, 3)), takes={"c1": "theirs"})
        self.assertIn(("tile", 2, 3, "FurnitureTop"), result.elements)
        self.assertNotIn(crate_item[0], result.elements)

    def test_an_untouched_item_made_furniture_just_converts(self):
        crate_item = item("SupplyCrate", 2.1, 2.9)
        result = merged(station(crate_item), station(crate_item, tile("Firelock", 1, 2)), station(tile("SupplyCrate", 2, 3)))
        self.assertTrue(result.clean)
        self.assertIn(("tile", 2, 3, "FurnitureTop"), result.elements)

    def test_a_moved_item_and_an_edit_elsewhere_combine(self):
        result = merged(station(item("Crowbar", 2.0, 2.0)), station(item("Crowbar", 3.0, 3.0)),
                        station(item("Crowbar", 2.0, 2.0), tile("Firelock", 1, 2)))
        self.assertTrue(result.clean)
        crowbars = [value for key, value in result.elements.items() if key[0] == "item"]
        self.assertEqual([3.0], [value["worldPosition"]["x"] for value in crowbars])

    def test_multi_cell_objects_that_now_overlap_are_flagged(self):
        door = "AirlockDoubleGlass"  # two cells wide: its anchor and the cell toward -x
        base = station()
        ours = station(tile(door, 3, 2))
        theirs = station(tile("DualGridSteelWall", 2, 2))
        result = merged(base, ours, theirs)
        self.assertEqual(1, len(result.overlaps))
        self.assertFalse(result.clean)

    def test_a_field_an_older_build_could_not_save_takes_the_base(self):
        paint = (("floor", 2, 2, "floorPaint"), 7)
        base = station(floors=[paint], schema=4)
        ours = station(tile("Firelock", 1, 2), schema=3)  # saved by a build before floorPaint
        result = merged(base, ours, station(floors=[paint], schema=4))
        self.assertTrue(result.clean)
        self.assertEqual(7, result.elements.get(("floor", 2, 2, "floorPaint")))
        self.assertEqual(4, json.loads(result.text)["schemaVersion"])

    def test_a_room_setting_an_older_build_could_not_save_takes_the_base(self):
        base = station(area(1, "Pod", needsNoPower=True), schema=10)
        result = merged(base, station(area(1, "Escape pod"), schema=9), base)
        self.assertTrue(result.clean)
        self.assertEqual({"displayName": "Escape pod", "needsNoPower": True},
                         {name: result.elements[("area", 1)][name] for name in ("displayName", "needsNoPower")})

    def test_a_setup_field_with_a_star_covers_every_key_it_starts(self):
        parts = {"key": "container:Parts", "json": "{}"}
        base = station(tile("SMES", 2, 2, setup=[parts]), schema=9)
        ours = station(tile("SMES", 2, 2), schema=8)  # saved by a build before the parts container
        result = merged(base, ours, station(tile("SMES", 2, 2, setup=[parts]), schema=9))
        self.assertTrue(result.clean)
        self.assertEqual([parts], result.elements[tile("SMES", 2, 2)[0]]["setup"])

    def test_the_report_names_the_spot_and_draws_it(self):
        base, ours, theirs = station(tile("Firelock", 2, 2)), station(tile("Firelock", 2, 2, 2)), station()
        result = merged(base, ours, theirs)
        text = "\n".join(mapmerge.report(result, decode(base), decode(ours), decode(theirs)))
        self.assertIn("c1: tile 2,2 Firelock", text)
        self.assertIn("[F]", text)
        self.assertIn("theirs:    nothing", text)


def git(cwd, *args, check=True):
    return subprocess.run(["git", *args], cwd=cwd, env=GIT_ENV, capture_output=True, check=check, text=True)


class GitTools(unittest.TestCase):
    """The driver, --resolve, inference and the PR check in a scratch repository."""

    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        self.root = pathlib.Path(self.dir.name)
        git(self.root, "init", "-q", "-b", "develop")
        (self.root / ".gitattributes").write_text("maps/*.json merge=ss3d-map\n")
        self.map = self.root / "maps/station.json"
        self.map.parent.mkdir()
        self.commit(station(), "base")

    def tearDown(self):
        self.dir.cleanup()

    def commit(self, text, message):
        self.map.write_text(text, encoding="utf8")
        git(self.root, "add", "-A")
        git(self.root, "commit", "-q", "-m", message)
        return git(self.root, "rev-parse", "HEAD").stdout.strip()

    def merge(self, branch):
        driver = f'"{sys.executable}" -I -B "{HERE / "mapmerge.py"}" --driver %O %A %B %P'
        return git(self.root, "-c", f"merge.ss3d-map.driver={driver}", "merge", "-q", "--no-edit", branch, check=False)

    def test_git_merges_edits_in_different_rooms(self):
        git(self.root, "checkout", "-q", "-b", "feature")
        self.commit(station(tile("Firelock", 1, 2)), "firelock")
        git(self.root, "checkout", "-q", "develop")
        self.commit(station(tile("EmergencyBeacon", 4, 4, 2)), "beacon")
        self.assertEqual(0, self.merge("feature").returncode)
        elements = mapmodel.decode(self.map).elements
        self.assertIn(("tile", 1, 2, "Firelock"), elements)
        self.assertIn(("tile", 4, 4, "WallMountHigh", 2), elements)

    def test_a_conflict_leaves_the_file_conflicted_with_a_report_and_resolve_finishes_it(self):
        self.commit(station(tile("Firelock", 2, 2)), "firelock")
        git(self.root, "checkout", "-q", "-b", "feature")
        self.commit(station(tile("Firelock", 2, 2, 2)), "turn it")
        git(self.root, "checkout", "-q", "develop")
        self.commit(station(), "remove it")
        self.assertNotEqual(0, self.merge("feature").returncode)
        self.assertIn("UU maps/station.json", git(self.root, "status", "--porcelain").stdout)
        self.assertIn("c1: tile 2,2 Firelock", (self.root / "maps/station.json.conflicts.txt").read_text())

        resolved = subprocess.run([sys.executable, "-I", "-B", str(HERE / "mapmerge.py"), "--resolve", "maps/station.json",
                                   "--take", "c1=theirs"], cwd=self.root, env=GIT_ENV, capture_output=True, text=True)
        self.assertEqual(0, resolved.returncode, resolved.stderr)
        self.assertIn("M  maps/station.json", git(self.root, "status", "--porcelain").stdout)
        self.assertIn(("tile", 2, 2, "Firelock"), mapmodel.decode(self.map).elements)
        self.assertFalse((self.root / "maps/station.json.conflicts.txt").exists())

    def test_inference_picks_the_closest_revision_and_lineage_wins(self):
        first = self.commit(station(tile("Firelock", 1, 2)), "one")
        self.commit(station(tile("Firelock", 1, 2), tile("Firelock", 4, 2), tile("Firelock", 4, 3)), "two")
        copy = decode(station(tile("Firelock", 1, 2), item("Crowbar", 2, 2)))
        commit, _, how, _ = mapbase.infer(copy, "maps/station.json", cwd=self.root)
        self.assertEqual((first, "inferred"), (commit, how))

        base_bytes = git(self.root, "show", "HEAD~2:maps/station.json").stdout.encode("utf8")
        copy.elements[("chunk-raw", "lineage")] = {"baseId": "station", "baseSha256": hashlib.sha256(base_bytes).hexdigest()}
        commit, _, how, _ = mapbase.infer(copy, "maps/station.json", cwd=self.root)
        self.assertEqual((git(self.root, "rev-parse", "HEAD~2").stdout.strip(), "lineage"), (commit, how))

    def test_the_pr_check_fails_a_stale_copy_and_lists_what_it_undoes(self):
        old = self.commit(station(tile("Firelock", 1, 2)), "before")
        self.commit(station(tile("Firelock", 1, 2), tile("EmergencyBeacon", 4, 4, 2), tile("Firelock", 4, 2)), "upstream")
        git(self.root, "checkout", "-q", "-b", "feature")
        stale = station(tile("Firelock", 1, 2), item("Crowbar", 2, 2))  # the copy saved before "upstream"
        self.commit(stale, "paste my copy")
        out = self.root / "comment.md"
        cwd = os.getcwd()
        try:
            os.chdir(self.root)
            prcheck.FOLDER, mapbase.REPO = "maps", self.root
            status = prcheck.main(["--base", "develop", "--head", "feature", "--out", str(out)])
        finally:
            os.chdir(cwd)
            prcheck.FOLDER, mapbase.REPO = "Builds/Game/Data/StationTemplates", REPO
        text = out.read_text()
        self.assertEqual(1, status, text)
        self.assertIn("Stale copy", text)
        self.assertIn(old[:7], text)
        self.assertIn("undoes 2 changes", text)
        self.assertIn("tile 4,4 WallMountHigh E: EmergencyBeacon -> nothing", text)


def has(*commits):
    return all(subprocess.run(["git", "cat-file", "-e", f"{commit}^{{commit}}"], cwd=REPO, capture_output=True).returncode == 0
               for commit in commits)


def at(commit, path):
    return decode(subprocess.run(["git", "show", f"{commit}:{path}"], cwd=REPO, capture_output=True, check=True).stdout.decode("utf8"))


@unittest.skipUnless(has("e3aaf812d", "866b4c274", "f10f80ef1", "87cc21297", "7bcb2bf18"),
                     "needs the map history (a full clone)")
class HistoryReplay(unittest.TestCase):
    """The Phase 3 done-when checks, on reconciles people did by hand."""

    def test_e3aaf812d_reconcile_comes_out_the_same(self):
        # The owner's upload converted to dual-grid walls (the reconcile's input, never committed), its base inferred
        # from git, then merged with upstream's firelocks, beacons and cabinets.
        owner = decode(lzma.decompress((HERE / "testdata/e3aaf812d-owner-copy.json.xz").read_bytes()).decode("utf8"))
        path = "Builds/Game/Data/StationTemplates/Firststation-dualgrid.json"
        commit, _, how, _ = mapbase.infer(owner, path, "e3aaf812d^")
        self.assertEqual(at("866b4c274", path).elements, at(commit, path).elements)
        result = mapmerge.merge(at(commit, path), owner, at("e3aaf812d^", path))
        self.assertTrue(result.clean)
        self.assertEqual(101, len(result.changed_theirs))
        self.assertEqual([], mapdiff.diff(at("e3aaf812d", "Builds/Game/Data/StationTemplates/Firststation.json"),
                                          decode(result.text)))

    def test_feature_branches_that_touched_different_rooms_merge_with_no_hand_edits(self):
        for merge_commit in ("87cc21297", "7bcb2bf18"):
            for name in ("Firststation", "classic-ministation"):
                with self.subTest(merge_commit=merge_commit, map=name):
                    path = f"Builds/Game/Data/StationTemplates/{name}.json"
                    parents = subprocess.run(["git", "rev-parse", f"{merge_commit}^1", f"{merge_commit}^2"], cwd=REPO,
                                             capture_output=True, check=True, text=True).stdout.split()
                    base = subprocess.run(["git", "merge-base", *parents], cwd=REPO, capture_output=True, check=True,
                                          text=True).stdout.strip()
                    result = mapmerge.merge(at(base, path), at(parents[0], path), at(parents[1], path))
                    self.assertTrue(result.clean)
                    self.assertEqual([], mapdiff.diff(at(merge_commit, path), decode(result.text)))


class Tables(unittest.TestCase):
    """The generated tables against the C# they come from (the EditMode test MapToolTablesTests checks all of it)."""

    def test_layers_are_the_tile_layer_enum_in_order(self):
        source = (REPO / "Assets/Scripts/SS3D/Systems/Tile/Enums/TileLayer.cs").read_text(encoding="utf8")
        body = re.sub(r"///.*", "", source[source.index("enum TileLayer"):])
        self.assertEqual(re.findall(r"^\s*(\w+),", body, re.M), TABLE.layers)

    def test_schema_fields_end_at_the_current_version(self):
        source = (REPO / "Assets/Scripts/SS3D/Data/Persistence/PersistenceEnvelope.cs").read_text(encoding="utf8")
        current = int(re.search(r"CurrentSchemaVersion\s*=\s*(\d+)", source).group(1))
        versions = [entry["version"] for entry in json.loads(mapmodel.SCHEMA_FIELDS.read_text())["versions"]]
        self.assertEqual(list(range(2, current + 1)), versions)


if __name__ == "__main__":
    unittest.main()
