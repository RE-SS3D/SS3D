"""A station map as a set of keyed elements, the shared code behind mapdiff, mapmerge and mapbase.

A map file is a PersistenceEnvelope whose chunks carry their payloads as JSON strings. `decode` turns one into a
StationMap: the envelope's own fields plus `elements`, a dict from a key that names one thing on the map (a tile
object in one cell and layer, an item, an area, a spawn point...) to its saved record. Two maps compare key by
key, which is what makes a semantic diff and a three-way merge possible; `encode` turns elements back into a file
the game loads.

Keys are tuples (the design's Semantic diff table):
    ("chunk", cx, cy)                          a tile chunk: its origin
    ("tile", x, y, layer[, dir])               one tile object; dir only on wall-mount layers, which hold four
    ("floor", x, y, field)                     a non-zero areaIds / floorDecalIds / floorPaint entry of a cell
    ("item", id, x, y, z)                      a loose item at its position rounded to 1 cm
    ("area", id)                               an area record
    ("spawn", kind, x, z, beaconName)          a spawn point or beacon in its cell
    ("gas", x, z, line)                        a gas marker in its cell
    ("liquid", x, y, z)                        a liquid ball, rounded to 1 cm
    ("tag", tag)                               a map-info tag
    ("field", contributor, name)               any other top-level field of a known chunk
    ("chunk-raw", contributor)                 a chunk this tool doesn't know: its whole payload
A second record under one key gets "#2" appended as an extra element, and so on.

A tile's layer is not saved: it comes from its asset. asset_layers.json (Unity-generated, see MapToolTables.cs)
gives each prefab id its layer and footprint. An asset missing from it keys by "?<id>" instead of a layer, so it
still diffs, but can't conflict with another asset in the same layer.

Stdlib only. Design: Documents/architecture/2026-12_map-lifecycle.md (Semantic diff and merge).
"""

import hashlib
import json
import pathlib

HERE = pathlib.Path(__file__).resolve().parent
ASSET_LAYERS = HERE / "asset_layers.json"
SCHEMA_FIELDS = HERE / "schema_fields.json"

CHUNK_SIZE = 16
TILEMAP, AREAS, SPAWNS, GAS, LIQUIDS, MAP_INFO = "tilemap", "areas", "spawn-points", "gas-markers", "liquids", "map-info"
FLOOR_FIELDS = ("areaIds", "floorDecalIds", "floorPaint")
TILE_TYPE = {"ns": "SS3D.Systems.Tile", "asm": "SS3D.Systems"}
SINGLE, CARDINAL = "SavedTileSingleLocation", "SavedTileCardinalLocation"
# Each known chunk's list of records and how its records are keyed. Every other top-level field is a ("field", ...).
RECORD_LISTS = {AREAS: "records", SPAWNS: "records", GAS: "records", LIQUIDS: "balls", MAP_INFO: "tags"}


class MapError(Exception):
    """A file this tool can't read as a station map."""


def _load_json(path):
    return json.loads(pathlib.Path(path).read_text(encoding="utf8"))


