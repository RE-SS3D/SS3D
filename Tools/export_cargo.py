"""Blender: blender -b --factory-startup -t 1 --python Tools/export_cargo.py -- <crates.blend>

Exports Eiko's supply crates (crates.blend, to go to SS3D-Art) to Assets/Art/Models/Furniture/Storage/Crates.fbx:
every crate style in both sizes, each as a body, a lid and, for a crate that can be ID-locked, a secure lid.

- Names are `Crate<Style><Size>`, `Crate<Style><Size>Lid` and `Crate<Style><Size>LidSecure`, with Size `Large` or
  `Small` and Style one of STYLES below (SS3D.Systems.Cargo.SupplyCrateStyle uses the same names).
- Each set is baked into world space and shifted so its body sits with its bounds centre over the origin and its
  base on y = 0. Lids keep their place on the body.
- Secure lids: Engineering, Hydroponics and Science have their own. The others get a copy of their lid with the
  file's generic topper ("Crate Lid Secure" / "Crate Lid Small Secure") centred on it. The Personal, Plasma,
  Security and Weapons lids already carry the topper, so they export no separate secure lid. Wooden crates are
  never ID-locked and get none.
- The topper keeps its "Emissive On" (green) and "Emissive Off" (red) slots: the lock lights. The Unity recipe
  gives them their own materials.
- `PackingChips<Size>`: the packing chips an open crate shows, in place inside the crate.
- Left out: "Body" and the X/Y/Z Wall room planes.

Unity side: SS3D -> Cargo -> Run Content Prefab Recipes (SS3D.Systems.Cargo.Editor.CargoContentPrefabRecipes).
"""
import sys
from pathlib import Path
import bpy
from mathutils import Vector

source = Path(sys.argv[sys.argv.index('--') + 1])
root = Path(__file__).resolve().parents[1]

# Exported style name -> the object-name prefix in crates.blend.
STYLES = {
    'Plain': 'Crate',
    'Engineering': 'Engineering Crate',
    'Electrical': 'Engineering E Crate',
    'Freezer': 'Freezer',
    'Hydroponics': 'Hydroponics Crate',
    'Medical': 'Medical Crate',
    'Oxygen': 'Oxygen Crate',
    'Personal': 'Personal Crate',
    'Plasma': 'Plasma Crate',
    'Radiation': 'Radiation Crate',
    'Science': 'Science Crate',
    'Security': 'Security Crate',
    'Weapons': 'Weapons Crate',
    'Wooden': 'Wooden Crate',
}
NEVER_SECURE = {'Wooden'}
TOPPERS = {'Large': 'Crate Lid Secure', 'Small': 'Crate Lid Small Secure'}
PACKING = {'Large': 'Packing Chips', 'Small': 'Packing Chips Small'}


def source_names(prefix, size):
    """(body, lid, own secure lid) object names; the Freezer's small lid is named the other way round."""
    if size == 'Large':
        return prefix, prefix + ' Lid', prefix + ' Lid Secure'
    if prefix == 'Freezer':
        return 'Freezer Small', 'Freezer Small Lid', None
    return prefix + ' Small', prefix + ' Lid Small', prefix + ' Lid Small Secure'


def world_points(obj):
    return [obj.matrix_world @ v.co for v in obj.data.vertices]


def bounds(objs):
    points = [p for o in objs for p in world_points(o)]
    low = Vector([min(p[i] for p in points) for i in range(3)])
    high = Vector([max(p[i] for p in points) for i in range(3)])
    return low, high


def has_lights(obj):
    return any(slot.material is not None and slot.material.name.startswith('Emissive') for slot in obj.material_slots)


def copy_object(obj, name):
    copy = obj.copy()
    copy.data = obj.data.copy()
    copy.name = name
    copy.data.name = name
    bpy.context.scene.collection.objects.link(copy)
    if copy.data.shape_keys is not None:
        copy.shape_key_clear()
    return copy


def bake(obj, offset):
    """World-space geometry minus offset, written into the mesh; the transform is cleared."""
    world = world_points(obj)
    obj.parent = None
    obj.matrix_world.identity()
    for vertex, position in zip(obj.data.vertices, world):
        vertex.co = position - offset


def centre_on(obj, target):
    """Moves obj in x and y so its bounds centre sits over target's."""
    low, high = bounds([obj])
    target_low, target_high = bounds([target])
    obj.location += Vector((((target_low.x + target_high.x) - (low.x + high.x)) / 2,
                            ((target_low.y + target_high.y) - (low.y + high.y)) / 2, 0.0))
    bpy.context.view_layer.update()
    return obj


def join_topper(lid, topper, name):
    """A copy of the lid with a copy of the topper centred on it, as one object."""
    joined = copy_object(lid, name)
    cap = centre_on(copy_object(topper, name + 'Topper'), lid)
    bpy.ops.object.select_all(action='DESELECT')
    joined.select_set(True)
    cap.select_set(True)
    bpy.context.view_layer.objects.active = joined
    bpy.ops.object.join()
    return joined


bpy.ops.wm.open_mainfile(filepath=str(source))
originals = list(bpy.data.objects)
exports = []
for style, prefix in STYLES.items():
    for size in ('Large', 'Small'):
        body_name, lid_name, secure_name = source_names(prefix, size)
        stem = f'Crate{style}{size}'
        body = copy_object(bpy.data.objects[body_name], stem)
        lid_source = bpy.data.objects[lid_name]
        parts = [body, copy_object(lid_source, stem + 'Lid')]
        if style not in NEVER_SECURE and not has_lights(lid_source):
            # The plain style's "Crate Lid Secure" is the generic topper itself, not a whole lid.
            if style != 'Plain' and secure_name is not None and secure_name in bpy.data.objects:
                # Modelled beside the crate in the file: centre it on the lid it replaces.
                parts.append(centre_on(copy_object(bpy.data.objects[secure_name], stem + 'LidSecure'), lid_source))
            else:
                parts.append(join_topper(lid_source, bpy.data.objects[TOPPERS[size]], stem + 'LidSecure'))

        low, high = bounds([body])
        origin = Vector(((low.x + high.x) / 2, (low.y + high.y) / 2, low.z))
        for part in parts:
            bake(part, origin)
        exports += parts

# The packing chips an open crate shows, modelled inside the plain crate of each size: baked with that crate's
# origin, so they sit where they do in the file. Every style shares the same inside.
for size, chips in PACKING.items():
    body = bpy.data.objects[source_names('Crate', size)[0]]
    low, high = bounds([body])
    part = copy_object(bpy.data.objects[chips], f'PackingChips{size}')
    bake(part, Vector(((low.x + high.x) / 2, (low.y + high.y) / 2, low.z)))
    exports.append(part)

for obj in originals:
    bpy.data.objects.remove(obj)

bpy.ops.object.select_all(action='DESELECT')
for obj in exports:
    obj.select_set(True)
bpy.context.view_layer.objects.active = exports[0]
destination = root / 'Assets/Art/Models/Furniture/Storage/Crates.fbx'
destination.parent.mkdir(parents=True, exist_ok=True)
bpy.ops.export_scene.fbx(filepath=str(destination), use_selection=True, object_types={'MESH'},
    axis_forward='-Z', axis_up='Y', apply_unit_scale=True, bake_space_transform=True,
    use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False, path_mode='STRIP')
print('EXPORTED', destination.relative_to(root), len(exports), 'meshes:', ' '.join(o.name for o in exports))
