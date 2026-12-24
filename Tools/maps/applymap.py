#!/usr/bin/env python3
"""A map a mapper shared (the editor's Save & Export zip), put into this checkout.

    applymap.py SOURCE [--map ID | --new NAME] [--take c1=mapper|current ... | --take all=mapper|current]
                [--out DIR] [--json]

SOURCE is the zip, or the map .json in it. In Unity, SS3D > Maps > Update Map From Zip runs this on a dropped file.

1. Pick the official map it builds on: the one its lineage names (a copy saved since official maps became read-only),
   else --map, else its file name. --new NAME adds it as a new `dev` map instead.
2. Find the revision the mapper started from (mapbase: by lineage, else inference) and merge their changes onto the
   map in the working tree, uncommitted edits included. Nobody has to know how old the copy is.
3. Bring an older map up to date the way the game does on load: each object by its prefab id, else by its name
   through RenamedTileObjects. An object this version no longer has is left out and listed.
4. Write the official map's file, and maps.json for a new map. Look at it in the game, then commit as usual.

Where the mapper and someone else changed the same spot, nothing in the checkout changes. Either pick a side per spot
with --take (the ids are in the output), or send the mapper the merged zip written beside SOURCE (or to --out) with
the message printed: its `map-conflicts` chunk makes the editor's Map Check list the spots (SubmissionSpots.cs), and
the map they send back goes in the same way. An overlap can't be picked, only fixed in the editor.

Exit status: 0 the map is updated, 1 spots to settle, 2 nothing done. The message for the mapper never uses Git words.
Stdlib only; needs git. Design: Documents/architecture/2026-12_map-lifecycle.md (Getting a map in).
"""

import argparse
import collections
import hashlib
import io
import json
import pathlib
import re
import subprocess
import sys
import zipfile

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
sys.path.insert(0, str(pathlib.Path(__file__).resolve().parents[1] / "map_import"))
import asset_ids  # noqa: E402
import manifest as maplist  # noqa: E402
import mapbase  # noqa: E402
import mapdiff  # noqa: E402
import mapmerge  # noqa: E402
import mapmodel  # noqa: E402

REPO = mapbase.REPO
FOLDER = mapbase.OFFICIAL
RENAMES_SOURCE = asset_ids.REPO / "Assets/Scripts/SS3D/Systems/Tile/RenamedTileObjects.cs"
CONFLICTS = "map-conflicts"  # SubmissionSpots.ContributorId
DROPPED = (mapbase.LINEAGE, CONFLICTS)  # an official file carries neither
INFERENCE_REVISIONS = 50
MAX_MAP_BYTES = 200 * 1024 * 1024
LISTED = 15
MESSAGE_SPOTS = 10  # keeps the message under Discord's 2000 characters
RESAVE = "Open it in the game's map editor, click Save & Export and use that zip."


class Failed(Exception):
    """Nothing was done, and why."""


class ChooseMap(Failed):
    """The map can't be told from the file: pass --map or --new."""


class Result:
    def __init__(self, status, summary, files=None, details=(), notes=(), spots=(), message="", download=None):
        self.status = status  # "updated" or "spots"
        self.summary = summary
        self.files = files or {}  # repo path -> bytes
        self.details = list(details)
        self.notes = list(notes)
        self.spots = list(spots)
        self.message = message  # for the mapper
        self.download = download  # (file name, zip bytes) for the mapper


def git(*args):
    return subprocess.run(["git", *args], capture_output=True, check=True, cwd=REPO).stdout


# Reading the map.

def read_export(data, file_name):
    """(map name, map text) from an exported zip's bytes, or a .json file's."""
    if file_name.lower().endswith(".json"):
        return pathlib.PurePath(file_name).stem, _text(data)
    try:
        archive = zipfile.ZipFile(io.BytesIO(data))
    except zipfile.BadZipFile:
        raise Failed(f"{file_name} isn't a zip or a map .json.") from None
    with archive:
        maps = [info for info in archive.infolist() if not info.is_dir() and info.filename.lower().endswith(".json")]
        if not maps:
            raise Failed(f"{file_name} has no map in it.")
        if len(maps) > 1:
            raise Failed(f"{file_name} holds {len(maps)} maps. Unzip it and drop them one at a time.")
        if maps[0].file_size > MAX_MAP_BYTES:
            raise Failed(f"The map in {file_name} is too large ({maps[0].file_size} bytes).")
        return pathlib.PurePosixPath(maps[0].filename).stem, _text(archive.read(maps[0]))


