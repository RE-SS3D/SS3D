#!/usr/bin/env python3
"""Semantic diff of two station maps: what was added, removed and changed, by thing on the map rather than by byte.

    mapdiff.py OLD NEW              a changelog: a summary line, then every change grouped by kind
    mapdiff.py OLD NEW --json       the same as JSON
    mapdiff.py OLD NEW --at X,Z     the layout of both maps around cell X,Z

OLD and NEW are paths, or git revisions of a file as REV:PATH (git show syntax). Items are paired by prefab and
nearest position, so a moved item is a move, not a removal and an addition. createdAt and gameVersion are never
a change. Exit status: 0 when the maps hold the same content, 1 when they differ.

Stdlib only. Design: Documents/architecture/2026-12_map-lifecycle.md (Semantic diff and merge).
"""

import argparse
import json
import math
import pathlib
import subprocess
import sys

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
import mapmodel  # noqa: E402
from mapmodel import base_key, describe, same  # noqa: E402

# An item that moved further than this between two maps counts as removed and added.
ITEM_PAIRING_METRES = 3.0
KIND_NAMES = {"tile": "tile objects", "floor": "floor cells", "item": "items", "area": "areas", "spawn": "spawn points",
              "gas": "gas markers", "liquid": "liquids", "tag": "tags", "chunk": "chunks", "field": "settings",
              "chunk-raw": "other chunks"}


def read_text(spec, cwd=None):
    """A path, or REV:PATH read from git."""
    path = pathlib.Path(spec)
    if path.exists() or ":" not in spec or (len(spec) > 1 and spec[1] == ":" and spec[0].isalpha()):
        return path.read_text(encoding="utf8")
    return subprocess.run(["git", "show", spec], capture_output=True, check=True, cwd=cwd).stdout.decode("utf8")


def load(spec, cwd=None):
    return mapmodel.decode_text(read_text(spec, cwd))


def item_position(record):
    p = record.get("worldPosition") or {}
    return p.get("x", 0.0), p.get("y", 0.0), p.get("z", 0.0)


def pair_items(reference, other):
    """{other key: reference key} for items that moved: same prefab, nearest first, within ITEM_PAIRING_METRES.
    Exact key matches are already paired and are left out."""
    lonely_reference = [key for key in reference if key[0] == "item" and key not in other]
    lonely_other = [key for key in other if key[0] == "item" and key not in reference]
    candidates = []
    for theirs in lonely_other:
        for ours in lonely_reference:
            if ours[1] != theirs[1]:
                continue
            distance = math.dist(item_position(reference[ours]), item_position(other[theirs]))
            if distance <= ITEM_PAIRING_METRES:
                candidates.append((distance, ours, theirs))
    candidates.sort()
    paired, used = {}, set()
    for _, ours, theirs in candidates:
        if ours in used or theirs in paired:
            continue
        paired[theirs] = ours
        used.add(ours)
    return paired


def _setup_key_matches(name, key):
    """Whether setup key `key` is schema field name `name`; a name ending in * covers every key with that prefix."""
    return key.startswith(name[:-1]) if name.endswith("*") else key == name


def _set_setup(record, name, entries):
    setup = [e for e in record.get("setup") or [] if not _setup_key_matches(name, e.get("key", ""))]
    return {**record, "setup": setup + entries}


def fill_newer_fields(base, side, side_schema, table=None):
    """`side` saved by a build older than fields `base` has: give those fields base's values, so a field the older
    build couldn't save doesn't read as the mapper deleting it (schema_fields.json)."""
    table = table or mapmodel.tables()
    newer = [field for field, version in table.introduced.items() if version > side_schema]
    if not newer:
        return side
    filled = dict(side)
    for field in newer:
        record, _, name = field.partition(".")
        if record == "chunk":
            for key in [key for key in filled if key[0] == "floor" and key[3] == name]:
                del filled[key]
            filled.update({key: value for key, value in base.items() if key[0] == "floor" and key[3] == name})
        elif record in ("object", "setup"):
            for key, value in filled.items():
                if key[0] not in ("tile", "item") or key not in base or not isinstance(base[key], dict):
                    continue
                if record == "object" and name in base[key]:
                    filled[key] = {**filled[key], name: base[key][name]}
                elif record == "setup":
                    entries = [e for e in base[key].get("setup") or [] if _setup_key_matches(name, e.get("key", ""))]
                    filled[key] = _set_setup(filled[key], name, entries)
        elif record == "area":
            for key, value in filled.items():
                if key[0] == "area" and key in base and name in base[key]:
                    filled[key] = {**value, name: base[key][name]}
        elif record == "spawn":
            base_by_cell = {}
            for key, value in base.items():
                if key[0] == "spawn" and value.get(name):
                    base_by_cell.setdefault(key[2:4], []).append((key, value))
            for key in [key for key in filled if key[0] == "spawn"]:
                matches = base_by_cell.get(key[2:4])
                if not matches:
                    continue
                base_key_, base_value = matches.pop(0)
                value = filled.pop(key)
                filled[base_key_] = {**value, "kind": base_value.get("kind", value.get("kind")),
                                     "beaconName": base_value.get("beaconName", ""),
                                     "nextBeacon": base_value.get("nextBeacon", "")}
    return filled


