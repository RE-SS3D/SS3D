#!/usr/bin/env python3
"""Builds the disposals test station: a lit hall with every disposal piece, machine and item, a trash room, a small cargo bay and a room of department computers.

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
  west, outside  the trash room, on the plan of MetaStation's (its disposals area in MetaStation.dmm), a tile for a tile and
              without its belt in from the corridor, and with plain panes for its sliding panel doors, or nothing where
              one crosses a belt. The unit by the south-west door sends its load to the outlet; belts take it through
              the recycler, past the stacker, which picks out the sheets, and on to the mass driver and a blast door to
              space. The stacker's stacks go down a chute and come out in the hall
  south-west, outside  a small cargo bay and the Quartermaster's office, for trying the two Cargo jobs. The bay has the ordering
              console, an airlock in its south wall the cargo shuttle docks at, lockers, a photocopier, a table of stamps and labels and a
              counter open to the hall; the office is behind it, through
              a door only the Quartermaster's ID opens
  south-west, outside  the department room: a computer for each department that orders from Cargo free, with its disposal outlet
              beside it. Its floor is five rooms side by side without walls, each a department's, so each one's crates open
              on its own colour and nowhere else. The delivery chute in the cargo bay feeds the pipe along it, which
              sorts by tag; what nobody there takes comes out at its east end
  middle      a nuclear device, its disk, and where operatives start, without which Secret, Quickplay's mode, won't start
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
CARDINAL_LAYERS = {5, 6, 14}

# The hall's inside, inclusive.
MIN_X, MAX_X, MIN_Z, MAX_Z = -12, 12, -9, 9
BUILDING_AREA = {(x, z) for x in range(-5, 3) for z in range(-6, -3)}
# Kept plain for building on (TrashRoomBuildScenarios).
EMPTY_CORNER = {(x, z) for x in range(7, 13) for z in range(-7, -3)}

# The trash room as MetaStation has it, north up; its right-hand wall is the hall's. '#' wall, 'w' reinforced window, '.' floor,
# 'D' blast door, 'A' airlock, ' ' space. The two rows under it are the maintenance corridor along its south side,
# whose belt into the room, beside the airlock, is a wall here.
ROOM_PLAN = (
    "##wwwww#",
    "D.w....#",
    "#D#....#",
    "w.#....A",
    "#.#....#",
    "#......#",
    "#......#",
    "###A####",
    "#......#",
    "#......A",
    "########",
)
# Where MetaStation's mass driver is on the hall's grid; room() counts from it, y down as in the map file.
ROOM_ORIGIN = (MIN_X - 7, 6)


# The cargo bay and the Quartermaster's office, inside, inclusive: (x, z) corners. The hall's west wall closes the bay on the
# east and the trash room's south wall closes both on the north.
CARGO_BAY_ROOM = ((MIN_X - 8, MIN_Z), (MIN_X - 2, -4))
OFFICE_ROOM = ((MIN_X - 13, MIN_Z), (MIN_X - 10, -4))
BAY_DOOR, BAY_COUNTER, OFFICE_DOOR, OFFICE_WINDOW = (MIN_X - 1, -6), (MIN_X - 1, -8), (MIN_X - 9, -6), (MIN_X - 9, -8)
# The cargo shuttle, seven tiles wide and ten long, stands south of it, west of the department room.
CARGO_DOCK = (MIN_X - 8, MIN_Z - 1)


def inside(corners):
    (x0, z0), (x1, z1) = corners
    return {(x, z) for x in range(x0, x1 + 1) for z in range(z0, z1 + 1)}


# Each room's area id; a door belongs to the room it leads into, whose access it asks for.
HALL_AREA, BAY_AREA, OFFICE_AREA = 1, 2, 3
CARGO_AREAS = ({cell: BAY_AREA for cell in inside(CARGO_BAY_ROOM) | {BAY_DOOR, BAY_COUNTER, CARGO_DOCK}}
               | {cell: OFFICE_AREA for cell in inside(OFFICE_ROOM) | {OFFICE_DOOR}})
BAY_APC, OFFICE_APC, HALL_APC = (MIN_X - 6, MIN_Z - 1), (MIN_X - 10, MIN_Z - 1), (4, MIN_Z - 1)

# The department room, south of the hall, whose wall it shares: three columns for each department, west to east. Its number in
# Department, its name there, its DisposalDestination and its floor.
DEPARTMENTS = ((2, "Security", 7, "TileShuttleRed"), (3, "Engineering", 4, "TileShuttleOrange"), (4, "Medical", 9, "TileShuttleBlue"),
               (5, "Science", 12, "TileShuttlePurple"), (7, "Service", 19, "TileShuttleWhite"))
DEPARTMENT_ROOM = ((MIN_X - 3, MIN_Z - 7), (MIN_X + 11, MIN_Z - 2))
DEPARTMENT_DOOR, DEPARTMENT_AREA = (MIN_X + 4, MIN_Z - 1), 4
DEPARTMENT_PIPE = MIN_Z - 5
BAY_CHUTE = (MIN_X - 4, MIN_Z)
BAY_BEACON, DEPARTMENT_BEACON = (-19, -7), (-8, -13)
MULEBOT_START = (-20, -7)


def department_of(cell):
    return (cell[0] - DEPARTMENT_ROOM[0][0]) // 3


def department_middle(index):
    return DEPARTMENT_ROOM[0][0] + index * 3 + 1


def department_apc(index):
    return department_middle(index) + 1, DEPARTMENT_ROOM[0][1] - 1


ROOM_AREAS = CARGO_AREAS | {cell: DEPARTMENT_AREA + department_of(cell) for cell in inside(DEPARTMENT_ROOM)} | {DEPARTMENT_DOOR: HALL_AREA}


def room(x, y):
    return ROOM_ORIGIN[0] + x, ROOM_ORIGIN[1] - y


ROOM = {room(x - 1, y - 1): mark for y, row in enumerate(ROOM_PLAN) for x, mark in enumerate(row) if mark != " "}
ROOM_INSIDE = {cell for cell, mark in ROOM.items() if mark not in "#w"}
# What a lever, a button or a console works has its number (MachineLink).
BELT_LINK, STACKER_LINK, LAUNCH_LINK, VENT_LINK = 1, 2, 3, 4

# Destinations (DisposalDestination) and what a sorting junction stores: one bit each, bit 0 meaning wrapped parcels.
DISPOSALS, CARGO_BAY, MEDBAY = 1, 2, 9
SORTS_WRAPPED = 1

# DisposalPiece.
PIPE, BENT, JUNCTION, SORTING, UNIT, OUTLET, CHUTE, BROKEN, ROTATOR, TRUNK = 0, 1, 2, 5, 7, 8, 9, 10, 11, 13
# Including the mirrored rotator, which a loose rotator flips into.
PIECES = 14
# Just above a table's top, so what is put there drops onto it.
TABLE_TOP = 0.85
MACHINES = ("DisposalBin", "DisposalOutlet", "DeliveryChute")


class Assets:
    """Tile and item assets by file name, with the id, layer and name a save records."""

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
                                int(layer.group(1)) if layer else None, self.by_guid[guid].stem)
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
        {"id": assets.get(name)[0], "itemName": assets.get(name)[2], "position": {"x": index, "y": 0}, "count": 1}
        for index, name in enumerate(names)])


class Station:
    def __init__(self, assets):
        self.assets = assets
        self.tiles = {}  # (layer, x, z) -> list of saved objects
        self.items = []

    def place(self, name, cell, direction=NORTH, *entries):
        asset_id, layer, saved_name = self.assets.get(name)
        placed = self.tiles.setdefault((layer, *cell), [])
        if placed and layer not in CARDINAL_LAYERS:
            raise SystemExit(f"{name} and {placed[0]['tileObjectSOName']} both want layer {layer} at {cell}")
        record = {"id": asset_id, "tileObjectSOName": saved_name,
                  "origin": {"x": cell[0] % CHUNK, "y": cell[1] % CHUNK}, "dir": direction}
        if entries:
            record["setup"] = list(entries)
        placed.append(record)

    def item(self, name, x, z, y=0.15, *entries):
        asset_id, _, saved_name = self.assets.get(name)
        record = {"id": asset_id, "itemName": saved_name, "worldPosition": {"x": x, "y": y, "z": z},
                  "rotation": {"x": 0.0, "y": 0.0, "z": 0.0, "w": 1.0}}
        if entries:
            record["setup"] = list(entries)
        self.items.append(record)
        return record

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
    tiled = {(x, z) for x in range(MIN_X, MAX_X + 1) for z in range(MIN_Z, MAX_Z + 1)
             if (x, z) not in pipes and (x, z) not in machines and (x, z) not in BUILDING_AREA and (x, z) not in EMPTY_CORNER}
    # The walls have lamps; these light only the middle, which the lamps don't reach.
    lights = set()
    for x in range(MIN_X + 4, MAX_X - 3, 3):
        for z in range(MIN_Z + 4, MAX_Z - 3, 3):
            near = [(x + dx, z + dz) for dx, dz in sorted(((a, b) for a in (-1, 0, 1) for b in (-1, 0, 1)), key=lambda d: abs(d[0]) + abs(d[1]))]
            lights |= set([cell for cell in near if cell in tiled][:1])
    for x in range(MIN_X - 1, MAX_X + 2):
        for z in range(MIN_Z - 1, MAX_Z + 2):
            cell = (x, z)
            station.place("Plenum", cell)
            if x in (MIN_X - 1, MAX_X + 1) or z in (MIN_Z - 1, MAX_Z + 1):
                if ROOM.get(cell) == "A" or cell in (BAY_DOOR, BAY_COUNTER, DEPARTMENT_DOOR):
                    continue
                # The trash room's pipes run under the wall between the two, as a station's do.
                if cell in machines or (cell in pipes and cell[0] != MIN_X - 1):
                    raise SystemExit(f"a wall stands on the disposals at {cell}")
                station.place("DualGridSteelWall", cell)
            elif cell in machines or (cell not in pipes and cell not in BUILDING_AREA):
                station.place("TileLight" if cell in lights else "TileWhite", cell)

    for cell, mark in sorted(ROOM.items()):
        if cell[0] == MIN_X - 1:
            continue  # the hall's wall
        station.place("Plenum", cell)
        if mark in "#w":
            station.place("DualGridSteelWall" if mark == "#" else "DualGridSteelWindowReinforced", cell)
        elif mark == "." and cell not in pipes:
            station.place("TilePlating", cell)


def build_cargo(station):
    # The grey tile's asset file is spelled TIleGrey.
    for x in range(OFFICE_ROOM[0][0] - 1, MIN_X - 1):
        for z in range(MIN_Z - 1, -2):
            cell = (x, z)
            if cell in ROOM:
                continue  # the trash room's wall
            station.place("Plenum", cell)
            if cell == OFFICE_WINDOW:
                station.place("DualGridSteelWindowReinforced", cell)
            elif cell not in CARGO_AREAS:
                station.place("DualGridSteelWall", cell)
            elif cell not in (OFFICE_DOOR, CARGO_DOCK):
                station.place("TIleGrey" if CARGO_AREAS[cell] == BAY_AREA else "TileWood", cell)

    station.place("AirlockSupplyGlass", BAY_DOOR, EAST)
    station.place("AirlockSupply", OFFICE_DOOR, EAST)
    station.place("AirlockExternal", CARGO_DOCK, NORTH)
    # Where the crew hands things over.
    station.place("TIleGrey", BAY_COUNTER)
    station.place("TableSteel", BAY_COUNTER)

    station.place("CargoOrderingConsole", (-17, -4), SOUTH)
    for x in (-20, -19):
        station.place("LockerCargo", (x, -4), SOUTH)
    station.place("SupplyCrate", (-14, -9), NORTH)
    station.place("StationComputer", (-18, -4), SOUTH, setup("computer.bounties", terminal=True))
    station.place("BountyPad", (-17, -6), SOUTH)
    # Off both doors' way, with the tile on its left free: its sheets come out there.
    station.place("Photocopier", (-19, -9), NORTH)
    for x in (-16, -15, -14):
        station.place("TableSteel", (x, -4))
    for name, x, z in (("StampAccepted", -15.25, -3.85), ("StampDenied", -15.0, -3.85), ("PenBlack", -15.2, -4.2),
                       ("PaperBin", -14.75, -4.0), ("DestinationTagger", -14.25, -4.0), ("PackageWrapper", -13.85, -4.0),
                       ("HandLabeler", -16.2, -3.95), ("HandLabelerRefill", -15.95, -3.95), ("TonerCartridge", -15.7, -3.95)):
        station.item(name, x, z, TABLE_TOP)

    station.place("CargoOrderingConsole", (-22, -4), SOUTH)
    station.place("LockerQM", (-25, -4), SOUTH)
    station.place("OfficeChair", (-24, -8), NORTH)
    station.place("PlantEarth", (-25, -9))
    for x in (-24, -23):
        station.place("TableWood", (x, -7))
    for name, x, z in (("StampQM", -24.25, -6.85), ("StampAccepted", -24.0, -6.85), ("StampDenied", -23.75, -6.85),
                       ("PenBlue", -24.2, -7.2), ("PaperBin", -23.0, -7.0)):
        station.item(name, x, z, TABLE_TOP)

    for x in (-24, -19, -15):
        station.place("LightTubeFixture", (x, MIN_Z - 1), NORTH)
    for x in (-24, -18, -15):
        station.place("LightTubeFixture", (x, -3), SOUTH)
    station.place("LightTubeFixture", (OFFICE_ROOM[0][0] - 1, -6), EAST)
    station.place("LightTubeFixture", (BAY_DOOR[0], -5), WEST)
    station.place("LightTubeFixture", (OFFICE_DOOR[0], -5), EAST)
    station.place("LightTubeFixture", (OFFICE_DOOR[0], -5), WEST)

    # One circuit for both rooms, in their south wall, fed from behind the office's west wall.
    for apc in (BAY_APC, OFFICE_APC):
        station.place("APC", apc, NORTH)
    west = OFFICE_ROOM[0][0] - 2
    for x in range(west + 1, BAY_APC[0] + 1):
        station.place("Cables", (x, MIN_Z - 1))
    for z in range(MIN_Z - 1, MIN_Z + 2):
        for name in ("Plenum", "TileWhite", "Cables"):
            station.place(name, (west, z))
        station.place("SMES", (west, z), EAST)


def build_departments(station):
    (west, south), (east, north) = DEPARTMENT_ROOM
    # From the bay's chute under its wall and into the room, along it, and up to the outlet for the rest.
    station.place("DeliveryChute", BAY_CHUTE, NORTH)
    line_in = path(BAY_CHUTE, (BAY_CHUTE[0], DEPARTMENT_PIPE), (west, DEPARTMENT_PIPE))
    station.run(line_in, tail=EAST)
    for index, (department, _, destination, _) in enumerate(DEPARTMENTS):
        x = department_middle(index)
        station.fitting("DisposalSorting", (x, DEPARTMENT_PIPE), EAST, sorts=1 << destination)
        station.run(path((x, DEPARTMENT_PIPE - 1), (x, south)), head=NORTH)
        station.outlet((x, south), NORTH, tiles=1)
        station.place("StationComputer", (x - 1, south), NORTH, setup("computer.department", department=department))
        if index < len(DEPARTMENTS) - 1:
            station.run([(x + 1, DEPARTMENT_PIPE), (x + 2, DEPARTMENT_PIPE)], head=WEST, tail=EAST)
        else:
            station.run(path((x + 1, DEPARTMENT_PIPE), (x + 1, north - 1)), head=WEST)
            station.outlet((x + 1, north - 1), WEST, tiles=1)

        apc = department_apc(index)
        station.place("APC", apc, NORTH)
        station.place("Cables", apc)
    for cell in line_in:
        if cell[1] < MIN_Z - 1 and cell[0] < west - 1:
            station.place("Plenum", cell)

    for x in range(west - 1, east + 2):
        for z in range(south - 1, north + 1):
            cell = (x, z)
            station.place("Plenum", cell)
            if cell not in ROOM_AREAS:
                station.place("DualGridSteelWall", cell)
            else:
                # Over the pipes too, so each department's floor is one whole block.
                station.place(DEPARTMENTS[department_of(cell)][3], cell)
    station.place("Airlock", DEPARTMENT_DOOR, NORTH)

    for x in range(department_apc(0)[0], department_apc(len(DEPARTMENTS) - 1)[0] + 1):
        for name in ("Plenum", "TileWhite", "Cables"):
            station.place(name, (x, south - 2))
    for x in range(department_apc(2)[0] - 1, department_apc(2)[0] + 2):
        station.place("SMES", (x, south - 2), SOUTH)


def build_lights(station):
    for x, y, direction in ((0, -1, SOUTH), (-1, 5, EAST), (-1, 3, EAST), (6, 0, WEST), (6, 5, WEST), (4, 6, NORTH), (1, 3, EAST),
                            (1, 9, NORTH), (4, 9, NORTH)):
        station.place("LightTubeFixture", room(x, y), direction)
    for x in range(MIN_X + 1, MAX_X, 3):
        station.place("LightTubeFixture", (x, MAX_Z + 1), SOUTH)
        if (x, MIN_Z - 1) != HALL_APC:
            station.place("LightTubeFixture", (x, MIN_Z - 1), NORTH)
    for z in range(MIN_Z + 2, MAX_Z, 3):
        station.place("LightTubeFixture", (MAX_X + 1, z), WEST)
        station.place("LightTubeFixture", (MIN_X - 1, z), EAST)
    (west, south), (east, north) = DEPARTMENT_ROOM
    for index in range(len(DEPARTMENTS)):
        x = department_middle(index)
        # Beside the door, for the department it opens on.
        station.place("LightTubeFixture", (x + 1 if (x, north + 1) == DEPARTMENT_DOOR else x, north + 1), SOUTH)
        station.place("LightTubeFixture", (x - 1, south - 1), NORTH)
    station.place("LightTubeFixture", (west - 1, south + 2), EAST)
    station.place("LightTubeFixture", (east + 1, south + 2), WEST)


def build_power(station):
    """An APC on the south wall, fed by three storage units behind it."""
    station.place("APC", HALL_APC, NORTH)
    station.place("Cables", HALL_APC)
    for x in range(HALL_APC[0] - 1, HALL_APC[0] + 2):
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

    # Into the trash room, onto its belt; and what its stacker sends down the chute, back out into the hall.
    station.run(path((MIN_X, -1), room(1, 7), room(1, 5), room(0, 5)))
    station.unit((MIN_X, -1))
    station.outlet(room(0, 5), EAST)
    station.run(path(room(2, 3), room(2, 2), (MIN_X, 4), (MIN_X, 6)))
    station.place("DeliveryChute", room(2, 3), EAST)
    station.outlet((MIN_X, 6), EAST)

    station.place("DisposalPipeDispenser", (-6, -5), EAST)
    station.lay_trunks()


def linked(number):
    return setup("machine.link", id=number)


def build_trash_room(station):
    """MetaStation's machines where it has them."""
    for cell, mark in ROOM.items():
        if mark == "A":
            station.place("AirlockMaintenance", cell, EAST if cell[0] == MIN_X - 1 else NORTH)

    # In from the outlet, through the recycler, round past the stacker and up to the driver.
    belts = [((1, 5), EAST), ((2, 5), EAST), ((4, 5), NORTH), ((4, 4), WEST), ((3, 4), WEST), ((2, 4), WEST),
             ((1, 4), WEST), ((0, 4), NORTH), ((0, 3), NORTH), ((0, 2), NORTH), ((0, 1), NORTH), ((3, 3), WEST)]
    for cell, direction in belts:
        station.place("ConveyorBelt", room(*cell), direction, linked(BELT_LINK))
    station.place("Recycler", room(3, 5), EAST, linked(BELT_LINK))
    # In from the belt to its south, out onto the one to its west.
    station.place("StackingMachine", room(4, 3), NORTH, linked(STACKER_LINK), setup("stacker", side=1))
    station.place("StackingConsole", room(6, 3), WEST, linked(STACKER_LINK))
    station.place("ConveyorLever", room(2, 0), SOUTH, linked(BELT_LINK))

    station.place("MassDriver", room(0, 0), WEST, linked(LAUNCH_LINK))
    station.place("BlastDoor", room(-1, 0), WEST, linked(LAUNCH_LINK))
    station.place("LaunchConsole", room(1, 1), EAST, linked(LAUNCH_LINK))
    # The vent door between the belts and the driver, open until its button or a launch shuts it. A launch does so in place
    # of MetaStation's pair of air shield generators, and opens it again after.
    station.place("BlastDoor", room(0, 1), NORTH, linked(VENT_LINK), setup("blastdoor", open=True, sealsFor=LAUNCH_LINK))
    station.place("DoorButton", room(1, 2), EAST, linked(VENT_LINK))

    # The glass screen between the belts and the room, from the chute round the stacker to the south wall. MetaStation has
    # small sliding doors in it at (3, 3), (4, 4) and (4, 5), here plain panes: the airlock at (2, 6) leads to the belts. The
    # one across a belt, (2, 3) east, is left out.
    for cell, sides in (((2, 3), (NORTH, SOUTH, WEST)), ((3, 3), (NORTH,)), ((4, 3), (NORTH, EAST)), ((4, 4), (EAST,)),
                        ((4, 5), (EAST,))):
        for side in sides:
            station.place("GlassPane", room(*cell), side)

    station.place("PlasticChairGrey", room(2, 1), WEST)
    station.place("Locker", room(5, 0), SOUTH)
    # Things to send down the belts: its litter, scrap the recycler takes, and a crate.
    for name, x, y in (("TrashBag", 0, 2), ("SodaCanCola", 3, 4), ("TrashBag", 1, 4), ("LightTubeBroken", 2, 4)):
        station.item(name, *room(x, y), 0.32 if name == "LightTubeBroken" else 0.45)
    for index, name in enumerate(("Crowbar", "Wrench", "FireExtinguisher", "Welder", "ScrewdriverBlue", "Multitool")):
        station.item(name, room(3, 1)[0] + (index % 3) * 0.5, room(3, 1)[1] - (index // 3) * 0.5)
    station.place("SupplyCrate", room(4, 7), SOUTH)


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

    # To build belts, a lever, buttons and glass panes with.
    for index, sheets in enumerate(("SteelSheet", "SteelSheet", "SteelSheet", "GlassSheet", "ElectricalCable")):
        station.item(sheets, 5.0 + index * 0.55, -1.0)

    # Filled parcels beside the sorting office's unit, most of them tagged; each takes the shape of what is in it,
    # so how high its middle lies on the floor goes by that.
    for index, (name, destination, content, height) in enumerate((
            ("Parcel", CARGO_BAY, "Crowbar", 0.08), ("ParcelSmall", MEDBAY, "EpinephrineMedipen", 0.08),
            ("ParcelBulky", DISPOSALS, "FireExtinguisher", 0.2), ("ParcelHuge", None, "OxygenTank", 0.13),
            ("Parcel", None, "M16A1", 0.08))):
        entries = [holding(station.assets, content)]
        if destination is not None:
            entries.append(setup("disposal.parcel", destination=destination))
        parcel = station.item(name, -11.0 + index * 1.2, 3.0, height, *entries)
        # Its sticker to the south, where the camera starts.
        parcel["rotation"] = {"x": 0.0, "y": 1.0, "z": 0.0, "w": 0.0}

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

    # A round in Secret or Nuclear Emergency needs both (MapValidator).
    station.place("NukeCart", (4, 5), SOUTH)
    station.item("NuclearAuthenticationDisk", 5.0, 5.0)

    junk = ("SodaCanCola", "SodaCanTonic", "SodaCanBeepyLime", "SodaCanCannedAir", "LightTubeBroken",
            "LightBulbBroken", "SodaCanDukePurpleTea", "SodaCanBeepsSoda")
    for heap, (x, z) in enumerate(((-11.0, 7.0), (-11.0, 2.0), (6.0, 7.0), (4.0, -5.0), (-11.0, -7.0))):
        for index in range(6):
            name = junk[(heap + index) % len(junk)]
            # A light tube stays where it is put, so that is on the floor; the rest drop.
            station.item(name, x + (index % 3) * 0.4, z + (index // 3) * 0.4, 0.045 if name == "LightTubeBroken" else 0.15)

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
    for _, x, z in station.tiles:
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
                hall = MIN_X <= cell[0] <= MAX_X and MIN_Z <= cell[1] <= MAX_Z
                if cell in ROOM_AREAS:
                    areas[local_z * CHUNK + local_x] = ROOM_AREAS[cell]
                elif hall or cell in ROOM_INSIDE:
                    areas[local_z * CHUNK + local_x] = HALL_AREA

        saved_chunks.append({"chunkKey": {"x": chunk_x, "y": chunk_z},
                             "originPosition": {"x": chunk_x * CHUNK, "y": 0.0, "z": chunk_z * CHUNK},
                             "savedTiles": saved, "areaIds": areas, "floorDecalIds": []})

    return {"mapName": "DisposalTest", "hasAuthoredAreas": True, "savedChunkList": saved_chunks,
            "savedItemList": station.items, "savedAreas": [], "references": {"version": 2, "RefIds": references}}


def area_record(area_id, name, apc, department="", access=0):
    return {"authored": True, "noApc": False, "id": area_id, "displayName": name, "parentTag": department,
            "apcWorldPosition": {"x": float(apc[0]), "y": 0.0, "z": apc[1]}, "hasDepartmentalLightTint": False,
            "departmentalLightTint": {"r": 0.0, "g": 0.0, "b": 0.0, "a": 0.0}, "defaultRequiredAccessBits": access,
            "lightingSwitchOn": True}


def job_spawn(job, x, z, direction=NORTH):
    return {"kind": 0, "jobName": job, "antagonistCategory": 0, "position": {"x": float(x), "y": 0.0, "z": float(z)},
            "direction": direction}


def creature(name, x, z, direction=NORTH):
    return {"kind": 2, "jobName": "", "antagonistCategory": 0, "creatureId": name,
            "position": {"x": float(x), "y": 0.0, "z": float(z)}, "direction": direction}


def delivery_beacon(name, x, z, side):
    """Where MULEbots stop; they put their load down to its side."""
    return {"kind": 5, "jobName": "", "antagonistCategory": 0, "beaconName": name,
            "position": {"x": float(x), "y": 0.0, "z": float(z)}, "direction": side}


def cargo_dock(cell, outward):
    """Where the cargo shuttle docks: SpawnPointKind.CargoDock."""
    return {"kind": 6, "jobName": "", "antagonistCategory": 0, "position": {"x": float(cell[0]), "y": 0.0, "z": float(cell[1])},
            "direction": outward}


def envelope(station):
    # AccessLevel.Cargo and Command, as the Quartermaster's locker.
    areas = {"authored": True, "records": [
        area_record(HALL_AREA, "Disposals test hall", HALL_APC),
        area_record(BAY_AREA, "Cargo Bay", BAY_APC, "Cargo"),
        area_record(OFFICE_AREA, "Quartermaster's Office", OFFICE_APC, "Cargo", 1 << 5 | 1 << 0),
        *(area_record(DEPARTMENT_AREA + index, name, department_apc(index), name) for index, (_, name, _, _) in enumerate(DEPARTMENTS))]}
    jobs = ("Assistant", "Engineer", "Captain", "Chemist", "Security", "Doctor", "Bartender", "Janitor")
    spawns = {"records": [job_spawn(job, 5 + index % 4, -1 - index // 4) for index, job in enumerate(jobs)]
              + [job_spawn("Cargo Technician", x, z) for x, z in ((-18, -6), (-16, -6), (-15, -7))]
              + [job_spawn("Quartermaster", -23, -5, SOUTH)]
              # SpawnPointKind.Antagonist, AntagonistSpawnCategory.NuclearOperatives.
              + [{"kind": 1, "jobName": "", "antagonistCategory": 2, "position": {"x": 1.0 + index, "y": 0.0, "z": 4.0},
                  "direction": 0} for index in range(4)]
              # Its home is the beacon beside it.
              + [creature("mulebot", *MULEBOT_START), delivery_beacon("Cargo Bay", *BAY_BEACON, NORTH),
                 delivery_beacon("Departments", *DEPARTMENT_BEACON, EAST), cargo_dock(CARGO_DOCK, SOUTH)]}
    # The game keeps one marker per tile (SpawnPointRegistry): a second one silently replaces the first.
    marked = [(record["position"]["x"], record["position"]["z"]) for record in spawns["records"]]
    assert len(marked) == len(set(marked)), "two map markers on one tile"

    def chunk(name, payload):
        return {"contributorId": name, "payloadJson": json.dumps(payload, separators=(",", ":"))}

    return {"schemaVersion": SCHEMA_VERSION, "envelopeType": "station-template",
            "createdAt": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%S.0000000Z"),
            "gameVersion": "0.5.0",
            "chunks": [chunk("tilemap", tilemap_payload(station)), chunk("map-info", {"tags": ["experimental_walls"]}),
                       chunk("areas", areas), chunk("spawn-points", spawns)]}


def print_map(station):
    """North up. Machines: U unit, O outlet, C chute, D dispenser, S storage unit. Pipes: = segment, T trunk,
    J junction, Y Y-junction, F sorting, R rotator. Trash room: > belt, L lever, X recycler, P stacking machine, M mass
    driver, B blast door, b button, c console, + airlock, w window,
    , plating. Cargo: y bounty pad, k crate, l locker, t table, h chair. # wall, . floor, : bare frame over a pipe."""
    marks = (("DisposalBin", "U"), ("DisposalOutlet", "O"), ("DeliveryChute", "C"), ("DisposalPipeDispenser", "D"),
             ("ConveyorBelt", ">"), ("ConveyorLever", "L"), ("Recycler", "X"), ("StackingMachine", "P"), ("MassDriver", "M"),
             ("BlastDoor", "B"), ("DoorButton", "b"), ("LaunchConsole", "c"), ("StationComputer", "c"),
             ("StackingConsole", "c"), ("AirlockMaintenance", "+"), ("ExternalAirlock", "+"), ("SupplyAirlock", "+"), ("SupplyAirlockGlass", "+"), ("Airlock", "+"), ("TileLight", "*"), *((floor, ".") for _, _, _, floor in DEPARTMENTS),
             ("CargoOrderingConsole", "c"), ("BountyPad", "y"), ("Photocopier", "x"), ("SupplyCrate", "k"), ("LockerCargo", "l"), ("LockerQM", "l"),
             ("TableSteel", "t"), ("TableWood", "t"), ("OfficeChair", "h"), ("DualGridSteelWindowReinforced", "w"), ("TilePlating", ","), ("SMES", "S"), ("APC", "A"), ("DisposalSorting", "F"), ("DisposalSortingFlipped", "F"),
             ("DisposalYJunction", "Y"), ("DisposalJunction", "J"), ("DisposalJunctionFlipped", "J"),
             ("DisposalRotator", "R"), ("DisposalRotatorFlipped", "R"), ("DisposalPipes", "="), ("DisposalTrunk", "T"), ("DualGridSteelWall", "#"), ("TileWhite", "."), ("TileGrey", "."), ("TileWood", "."), ("Plenum", ":"))
    names = {}
    for (_, x, z), placed in station.tiles.items():
        names.setdefault((x, z), set()).update(o["tileObjectSOName"] for o in placed)
    for z in range(MAX_Z + 1, DEPARTMENT_ROOM[0][1] - 3, -1):
        print("".join(next((mark for name, mark in marks if name in names.get((x, z), ())), " ")
                      for x in range(OFFICE_ROOM[0][0] - 2, MAX_X + 2)), z)


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--map", action="store_true", help="print the layout")
    args = parser.parse_args()

    station = Station(Assets())
    build_departments(station)
    build_disposals(station)
    build_trash_room(station)
    build_shell(station)
    build_cargo(station)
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
