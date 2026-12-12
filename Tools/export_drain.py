"""Blender: blender -b --factory-startup -t 1 --python Tools/export_drain.py -- <Drain.blend> [<repo root>]
Exports the floor drain (SS3D-Art's Assets/Models/Furniture/Generic/Drain.blend) to
Assets/Art/Models/Furniture/Generic/Drain.fbx: the one `Drain` mesh, baked into world space with the floor at y = 0 (its
grate stands 1.4 cm proud of it and its basin sinks 10 cm under). The blend's floor, walls and arrows are its staging and
stay behind. Its material keeps its name, `Palette05`, the station's palette.
Unity side: Assets/Content/WorldObjects/Furniture/Generic/FloorDrain.prefab draws it (liquids.md, Drains).
"""
import sys
from pathlib import Path

import bpy

args = sys.argv[sys.argv.index('--') + 1:]
source = Path(args[0])
root = Path(args[1]) if len(args) > 1 else Path(__file__).resolve().parents[1]
destination = root / 'Assets/Art/Models/Furniture/Generic/Drain.fbx'

bpy.ops.wm.open_mainfile(filepath=str(source))
if 'Drain' not in bpy.data.objects:
    raise SystemExit(f'No Drain object in {source}')

for obj in list(bpy.data.objects):
    if obj.name != 'Drain':
        bpy.data.objects.remove(obj)

drain = bpy.data.objects['Drain']
drain.data = drain.data.copy()
world = [drain.matrix_world @ v.co for v in drain.data.vertices]
drain.parent = None
drain.matrix_world.identity()
for vertex, position in zip(drain.data.vertices, world):
    vertex.co = position
drain.data.name = 'Drain'

bpy.ops.object.select_all(action='DESELECT')
drain.select_set(True)
bpy.context.view_layer.objects.active = drain
destination.parent.mkdir(parents=True, exist_ok=True)
bpy.ops.export_scene.fbx(filepath=str(destination), use_selection=True, object_types={'MESH'},
    axis_forward='-Z', axis_up='Y', apply_unit_scale=True, bake_space_transform=True,
    use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False, path_mode='STRIP')
print('EXPORTED', destination)
