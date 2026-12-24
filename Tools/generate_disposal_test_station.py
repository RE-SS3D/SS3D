#!/usr/bin/env python3
"""Builds the disposals test station: one brightly lit hall with every disposal piece, machine and item.

Writes Builds/Game/Data/StationTemplates/disposaltest.json, where the game lists it. Run from anywhere; no Unity
needed. --map prints the layout.

The hall, north up:
  north-west  a unit, a bent run and an outlet
  west        the sorting office: a unit and a delivery chute merge, then Cargo Bay, Medbay and wrapped parcels
              are each sorted off; everything else comes out at the far end. Filled parcels of several shapes, and
              before the chute crates and lockers, wrapped and not
  north       a unit through both rotators: right turn, then left
  north, west of it  a unit feeding a junction and a ring back into it: whatever goes in goes round until it stops
  north-east  a unit feeding a Y-junction that splits at random
  south-east  two units merging through a mirrored junction
  outer ring  one long run, for riding
  south       bare plating, the pipe dispenser, rapid pipe dispensers, loose pieces and tools for building
Pipes run over bare plating so they can be seen and clicked.
"""

import argparse
import datetime
import json
import re
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent / "map_import"))
from asset_ids import SCHEMA_VERSION  # noqa: E402

ROOT = Path(__file__).resolve().parent.parent
TILES = ROOT / "Assets/Content/Data/TileMap/Resources"
DATA = ROOT / "Assets/Content/Data"
CONSTRUCT_PREFAB = ROOT / "Assets/Content/WorldObjects/Items/Functional/Tools/Logistics/DisposalConstruct.prefab"
OUTPUT = ROOT / "Builds/Game/Data/StationTemplates/disposaltest.json"

NORTH, EAST, SOUTH, WEST = 0, 2, 4, 6
STEP = {NORTH: (0, 1), EAST: (1, 0), SOUTH: (0, -1), WEST: (-1, 0)}
CHUNK = 16
# TileLayer.WallMountHigh and WallMountLow hold up to four objects a cell.
CARDINAL_LAYERS = {5, 6}

# The hall's inside, inclusive.
MIN_X, MAX_X, MIN_Z, MAX_Z = -12, 12, -9, 9
BUILDING_AREA = {(x, z) for x in range(-5, 3) for z in range(-6, -3)}
PILLARS = [(-3, 6), (3, 6), (-10, 4), (0, 4), (3, -2), (-5, -2), (-10, -4), (9, 1)]

# Destinations (DisposalDestination) and what a sorting junction stores: one bit each, bit 0 meaning wrapped parcels.
DISPOSALS, CARGO_BAY, MEDBAY = 1, 2, 9
SORTS_WRAPPED = 1

# DisposalPiece.
PIPE, BENT, JUNCTION, SORTING, UNIT, OUTLET, CHUTE, BROKEN, ROTATOR, TRUNK = 0, 1, 2, 5, 7, 8, 9, 10, 11, 13
# Including the mirrored rotator, which a loose rotator flips into.
PIECES = 14
MACHINES = ("DisposalBin", "DisposalOutlet", "DeliveryChute")


class Assets:
    """Tile and item assets by name, with the id and layer a save records."""

    def __init__(self):
        self.files = {path.stem: path for path in TILES.rglob("*.asset")}
        self.by_guid = {}
        for meta in DATA.rglob("*.asset.meta"):
            found = re.search(r"^guid: (\w+)", meta.read_text(encoding="utf-8"), re.M)
            if found:
                self.by_guid[found.group(1)] = meta.with_suffix("")
        self.cache = {}

    def get(self, name):
        if name not in self.cache:
            text = self.files[name].read_text(encoding="utf-8")
            guid = re.search(r"PrefabAsset: \{fileID: \d+, guid: (\w+)", text).group(1)
            reference = self.by_guid[guid].read_text(encoding="utf-8")
            layer = re.search(r"^  layer: (\d+)", text, re.M)
            self.cache[name] = (re.search(r"^  Id: (\w+)", reference, re.M).group(1),
                                int(layer.group(1)) if layer else None)
        return self.cache[name]


