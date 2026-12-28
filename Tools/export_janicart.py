"""Blender: blender -b --factory-startup -t 1 --python Tools/export_janicart.py -- <Janicart.blend> [<repo root>]
Exports the janicart (SS3D-Art's Assets/Models/Entities/Vehicles/Janicart.blend) to
Assets/Art/Models/Entities/Vehicles/Janicart.fbx: the `Janicart` body, and `JanicartWheel` and `JanicartSteeringWheel`, each
round its own pivot so Unity can turn it; and its key and two upgrades to files of their own beside it, each centred,
and the buffer's skirt (`JanicartBufferBrush`) cut off it at its collar, so that Unity can spin it. Prints
where the pivots end up in Unity, which Assets/Content/WorldObjects/Furniture/Generic/Janicart.prefab's parts stand at
(cleaning.md §4a); the upgrades stand whole metres beside the cart in the .blend, which is where they go but for that. The
floor, the arrows and the reference pictures stay behind.
"""
import sys
from pathlib import Path

import bmesh
import bpy
from mathutils import Vector

BODY = 'Janicart'
PARTS = ('JanicartWheel', 'JanicartSteeringWheel')
KEY = 'JanicartKey'
UPGRADES = {'Floor Buffer': 'JanicartBuffer', 'Vacuum Buffer': 'JanicartVacuum'}
BUFFER = 'JanicartBuffer'
BRUSH = 'JanicartBufferBrush'

args = sys.argv[sys.argv.index('--') + 1:]
source = Path(args[0])
root = Path(args[1]) if len(args) > 1 else Path(__file__).resolve().parents[1]
folder = root / 'Assets/Art/Models/Entities/Vehicles'

bpy.ops.wm.open_mainfile(filepath=str(source))
missing = [name for name in (BODY, *PARTS, KEY, *UPGRADES) if name not in bpy.data.objects]
if missing:
    raise SystemExit(f'No {missing} in {source}')


def middle(obj):
    corners = [obj.matrix_world @ v.co for v in obj.data.vertices]
    return Vector([(min(c[i] for c in corners) + max(c[i] for c in corners)) / 2 for i in range(3)])


pivots = {BODY: Vector(), KEY: middle(bpy.data.objects[KEY])}
for name in PARTS:
    pivots[name] = bpy.data.objects[name].matrix_world.translation.copy()
    at = pivots[name]
    print('PIVOT', name, f'({-at.x:.4f}, {at.z:.4f}, {-at.y:.4f})')

for source_name, name in UPGRADES.items():
    obj = bpy.data.objects[source_name]
    obj.name = name
    pivots[name] = at = middle(obj)
    print('PIVOT', name, f'({round(at.x) - at.x:.4f}, {at.z:.4f}, {-at.y:.4f})')

baked = {}
for name, pivot in pivots.items():
    obj = bpy.data.objects[name]
    obj.data = obj.data.copy()
    baked[obj] = [obj.matrix_world @ v.co - pivot for v in obj.data.vertices]

for obj in list(bpy.data.objects):
    if obj not in baked:
        bpy.data.objects.remove(obj)

for obj, positions in baked.items():
    obj.parent = None
    obj.matrix_world.identity()
    for vertex, position in zip(obj.data.vertices, positions):
        vertex.co = position
    obj.data.name = obj.name

def cut_brush(buffer):
    """The faces that reach the floor become an object of their own, round the same pivot."""
    floor = min(v.co.z for v in buffer.data.vertices) + 0.001
    brush = buffer.copy()
    brush.data = buffer.data.copy()
    brush.name = brush.data.name = BRUSH
    bpy.context.scene.collection.objects.link(brush)
    for obj, keeps_brush in ((buffer, False), (brush, True)):
        mesh = bmesh.new()
        mesh.from_mesh(obj.data)
        gone = [f for f in mesh.faces if any(v.co.z < floor for v in f.verts) != keeps_brush]
        bmesh.ops.delete(mesh, geom=gone, context='FACES')
        mesh.to_mesh(obj.data)
        mesh.free()
        print('CUT', obj.name, len(obj.data.polygons), 'faces')


cut_brush(bpy.data.objects[BUFFER])

folder.mkdir(parents=True, exist_ok=True)
for file, names in ((BODY, (BODY, *PARTS)), *((name, (name, BRUSH) if name == BUFFER else (name,)) for name in (KEY, *UPGRADES.values()))):
    bpy.ops.object.select_all(action='DESELECT')
    for name in names:
        bpy.data.objects[name].select_set(True)
    bpy.context.view_layer.objects.active = bpy.data.objects[names[0]]
    bpy.ops.export_scene.fbx(filepath=str(folder / f'{file}.fbx'), use_selection=True, object_types={'MESH'},
        axis_forward='-Z', axis_up='Y', apply_unit_scale=True, bake_space_transform=True,
        use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False, path_mode='STRIP')
    print('EXPORTED', folder / f'{file}.fbx')