def _text(data):
    try:
        return data.decode("utf-8-sig")
    except UnicodeDecodeError:
        raise Failed("The map can't be read: it isn't text.") from None


def decode(text):
    try:
        return mapmodel.decode_text(text)
    except (mapmodel.MapError, KeyError, TypeError, ValueError) as error:
        raise Failed(f"The map can't be read ({error}). If it comes from a very old build: {RESAVE}") from None


class Assets:
    """The assets a saved object can resolve to, as the game does it (SavedAssetLookup)."""

    def __init__(self, assets=None, renames=None):
        self.by_name = assets if assets is not None else asset_ids.load_assets()
        self.by_id = {asset_id: name for name, asset_id in self.by_name.values() if asset_id}
        if renames is None:
            renames = dict(re.findall(r'\{ "([^"]+)", "([^"]+)" \}', RENAMES_SOURCE.read_text(encoding="utf8")))
        self.renames = {old.lower(): new for old, new in renames.items()}

    def resolve(self, saved_id, saved_name):
        """(name, id) today, or None."""
        if saved_id in self.by_id:
            return self.by_id[saved_id], saved_id
        name = (saved_name or "").lower()
        return self.by_name.get(self.renames.get(name, name).lower())


def upgrade(text, assets):
    """(the map text with every object under today's id and name, Counter of the names left out). The schema version
    stays: the merge needs to know which fields the build that saved it had."""
    document, lost = json.loads(text), collections.Counter()

    def current(record):
        name_key = "itemName" if "itemName" in record else "tileObjectSOName"
        found = assets.resolve(record.get("id"), record.get(name_key))
        if found is None:
            lost[record.get(name_key) or record.get("id") or "?"] += 1
            return None
        rest = {key: value for key, value in record.items() if key != "id"}
        return {"id": found[1], **rest, name_key: found[0]}

    for chunk in document["chunks"]:
        if chunk["contributorId"] != mapmodel.TILEMAP:
            continue
        payload = json.loads(chunk["payloadJson"])
        payload["savedItemList"] = [r for r in map(current, payload.get("savedItemList") or []) if r is not None]
        references, gone = payload.get("references") or {}, set()
        for ref in references.get("RefIds", []):
            data = ref["data"]
            if "_placedSaveObjects" in data:
                data["_placedSaveObjects"] = [r for r in map(current, data["_placedSaveObjects"]) if r is not None]
                empty = not data["_placedSaveObjects"]
            elif "_placedSaveObject" in data:
                data["_placedSaveObject"] = current(data["_placedSaveObject"])
                empty = data["_placedSaveObject"] is None
            else:
                continue
            if empty:
                gone.add(ref["rid"])
        if gone:
            references["RefIds"] = [ref for ref in references["RefIds"] if ref["rid"] not in gone]
            for tiles in payload.get("savedChunkList") or []:
                tiles["savedTiles"] = [t for t in tiles.get("savedTiles") or [] if t.get("rid") not in gone]
        chunk["payloadJson"] = json.dumps(payload, separators=(",", ":"), ensure_ascii=False)
    return json.dumps(document, separators=(",", ":"), ensure_ascii=False), lost


def lost_notes(lost):
    if not lost:
        return []
    names = ", ".join(f"{name} ({count})" for name, count in sorted(lost.items()))
    return [f"Left out, because this version has no such object: {names}. If they are new, update your checkout first."]


# Choosing the official map.

def slug(name):
    return re.sub(r"[^a-z0-9]+", "-", name.lower()).strip("-")


def choose_map(copy, entries, choice="", file_name=""):
    """The manifest entry the copy builds on."""
    if choice:
        chosen = _match(entries, choice)
        if chosen is None:
            raise ChooseMap(f'"{choice}" isn\'t an official map.')
        return chosen
    recorded = (mapbase.lineage(copy) or {}).get("baseId") or ""
    entry = next((entry for entry in entries if entry["id"] == recorded), None)
    if entry is not None and entry.get("class") not in maplist.SHIPPED:
        raise ChooseMap(f"This is a copy of {recorded}, which the game no longer ships. Add it as a new map.")
    entry = entry or _match(entries, file_name)
    if entry is None:
        raise ChooseMap(f'"{file_name}" doesn\'t say which official map it builds on. Pick the map, or add it as new.')
    return entry


