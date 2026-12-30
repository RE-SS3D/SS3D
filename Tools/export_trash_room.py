"""Blender: blender -b -t 1 --factory-startup --python Tools/export_trash_room.py -- <SS3D-Art checkout> [name ...]

Names pick sources by file name; none exports them all.

Exports the trash room's machines (design disposal.md, "The trash room") from SS3D-Art into Assets/Art/Models, one FBX
per source file. Unity names each mesh after its object and keeps its id from that name, so renaming an object in a
source breaks what uses it. The parts that move (a pusher, a press, a lever, a door's leaves) stay objects of their own.

The conveyor's ribs are built here: the source belts are plain, and without something crossing them a running belt looks
the same as a stopped one. They carry the belt's palette material.
"""
import math
import re
import sys
from pathlib import Path

import bpy

MODELS = Path(__file__).resolve().parent.parent / 'Assets/Art/Models'
SUPPLY = 'Furniture/Machines/Supply/'
MOUNTS = 'Structures/WallMounts/'

# Source, and the objects to take from it.
SOURCES = {
    SUPPLY + 'Conveyors': ('ConveyorI', 'ConveyorL', 'ConveyorO', 'ConveyorU', 'Lever', 'LeverBase'),
    SUPPLY + 'Recycler': ('Recycler', 'RecyclerButton', 'RecyclerLeverC', 'RecyclerLeverL', 'RecyclerLeverR', 'RecyclerWheel'),
    SUPPLY + 'MassDriver': ('MassDriver', 'MassDriverPusher'),
    SUPPLY + 'StackingMachine': ('StackingMachine', 'StackingMachineLight', 'StackingMachinePress'),
    SUPPLY + 'DisposalPipeDispenser': ('DisposalPipeDispenser', 'DisposalPipeDispenserLever'),
    SUPPLY + 'DeliveryChute': ('DeliveryChute', 'DeliveryChuteDoorL', 'DeliveryChuteDoorR'),
    'Structures/Doors/BlastDoor': ('BlastDoorL', 'BlastDoorR'),
    MOUNTS + 'WallButton': None,
    MOUNTS + 'AirlockSensor': None,
    MOUNTS + 'RequestConsole': None,
}

BELT_TOP = 0.269
RIB_RISE = 0.006
RIB_WIDTH = 0.03
# A palette cell a little lighter than the belt.
RIB_CELL = (2, 15)
STRAIGHT_RIBS = 4
CORNER_RIBS = 3


def rib_mesh(name, bars, material):
    """Each bar is the four corners of its top, counter-clockwise from above; it gets short sides, no bottom."""
    verts, faces = [], []
    for corners in bars:
        start = len(verts)
        verts += [(x, y, BELT_TOP + RIB_RISE) for x, y in corners] + [(x, y, BELT_TOP - 0.02) for x, y in corners]
        faces.append((start, start + 1, start + 2, start + 3))
        faces += [(start + i, start + 4 + i, start + 4 + (i + 1) % 4, start + (i + 1) % 4) for i in range(4)]
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.materials.append(material)
    uv = mesh.uv_layers.new(name='UVMap')
    for loop in uv.data:
        loop.uv = ((RIB_CELL[0] + 0.5) / 16, (RIB_CELL[1] + 0.5) / 16)
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def build_ribs(material):
    half = RIB_WIDTH / 2
    straight = []
    for index in range(STRAIGHT_RIBS):
        y = 0.5 - index / STRAIGHT_RIBS
        straight.append(((-0.43, y - half), (0.43, y - half), (0.43, y + half), (-0.43, y + half)))
    # All but the one on the edge, for a belt that rolls under there.
    inner = straight[1:]
    # About the inside of the bend, where the mesh has its origin: ConveyorL is open at +Y and +X.
    corner = []
    for index in range(CORNER_RIBS):
        angle = math.radians(180 + 90 * index / CORNER_RIBS)
        out, side = (math.cos(angle), math.sin(angle)), (-math.sin(angle), math.cos(angle))
        ends = [(r, s) for r, s in ((0.08, -half), (0.9, -half), (0.9, half), (0.08, half))]
        corner.append(tuple((out[0] * r + side[0] * s, out[1] * r + side[1] * s) for r, s in ends))
    return [rib_mesh('ConveyorRibs', straight, material), rib_mesh('ConveyorRibsInner', inner, material),
        rib_mesh('ConveyorRibsCorner', corner, material)]


def export(art, source, names):
    bpy.ops.wm.open_mainfile(filepath=str(art / 'Assets/Models' / (source + '.blend')))
    models = bpy.data.collections.get('Models')
    kept = [obj for obj in bpy.data.objects if obj.type == 'MESH'
            and (obj.name in names if names else models is not None and models in obj.users_collection)]
    if names and len(kept) != len(names):
        raise SystemExit(f'{source}: found {[o.name for o in kept]}, wanted {names}')

    for obj in kept:
        # A piece keeps its own origin; where it stands in the source's showroom doesn't matter.
        if obj.parent is None:
            obj.location = (0, 0, 0)
        # Shape keys or an armature would make Unity import a skinned mesh, with no MeshFilter to use.
        obj.shape_key_clear()
        obj.modifiers.clear()
        for slot in obj.material_slots:
            # 'Palette05.009' is a copy Blender numbered; Unity's material remap goes by the plain name.
            name = re.sub(r'\.\d+$', '', slot.material.name)
            slot.material = bpy.data.materials.get(name) or slot.material
            slot.material.name = name
    if source.endswith('Conveyors'):
        kept += build_ribs(next(m for m in bpy.data.objects['ConveyorI'].data.materials))

    bpy.ops.object.select_all(action='DESELECT')
    for obj in kept:
        obj.hide_viewport = False
        obj.hide_set(False)
        obj.select_set(True)
    bpy.context.view_layer.objects.active = kept[0]
    target = MODELS / (source + '.fbx')
    target.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.export_scene.fbx(filepath=str(target), use_selection=True, object_types={'MESH'},
        axis_forward='-Z', axis_up='Y', apply_unit_scale=True, bake_space_transform=True,
        use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False, path_mode='STRIP')
    print('EXPORTED', source, sorted(obj.name for obj in kept))


arguments = sys.argv[sys.argv.index('--') + 1:]
for path, objects in SOURCES.items():
    if len(arguments) == 1 or path.rsplit('/', 1)[-1] in arguments[1:]:
        export(Path(arguments[0]), path, objects)