def rest_heights():
    """How high each loose piece's pivot sits when its collider stands on the floor."""
    text = CONSTRUCT_PREFAB.read_text(encoding="utf-8")
    boxes = re.findall(r"centre: \{x: [^,]+, y: ([^,]+), z: [^}]+\}\s*size: \{x: [^,]+, y: ([^,]+),", text)
    if len(boxes) != PIECES:
        raise SystemExit(f"{CONSTRUCT_PREFAB.name} has {len(boxes)} looks, expected {PIECES}")
    return [round(float(size) / 2 - float(centre), 3) for centre, size in boxes]


def setup(key, **values):
    return {"key": key, "json": json.dumps(values, separators=(",", ":"))}


def holding(assets, *names):
    """What a parcel holds: the setup its container saves."""
    return setup("container:Container", items=[
        {"id": assets.get(name)[0], "itemName": name, "position": {"x": index, "y": 0}, "count": 1}
        for index, name in enumerate(names)])


class Station:
    def __init__(self, assets):
        self.assets = assets
        self.tiles = {}  # (layer, x, z) -> list of saved objects
        self.items = []

    def place(self, name, cell, direction=NORTH, *entries):
        asset_id, layer = self.assets.get(name)
        placed = self.tiles.setdefault((layer, *cell), [])
        if placed and layer not in CARDINAL_LAYERS:
            raise SystemExit(f"{name} and {placed[0]['tileObjectSOName']} both want layer {layer} at {cell}")
        record = {"id": asset_id, "tileObjectSOName": name,
                  "origin": {"x": cell[0] % CHUNK, "y": cell[1] % CHUNK}, "dir": direction}
        if entries:
            record["setup"] = list(entries)
        placed.append(record)

    def item(self, name, x, z, y=0.15, *entries):
        asset_id, _ = self.assets.get(name)
        record = {"id": asset_id, "itemName": name, "worldPosition": {"x": x, "y": y, "z": z},
                  "rotation": {"x": 0.0, "y": 0.0, "z": 0.0, "w": 1.0}}
        if entries:
            record["setup"] = list(entries)
        self.items.append(record)

    def segment(self, cell, *ends):
        bits = 0
        for direction in ends:
            bits |= 1 << direction
        self.place("DisposalPipes", cell, NORTH, setup("disposal.pipe", ends=bits, fixedShape=True))

    def run(self, cells, head=None, tail=None):
        """Segments along neighbouring cells; head and tail open the first and last toward a junction."""
        for index, cell in enumerate(cells):
            ends = [head] if index == 0 and head is not None else []
            ends += [tail] if index == len(cells) - 1 and tail is not None else []
            for other in (cells[index - 1] if index > 0 else None,
                          cells[index + 1] if index < len(cells) - 1 else None):
                if other is not None:
                    offset = (other[0] - cell[0], other[1] - cell[1])
                    ends.append(next(direction for direction, step in STEP.items() if step == offset))
            self.segment(cell, *ends)

    def fitting(self, name, cell, facing, sorts=None):
        entries = [] if sorts is None else [setup("disposal.pipe", sorts=sorts)]
        self.place(name, cell, facing, *entries)

    def unit(self, cell, facing=SOUTH):
        self.place("DisposalBin", cell, facing)

    def lay_trunks(self):
        """
        The segment under each machine becomes a trunk, facing the run it came from. Every other segment must have two
        ends, as in /tg/: one end draws as a straight pipe and lets nothing in from the other side.
        """
        pipe_layer = self.assets.get("DisposalPipes")[1]
        machines = [(x, z) for (_, x, z), placed in self.tiles.items()
                    if any(o["tileObjectSOName"] in MACHINES for o in placed)]
        for cell in machines:
            record = self.tiles[(pipe_layer, *cell)][0]
            bits = json.loads(record["setup"][0]["json"])["ends"]
            ends = [direction for direction in STEP if bits & (1 << direction)]
            if len(ends) != 1:
                raise SystemExit(f"the pipe under the machine at {cell} has {len(ends)} ends, a trunk has one")
            del self.tiles[(pipe_layer, *cell)]
            self.place("DisposalTrunk", cell, ends[0])
        for (layer, *cell), placed in self.tiles.items():
            for record in placed:
                if record["tileObjectSOName"] == "DisposalPipes":
                    bits = json.loads(record["setup"][0]["json"])["ends"]
                    if bin(bits).count("1") != 2:
                        raise SystemExit(f"the pipe at {tuple(cell)} has only one end")

    def outlet(self, cell, facing, tiles=None):
        entries = [] if tiles is None else [setup("disposal.outlet", tiles=tiles)]
        self.place("DisposalOutlet", cell, facing, *entries)