def _match(entries, text):
    wanted = (text or "").strip().lower()
    if not wanted:
        return None
    for entry in entries:
        if entry.get("class") not in maplist.SHIPPED:
            continue
        names = {entry["id"], (entry.get("name") or "").lower(), pathlib.PurePath(entry.get("file") or "").stem.lower()}
        if wanted in names:
            return entry
    return None


# Building the result.

def with_chunks(text, drop=(), add=None):
    """The map text without the chunks in drop, then the chunks in add ({contributor: payload}) appended."""
    document = json.loads(text)
    chunks = [chunk for chunk in document["chunks"] if chunk["contributorId"] not in drop and chunk["contributorId"]
              not in (add or {})]
    for contributor, payload in (add or {}).items():
        chunks.append({"contributorId": contributor, "payloadJson": json.dumps(payload, separators=(",", ":"),
                                                                                ensure_ascii=False)})
    document["chunks"] = chunks
    return json.dumps(document, separators=(",", ":"), ensure_ascii=False)


def at_current_schema(text):
    """The text stamped with today's schema version. The game never loads by version: it recognises an older shape by its
    content (ItemToFurnitureMigration for schema 5's crate) or loads it as it stands (schema 6's pipes), so an unconverted
    record stays valid under the new number. A schema the loader must branch on would need a conversion here."""
    document = json.loads(text)
    document["schemaVersion"] = asset_ids.SCHEMA_VERSION
    return json.dumps(document, separators=(",", ":"), ensure_ascii=False)


def spot_where(key, record, station):
    """Where a spot is, in the mapper's words: "Medbay, at 12, -40", or "the room "Medbay"."""
    if key[0] == "area":
        return f'the room "{mapdiff.label(key, record)}"' if isinstance(record, dict) else "a room"
    cell = mapmodel.world_cell(key, record)
    if cell is None or key[0] == "chunk":
        return "the map's settings"
    room = mapdiff.area_at(station, cell)
    return (f"{room}, " if room else "") + f"at {cell[0]}, {cell[1]}"


FACING = {"0": "north", "2": "east", "4": "south", "6": "west"}


def _what(conflict, record):
    text = mapmerge.side_text(conflict, record)
    if text == "nothing":
        return "nothing there"
    return re.sub(r"\bdir: (\d)", lambda match: "facing " + FACING.get(match.group(1), match.group(1)), text)


class Spot:
    """A place someone has to look at: a conflict (number = its id's, so "Spot 3" is --take c3) or an overlap."""

    def __init__(self, number, where, facts, picture, cell, can_pick=True):
        self.id = f"c{number}"
        self.can_pick = can_pick  # an overlap has no sides
        self.title = f"Spot {number}: {where}"
        self.facts = facts  # sentences
        self.picture = picture  # layout rows, or []
        self.cell = cell


def spots(result, current, copy, picked):
    """The conflicts not in picked, then the overlaps, in plain words."""
    found = []
    for conflict in result.conflicts:
        if conflict.id in picked:
            continue
        record = next((r for r in (conflict.theirs, conflict.ours, conflict.base) if r is not None), None)
        cell = None if conflict.key[0] in ("area", "tag", "field", "chunk-raw", "chunk") else conflict.cell()
        picture = []
        if cell is not None:
            columns = [mapdiff.layout(side.elements, cell, radius=3, highlight={cell}) for side in (copy, current)]
            picture = mapdiff.side_by_side(columns, ["Mapper", "Now"])
        found.append(Spot(conflict.id[1:], spot_where(conflict.key, record, current.elements),
                          [f"Before: {_what(conflict, conflict.base)}",
                           f"The mapper: {_what(conflict, conflict.theirs)}",
                           f"Now: {_what(conflict, conflict.ours)}"], picture, cell))
    for number, (first, second) in enumerate(result.overlaps, len(result.conflicts) + 1):
        names = [mapdiff.label(key, result.elements.get(key)) for key in (first, second)]
        found.append(Spot(number, spot_where(first, result.elements.get(first), result.elements),
                          [f"{names[0]} and {names[1]} now overlap, and the game loads only one of them. Move or "
                           f"remove one"], [], (first[1], first[2]), can_pick=False))
    return found


