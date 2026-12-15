"""Blender: blender -b -t 1 --factory-startup --python Tools/export_double_barrel_shotgun.py -- <SS3D-Art root>

Exports the debug double-barrel shotgun and its shells from a local SS3D-Art checkout (or a copy laid out the
same way) into Assets/Art/Models/Items/Weapons/Ranged/Physical/Shotguns/DoubleBarrelShotgun.fbx. The source
.blend is only read: nothing is saved back.

- DoubleBarrelShotgun: the stock and action, its origin at the bounds centre of the whole gun (stock and barrels).
- DoubleBarrelShotgunBarrel: the barrels, a child of the stock, its origin kept at the artist's hinge pivot, so
  turning it about its own X axis breaks the gun open.
- ShotgunShell: its own root, its origin at its bounds centre.
- ShotgunShellSpent (the blend's ShotgunShell.Spent, renamed): the fired shell, likewise.

The sawn-off pair (DoubleBarrelShotgunShort, DoubleBarrelShotgunShortBarrel) and the World studio collection are
left out. Object names are kept: Unity derives the meshes' file IDs from them, and the prefab references them.
The smooth-by-angle modifiers are applied by the export; palette UVs and material slots are untouched.

Unity side: SS3D -> Combat -> Run Content Prefab Recipes (DoubleBarrelShotgunPrefabSetup).
"""
import sys
from pathlib import Path
import bpy
from mathutils import Matrix, Vector

RELATIVE = Path('Models/Items/Weapons/Ranged/Physical/Shotguns/DoubleBarrelShotgun.blend')
DESTINATION = Path('Assets/Art/Models/Items/Weapons/Ranged/Physical/Shotguns/DoubleBarrelShotgun.fbx')

source = Path(sys.argv[sys.argv.index('--') + 1])
root = Path(__file__).resolve().parents[1]
bpy.ops.wm.open_mainfile(filepath=str(source / 'Assets' / RELATIVE))
body = bpy.data.objects['DoubleBarrelShotgun']
barrel = bpy.data.objects['DoubleBarrelShotgunBarrel']
shell = bpy.data.objects['ShotgunShell']
spent = bpy.data.objects['ShotgunShell.Spent']
spent.name = 'ShotgunShellSpent'


def world_points(obj):
    return [obj.matrix_world @ v.co for v in obj.data.vertices]


def bounds_centre(points):
    return Vector([(min(p[i] for p in points) + max(p[i] for p in points)) / 2 for i in range(3)])


def bake(obj, pivot):
    """Writes world-space geometry relative to pivot into the mesh and clears the object's transform."""
    world = world_points(obj)
    obj.parent = None
    obj.matrix_parent_inverse = Matrix.Identity(4)
    obj.matrix_world = Matrix.Identity(4)
    for vertex, position in zip(obj.data.vertices, world):
        vertex.co = position - pivot


# Mesh data shared with an unexported object (the sawn-off) must not be rewritten under it. The copy takes its
# object's name, so the FBX's meshes are named as their objects are.
for obj in (body, barrel, shell, spent):
    source_mesh = obj.data
    obj.data = source_mesh.copy()
    source_mesh.name = obj.name + '_source'
    obj.data.name = obj.name

hinge = barrel.matrix_world.translation.copy()
centre = bounds_centre(world_points(body) + world_points(barrel))
shell_centre = bounds_centre(world_points(shell))
spent_centre = bounds_centre(world_points(spent))
bake(body, centre)
bake(barrel, hinge)
bake(shell, shell_centre)
bake(spent, spent_centre)
barrel.parent = body
barrel.matrix_parent_inverse = Matrix.Identity(4)
barrel.matrix_basis = Matrix.Translation(hinge - centre)
bpy.context.view_layer.update()

bpy.ops.object.select_all(action='DESELECT')
for obj in (body, barrel, shell, spent):
    obj.select_set(True)
bpy.context.view_layer.objects.active = body
destination = root / DESTINATION
destination.parent.mkdir(parents=True, exist_ok=True)
bpy.ops.export_scene.fbx(filepath=str(destination), use_selection=True, object_types={'MESH'},
    axis_forward='-Z', axis_up='Y', apply_unit_scale=True, bake_space_transform=True,
    use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False, path_mode='STRIP')
print('EXPORTED', destination.relative_to(root), 'meshes', [o.data.name for o in (body, barrel, shell, spent)],
      'hinge', tuple(round(v, 4) for v in hinge - centre))
