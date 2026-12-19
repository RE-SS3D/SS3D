#!/usr/bin/env python3
"""Three-way merge of station maps, and the `ss3d-map` git merge driver.

    mapmerge.py BASE OURS THEIRS -o OUT [--take ID=ours|theirs ...] [--keep ours|theirs] [--report FILE]
        Merge OURS and THEIRS, two edits of BASE, into OUT. Each is a path or REV:PATH. Prints the report.
    mapmerge.py --driver %O %A %B %P
        Git's call (Tools/merge/setup.sh): the result goes to %A. A conflict leaves the file conflicted (exit 1),
        holding our side at each conflicting spot, and writes the report beside it as <file>.conflicts.txt.
    mapmerge.py --resolve PATH... [--take ID=ours|theirs ...] [--keep ours|theirs]
        Re-merge a file that a merge or rebase left conflicted, from git's index stages; stage it when clean.

The merge works key by key (mapmodel.py): a thing only one side changed takes that side, a thing both changed the
same way takes it once, and a thing both changed differently is a conflict, listed with an id (c1, c2...), the
cell, the room and a picture of the spot on all three maps. The merged map holds `--keep`'s side at each conflict
(default ours) unless `--take c3=theirs` picks per conflict. After the merge, a footprint pass lists multi-cell
objects that now overlap. Exit status: 0 clean, 1 conflicts or overlaps, 2 unreadable input.

Stdlib only. Design: Documents/architecture/2026-12_map-lifecycle.md (Semantic diff and merge).
"""

import argparse
import json
import math
import pathlib
import subprocess
import sys

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
import mapdiff  # noqa: E402
import mapmodel  # noqa: E402
from mapmodel import base_key, describe, same  # noqa: E402

REPORT_SUFFIX = ".conflicts.txt"


class Conflict:
    """Both sides changed one thing differently. `picks` holds what each choice writes: {key: record, or None to
    remove}. `fields` names the conflicting fields when the rest of a record merged field by field."""

    def __init__(self, number, key, base, ours, theirs, picks, fields=None):
        self.id = f"c{number}"
        self.key, self.base, self.ours, self.theirs = key, base, ours, theirs
        self.picks = picks
        self.fields = fields

    def cell(self):
        for record in (self.ours, self.theirs, self.base):
            if record is not None:
                return mapmodel.world_cell(self.key, record)
        return mapmodel.world_cell(self.key)


class MergeResult:
    def __init__(self, text, elements, conflicts, overlaps, changed_ours, changed_theirs):
        self.text = text
        self.elements = elements
        self.conflicts = conflicts
        self.overlaps = overlaps  # [(key, key)] multi-cell objects that overlap after the merge but not before
        self.changed_ours = changed_ours  # keys our side changed from base
        self.changed_theirs = changed_theirs

    @property
    def clean(self):
        return not self.conflicts and not self.overlaps


def ordered_union(first, second, keep):
    """first's order, with second's extra keys after the nearest key that precedes them in second; only keys in
    keep."""
    present = set(first)
    after, anchor = {}, None
    for key in second:
        if key in present:
            anchor = key
        elif key in keep:
            after.setdefault(anchor, []).append(key)
    order = [key for key in after.get(None, [])]
    for key in first:
        if key in keep:
            order.append(key)
        order.extend(after.get(key, []))
    return order


def footprints(elements, table):
    """{(layer, x, z): [keys]} for every single-location tile, each cell of a multi-cell one."""
    cells = {}
    for key, value in elements.items():
        if key[0] != "tile" or len(base_key(key)) != 4 or not isinstance(value, dict):
            continue
        for dx, dz in table.footprint(value):
            cells.setdefault((base_key(key)[3], key[1] + dx, key[2] + dz), []).append(key)
    return cells


def overlaps(elements, table):
    """Pairs of tile objects in one layer that share a cell, at least one of them multi-cell (TileFootprint)."""
    found = set()
    for keys in footprints(elements, table).values():
        if len(keys) < 2:
            continue
        multi = [key for key in keys if len(table.footprint(elements[key])) > 1]
        for key in multi:
            for other in keys:
                if other != key:
                    found.add(tuple(sorted((key, other), key=repr)))
    return found