def markers(found):
    """The map-conflicts chunk's payload: one Map Check entry per spot (SubmissionSpots.cs)."""
    records = []
    for spot in found:
        record = {"title": spot.title, "body": ". ".join(spot.facts).replace("Before:", "Before you started:").replace("The mapper:", "Yours:")
                  + ". The map has the version marked Now; change it if yours should stay, then export again.",
                  "hasCell": spot.cell is not None}
        if spot.cell is not None:
            record.update({"x": spot.cell[0], "z": spot.cell[1]})
        records.append(record)
    return {"spots": records}


def changelog(found, station):
    """(one-line summary, the listed changes): chunks are bookkeeping, so the summary leaves them out."""
    lines = mapdiff.report(found, station, LISTED)
    return mapdiff.summary([change for change in found if change[0][0] != "chunk"]), lines[1:]


def zip_map(name, text):
    buffer = io.BytesIO()
    with zipfile.ZipFile(buffer, "w", zipfile.ZIP_DEFLATED) as archive:
        archive.writestr(f"{name}.json", text)
    return buffer.getvalue()


def find_base(recorded, entry, path, current_bytes):
    """(the text the mapper started from, a note on how that was found)."""
    sha = (mapbase.lineage(recorded) or {}).get("baseSha256")
    if sha == hashlib.sha256(current_bytes).hexdigest():
        return current_bytes.decode("utf8"), "started from the current version"
    found = mapbase.infer(recorded, path, "HEAD", INFERENCE_REVISIONS)
    if found is None:  # a new map that isn't committed yet: the zip replaces it
        return current_bytes.decode("utf8"), "not in git yet, so the zip replaces it"
    commit, blob, how, _ = found
    if sha and how != "lineage":
        for elsewhere, other in mapbase.revisions(path, "--all", INFERENCE_REVISIONS):
            if hashlib.sha256(mapbase.blobs([other])[other]).hexdigest() == sha:
                raise Failed(f"The mapper started from a newer {entry['name']} than your checkout has "
                             f"({elsewhere[:10]}). Update your checkout first.")
    text = mapbase.blobs([blob])[blob].decode("utf8")
    date = git("show", "-s", "--format=%cs", commit).decode("utf8").strip()
    return text, f"started from the version of {date} ({commit[:10]}" + (")" if how == "lineage" else ", best match)")


def update_existing(recorded, copy_text, name, entry, takes, assets, notes):
    """recorded is the mapper's map as sent; copy_text the same, brought up to date, without lineage and spot list."""
    path = f"{FOLDER}/{entry['file']}"
    try:
        current_bytes = (REPO / path).read_bytes()
    except FileNotFoundError:
        raise Failed(f"Your checkout has no {path}.") from None
    base_text, how = find_base(recorded, entry, path, current_bytes)
    base = decode(upgrade(base_text, assets)[0])
    current, copy = decode(current_bytes.decode("utf8")), decode(copy_text)
    changes = mapdiff.diff(base, copy)
    if not changes:
        raise Failed(f"This map has no changes compared with the {entry['name']} it was made from.")

    sides = {"mapper": "theirs", "current": "ours"}
    result = mapmerge.merge(base, current, copy, takes={k: sides[v] for k, v in takes.items() if k != "all"},
                            keep=sides[takes.get("all", "current")])
    unknown = set(takes) - {"all"} - {c.id for c in result.conflicts}
    if unknown:
        raise Failed(f"No spot is called {', '.join(sorted(unknown))}. The map changed since you picked: start again.")
    picked = {c.id for c in result.conflicts if c.id in takes or "all" in takes}
    summary, details = changelog(changes, copy.elements)
    notes = [f"The mapper {how}; {len(result.changed_ours)} changes made since then are kept."
             if "started" in how else f"{entry['name']} is {how}."] + notes

    if len(picked) == len(result.conflicts) and not result.overlaps:
        text = at_current_schema(with_chunks(result.text, drop=DROPPED))
        return Result("updated", f"{entry['name']}: {summary}", {path: text.encode("utf8")}, details, notes)

    if picked:
        notes.append("The merged zip has your picks." if len(picked) < len(result.conflicts) else
                     "With these picks, some objects overlap.")
    found = spots(result, current, copy, picked)
    lineage = {"baseId": entry["id"], "baseSha256": hashlib.sha256(current_bytes).hexdigest(),
               "baseGameVersion": "develop"}
    merged_name = re.sub(r"( merged)+$", "", name) + " merged"
    text = with_chunks(result.text, drop=DROPPED, add={mapbase.LINEAGE: lineage, CONFLICTS: markers(found)})
    return Result("spots", f"{entry['name']}: {summary}", {}, details, notes, found,
                  message_for_mapper(entry["name"], merged_name, found),
                  (f"{merged_name}.zip", zip_map(merged_name, text)))


