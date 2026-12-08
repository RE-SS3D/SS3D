"""Blender: blender -b --factory-startup -t 1 --python Tools/export_canisters.py -- <Canisters.blend|LargeCanisters.blend> [<repo root>]

Exports the gas canisters (SS3D-Art Assets/Models/Furniture/Machines/Atmospherics/Canisters.blend) or the large gas
tanks (LargeCanisters.blend, same folder) to Assets/Art/Models/Furniture/Machines/Atmospherics/Canisters.fbx or
LargeCanisters.fbx. Only the variants whose gas SS3D simulates are kept (gas-canisters.plan.md): Air, Oxygen,
Nitrogen, CarbonDioxide, Plasma and Generic canisters; Air, Oxygen and Plasma large tanks. Each mesh is baked into
world space with its modifiers applied and shifted so its footprint is centred on the origin with its base on y = 0.
The modelers-kit room planes, arrows and port are dropped. Materials keep their names: faces on `Palette05 Emission`
(the status lights) get PaletteEmission.mat in Unity.

Unity side: SS3D -> Atmospherics -> Run Content Prefab Recipes (GasCanisterPrefabSetup).
"""
import sys
from pathlib import Path
import bpy
from mathutils import Vector

args = sys.argv[sys.argv.index('--') + 1:]
source = Path(args[0])
root = Path(args[1]) if len(args) > 1 else Path(__file__).resolve().parents[1]
large = source.stem == 'LargeCanisters'
prefix, variants = (('LargeTank', ['Air', 'Oxygen', 'Plasma']) if large
                    else ('Canister', ['Air', 'Oxygen', 'Nitrogen', 'CarbonDioxide', 'Plasma', 'Generic']))
destination = root / 'Assets/Art/Models/Furniture/Machines/Atmospherics' / (source.stem + '.fbx')

bpy.ops.wm.open_mainfile(filepath=str(source))
wanted = {prefix + v for v in variants}
missing = sorted(wanted - set(bpy.data.objects.keys()))
if missing:
    raise SystemExit(f'Missing objects in {source}: {missing}')

for obj in list(bpy.data.objects):
    if obj.name not in wanted:
        bpy.data.objects.remove(obj)

depsgraph = bpy.context.evaluated_depsgraph_get()
exported = []
for name in sorted(wanted):
    obj = bpy.data.objects[name]
    mesh = bpy.data.meshes.new_from_object(obj.evaluated_get(depsgraph))
    obj.modifiers.clear()
    obj.data = mesh
    world = [obj.matrix_world @ v.co for v in mesh.vertices]
    low = Vector([min(p[i] for p in world) for i in range(3)])
    high = Vector([max(p[i] for p in world) for i in range(3)])
    origin = Vector(((low.x + high.x) / 2, (low.y + high.y) / 2, low.z))
    obj.parent = None
    obj.matrix_world.identity()
    for vertex, position in zip(mesh.vertices, world):
        vertex.co = position - origin
    mesh.name = name
    print('MESH', name, tuple(round(high[i] - low[i], 3) for i in range(3)))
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
