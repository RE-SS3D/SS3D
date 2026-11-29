"""Blender: blender -b --factory-startup -t 1 --python Tools/export_cargo.py -- <SS3D-Art root>

Exports the cargo ordering content from a local SS3D-Art checkout:

- Assets/Art/Models/Furniture/Storage/Crates.fbx: the small supply crate in its two forms. `CrateSmall` /
  `CrateSmallLid` / `CrateSmallLock` is the plain crate (a latch, pried open with a crowbar);
  `CrateSecuritySmall` / `CrateSecuritySmallLid` / `CrateSecuritySmallLock` is the secure one (ID-locked, with
  the keypad lock plate). Each set is baked into world space and shifted so its body sits with its
  bounds centre over the origin and its base on y = 0. The lock plates are modelled off to one side in the
  source file; they are moved onto the recess in the crate's front face. The crate colour variants
  (medical, engineering, ...), the big crates and the modelers-kit room planes are left out.
The cargo ordering console's model is Eiko's retro Cargo Computer: see Tools/export_classic_computers.py.

Unity side: SS3D -> Cargo -> Run Content Prefab Recipes (SS3D.Systems.Cargo.Editor.CargoContentPrefabRecipes).
"""
import sys
from pathlib import Path
import bpy
from mathutils import Vector

source = Path(sys.argv[sys.argv.index('--') + 1])
root = Path(__file__).resolve().parents[1]

# Blender units are metres. The lock plate sits on the crate's recessed front panel (Blender -Y is the front).
LOCK_SHIFT = Vector((0.0, 0.28, 0.30))

# body, lid, lock: one exported set per crate form.
CRATE_SETS = (
    ('CrateSmall', 'CrateSmallLid', 'CrateSmallLock'),
    ('CrateSecuritySmall', 'CrateSecuritySmallLid', 'CrateSecuritySmallLock'),
)

def open_blend(relative):
    bpy.ops.wm.open_mainfile(filepath=str(source / 'Assets/Models' / relative))


def keep_only(names):
    for obj in list(bpy.data.objects):
        if obj.name not in names:
            bpy.data.objects.remove(obj)


def bake_all(objs, offset_for):
    """Writes each object's world-space geometry minus its offset into its mesh and clears its transform.
    World positions are read for every object first: baking a parent must not move its children's."""
    captured = []
    for obj in objs:
        obj.data = obj.data.copy()
        # Some source parts carry shape keys (the console's screen variants). With keys, Blender evaluates the
        # key blocks and ignores the vertex positions written below, and Unity imports the mesh as a
        # SkinnedMeshRenderer, which the prefab recipes can't bake. The basis is the shape we want.
        if obj.data.shape_keys is not None:
            obj.shape_key_clear()
        captured.append([obj.matrix_world @ v.co for v in obj.data.vertices])
    for obj, world in zip(objs, captured):
        obj.parent = None
        obj.matrix_world.identity()
        offset = offset_for(obj)
        for vertex, position in zip(obj.data.vertices, world):
            vertex.co = position - offset


def bounds(objs):
    points = [o.matrix_world @ v.co for o in objs for v in o.data.vertices]
    low = Vector([min(p[i] for p in points) for i in range(3)])
    high = Vector([max(p[i] for p in points) for i in range(3)])
    return low, high


def shift(obj, offset):
    for vertex in obj.data.vertices:
        vertex.co += offset


def export(objs, destination):
    bpy.ops.object.select_all(action='DESELECT')
    for obj in objs:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    destination.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.export_scene.fbx(filepath=str(destination), use_selection=True, object_types={'MESH'},
        axis_forward='-Z', axis_up='Y', apply_unit_scale=True, bake_space_transform=True,
        use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False, path_mode='STRIP')
    print('EXPORTED', destination.relative_to(root))


# Crates: every set is shifted by its own body's base centre, so lid and lock keep their place on it.
open_blend('Furniture/Storage/Crates.blend')
wanted = [name for crate in CRATE_SETS for name in crate]
objects = {name: bpy.data.objects[name] for name in wanted}
keep_only(wanted)
exports = []
for body_name, lid_name, lock_name in CRATE_SETS:
    body, lid, lock = objects[body_name], objects[lid_name], objects[lock_name]
    low, high = bounds([body])
    origin = Vector(((low.x + high.x) / 2, (low.y + high.y) / 2, low.z))
    bake_all([body, lid, lock], lambda _: origin)
    shift(lock, LOCK_SHIFT)
    exports += [body, lid, lock]
export(exports, root / 'Assets/Art/Models/Furniture/Storage/Crates.fbx')