def message_for_mapper(display, merged_name, found):
    count = f"{len(found)} spot" + ("s" if len(found) != 1 else "")
    lines = [f"Your {display} is almost in! Someone else changed {count} you changed too, so have a look at "
             + ("those:" if len(found) != 1 else "it:")]
    lines += [f"- {spot.title}" for spot in found[:MESSAGE_SPOTS]]
    if len(found) > MESSAGE_SPOTS:
        lines.append(f"- and {len(found) - MESSAGE_SPOTS} more")
    lines += ["Everything else is already put together in the attached zip.",
              "1. In the map editor, open **Load**, click **Open Maps Folder** and drop the zip in.",
              f'2. Load "{merged_name}" and open **Map Check**. It lists each spot, and Locate takes you there. The map '
              "has the other person's version, so change it where yours should stay.",
              "3. Click **Save & Export** and send the new zip here."]
    return "\n".join(lines)


def manifest_with(manifest_text, entry):
    """maps.json's text with entry added after the last shipped map, one entry per line as the file keeps them."""
    lines = manifest_text.splitlines(keepends=True)
    shipped_lines = [i for i, line in enumerate(lines) if '"class"' in line and any(
        f'"class": "{cls}"' in line for cls in maplist.SHIPPED)]
    if not shipped_lines:
        raise SystemExit(f"{maplist.MANIFEST} lists no shipped map")
    last = shipped_lines[-1]
    indent = re.match(r"\s*", lines[last]).group(0)
    fields = ", ".join(f"{json.dumps(k)}: {json.dumps(v, ensure_ascii=False)}" for k, v in entry.items())
    if not lines[last].rstrip("\r\n").endswith(","):
        lines[last] = lines[last].rstrip("\r\n") + ",\n"
        new_line = f"{indent}{{ {fields} }}\n"
    else:
        new_line = f"{indent}{{ {fields} }},\n"
    lines.insert(last + 1, new_line)
    text = "".join(lines)
    expected = json.loads(manifest_text)
    position = [e.get("class") in maplist.SHIPPED for e in expected["maps"]]
    expected["maps"].insert(len(position) - position[::-1].index(True), entry)
    if json.loads(text) != expected:
        raise SystemExit(f"couldn't add the entry to {maplist.MANIFEST} by its layout")
    return text


def add_new(copy_text, name, manifest_bytes, notes):
    manifest_text = manifest_bytes.decode("utf8").replace("\r\n", "\n")
    entries = json.loads(manifest_text).get("maps", [])
    map_id = slug(name)
    if not map_id:
        raise Failed("A new map needs a name with letters or numbers in it.")
    file_name = f"{map_id}.json"
    taken = {slug(value) for entry in entries for value in
             (entry["id"], entry.get("name") or "", pathlib.PurePath(entry.get("file") or "").stem)}
    if map_id in taken or (REPO / FOLDER / file_name).exists():
        raise Failed(f'There is already a map called "{name}". Pick another name, or update that one.')
    entry = {"id": map_id, "file": file_name, "name": name, "class": "dev"}
    copy = decode(copy_text)
    summary, _ = changelog([(key, None, value) for key, value in copy.elements.items()], copy.elements)
    text = at_current_schema(copy_text)
    return Result("updated", f"New dev map {name}: {summary}",
                  {f"{FOLDER}/{file_name}": text.encode("utf8"),
                   f"{FOLDER}/{maplist.MANIFEST}": manifest_with(manifest_text, entry).encode("utf8")},
                  notes=notes + ["It ships behind Show dev maps. Set its class to station in maps.json to promote it."])