def align(reference, other, other_schema=None, reference_schema=None):
    """`other`'s elements re-keyed onto `reference`'s: moved items take the reference item's key, and fields newer than
    other's schema take the reference's values. Order is kept."""
    if other_schema is not None and reference_schema is not None and other_schema < reference_schema:
        other = fill_newer_fields(reference, other, other_schema)
    paired = pair_items(reference, other)
    if not paired:
        return other
    return {paired.get(key, key): value for key, value in other.items()}


def changes(old, new):
    """[(key, old record or None, new record or None)] for every element that differs, in key order."""
    found = []
    for key in sorted(set(old) | set(new), key=repr):
        before, after = old.get(key), new.get(key)
        if before is None or after is None or not same(key, before, after):
            found.append((key, before, after))
    return found


def diff(old_map, new_map):
    """The changes from old_map to new_map (StationMaps), items paired and newer fields filled."""
    aligned = align(old_map.elements, new_map.elements, new_map.schema, old_map.schema)
    return changes(old_map.elements, aligned)


def verb(before, after):
    return "added" if before is None else "removed" if after is None else "changed"


def _moved(key, before, after):
    return key[0] == "item" and before and after and item_position(before) != item_position(after)


def summary(found):
    """One line: "+412 tile objects, -3 items, 2 areas changed"."""
    counts = {}
    for key, before, after in found:
        counts.setdefault(key[0], {"added": 0, "removed": 0, "changed": 0})[verb(before, after)] += 1
    parts = []
    for kind in KIND_NAMES:
        if kind not in counts:
            continue
        c, name = counts[kind], KIND_NAMES[kind]
        if c["added"]:
            parts.append(f"+{c['added']} {name}")
        if c["removed"]:
            parts.append(f"-{c['removed']} {name}")
        if c["changed"]:
            parts.append(f"{c['changed']} {name} changed")
    return ", ".join(parts) if parts else "no content change"


def label(key, record):
    """What an element is, for people: "DualGridSteelWall", "area 3 Medbay"."""
    if not isinstance(record, dict):
        return json.dumps(record)[:60]
    name = mapmodel.item_name(record)
    if key[0] == "area":
        return f"{record.get('displayName', '')}".strip() or "(unnamed)"
    if key[0] == "spawn":
        if record.get("kind") == 4:
            return "evac dock"
        return record.get("beaconName") or record.get("jobName") or f"kind {record.get('kind')}"
    return name or json.dumps(record, sort_keys=True)[:60]


def area_names(station):
    """{area id: display name} of a map."""
    return {key[1]: value.get("displayName", "") for key, value in station.items() if key[0] == "area"}


def area_at(station, cell):
    """The display name of the area holding cell (x, z), or ""."""
    if cell is None:
        return ""
    area = station.get(("floor", cell[0], cell[1], "areaIds"))
    return area_names(station).get(area, "") if area else ""


def where(station, key, record=None):
    cell = mapmodel.world_cell(key, record)
    room = area_at(station, cell)
    return f" ({room})" if room else ""


def describe_change(key, before, after, station=None):
    record = after if after is not None else before
    text = f"{verb(before, after)} {describe(key)}: "
    if before is not None and after is not None:
        old, new = label(key, before), label(key, after)
        if _moved(key, before, after):
            x, _, z = item_position(after)
            text += f"{new} moved to {x:.2f},{z:.2f}"
        elif old != new:
            text += f"{old} -> {new}"
        else:
            fields = sorted(name for name in set(before) | set(after)
                            if isinstance(before, dict) and before.get(name) != after.get(name))
            text += f"{new} ({', '.join(fields)})" if fields else new
    else:
        text += label(key, record)
    return text + (where(station, key, record) if station is not None else "")


