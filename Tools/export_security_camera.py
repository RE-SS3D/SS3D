"""Blender: blender -b -t 1 --python Tools/export_security_camera.py -- <SS3D-Art>/Assets/Models/Structures/WallMounts/SecurityCamera.blend

Exports SS3D-Art's security camera to Assets/Art/Models/Structures/WallMounts/SecurityCamera.fbx: the bracket on the wall
(`SecurityCamera`), the part that turns on it (`SecurityCameraHead`, with its origin on the joint) and the one visible wire,
whole (`SecurityCameraWire`) and cut (`SecurityCameraWireCut`), each at the mount's own origin.

The .blend hangs it on the wall tile one metre ahead; other wall mounts are modelled around the wall's centre, so it comes
back that metre. The modelers-kit room planes are not exported. The .blend is not saved.
"""
import sys
from pathlib import Path
import bmesh
import bpy
from mathutils import Matrix, Vector

source = Path(sys.argv[sys.argv.index('--') + 1])
root = Path(__file__).resolve().parents[1]
destination = root / 'Assets/Art/Models/Structures/WallMounts/SecurityCamera.fbx'
# The joint, in the .blend's metres. Loose pieces that reach above it belong to the head.
JOINT = Vector((0, 0.61, 2.15))
HEAD_ABOVE = 2.175
PARTS = ('SecurityCamera', 'SecurityCameraWire', 'SecurityCameraWireCut')

bpy.ops.wm.open_mainfile(filepath=str(source))
parts = [bpy.data.objects[name] for name in PARTS]
places = [part.matrix_world.copy() for part in parts]
for obj in list(bpy.data.objects):
    if obj not in parts:
        bpy.data.objects.remove(obj)

# Cut the head off the bracket, piece by loose piece.
camera = parts[0]
camera.data = camera.data.copy()
camera.data.transform(places[0])
places[0] = Matrix.Identity(4)
head = camera.copy()
head.data = camera.data.copy()
head.name = 'SecurityCameraHead'
bpy.context.scene.collection.objects.link(head)
parts.append(head)
places.append(Matrix.Identity(4))


def keep(obj, wants_head):
    mesh = bmesh.new()
    mesh.from_mesh(obj.data)
    left = set(mesh.verts)
    drop = []
    while left:
        piece, todo = set(), [left.pop()]
        while todo:
            vertex = todo.pop()
            piece.add(vertex)
            for edge in vertex.link_edges:
                other = edge.other_vert(vertex)
                if other in left:
                    left.remove(other)
                    todo.append(other)
        if (max(vertex.co.z for vertex in piece) > HEAD_ABOVE) != wants_head:
            drop += piece
    bmesh.ops.delete(mesh, geom=drop, context='VERTS')
    mesh.to_mesh(obj.data)
    mesh.free()


keep(camera, False)
keep(head, True)

bpy.ops.object.select_all(action='DESELECT')
for mesh in bpy.data.meshes:
    mesh.name = 'Source'  # frees the names: Unity finds a mesh by its name
for part, place in zip(parts, places):
    part.parent = None
    part.data = part.data.copy()
    part.data.name = part.name
    part.data.transform(Matrix.Translation((0, -1, 0)) @ place)
    part.matrix_world = Matrix.Identity(4)
    if part is head:
        joint = JOINT + Vector((0, -1, 0))
        part.data.transform(Matrix.Translation(-joint))
        part.matrix_world = Matrix.Translation(joint)
    part.hide_set(False)
    part.hide_viewport = False
    part.select_set(True)

bpy.ops.export_scene.fbx(filepath=str(destination), use_selection=True, object_types={'MESH'},
    axis_forward='-Z', axis_up='Y', apply_unit_scale=True, bake_space_transform=True,
    use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False, path_mode='STRIP')
print('EXPORTED', destination.relative_to(root))
