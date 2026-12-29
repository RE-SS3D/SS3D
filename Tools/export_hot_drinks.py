"""Blender: blender -b --factory-startup -t 1 --python Tools/export_hot_drinks.py -- <VendingMachines.blend> [<repo root>]

Exports the hot drinks vendor (SS3D-Art Furniture/Machines/Vendors/VendingMachines.blend, `HotDrinks`) to
Assets/Art/Models/Furniture/Machines/Vendors/HotDrinks.fbx. The blend is only read. The other vendors stay in
VendingMachines.fbx, which this never writes. Meshes:

  HotDrinks             the casing. Slots: Palette05, Palette05 Emission (the buttons), ScreenAd (the picture)
  HotDrinksGlass        the window in front of the picture: the blend's ScreenWindow faces, so it can break
  HotDrinksGlassBroken  what a broken window leaves in its frame, built here from the window's outline
  HotDrinksMaintPanel   the maintenance hatch

Unity finds the meshes by object name, so keep the names. Unity side: VendorHotDrinks.prefab.
"""
import sys
from pathlib import Path

import bmesh
import bpy

args = sys.argv[sys.argv.index('--') + 1:]
source = Path(args[0])
root = Path(args[1]) if len(args) > 1 else Path(__file__).resolve().parents[1]
destination = root / 'Assets/Art/Models/Furniture/Machines/Vendors/HotDrinks.fbx'

CASING_SLOTS = ['Palette05', 'Palette05 Emission', 'ScreenAd']
WINDOW = 'ScreenWindow'

# How far the glass left in the frame reaches in (m), at points round the window from its bottom left corner:
# (side, how far along it, reach). A zero is bare frame.
SHARDS = [
    ('bottom', 0.00, 0.055), ('bottom', 0.16, 0.030), ('bottom', 0.27, 0.115), ('bottom', None, 0.040), ('bottom', 0.55, 0.018),
    ('bottom', 0.70, 0.085), ('bottom', 0.84, 0.028),
    ('right', 0.00, 0.070), ('right', 0.10, 0.022), ('right', 0.21, 0.075), ('right', 0.33, 0.0), ('right', 0.52, 0.0),
    ('right', 0.63, 0.052), ('right', 0.76, 0.016), ('right', 0.88, 0.060),
    ('top', 0.00, 0.080), ('top', 0.17, 0.024), ('top', 0.31, 0.070), ('top', 0.45, 0.0), ('top', None, 0.0), ('top', 0.80, 0.050),
    ('left', 0.00, 0.090), ('left', 0.12, 0.026), ('left', 0.24, 0.062), ('left', 0.38, 0.0), ('left', 0.58, 0.0),
    ('left', 0.70, 0.044), ('left', 0.86, 0.020),
]

bpy.ops.wm.open_mainfile(filepath=str(source))
vendor = bpy.data.objects['HotDrinks']
names = [slot.material.name if slot.material else '' for slot in vendor.material_slots]
used = {names[polygon.material_index] for polygon in vendor.data.polygons}
if used != {*CASING_SLOTS, WINDOW}:
    raise SystemExit(f'Unexpected material slots on HotDrinks in {source.name}: {sorted(used)}')


def part(name, faces, slots):
    """A copy of the vendor's `faces` as its own object at the origin."""
    mesh = vendor.data.copy()
    mesh.name = name
    of = [names[polygon.material_index] for polygon in mesh.polygons]
    built = bmesh.new()
    built.from_mesh(mesh)
    built.faces.ensure_lookup_table()
    drop = [face for face in built.faces if of[face.index] not in faces]
    bmesh.ops.delete(built, geom=drop, context='FACES')
    built.to_mesh(mesh)
    built.free()
    kept = [names[polygon.material_index] for polygon in mesh.polygons]
    mesh.materials.clear()
    for slot in slots:
        mesh.materials.append(bpy.data.materials[slot])
    # Clearing the slots puts every face on the first one.
    for polygon, name in zip(mesh.polygons, kept):
        polygon.material_index = slots.index(name)
    return mesh


def broken(window):
    """The glass left round the window's edge, laid on its faces: seen from the front, +X is right and +Z is up."""
    corners = sorted({(round(v.co.x, 4), round(v.co.y, 4)) for v in window.vertices})
    if len(corners) != 3:
        raise SystemExit(f'The window should be two flat faces side by side, found edges at {corners}')
    bottom, top = min(v.co.z for v in window.vertices), max(v.co.z for v in window.vertices)
    left, right, height = corners[0][0], corners[2][0], top - bottom
    fold = (corners[1][0] - left) / (right - left)

    def at(x, z):
        (xa, ya), (xb, yb) = (corners[0], corners[1]) if x <= corners[1][0] else (corners[1], corners[2])
        return x, ya + (yb - ya) * (x - xa) / (xb - xa), z

    rim, inner = [], []
    for side, along, reach in SHARDS:
        # None stands on the fold between the two faces, so no piece of glass bends.
        corner = along == 0
        if side in ('bottom', 'top'):
            along = fold if along is None else along
            x = left + (right - left) * (along if side == 'bottom' else (1 - fold if along == fold else 1 - along))
            x = corners[1][0] if along == fold else x
            z, inward = (bottom, 1) if side == 'bottom' else (top, -1)
            across = (0.7 if side == 'bottom' else -0.7) if corner else 0
            step = (across * reach, inward * reach * (0.7 if corner else 1))
        else:
            z = bottom + height * (along if side == 'right' else 1 - along)
            x, inward = (right, -1) if side == 'right' else (left, 1)
            upward = (0.7 if side == 'right' else -0.7) if corner else 0
            step = (inward * reach * (0.7 if corner else 1), upward * reach)
        rim.append((x, z))
        inner.append((x + step[0], z + step[1]))

    built = bmesh.new()
    uv = built.loops.layers.uv.new('UVMap')
    for i in range(len(rim)):
        j = (i + 1) % len(rim)
        outline = [rim[i], rim[j], inner[j], inner[i]]
        points = [p for k, p in enumerate(outline) if p not in outline[:k]]
        if len(points) < 3:
            continue
        face = built.faces.new([built.verts.new(at(*p)) for p in points])
        for loop in face.loops:
            loop[uv].uv = (0, 0)
    built.normal_update()
    for face in built.faces:
        if face.normal.y > 0:
            face.normal_flip()
    bmesh.ops.remove_doubles(built, verts=built.verts, dist=1e-5)
    mesh = bpy.data.meshes.new('HotDrinksGlassBroken')
    built.to_mesh(mesh)
    built.free()
    mesh.materials.append(bpy.data.materials[WINDOW])
    return mesh


glass = part('HotDrinksGlass', {WINDOW}, [WINDOW])
meshes = {
    'HotDrinks': part('HotDrinks', set(CASING_SLOTS), CASING_SLOTS),
    'HotDrinksGlass': glass,
    'HotDrinksGlassBroken': broken(glass),
    'HotDrinksMaintPanel': bpy.data.objects['HotDrinksMaintPanel'].data.copy(),
}

for obj in list(bpy.data.objects):
    bpy.data.objects.remove(obj)
for name, mesh in meshes.items():
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    obj.select_set(True)

bpy.ops.export_scene.fbx(
    filepath=str(destination), use_selection=True, object_types={'MESH'},
    axis_forward='-Z', axis_up='Y', bake_space_transform=True, apply_scale_options='FBX_SCALE_UNITS',
    use_mesh_modifiers=False, mesh_smooth_type='FACE', bake_anim=False, path_mode='STRIP')
print('EXPORTED', ', '.join(meshes), 'to', destination.relative_to(root))