class Tables:
    """The generated tables: asset layers and footprints, and which schema version added which field."""

    def __init__(self, asset_layers=None, schema_fields=None):
        layers = asset_layers if asset_layers is not None else _load_json(ASSET_LAYERS)
        self.layers = layers["layers"]
        self.wall_mount = set(layers["wallMountLayers"])
        self.assets = layers["assets"]
        self.by_name = {}
        for asset_id, asset in self.assets.items():
            self.by_name.setdefault(asset["name"].lower(), asset_id)
        fields = schema_fields if schema_fields is not None else _load_json(SCHEMA_FIELDS)
        self.introduced = {field: entry["version"] for entry in fields["versions"] for field in entry["fields"]}

    def asset_of(self, record):
        """The asset id of a saved tile object or item, by id, else by name (schema 1 saves have no id)."""
        asset_id = record.get("id") or ""
        if asset_id in self.assets:
            return asset_id
        name = record.get("tileObjectSOName") or record.get("itemName") or ""
        return self.by_name.get(name.lower(), asset_id or name)

    def layer_of(self, record):
        asset = self.assets.get(self.asset_of(record))
        return asset["layer"] if asset else "?" + (record.get("id") or record.get("tileObjectSOName") or "")

    def footprint(self, record):
        """World cell offsets the object covers from its anchor (TileObjectSo.GetGridOffsetList)."""
        asset = self.assets.get(self.asset_of(record))
        width, height = (asset["width"], asset["height"]) if asset else (1, 1)
        direction = record.get("dir", 0)
        if direction % 2:
            return [(0, 0)]
        offsets = []
        for x in range(width):
            for z in range(height):
                offsets.append({2: (-z, x), 4: (x, z), 6: (z, -x)}.get(direction, (-x, -z)))
        return offsets


_TABLES = None


def tables():
    global _TABLES
    if _TABLES is None:
        _TABLES = Tables()
    return _TABLES


def rounded(value, step=100):
    return round(value * step)


def cell(position):
    return round(position["x"]), round(position["z"])


class StationMap:
    """A decoded map: the envelope fields, the chunk order, each chunk's raw payload string and the elements."""

    def __init__(self, envelope, contributors, raw, elements, layout):
        self.envelope = envelope  # schemaVersion, envelopeType, createdAt, gameVersion (no chunks)
        self.contributors = contributors  # chunk order
        self.raw = raw  # contributor -> payloadJson as read, reused when a chunk comes through unchanged
        self.elements = elements  # key -> record
        self.layout = layout  # contributor -> top-level payload key order, for encoding

    @property
    def schema(self):
        return self.envelope.get("schemaVersion", 1)


def contributor_of(key):
    kind = key[0]
    if kind in ("chunk", "tile", "floor", "item"):
        return TILEMAP
    if kind in ("field", "chunk-raw"):
        return key[1]
    return {"area": AREAS, "spawn": SPAWNS, "gas": GAS, "liquid": LIQUIDS, "tag": MAP_INFO}[kind]


def _add(elements, key, value):
    if key in elements:
        n = 2
        while key + (f"#{n}",) in elements:
            n += 1
        key = key + (f"#{n}",)
    elements[key] = value


def _record_key(contributor, record):
    if contributor == AREAS:
        return ("area", record.get("id"))
    if contributor == SPAWNS:
        x, z = cell(record.get("position") or {"x": 0, "z": 0})
        return ("spawn", record.get("kind", 0), x, z, record.get("beaconName") or "")
    if contributor == GAS:
        x, z = cell(record.get("Position") or {"x": 0, "z": 0})
        return ("gas", x, z, record.get("Line", 0))
    if contributor == LIQUIDS:
        p = record.get("position") or record.get("Position") or {}
        return ("liquid", rounded(p.get("x", 0)), rounded(p.get("y", 0)), rounded(p.get("z", 0)))
    if contributor == MAP_INFO:
        return ("tag", record)
    raise KeyError(contributor)