def line(start, end):
    """The cells from start to end along one axis, both included."""
    (x0, z0), (x1, z1) = start, end
    steps = max(abs(x1 - x0), abs(z1 - z0))
    return [(x0 + (x1 - x0) * i // steps, z0 + (z1 - z0) * i // steps) for i in range(steps + 1)] if steps else [start]


def path(*corners):
    cells = [corners[0]]
    for start, end in zip(corners, corners[1:]):
        cells += line(start, end)[1:]
    return cells


def build_shell(station):
    pipes = {(x, z) for (layer, x, z), placed in station.tiles.items()
             if any(o["tileObjectSOName"].startswith("Disposal") and layer == station.assets.get("DisposalPipes")[1]
                    for o in placed)}
    machines = {(x, z) for (layer, x, z) in station.tiles if layer == station.assets.get("DisposalBin")[1]}
    for x in range(MIN_X - 1, MAX_X + 2):
        for z in range(MIN_Z - 1, MAX_Z + 2):
            cell = (x, z)
            station.place("Plenum", cell)
            if x in (MIN_X - 1, MAX_X + 1) or z in (MIN_Z - 1, MAX_Z + 1) or cell in PILLARS:
                if cell in pipes or cell in machines:
                    raise SystemExit(f"a wall stands on the disposals at {cell}")
                station.place("DualGridSteelWall", cell)
            elif cell in machines or (cell not in pipes and cell not in BUILDING_AREA):
                station.place("TileWhite", cell)


def build_lights(station):
    for x in (-11, -8, -5, -2, 1, 4, 7, 10):
        station.place("LightTubeFixture", (x, MAX_Z + 1), SOUTH)
        station.place("LightTubeFixture", (x, MIN_Z - 1), NORTH)
    for z in (-7, -4, -1, 2, 5, 8):
        station.place("LightTubeFixture", (MAX_X + 1, z), WEST)
        station.place("LightTubeFixture", (MIN_X - 1, z), EAST)
    for pillar in PILLARS:
        for direction in (NORTH, EAST, SOUTH, WEST):
            station.place("LightTubeFixture", pillar, direction)


def build_power(station):
    """An APC on the south wall, fed by three storage units behind it."""
    station.place("APC", (0, MIN_Z - 1), NORTH)
    station.place("Cables", (0, MIN_Z - 1))
    for x in (-1, 0, 1):
        station.place("Cables", (x, MIN_Z - 2))
        station.place("Plenum", (x, MIN_Z - 2))
        station.place("TileWhite", (x, MIN_Z - 2))
        station.place("SMES", (x, MIN_Z - 2), SOUTH)


def build_disposals(station):
    # North-west: a unit, two bends and an outlet.
    station.run(path((-11, 8), (-8, 8), (-8, 6), (-6, 6)))
    station.unit((-11, 8))
    station.outlet((-6, 6), EAST)

    # The sorting office: a unit and a chute merge, three sorting junctions, then the default outlet.
    station.run(path((-11, 1), (-10, 1)), tail=EAST)
    station.unit((-11, 1))
    station.run(path((-11, -1), (-9, -1), (-9, 0)), tail=NORTH)
    # Its back to its own pipe: fed from the open floor to the south.
    station.place("DeliveryChute", (-11, -1), SOUTH)
    station.fitting("DisposalJunction", (-9, 1), EAST)
    station.segment((-8, 1), WEST, EAST)
    station.fitting("DisposalSorting", (-7, 1), EAST, sorts=1 << CARGO_BAY)
    station.run(path((-7, 0), (-7, -3)), head=NORTH)
    station.outlet((-7, -3), SOUTH)
    station.run(path((-6, 1), (-5, 1)), head=WEST, tail=EAST)
    station.fitting("DisposalSortingFlipped", (-4, 1), EAST, sorts=1 << MEDBAY)
    station.run(path((-4, 2), (-4, 3)), head=SOUTH)
    station.outlet((-4, 3), NORTH)
    station.segment((-3, 1), WEST, EAST)
    station.fitting("DisposalSorting", (-2, 1), EAST, sorts=SORTS_WRAPPED)
    station.run(path((-2, 0), (-2, -2)), head=NORTH)
    station.outlet((-2, -2), SOUTH)
    station.run(path((-1, 1), (1, 1)), head=WEST)
    station.outlet((1, 1), EAST)

    # North: a unit, a right turn at a rotator, a left turn at a mirrored one, then an outlet.
    station.run(path((0, 7), (0, 6)), tail=SOUTH)
    station.unit((0, 7))
    station.fitting("DisposalRotator", (0, 5), NORTH)
    station.segment((-1, 5), EAST, WEST)
    station.fitting("DisposalRotatorFlipped", (-2, 5), NORTH)
    station.run(path((-2, 4), (-2, 3)), head=NORTH)
    station.outlet((-2, 3), EAST)

    # A pipe loop: in from the unit, then round the ring and back into the junction's side for good.
    station.run(path((-9, 5), (-8, 5)), tail=EAST)
    station.unit((-9, 5))
    station.fitting("DisposalJunction", (-7, 5), EAST)
    station.run(path((-6, 5), (-5, 5), (-5, 4), (-7, 4)), head=WEST, tail=NORTH)

    # North-east: a Y-junction splitting at random.
    station.run(path((7, 7), (7, 5)), tail=SOUTH)
    station.unit((7, 7))
    station.fitting("DisposalYJunction", (7, 4), NORTH)
    station.run(path((6, 4), (5, 4)), head=EAST)
    station.outlet((5, 4), WEST)
    station.run(path((8, 4), (9, 4)), head=WEST)
    station.outlet((9, 4), EAST, tiles=4)

    # South-east: two units merging through a mirrored junction.
    station.run(path((4, -6), (6, -6)), tail=EAST)
    station.unit((4, -6))
    station.run(path((7, -3), (7, -5)), tail=SOUTH)
    station.unit((7, -3))
    station.fitting("DisposalJunctionFlipped", (7, -6), EAST)
    station.run(path((8, -6), (9, -6), (9, -3)), head=WEST)
    station.outlet((9, -3), NORTH)

    # The long way round, for riding.
    station.run(path((-11, -8), (11, -8), (11, 8), (3, 8)))
    station.unit((-11, -8), NORTH)
    station.outlet((3, 8), WEST, tiles=6)

    # Something to build onto: a short run over the bare plating.
    station.run(path((-3, -4), (0, -4)), head=WEST)
    station.outlet((0, -4), EAST)

    station.place("DisposalPipeDispenser", (-6, -5), EAST)
    station.lay_trunks()


def build_items(station):
    heights = rest_heights()

    for x, name in enumerate(("TrashBag", "TrashBag")):
        station.item(name, 5.0 + x * 0.6, 1.0)
    # The one kind of storage the package wrapper takes.
    station.item("SurvivalBox", 5.0, 3.0)
    station.item("PackageWrapper", 5.0, 2.0)
    station.item("PackageWrapper", 5.6, 2.0)
    station.item("DestinationTagger", 6.5, 1.0)
    station.item("DestinationTagger", 6.5, 2.0)
    station.item("BoxCutter", 7.0, 1.0)
    for x, z in ((7.8, -0.2), (-1.2, -3.0)):
        station.item("RapidPipeDispenser", x, z)

    for spot, base in (((5.0, -0.2), 0.0), ((-4.0, -3.0), 0.0)):
        for index, tool in enumerate(("Wrench", "Welder", "Crowbar", "ScrewdriverBlue", "Multitool")):
            station.item(tool, spot[0] + index * 0.55, spot[1] + base)

    # Filled parcels beside the sorting office's unit, most of them tagged; each takes the shape of what is in it.
    for index, (name, destination, content) in enumerate((
            ("Parcel", CARGO_BAY, "Crowbar"), ("ParcelSmall", MEDBAY, "EpinephrineMedipen"),
            ("ParcelBulky", DISPOSALS, "FireExtinguisher"), ("ParcelHuge", None, "OxygenTank"),
            ("Parcel", None, "M16A1"))):
        entries = [holding(station.assets, content)]
        if destination is not None:
            entries.append(setup("disposal.parcel", destination=destination))
        station.item(name, -11.0 + index * 1.2, 3.0, 0.4, *entries)

    # Before the chute: a wrapped crate to shove in, one to wrap, and a locker of each kind.
    station.place("SupplyCrate", (-11, -3), SOUTH, setup("disposal.wrapping", destination=CARGO_BAY))
    station.place("SupplyCrate", (-10, -3), SOUTH)
    station.place("Locker", (-9, -3), SOUTH)
    station.place("Locker", (-8, -3), SOUTH, setup("disposal.wrapping", destination=MEDBAY))
    station.item("PackageWrapper", -10.0, -2.0)
    station.item("DestinationTagger", -9.4, -2.0)
    station.item("BoxCutter", -9.4, -1.5)
    # For the shreds a torn-open parcel leaves.
    station.item("Mop", -9.9, -1.5)
    station.place("Sink", (-10, -1), SOUTH)
    # Canisters to wrap, and sheets for parcel notes.
    for x in (-7, -6):
        station.place("CanisterAir", (x, -2), SOUTH)
    for x in (-8.6, -8.3):
        station.item("Paper", x, -2.0)
    for x in (-11.8, -11.5):
        station.item("Paper", x, 3.6)

    junk = ("SodaCanCola", "SodaCanTonic", "SodaCanBeepyLime", "SodaCanCannedAir", "LightTubeBroken",
            "LightBulbBroken", "SodaCanDukePurpleTea", "SodaCanBeepsSoda")
    for heap, (x, z) in enumerate(((-11.0, 7.0), (-11.0, 2.0), (6.0, 7.0), (4.0, -5.0), (-11.0, -7.0))):
        for index in range(6):
            station.item(junk[(heap + index) % len(junk)], x + (index % 3) * 0.4, z + (index // 3) * 0.4)

    # One of each loose piece, unwrenched, south of the building area.
    for index, piece in enumerate((PIPE, BENT, JUNCTION, SORTING, TRUNK, UNIT, OUTLET, CHUTE, ROTATOR)):
        station.item("DisposalConstruct", -4.0 + index * 1.2, -7.0, heights[piece],
                     setup("disposal.construct", piece=piece, facing=NORTH, anchored=False))
    # A broken stub lies under the floor, so it stands on bare plating.
    station.item("DisposalConstruct", -5.0, -6.0, 0.0,
                 setup("disposal.construct", piece=BROKEN, facing=NORTH, anchored=True))


def tilemap_payload(station):
    chunks = {}
    for x in range(MIN_X - 1, MAX_X + 2):
        for z in range(MIN_Z - 2, MAX_Z + 2):
            chunks.setdefault((x // CHUNK, z // CHUNK), [])
    for (layer, x, z), placed in sorted(station.tiles.items()):
        chunks[(x // CHUNK, z // CHUNK)].append((layer, x % CHUNK, z % CHUNK, placed))

    references, saved_chunks, rid = [], [], 1000
    for (chunk_x, chunk_z), locations in sorted(chunks.items()):
        saved = []
        for layer, x, y, placed in sorted(locations, key=lambda entry: entry[:3]):
            if layer in CARDINAL_LAYERS:
                kind, data = "SavedTileCardinalLocation", {"_placedSaveObjects": placed, "x": x, "y": y}
            else:
                kind, data = "SavedTileSingleLocation", {"_placedSaveObject": placed[0], "_x": x, "_y": y}
            references.append({"rid": rid, "type": {"class": kind, "ns": "SS3D.Systems.Tile", "asm": "SS3D.Systems"},
                               "data": data})
            saved.append({"rid": rid})
            rid += 1

        areas = [0] * (CHUNK * CHUNK)
        for local_z in range(CHUNK):
            for local_x in range(CHUNK):
                cell = (chunk_x * CHUNK + local_x, chunk_z * CHUNK + local_z)
                if MIN_X <= cell[0] <= MAX_X and MIN_Z <= cell[1] <= MAX_Z and cell not in PILLARS:
                    areas[local_z * CHUNK + local_x] = 1

        saved_chunks.append({"chunkKey": {"x": chunk_x, "y": chunk_z},
                             "originPosition": {"x": chunk_x * CHUNK, "y": 0.0, "z": chunk_z * CHUNK},
                             "savedTiles": saved, "areaIds": areas, "floorDecalIds": []})

    return {"mapName": "DisposalTest", "hasAuthoredAreas": True, "savedChunkList": saved_chunks,
            "savedItemList": station.items, "savedAreas": [], "references": {"version": 2, "RefIds": references}}


def envelope(station):
    areas = {"authored": True, "records": [{
        "authored": True, "noApc": False, "id": 1, "displayName": "Disposals test hall", "parentTag": "",
        "apcWorldPosition": {"x": 0.0, "y": 0.0, "z": MIN_Z - 1}, "hasDepartmentalLightTint": False,
        "departmentalLightTint": {"r": 0.0, "g": 0.0, "b": 0.0, "a": 0.0}, "defaultRequiredAccessBits": 0,
        "lightingSwitchOn": True}]}
    jobs = ("Assistant", "Engineer", "Captain", "Security", "Doctor")
    spawns = {"records": [{"kind": 0, "jobName": job, "antagonistCategory": 0,
                           "position": {"x": 5.0 + index % 3, "y": 0.0, "z": -1.0 - index // 3}, "direction": 0}
                          for index, job in enumerate(jobs)]}

    def chunk(name, payload):
        return {"contributorId": name, "payloadJson": json.dumps(payload, separators=(",", ":"))}

    return {"schemaVersion": SCHEMA_VERSION, "envelopeType": "station-template",
            "createdAt": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%S.0000000Z"),
            "gameVersion": "0.5.0",
            "chunks": [chunk("tilemap", tilemap_payload(station)), chunk("map-info", {"tags": ["experimental_walls"]}),
                       chunk("areas", areas), chunk("spawn-points", spawns)]}


def print_map(station):
    """North up. Machines: U unit, O outlet, C chute, D dispenser, S storage unit. Pipes: = segment, T trunk,
    J junction, Y Y-junction, F sorting, R rotator. # wall, . floor, : bare plating."""
    marks = (("DisposalBin", "U"), ("DisposalOutlet", "O"), ("DeliveryChute", "C"), ("DisposalPipeDispenser", "D"),
             ("SMES", "S"), ("APC", "A"), ("DisposalSorting", "F"), ("DisposalSortingFlipped", "F"),
             ("DisposalYJunction", "Y"), ("DisposalJunction", "J"), ("DisposalJunctionFlipped", "J"),
             ("DisposalRotator", "R"), ("DisposalRotatorFlipped", "R"), ("DisposalPipes", "="), ("DisposalTrunk", "T"), ("DualGridSteelWall", "#"), ("TileWhite", "."), ("Plenum", ":"))
    names = {}
    for (_, x, z), placed in station.tiles.items():
        names.setdefault((x, z), set()).update(o["tileObjectSOName"] for o in placed)
    for z in range(MAX_Z + 1, MIN_Z - 3, -1):
        print("".join(next((mark for name, mark in marks if name in names.get((x, z), ())), " ")
                      for x in range(MIN_X - 1, MAX_X + 2)), z)


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--map", action="store_true", help="print the layout")
    args = parser.parse_args()

    station = Station(Assets())
    build_disposals(station)
    build_shell(station)
    build_lights(station)
    build_power(station)
    build_items(station)

    OUTPUT.write_text(json.dumps(envelope(station), indent=4) + "\n", encoding="utf-8", newline="\n")
    lights = sum(o["tileObjectSOName"] == "LightTubeFixture" for placed in station.tiles.values() for o in placed)
    print(f"{OUTPUT.relative_to(ROOT).as_posix()}: {len(station.tiles)} tile locations, {len(station.items)} items, "
          f"{lights} lights")
    if args.map:
        print_map(station)


if __name__ == "__main__":
    main()
