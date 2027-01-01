"""Blender: blender -b -t 1 --python Tools/export_ai_core.py -- <SS3D-Art>/Assets/Models/Furniture/Machines/Science/AICore.blend

Exports SS3D-Art's AI core to Assets/Art/Models/Furniture/Machines/Science/AICore.fbx, centred on its tile and standing on the floor. The
modelers-kit room planes are not exported. The .blend is not saved.
"""
import sys
from pathlib import Path
import bpy
from mathutils import Matrix, Vector

source = Path(sys.argv[sys.argv.index('--') + 1])
root = Path(__file__).resolve().parents[1]
destination = root / 'Assets/Art/Models/Furniture/Machines/Science/AICore.fbx'

bpy.ops.wm.open_mainfile(filepath=str(source))
core = bpy.data.objects['AICore']
place = core.matrix_world.copy()
for obj in list(bpy.data.objects):
    if obj is not core and obj != core:
        bpy.data.objects.remove(obj)

core.data = core.data.copy()
core.data.transform(place)
xs, ys = [v.co.x for v in core.data.vertices], [v.co.y for v in core.data.vertices]
core.data.transform(Matrix.Translation(Vector((-(min(xs) + max(xs)) / 2, -(min(ys) + max(ys)) / 2, -min(v.co.z for v in core.data.vertices)))))
core.parent = None
core.matrix_world = Matrix.Identity(4)
for mesh in bpy.data.meshes:
    mesh.name = 'Source'  # frees the name: Unity finds a mesh by its name
core.name = core.data.name = 'AiCore'
core.hide_set(False)
core.select_set(True)
destination.parent.mkdir(parents=True, exist_ok=True)
bpy.ops.export_scene.fbx(filepath=str(destination), use_selection=True, object_types={'MESH'},
    axis_forward='-Z', axis_up='Y', apply_unit_scale=True, bake_space_transform=True,
    use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False, path_mode='STRIP')
print('EXPORTED', destination.relative_to(root))