def merge_fields(key, base, ours, theirs):
    """Two dict records both sides changed, merged field by field: (with ours' value at each conflicting field, with
    theirs', the conflicting fields)."""
    nb, no, nt = (mapmodel.normalized(key, record) for record in (base, ours, theirs))
    with_ours, with_theirs, conflicting = {}, {}, []
    for field in list(ours) + [field for field in theirs if field not in ours]:
        b, o, t = nb.get(field), no.get(field), nt.get(field)
        if o == t or t == b:
            source = ours if field in ours else theirs
        elif o == b:
            source = theirs if field in theirs else ours
        else:
            conflicting.append(field)
            if field in ours:
                with_ours[field] = ours[field]
            if field in theirs:
                with_theirs[field] = theirs[field]
            continue
        if field in source:
            with_ours[field] = with_theirs[field] = source[field]
    return with_ours, with_theirs, conflicting


def conversions(base, side, table):
    """{base item key: side tile key} where side replaced an item with a tile object of the same prefab within
    mapdiff.ITEM_PAIRING_METRES (ItemToFurnitureMigration, the supply crate in schema 5), nearest first."""
    added = {}
    for key, value in side.items():
        if key[0] == "tile" and key not in base and isinstance(value, dict):
            added.setdefault(table.asset_of(value), []).append(key)
    candidates = []
    for key, value in base.items():
        if key[0] != "item" or key in side:
            continue
        x, _, z = mapdiff.item_position(value)
        for tile in added.get(table.asset_of(value), []):
            distance = math.dist((x, z), (tile[1], tile[2]))
            if distance <= mapdiff.ITEM_PAIRING_METRES:
                candidates.append((distance, repr(key), repr(tile), key, tile))
    pairs, used = {}, set()
    for _, _, _, item, tile in sorted(candidates):
        if item not in pairs and tile not in used:
            pairs[item] = tile
            used.add(tile)
    return pairs


def merge(base, ours, theirs, takes=None, keep="ours", table=None):
    """Merge two StationMaps edited from base. takes: {conflict id: "ours"|"theirs"}; keep: the side a conflict
    without a pick takes."""
    table = table or mapmodel.tables()
    takes = takes or {}
    o = mapdiff.align(base.elements, ours.elements, ours.schema, base.schema)
    t = mapdiff.align(base.elements, theirs.elements, theirs.schema, base.schema)
    b = base.elements

    merged, conflicts, handled = {}, [], set()
    changed_ours = {key for key in set(b) | set(o) if not _same(key, b.get(key), o.get(key))}
    changed_theirs = {key for key in set(b) | set(t) if not _same(key, b.get(key), t.get(key))}

    # One side turned an item into a tile object; if the other side moved, changed or removed that item, the two
    # are one thing changed twice, not an item edit and an unrelated new tile.
    for side, converter, other in (("theirs", t, o), ("ours", o, t)):
        for item, tile in conversions(b, converter, table).items():
            if item in handled or tile in other or _same(item, b[item], other.get(item)):
                continue
            handled.update((item, tile))
            converted = {item: None, tile: converter[tile]}
            kept = {item: other.get(item), tile: None}
            picks = {"theirs": converted, "ours": kept} if side == "theirs" else {"ours": converted, "theirs": kept}
            conflicts.append(Conflict(len(conflicts) + 1, tile, b[item],
                                      picks["ours"][item] or picks["ours"][tile],
                                      picks["theirs"][item] or picks["theirs"][tile], picks))

    for key in sorted(set(b) | set(o) | set(t), key=repr):
        if key in handled:
            continue
        bv, ov, tv = b.get(key), o.get(key), t.get(key)
        if key not in changed_theirs or _same(key, ov, tv):
            value = ov
        elif key not in changed_ours:
            value = tv
        elif all(isinstance(record, dict) for record in (bv, ov, tv)):
            with_ours, with_theirs, fields = merge_fields(key, bv, ov, tv)
            if not fields:
                value = with_ours
            else:
                conflicts.append(Conflict(len(conflicts) + 1, key, bv, ov, tv,
                                          {"ours": {key: with_ours}, "theirs": {key: with_theirs}}, fields))
                continue
        else:
            conflicts.append(Conflict(len(conflicts) + 1, key, bv, ov, tv, {"ours": {key: ov}, "theirs": {key: tv}}))
            continue
        if value is not None:
            merged[key] = value
    for conflict in conflicts:
        for key, value in conflict.picks[takes.get(conflict.id, keep)].items():
            if value is None:
                merged.pop(key, None)
            else:
                merged[key] = value

    order = ordered_union(list(o), list(t), merged)
    before = overlaps(o, table) | overlaps(t, table)
    new_overlaps = sorted(overlaps(merged, table) - before, key=repr)

    in_ours, in_theirs, in_base = set(ours.contributors), set(theirs.contributors), set(base.contributors)
    contributors = [c for c in ordered_union(ours.contributors, theirs.contributors, in_ours | in_theirs)
                    if (c in in_ours and c in in_theirs) or c not in in_base]
    reuse = {}
    for contributor in contributors:
        mine = [(k, merged[k]) for k in order if mapmodel.contributor_of(k) == contributor]
        for side, aligned in ((ours, o), (theirs, t)):
            if contributor in side.raw and mine == [(k, v) for k, v in aligned.items() if mapmodel.contributor_of(k) == contributor]:
                reuse[contributor] = side.raw[contributor]
                break
    envelope = _merged_envelope(base, ours, theirs)
    layouts = {**theirs.layout, **ours.layout}
    text = mapmodel.encode(envelope, contributors, merged, order, layouts, reuse, table)
    return MergeResult(text, merged, conflicts, new_overlaps, changed_ours, changed_theirs)


