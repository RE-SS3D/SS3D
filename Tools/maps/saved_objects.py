#!/usr/bin/env python3
"""Every object an official map has ever saved, for the test that older maps still load.

    saved_objects.py    rewrite Testing/fixtures/maps/saved-objects.json

Reads every revision of the map files git has, plus the working tree's, and every tile asset of today (a mapper's own
map can hold any of them), and writes each distinct prefab id and name. SavedAssetLookupTests resolves them all the
way the game does, so removing or replacing an asset without a RenamedTileObjects entry fails there. Entries already
in the file stay: they are what older builds saved. Run it after adding assets; needs the full history. Stdlib only.
Design: Documents/architecture/2026-12_map-lifecycle.md (Older maps).
"""

import json
import pathlib
import sys

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
sys.path.insert(0, str(pathlib.Path(__file__).resolve().parents[1] / "map_import"))
import asset_ids  # noqa: E402
import mapbase  # noqa: E402

FOLDERS = (mapbase.OFFICIAL, "Builds/Game/Data/Tilemaps")
FIXTURE = mapbase.REPO / "Testing/fixtures/maps/saved-objects.json"


def map_blobs():
    """The blob ids of every map file revision, merge results included."""
    found = set()
    for line in mapbase.git("log", "-m", "--format=", "--raw", "--no-abbrev", "--", *FOLDERS).decode("utf8").splitlines():
        meta, _, path = line.partition("\t")
        if meta.startswith(":") and path.endswith(".json") and not path.endswith("/maps.json"):
            found.add(meta.split()[3])
    return sorted(blob for blob in found if set(blob) != {"0"})


def objects(node):
    """The (id, name) of every tile object and item in a tilemap payload, of any schema."""
    if isinstance(node, list):
        for child in node:
            yield from objects(child)
    elif isinstance(node, dict):
        name = next((node[key] for key in asset_ids.NAME_KEYS if node.get(key)), None)
        if name:
            yield node.get("id") or "", name
        else:
            for child in node.values():
                yield from objects(child)


def saved_in(data):
    try:
        document = json.loads(data.decode("utf-8-sig"))
    except ValueError:
        return set()  # an updater placeholder
    if "chunks" in document:
        payloads = [json.loads(chunk["payloadJson"]) for chunk in document["chunks"]
                    if chunk["contributorId"] == "tilemap"]
        return set(objects(payloads))
    return set(objects(document))  # a map from before the envelope


def main():
    pairs = set()
    if FIXTURE.exists():
        pairs |= {(entry["id"], entry["name"]) for entry in json.loads(FIXTURE.read_text(encoding="utf8"))["objects"]}
    for data in mapbase.blobs(map_blobs()).values():
        pairs |= saved_in(data)
    for folder in FOLDERS:
        for path in (mapbase.REPO / folder).glob("*.json"):
            if path.name != "maps.json":
                pairs |= saved_in(path.read_bytes())
    pairs |= {(asset_id, name) for name, asset_id in asset_ids.load_assets().values()}
    rows = [json.dumps({"id": asset_id, "name": name}) for asset_id, name in
            sorted(pairs, key=lambda pair: (pair[1].lower(), pair[1], pair[0]))]
    FIXTURE.parent.mkdir(parents=True, exist_ok=True)
    FIXTURE.write_text('{\n  "objects": [\n    ' + ",\n    ".join(rows) + "\n  ]\n}\n", encoding="utf8", newline="\n")
    print(f"{FIXTURE.relative_to(mapbase.REPO)}: {len(rows)} objects")


if __name__ == "__main__":
    main()
