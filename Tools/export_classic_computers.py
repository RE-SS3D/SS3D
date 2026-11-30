"""Blender: blender -b --factory-startup -t 1 --python Tools/export_classic_computers.py -- <ClassicComputers.blend> [<repo root>]

Exports the retro station computers (Eiko's ClassicComputers.blend, built on SS3D-Art's ClassicComputer) to
Assets/Art/Models/Furniture/Machines/Computers/ClassicComputers.fbx: one mesh per department, named
`ClassicComputer<Department>` (Basic, Cargo, Cloning, Command, Medical, Security, Xeno). Each is baked into world
space and shifted so its footprint is centred on the origin with its base on y = 0. The front (screen and keyboard)
faces Blender -Y, like the SS3D-Art consoles. Materials keep their names: `Palette05` for the body and `Monitor` for
the screen, whose UVs fill the department's screen video (Textures/Furniture/Machines/Computers/Console*.mp4).
Shape keys are cleared (none today; a keyed mesh would import as a SkinnedMeshRenderer).

Unity side: the station console recipes (e.g. SS3D -> Cargo -> Run Content Prefab Recipes) bake the mesh they need.
"""
import sys
from pathlib import Path
import bpy
from mathutils import Vector

args = sys.argv[sys.argv.index('--') + 1:]
source = Path(args[0])
root = Path(args[1]) if len(args) > 1 else Path(__file__).resolve().parents[1]
destination = root / 'Assets/Art/Models/Furniture/Machines/Computers/ClassicComputers.fbx'

DEPARTMENTS = ['Basic', 'Cargo', 'Cloning', 'Command', 'Medical', 'Security', 'Xeno']

bpy.ops.wm.open_mainfile(filepath=str(source))
wanted = {f'{d} Computer': f'ClassicComputer{d}' for d in DEPARTMENTS}
missing = [name for name in wanted if name not in bpy.data.objects]
if missing:
    raise SystemExit(f'Missing objects in {source}: {missing}')

for obj in list(bpy.data.objects):
    if obj.name not in wanted:
        bpy.data.objects.remove(obj)

exported = []
for old, new in wanted.items():
    obj = bpy.data.objects[old]
    obj.data = obj.data.copy()
    if obj.data.shape_keys is not None:
        obj.shape_key_clear()
    world = [obj.matrix_world @ v.co for v in obj.data.vertices]
    low = Vector([min(p[i] for p in world) for i in range(3)])
    high = Vector([max(p[i] for p in world) for i in range(3)])
    origin = Vector(((low.x + high.x) / 2, (low.y + high.y) / 2, low.z))
    obj.parent = None
    obj.matrix_world.identity()
    for vertex, position in zip(obj.data.vertices, world):
        vertex.co = position - origin
    obj.name = new
    obj.data.name = new
    exported.append(obj)

bpy.ops.object.select_all(action='DESELECT')
for obj in exported:
    obj.select_set(True)
bpy.context.view_layer.objects.active = exported[0]
destination.parent.mkdir(parents=True, exist_ok=True)
bpy.ops.export_scene.fbx(filepath=str(destination), use_selection=True, object_types={'MESH'},
    axis_forward='-Z', axis_up='Y', apply_unit_scale=True, bake_space_transform=True,
    use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False, path_mode='STRIP')
print('EXPORTED', destination)