def report(found, station=None, limit=None):
    """The changelog as lines: the summary, then each kind's changes."""
    lines = [summary(found)]
    by_kind = {}
    for change in found:
        by_kind.setdefault(change[0][0], []).append(change)
    for kind, group in by_kind.items():
        lines.append("")
        lines.append(f"{KIND_NAMES.get(kind, kind)}:")
        shown = group if limit is None else group[:limit]
        lines.extend("  " + describe_change(*change, station=station) for change in shown)
        if len(shown) < len(group):
            lines.append(f"  ... and {len(group) - len(shown)} more")
    return lines


# Layout printing. One character per cell, north up; the first rule that matches a cell's objects wins.
MARKS = (
    (("Firelock",), "F"), (("Airlock", "Door"), "D"), (("Window",), "W"), (("Wall",), "#"),
    (("Table", "Counter"), "t"), (("Chair", "Stool", "Bench", "Bed"), "h"), (("Locker", "Crate", "Closet"), "L"),
    (("APC", "SMES", "Machine", "Vendor", "Computer", "Console", "Generator", "Canister", "Tank"), "M"),
)
LEGEND = "# wall  W window  D door  F firelock  t table  h seat  L locker  M machine  o other  . floor  : plating"


def cell_mark(names, layers):
    for needles, mark in MARKS:
        if any(needle in name for name in names for needle in needles):
            return mark
    if layers & {"FurnitureBase", "FurnitureTop"}:
        return "o"
    if "Turf" in layers:
        return "."
    if "Plenum" in layers:
        return ":"
    return " "


def layout(station, centre, radius=4, highlight=()):
    """Rows of the map around centre (x, z), north up; highlighted cells shown in brackets on their row's right."""
    names, layers = {}, {}
    cx, cz = centre
    for key, value in station.items():
        if key[0] != "tile" or abs(key[1] - cx) > radius or abs(key[2] - cz) > radius:
            continue
        names.setdefault((key[1], key[2]), set()).add(mapmodel.item_name(value) if isinstance(value, dict) else "")
        layers.setdefault((key[1], key[2]), set()).add(base_key(key)[3])
    rows = []
    for z in range(cz + radius, cz - radius - 1, -1):
        row = ""
        for x in range(cx - radius, cx + radius + 1):
            mark = cell_mark(names.get((x, z), set()), layers.get((x, z), set()))
            row += f"[{mark}]" if (x, z) in highlight else f" {mark} "
        rows.append(f"{z:>5} {row}")
    rows.append("      " + "".join(f"{x:^3}"[-3:] for x in range(cx - radius, cx + radius + 1)))
    return rows


def side_by_side(columns, titles):
    width = max(len(row) for column in columns for row in column)
    lines = ["  ".join(title.ljust(width) for title in titles)]
    for parts in zip(*columns):
        lines.append("  ".join(part.ljust(width) for part in parts).rstrip())
    return lines


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("old")
    parser.add_argument("new")
    parser.add_argument("--json", action="store_true")
    parser.add_argument("--limit", type=int, default=None, help="list at most this many changes per kind")
    parser.add_argument("--at", help="print both layouts around cell X,Z")
    args = parser.parse_args(argv)
    try:
        old_map, new_map = load(args.old), load(args.new)
    except (mapmodel.MapError, OSError, subprocess.CalledProcessError) as error:
        print(f"can't read the maps: {error}", file=sys.stderr)
        return 2
    if args.at:
        x, z = (int(part) for part in args.at.split(","))
        print("\n".join(side_by_side([layout(old_map.elements, (x, z), highlight={(x, z)}),
                                      layout(new_map.elements, (x, z), highlight={(x, z)})], ["old", "new"])))
        print(LEGEND)
        return 0
    found = diff(old_map, new_map)
    if args.json:
        print(json.dumps({"summary": summary(found), "changes": [
            {"key": describe(key), "change": verb(before, after), "old": before, "new": after}
            for key, before, after in found]}, indent=1))
    else:
        print("\n".join(report(found, new_map.elements, args.limit)))
    return 1 if found else 0


if __name__ == "__main__":
    sys.exit(main())