def _same(key, a, b):
    if a is None or b is None:
        return a is None and b is None
    return same(key, a, b)


def _merged_envelope(base, ours, theirs):
    newest = max((ours, theirs), key=lambda side: side.envelope.get("createdAt") or "")
    envelope = dict(ours.envelope)
    envelope["schemaVersion"] = max(side.schema for side in (base, ours, theirs))
    for field in ("createdAt", "gameVersion"):
        if field in newest.envelope:
            envelope[field] = newest.envelope[field]
    return envelope


def _side_text(conflict, record):
    if record is None:
        return "nothing"
    text = mapdiff.label(conflict.key, record)
    if conflict.key[0] == "tile" and isinstance(record, dict) and "itemName" in record:
        text += " as an item"
    if conflict.fields and isinstance(record, dict):
        text += " (" + ", ".join(f"{field}: {json.dumps(record.get(field))}" for field in conflict.fields) + ")"
    return text


def report(result, base, ours, theirs, names=("ours", "theirs")):
    """The merge report as lines: the outcome, each conflict with its spot drawn on all three maps, overlaps."""
    lines = []
    if result.clean:
        lines.append(f"Merged cleanly: {len(result.changed_ours)} changes from {names[0]}, "
                     f"{len(result.changed_theirs)} from {names[1]}.")
    else:
        lines.append(f"{len(result.conflicts)} conflicts and {len(result.overlaps)} overlaps "
                     f"({len(result.changed_ours)} changes from {names[0]}, {len(result.changed_theirs)} from {names[1]}).")
    for conflict in result.conflicts:
        cell = conflict.cell()
        room = mapdiff.area_at(result.elements, cell) or mapdiff.area_at(base.elements, cell)
        lines.append("")
        lines.append(f"{conflict.id}: {describe(conflict.key)}" + (f" ({room})" if room else ""))
        lines.append(f"  base:      {_side_text(conflict, conflict.base)}")
        lines.append(f"  {names[0] + ':':<10} {_side_text(conflict, conflict.ours)}")
        lines.append(f"  {names[1] + ':':<10} {_side_text(conflict, conflict.theirs)}")
        if cell is not None and conflict.key[0] in ("tile", "floor", "item", "spawn", "gas"):
            columns = [mapdiff.layout(side.elements, cell, radius=3, highlight={cell}) for side in (base, ours, theirs)]
            lines.extend("  " + row for row in mapdiff.side_by_side(columns, ["base", names[0], names[1]]))
    for first, second in result.overlaps:
        room = mapdiff.area_at(result.elements, (first[1], first[2]))
        lines.append("")
        lines.append(f"overlap: {describe(first)} and {describe(second)}" + (f" ({room})" if room else "")
                     + ": the game loads only one of them; move or remove one")
    if result.conflicts:
        lines.append("")
        lines.append(mapdiff.LEGEND)
        lines.append(f"The merged map keeps {names[0]} at each conflict; pick per conflict with --take c1=ours|theirs.")
    return lines


