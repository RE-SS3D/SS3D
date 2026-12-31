"""Blender: blender -b -t 1 --python Tools/export_security_camera.py -- <SS3D-Art>/Assets/Models/Structures/WallMounts/SecurityCamera.blend

Exports SS3D-Art's security camera to Assets/Art/Models/Structures/WallMounts/SecurityCamera.fbx: the camera and its one
visible wire, whole (`SecurityCameraWire`) and cut (`SecurityCameraWireCut`), each at the mount's own origin.

The .blend hangs it on the wall tile one metre ahead; other wall mounts are modelled around the wall's centre, so it comes
back that metre. The modelers-kit room planes are not exported. The .blend is not saved.
"""
import sys
from pathlib import Path
import bpy
from mathutils import Matrix

source = Path(sys.argv[sys.argv.index('--') + 1])
root = Path(__file__).resolve().parents[1]
destination = root / 'Assets/Art/Models/Structures/WallMounts/SecurityCamera.fbx'
PARTS = ('SecurityCamera', 'SecurityCameraWire', 'SecurityCameraWireCut')

bpy.ops.wm.open_mainfile(filepath=str(source))
parts = [bpy.data.objects[name] for name in PARTS]
places = [part.matrix_world.copy() for part in parts]
for obj in list(bpy.data.objects):
    if obj not in parts:
        bpy.data.objects.remove(obj)

bpy.ops.object.select_all(action='DESELECT')
for mesh in bpy.data.meshes:
    mesh.name = 'Source'  # frees the names: Unity finds a mesh by its name
for part, place in zip(parts, places):
    part.parent = None
    part.data = part.data.copy()
    part.data.name = part.name
    part.data.transform(Matrix.Translation((0, -1, 0)) @ place)
    part.matrix_world = Matrix.Identity(4)
    part.hide_set(False)
    part.hide_viewport = False
    part.select_set(True)

bpy.ops.export_scene.fbx(filepath=str(destination), use_selection=True, object_types={'MESH'},
    axis_forward='-Z', axis_up='Y', apply_unit_scale=True, bake_space_transform=True,
    use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False, path_mode='STRIP')
print('EXPORTED', destination.relative_to(root))