def apply(data, file_name, choice="", new_name="", takes=None, assets=None):
    """The result, with nothing written yet."""
    name, text = read_export(data, file_name)
    recorded = decode(text)  # with its lineage, which only finds the base
    if not any(key[0] == "tile" for key in recorded.elements):
        raise Failed("This map is empty: it has no floor, walls or objects.")
    if recorded.schema > asset_ids.SCHEMA_VERSION:
        raise Failed("This map was saved by a newer version of the game than your checkout. Update your checkout first.")
    assets = assets or Assets()
    copy_text, lost = upgrade(with_chunks(text, drop=DROPPED), assets)
    manifest_bytes = (REPO / FOLDER / maplist.MANIFEST).read_bytes()
    if new_name:
        return add_new(copy_text, new_name.strip(), manifest_bytes, lost_notes(lost))
    file_stem = re.sub(r"( merged)+$", "", name)
    entry = choose_map(recorded, json.loads(manifest_bytes)["maps"], choice, file_stem)
    return update_existing(recorded, copy_text, name, entry, takes or {}, assets, lost_notes(lost))


def write(result, out):
    """Writes the checkout's files, and the mapper's zip under a free name in out. Returns that zip's path."""
    for path, data in result.files.items():
        (REPO / path).write_bytes(data)
    if not result.download:
        return None
    out.mkdir(parents=True, exist_ok=True)
    stem, number = pathlib.PurePath(result.download[0]).stem, 1
    target = out / f"{stem}.zip"
    while target.exists():
        number += 1
        target = out / f"{stem} ({number}).zip"
    target.write_bytes(result.download[1])
    return target


def as_json(result, download):
    return {"status": result.status, "summary": result.summary, "notes": result.notes, "details": result.details,
            "files": list(result.files), "message": result.message, "download": str(download or ""),
            "spots": [{"id": spot.id, "title": spot.title, "facts": spot.facts, "picture": spot.picture,
                       "canPick": spot.can_pick} for spot in result.spots]}


def as_text(result, download):
    lines = [result.summary] + result.details + [""] + result.notes
    if result.status == "updated":
        return "\n".join(lines + ["", "Updated " + ", ".join(result.files) + ". Look at it in the game, then commit."])
    lines += ["", f"{len(result.spots)} spots both changed. Your checkout is untouched.", ""]
    for spot in result.spots:
        lines += [spot.title + (f"  (--take {spot.id}=mapper|current)" if spot.can_pick else "")]
        lines += [f"  {fact}" for fact in spot.facts] + [f"  {row}" for row in spot.picture] + [""]
    if any(spot.picture for spot in result.spots):
        lines += [mapdiff.LEGEND, ""]
    return "\n".join(lines + ["Pick sides with --take (or all=mapper, all=current), or send the mapper",
                              f"  {download}", "with this message:", "", result.message])


def _parse_takes(values):
    takes = {}
    for value in values or []:
        spot, _, side = value.partition("=")
        if side not in ("mapper", "current"):
            raise SystemExit(f"--take {value}: use ID=mapper or ID=current")
        takes[spot] = side
    return takes


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("source", type=pathlib.Path, help="an exported .zip, or a map .json")
    which = parser.add_mutually_exclusive_group()
    which.add_argument("--map", default="", help="the official map to update (its id, name or file name)")
    which.add_argument("--new", metavar="NAME", default="", help="add it as a new dev map with this name")
    parser.add_argument("--take", action="append", metavar="ID=SIDE", help="c1=mapper, c1=current or all=mapper")
    parser.add_argument("--out", type=pathlib.Path, help="where the mapper's merged zip goes (default: beside SOURCE)")
    parser.add_argument("--json", action="store_true", help="print the result as JSON (the Unity window reads it)")
    args = parser.parse_args(argv)
    takes = _parse_takes(args.take)
    try:
        try:
            data = args.source.read_bytes()
        except OSError as error:
            raise Failed(f"Can't read {args.source}: {error.strerror}.") from None
        result = apply(data, args.source.name, args.map, args.new, takes)
    except Failed as error:
        choose = isinstance(error, ChooseMap)
        if args.json:
            print(json.dumps({"status": "choose" if choose else "failed", "summary": str(error)}))
        else:
            print(str(error) + (" Use --map ID or --new NAME." if choose else ""), file=sys.stderr)
        return 2
    download = write(result, (args.out or args.source.parent).resolve())
    print(json.dumps(as_json(result, download)) if args.json else as_text(result, download))
    return 0 if result.status == "updated" else 1


if __name__ == "__main__":
    sys.exit(main())