def _decode_tilemap(payload, elements, table):
    for name, value in payload.items():
        if name not in ("savedChunkList", "savedItemList", "references"):
            elements[("field", TILEMAP, name)] = value
    refs = {ref["rid"]: ref for ref in (payload.get("references") or {}).get("RefIds", [])}
    for chunk in payload.get("savedChunkList") or []:
        cx, cy = chunk["chunkKey"]["x"], chunk["chunkKey"]["y"]
        origin = chunk["originPosition"]
        ox, oz = round(origin["x"]), round(origin["z"])
        if (ox, oz) != (cx * CHUNK_SIZE, cy * CHUNK_SIZE):
            raise MapError(f"chunk {cx},{cy} has origin {ox},{oz}, not its key times {CHUNK_SIZE}")
        _add(elements, ("chunk", cx, cy), {"originPosition": origin})
        for field in FLOOR_FIELDS:
            for index, value in enumerate(chunk.get(field) or []):
                if value:
                    elements[("floor", ox + index % CHUNK_SIZE, oz + index // CHUNK_SIZE, field)] = value
        for tile in chunk.get("savedTiles") or []:
            ref = refs.get(tile.get("rid"))
            if ref is None:
                raise MapError(f"chunk {cx},{cy} names tile rid {tile.get('rid')}, which has no record")
            data, kind = ref["data"], ref["type"]["class"]
            if kind == SINGLE:
                x, y = ox + data["_x"], oz + data["_y"]
                record = data["_placedSaveObject"]
                _add(elements, ("tile", x, y, table.layer_of(record)), record)
            elif kind == CARDINAL:
                x, y = ox + data["x"], oz + data["y"]
                for record in data["_placedSaveObjects"]:
                    _add(elements, ("tile", x, y, table.layer_of(record), record.get("dir", 0)), record)
            else:
                raise MapError(f"unknown tile location type {kind}")
    for item in payload.get("savedItemList") or []:
        p = item.get("worldPosition") or {}
        key = ("item", table.asset_of(item), rounded(p.get("x", 0)), rounded(p.get("y", 0)), rounded(p.get("z", 0)))
        _add(elements, key, item)


def decode_text(text, table=None):
    table = table or tables()
    try:
        document = json.loads(text)
    except ValueError as error:
        raise MapError(f"not JSON: {error}") from error
    if not isinstance(document, dict) or "chunks" not in document:
        raise MapError("not a station template (no chunks): a legacy Tilemaps map or a placeholder")
    envelope = {key: value for key, value in document.items() if key != "chunks"}
    contributors, raw, elements, layout = [], {}, {}, {}
    for chunk in document["chunks"]:
        contributor = chunk["contributorId"]
        if contributor in raw:
            raise MapError(f"two {contributor} chunks")
        contributors.append(contributor)
        raw[contributor] = chunk["payloadJson"]
        try:
            payload = json.loads(chunk["payloadJson"])
        except ValueError as error:
            raise MapError(f"{contributor} payload is not JSON: {error}") from error
        if contributor == TILEMAP:
            layout[contributor] = list(payload)
            _decode_tilemap(payload, elements, table)
        elif contributor in RECORD_LISTS and isinstance(payload, dict):
            layout[contributor] = list(payload)
            listed = RECORD_LISTS[contributor]
            for name, value in payload.items():
                if name != listed:
                    elements[("field", contributor, name)] = value
            for record in payload.get(listed) or []:
                _add(elements, _record_key(contributor, record), True if contributor == MAP_INFO else record)
        else:
            elements[("chunk-raw", contributor)] = payload
    return StationMap(envelope, contributors, raw, elements, layout)


def decode(path, table=None):
    return decode_text(pathlib.Path(path).read_text(encoding="utf8"), table)


def _dumps(value):
    return json.dumps(value, separators=(",", ":"), ensure_ascii=False)


def is_repeat(part):
    return isinstance(part, str) and part.startswith("#") and part[1:].isdigit()


def base_key(key):
    """The key without a "#n" repeat suffix."""
    return key[:-1] if len(key) > 2 and is_repeat(key[-1]) else key


def _encode_tilemap(elements, order, layout, table):
    layer_rank = {layer: index for index, layer in enumerate(table.layers)}
    chunks, tiles, floors, items, fields = {}, {}, {}, [], {}
    for key in order:
        value = elements[key]
        kind = key[0]
        if kind == "chunk":
            chunks[base_key(key)[1:]] = value
        elif kind == "tile":
            tiles[key] = value
        elif kind == "floor":
            floors[key] = value
        elif kind == "item":
            items.append(value)
        elif kind == "field" and key[1] == TILEMAP:
            fields[key[2]] = value

    def chunk_of(x, y):
        return x // CHUNK_SIZE, y // CHUNK_SIZE

    for key in list(tiles) + list(floors):
        if chunk_of(key[1], key[2]) not in chunks:
            cx, cy = chunk_of(key[1], key[2])
            chunks[(cx, cy)] = {"originPosition": {"x": float(cx * CHUNK_SIZE), "y": 0.0, "z": float(cy * CHUNK_SIZE)}}

    by_chunk = {position: [] for position in chunks}
    for key, record in tiles.items():
        by_chunk[chunk_of(key[1], key[2])].append((key, record))
    floor_arrays = {position: {field: [0] * (CHUNK_SIZE * CHUNK_SIZE) for field in FLOOR_FIELDS} for position in chunks}
    for key, value in floors.items():
        x, y, field = key[1], key[2], key[3]
        floor_arrays[chunk_of(x, y)][field][(y % CHUNK_SIZE) * CHUNK_SIZE + x % CHUNK_SIZE] = value

    rid = 1000
    saved_chunks, refs = [], []
    for (cx, cy), chunk in chunks.items():
        ox, oy = cx * CHUNK_SIZE, cy * CHUNK_SIZE
        # TileChunk.Save: by layer in enum order, then x, then y; a wall-mount cell is one record for all its sides.
        locations = {}
        for key, record in by_chunk[(cx, cy)]:
            layer = base_key(key)[3]
            cardinal = len(base_key(key)) == 5
            location = (layer_rank.get(layer, len(layer_rank)), layer, key[1] - ox, key[2] - oy, cardinal)
            locations.setdefault(location, []).append(record)
        saved_tiles = []
        for (_, _, x, y, cardinal), records in sorted(locations.items()):
            if cardinal:
                records.sort(key=lambda record: record.get("dir", 0))
                data = {"_placedSaveObjects": records, "x": x, "y": y}
                saved = [(CARDINAL, data)]
            else:
                saved = [(SINGLE, {"_placedSaveObject": record, "_x": x, "_y": y}) for record in records]
            for kind, data in saved:
                refs.append({"rid": rid, "type": {"class": kind, **TILE_TYPE}, "data": data})
                saved_tiles.append({"rid": rid})
                rid += 1
        arrays = floor_arrays[(cx, cy)]
        saved_chunks.append({
            "chunkKey": {"x": cx, "y": cy},
            "originPosition": chunk["originPosition"],
            "savedTiles": saved_tiles,
            # TileChunk.Save writes null (JsonUtility: []) for an all-zero array.
            **{field: arrays[field] if any(arrays[field]) else [] for field in FLOOR_FIELDS},
        })

    built = {"savedChunkList": saved_chunks, "savedItemList": items, "references": {"version": 2, "RefIds": refs}}
    built.update(fields)
    names = layout or ["mapName", "hasAuthoredAreas", "savedChunkList", "savedItemList", "savedAreas", "references"]
    return {name: built[name] for name in names if name in built} | {k: v for k, v in built.items() if k not in names}


def encode_payload(contributor, elements, order, layout, table=None):
    """One chunk's payload from its elements, keys in `order`."""
    table = table or tables()
    if contributor == TILEMAP:
        return _encode_tilemap(elements, order, layout, table)
    keys = [key for key in order if contributor_of(key) == contributor]
    raw = [key for key in keys if key[0] == "chunk-raw"]
    if raw:
        return elements[raw[0]]
    listed = RECORD_LISTS[contributor]
    built = {listed: [key[1] if contributor == MAP_INFO else elements[key] for key in keys if key[0] != "field"]}
    built.update({key[2]: elements[key] for key in keys if key[0] == "field"})
    names = layout or list(built)
    return {name: built[name] for name in names if name in built} | {k: v for k, v in built.items() if k not in names}


def encode(envelope, contributors, elements, order, layouts, reuse=None, table=None):
    """The map file's text. `reuse` maps a contributor to a raw payload string to write as is (the chunk came
    through the merge unchanged from one side)."""
    reuse = reuse or {}
    chunks = []
    for contributor in contributors:
        if contributor in reuse:
            payload = reuse[contributor]
        else:
            payload = _dumps(encode_payload(contributor, elements, order, layouts.get(contributor), table))
        chunks.append({"contributorId": contributor, "payloadJson": payload})
    return _dumps({**envelope, "chunks": chunks})


def canonical(station):
    """The content without createdAt and gameVersion, every element in key order: equal for equal content."""
    envelope = {key: value for key, value in station.envelope.items() if key not in ("createdAt", "gameVersion")}
    elements = sorted((repr(key), _dumps(normalized(key, value))) for key, value in station.elements.items())
    return _dumps({"envelope": envelope, "elements": elements})


def content_hash(station):
    return hashlib.sha256(canonical(station).encode("utf8")).hexdigest()


def normalized(key, value):
    """The part of a record a comparison looks at. Tile objects and items with an id drop their name, so a renamed
    prefab is no change (the design's "keying by prefab GUID"). An empty string is dropped: JsonUtility loads a missing
    string field as "", so a build that writes beaconName "" and one that leaves it out saved the same map."""
    if not isinstance(value, dict):
        return value
    named = key[0] in ("tile", "item") and value.get("id")
    return {k: v for k, v in value.items() if v != "" and not (named and k in ("tileObjectSOName", "itemName"))}


def same(key, a, b):
    return normalized(key, a) == normalized(key, b)


def describe(key):
    """A key as a short readable string, e.g. "tile 12,-40 Turf"."""
    kind = key[0]
    suffix = f" {key[-1]}" if base_key(key) != key else ""
    key = base_key(key)
    if kind == "tile":
        sides = {0: "N", 2: "E", 4: "S", 6: "W"}
        return f"tile {key[1]},{key[2]} {key[3]}" + (f" {sides.get(key[4], key[4])}" if len(key) == 5 else "") + suffix
    if kind == "floor":
        return f"{key[3]} {key[1]},{key[2]}" + suffix
    if kind == "chunk":
        return f"chunk {key[1]},{key[2]}" + suffix
    if kind == "item":
        return f"item {key[1]} at {key[2] / 100:g},{key[3] / 100:g},{key[4] / 100:g}" + suffix
    if kind == "spawn":
        return f"spawn kind {key[1]} {key[2]},{key[3]}" + (f" {key[4]}" if key[4] else "") + suffix
    if kind == "gas":
        return f"gas marker {key[1]},{key[2]} line {key[3]}" + suffix
    if kind == "liquid":
        return f"liquid {key[1] / 100:g},{key[2] / 100:g},{key[3] / 100:g}" + suffix
    if kind == "area":
        return f"area {key[1]}" + suffix
    if kind == "tag":
        return f"tag {key[1]}" + suffix
    if kind == "field":
        return f"{key[1]}.{key[2]}" + suffix
    return f"{key[1]} chunk" + suffix


def world_cell(key, value=None):
    """The (x, z) cell an element sits in, or None (areas, tags, fields)."""
    kind = key[0]
    if kind in ("tile", "floor"):
        return key[1], key[2]
    if kind == "item" and isinstance(value, dict):
        return cell(value.get("worldPosition") or {"x": 0, "z": 0})
    if kind == "item":
        return round(key[2] / 100), round(key[4] / 100)
    if kind in ("spawn",):
        return key[2], key[3]
    if kind == "gas":
        return key[1], key[2]
    if kind == "liquid":
        return round(key[1] / 100), round(key[3] / 100)
    if kind == "chunk":
        return key[1] * CHUNK_SIZE, key[2] * CHUNK_SIZE
    return None


def item_name(record):
    return record.get("tileObjectSOName") or record.get("itemName") or record.get("displayName") or record.get("beaconName") or ""