def _parse_takes(values):
    takes = {}
    for value in values or []:
        conflict_id, _, side = value.partition("=")
        if side not in ("ours", "theirs"):
            raise SystemExit(f"--take {value}: use ID=ours or ID=theirs")
        takes[conflict_id] = side
    return takes


def _write(path, text):
    with open(path, "w", encoding="utf8", newline="") as handle:
        handle.write(text)


def driver(base_path, ours_path, theirs_path, label):
    """Git's merge driver: merged map into ours_path; exit 1 leaves the file conflicted with a report beside it."""
    try:
        sides = [mapmodel.decode(path) for path in (base_path, ours_path, theirs_path)]
    except (mapmodel.MapError, OSError, UnicodeDecodeError):  # maps.json, or not a map: git's own line merge
        return subprocess.call(["git", "merge-file", "-L", f"ours:{label}", "-L", "base", "-L", "theirs",
                                ours_path, base_path, theirs_path])
    result = merge(*sides)
    _write(ours_path, result.text)
    report_path = pathlib.Path(label + REPORT_SUFFIX)
    if result.clean:
        if report_path.exists():
            report_path.unlink()
        return 0
    try:
        _write(report_path, "\n".join(report(result, *sides)) + "\n")
        where = f"; see {report_path}"
    except OSError:
        where = ""
    print(f"{label}: {len(result.conflicts)} map conflicts, {len(result.overlaps)} overlaps{where}. "
          f"Re-run with picks: python3 Tools/maps/mapmerge.py --resolve {label} --take c1=theirs", file=sys.stderr)
    return 1


def resolve(paths, takes, keep):
    failed = 0
    for path in paths:
        stages = [subprocess.run(["git", "show", f":{n}:{path}"], capture_output=True).stdout for n in (1, 2, 3)]
        try:
            sides = [mapmodel.decode_text(stage.decode("utf8")) for stage in stages]
        except (mapmodel.MapError, UnicodeDecodeError) as error:
            print(f"{path}: can't read its index stages ({error})", file=sys.stderr)
            failed += 1
            continue
        result = merge(*sides, takes=takes, keep=keep)
        _write(path, result.text)
        print("\n".join(report(result, *sides)))
        unpicked = [c.id for c in result.conflicts if c.id not in takes]
        if result.overlaps or (unpicked and keep is None):
            print(f"{path}: written, left conflicted", file=sys.stderr)
            failed += 1
            continue
        report_path = pathlib.Path(path + REPORT_SUFFIX)
        if report_path.exists():
            report_path.unlink()
        subprocess.run(["git", "add", "--", path], check=True)
        print(f"{path}: merged and staged")
    return 1 if failed else 0


def main(argv=None):
    argv = sys.argv[1:] if argv is None else argv
    if argv[:1] == ["--driver"]:
        if len(argv) < 4:
            raise SystemExit(__doc__)
        return driver(argv[1], argv[2], argv[3], argv[4] if len(argv) > 4 else argv[2])
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("--resolve", nargs="+", metavar="PATH")
    parser.add_argument("sides", nargs="*", metavar="BASE OURS THEIRS")
    parser.add_argument("-o", "--output")
    parser.add_argument("--take", action="append", metavar="ID=SIDE")
    parser.add_argument("--keep", choices=("ours", "theirs"), help="the side every unpicked conflict takes")
    parser.add_argument("--report", help="also write the report here")
    args = parser.parse_args(argv)
    takes = _parse_takes(args.take)
    if args.resolve:
        return resolve(args.resolve, takes, args.keep)
    if len(args.sides) != 3 or not args.output:
        parser.error("give BASE OURS THEIRS and -o OUT")
    try:
        sides = [mapdiff.load(spec) for spec in args.sides]
    except (mapmodel.MapError, OSError, subprocess.CalledProcessError) as error:
        print(f"can't read the maps: {error}", file=sys.stderr)
        return 2
    result = merge(*sides, takes=takes, keep=args.keep or "ours")
    _write(args.output, result.text)
    lines = report(result, *sides)
    print("\n".join(lines))
    if args.report:
        _write(args.report, "\n".join(lines) + "\n")
    unpicked = [c.id for c in result.conflicts if c.id not in takes and not args.keep]
    return 1 if result.overlaps or unpicked else 0


if __name__ == "__main__":
    sys.exit(main())
