"""Blender: blender -b --factory-startup -t 1 --python Tools/export_shuttle_parts.py -- <SS3D-Art>/Assets/Models [<repo root>]
Exports the shuttle's floors, seats, engines, hull airlock and computer from SS3D-Art to Assets/Art/Models/, each piece with its
own origin at the middle of its tile and the floor at y = 0. The front is Blender -Y, Unity +Z.
- ShuttleFloor.fbx: eight colours. The panels stand 1.3 cm proud in the blend, enough to swallow paper lying on them, so
  heights are scaled to 7.6 mm, the light floor's.
- ShuttleSeat.fbx: the passenger seat, its belt (its own mesh, shown only while someone sits) and the command seat.
- ShuttleEngine.fbx: the engine and the compressor behind it, light and dark. The engine's shaft reaches into the
  compressor's tile.
- ShuttleAirlock.fbx: leaves named as AirlockSkinSetup looks them up (R is Blender +X). Slot 0 is the door, slot 1 only
  the lights over it, which the game colours. From AirlockShuttle.R and .L in Airlocks.blend, whose hatch sits
  where the department doors' does.
- ClassicComputerGrey.fbx: the shuttle's computer. Slot 1 is the monitor. The blend gives it no UVs of its own, so they are
  laid on from the front here: the picture fills the glass from edge to edge.
The blends' floor, walls and arrows are their staging and stay behind. The blends are not saved.
"""
import sys
from pathlib import Path

import bmesh
import bpy
from mathutils import Matrix, Vector

FLOOR_HEIGHT = 0.0076

args = sys.argv[sys.argv.index('--') + 1:]
models = Path(args[0])
root = Path(args[1]) if len(args) > 1 else Path(__file__).resolve().parents[1]


def open_blend(path):
    bpy.ops.wm.open_mainfile(filepath=str(models / path))
    bpy.context.view_layer.update()


def bake(names, origin):
    """The named objects as one bmesh in world space around origin."""
    combined = bmesh.new()
    for name in names:
        obj = bpy.data.objects[name]
        mesh = obj.data.copy()
        mesh.transform(Matrix.Translation(-Vector(origin)) @ obj.matrix_world)
        mesh.uv_layers.active.name = 'UVMap'
        combined.from_mesh(mesh)
    return combined


def bake_whole(name):
    """One object around its own origin, with its modifiers and its own material slots."""
    obj = bpy.data.objects[name]
    leaf = bmesh.new()
    leaf.from_mesh(obj.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh())
    return leaf


def map_screen(built, slot):
    """UVs for the faces in a material slot, seen from the front (Blender -Y), filling 0 to 1."""
    uv = built.loops.layers.uv.active
    loops = [loop for face in built.faces if face.material_index == slot for loop in face.loops]
    low, high = (Vector([edge(loop.vert.co[axis] for loop in loops) for axis in (0, 2)]) for edge in (min, max))
    for loop in loops:
        loop[uv].uv = ((loop.vert.co.x - low.x) / (high.x - low.x), (loop.vert.co.z - low.y) / (high.y - low.y))


def finish(built, name, slots):
    mesh = bpy.data.meshes.new(name)
    built.to_mesh(mesh)
    built.free()
    for slot in slots:
        mesh.materials.append(bpy.data.materials[slot])
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def export(objects, destination):
    bpy.ops.object.select_all(action='DESELECT')
    for obj in objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    path = root / 'Assets/Art/Models' / destination
    path.parent.mkdir(parents=True, exist_ok=True)
    # The names were taken by the source objects: free them, so Unity's mesh names match.
    for obj in objects:
        name = obj.name.split('.')[0]
        for taken in (bpy.data.objects.get(name), bpy.data.meshes.get(name)):
            if taken is not None and taken not in (obj, obj.data):
                taken.name = name + '_source'
        obj.name = obj.data.name = name
    bpy.ops.export_scene.fbx(filepath=str(path), use_selection=True, object_types={'MESH'},
        axis_forward='-Z', axis_up='Y', apply_unit_scale=True, bake_space_transform=True,
        use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False, path_mode='STRIP')
    print('EXPORTED', path, [obj.name for obj in objects])


PALETTE, GLOW = 'Palette05', 'Palette05 Emission'

open_blend('Structures/Floors/Tiles/ShuttleFloor.blend')
floors = []
for colour in ('Black', 'GreyDark', 'Grey', 'White', 'Blue', 'Red', 'Orange', 'Purple'):
    source = 'ShuttleFloor' + colour
    built = bake([source], bpy.data.objects[source].matrix_world.translation)
    top = max(v.co.z for v in built.verts)
    for vertex in built.verts:
        vertex.co.z *= FLOOR_HEIGHT / top
    built.normal_update()
    floors.append(finish(built, source, [PALETTE]))
export(floors, 'Structures/Floors/Tiles/ShuttleFloor.fbx')

open_blend('Furniture/Generic/Seats/ShuttleSeat.blend')
seats = [finish(bake([name], bpy.data.objects[anchor].matrix_world.translation), name, [PALETTE])
    for name, anchor in (('ShuttleSeat', 'ShuttleSeat'), ('ShuttleSeatBelt', 'ShuttleSeat'), ('ShuttleSeatCommand', 'ShuttleSeatCommand'))]
export(seats, 'Furniture/Generic/Seats/ShuttleSeat.fbx')

open_blend('Furniture/Machines/Engineering/ShuttleEngine.blend')
engines = [finish(bake([name], bpy.data.objects[name].matrix_world.translation), name, [PALETTE, GLOW])
    for name in ('ShuttleEngine', 'ShuttleEngineDark', 'ShuttleEngineCompressor', 'ShuttleEngineCompressorDark')]
export(engines, 'Furniture/Machines/Engineering/ShuttleEngine.fbx')

open_blend('Structures/Doors/Airlocks.blend')
leaves = [
    finish(bake_whole('AirlockShuttle.R'), 'AirlockShuttleR', [PALETTE, GLOW]),
    finish(bake_whole('AirlockShuttle.L'), 'AirlockShuttleL', [PALETTE, GLOW]),
]
export(leaves, 'Structures/Doors/ShuttleAirlock.fbx')

open_blend('Furniture/Machines/Computers/ClassicComputer.blend')
computer = bake_whole('ClassicComputerGrey')
# Slot 1, the palette's glow, is on no face; the monitor takes its place.
for face in computer.faces:
    face.material_index = min(face.material_index, 1)
map_screen(computer, 1)
export([finish(computer, 'ClassicComputerGrey', [PALETTE, 'ComputerScreen'])], 'Furniture/Machines/Computers/ClassicComputerGrey.fbx')
