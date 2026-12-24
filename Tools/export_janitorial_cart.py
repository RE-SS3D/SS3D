"""Blender: blender -b --factory-startup -t 1 --python Tools/export_janitorial_cart.py -- <JanitorialCart.blend> [<repo root>]
Exports the janitorial cart (SS3D-Art's Assets/Models/Furniture/Storage/JanitorialCart.blend) to
Assets/Art/Models/Furniture/Storage/JanitorialCart.fbx: the `JanitorialCart` and `MopBucket` meshes, baked into one space with
the wheels at y = 0 and the middle of the cart's length over the origin, so it stands centred on its tile, and `BucketWater`,
a box that fills the bucket in front of its wringer, which LiquidSurface cuts at the water's level. The bucket's Fluid
shape key and the blend's floor and arrows stay behind. Prints where the blend's slots (JanitorialCartSlot*) end up in Unity,
which Assets/Content/WorldObjects/Furniture/Generic/JanitorialCart.prefab's displays stand at (cleaning.md, The cart).
"""
import sys
from pathlib import Path

import bpy
from mathutils import Vector

NAMES = ('JanitorialCart', 'MopBucket')

# The bucket's inside in front of the wringer, in the blend (m).
WATER = ((-0.18, 0.18), (-0.18, 0.05), (0.395, 0.66))

args = sys.argv[sys.argv.index('--') + 1:]
source = Path(args[0])
root = Path(args[1]) if len(args) > 1 else Path(__file__).resolve().parents[1]
destination = root / 'Assets/Art/Models/Furniture/Storage/JanitorialCart.fbx'

bpy.ops.wm.open_mainfile(filepath=str(source))
missing = [name for name in NAMES if name not in bpy.data.objects]
if missing:
    raise SystemExit(f'No {missing} in {source}')

meshes = [bpy.data.objects[name] for name in NAMES]
length = [(obj.matrix_world @ v.co).y for obj in meshes for v in obj.data.vertices]
middle = Vector((0, (min(length) + max(length)) / 2, 0))
for obj in bpy.data.objects:
    if obj.type == 'EMPTY' and obj.name.startswith('JanitorialCartSlot'):
        at = obj.matrix_world.translation - middle
        print('SLOT', obj.name, f'({-at.x:.3f}, {at.z:.3f}, {-at.y:.3f})')

baked = {}
for obj in meshes:
    obj.data = obj.data.copy()
    if obj.data.shape_keys:
        obj.shape_key_clear()
    baked[obj] = [obj.matrix_world @ v.co - middle for v in obj.data.vertices]

for obj in list(bpy.data.objects):
    if obj not in baked:
        bpy.data.objects.remove(obj)

corners = [Vector((x, y, z)) for x in WATER[0] for y in WATER[1] for z in WATER[2]]
water = bpy.data.meshes.new('BucketWater')
water.from_pydata([[0, 0, 0]] * 8, [], [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)])
water.materials.append(meshes[1].data.materials[0])
box = bpy.data.objects.new('BucketWater', water)
bpy.context.scene.collection.objects.link(box)
baked[box] = [corner - middle for corner in corners]

bpy.ops.object.select_all(action='DESELECT')
for obj, positions in baked.items():
    obj.parent = None
    obj.matrix_world.identity()
    for vertex, position in zip(obj.data.vertices, positions):
        vertex.co = position
    obj.data.name = obj.name
    obj.select_set(True)

bpy.context.view_layer.objects.active = meshes[0]
destination.parent.mkdir(parents=True, exist_ok=True)
bpy.ops.export_scene.fbx(filepath=str(destination), use_selection=True, object_types={'MESH'},
    axis_forward='-Z', axis_up='Y', apply_unit_scale=True, bake_space_transform=True,
    use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False, path_mode='STRIP')
print('EXPORTED', destination)
