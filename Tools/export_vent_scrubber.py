"""Blender: blender -b --factory-startup -t 1 --python Tools/export_vent_scrubber.py -- <Vent&Scrubber.blend> [<repo root>]
Exports the floor vent and scrubber (SS3D-Art's Assets/Models/Furniture/Machines/Atmospherics/Vent&Scrubber.blend) to
Assets/Art/Models/Furniture/Machines/Atmospherics/Vent&Scrubber.fbx, each centred on the origin with the floor's top at
y = 0: the housing sinks 3 to 4 cm into the floor, and the flat *Cutout meshes are the lids that hide the floor over them (StationFloorInset.shader).

What it changes on the way out, the blend staying as it is:
- The vent's grille (the blend's `VentCutout` object) joins its frame, over a dark plate that closes the housing's open
  bottom: what lies under a covered floor isn't drawn, so the slots would show the void.
- Every light face points up, and its UVs lie flat over the housing, (0.5, 0.5) in the middle and 0 to 1 across 0.6 m,
  which is what StationPortLight.shader draws its patterns from.
The FBX keeps the old object names, which Unity's mesh ids follow (`fileIdsGeneration: 2`), so the prefabs keep their meshes.
"""
import sys
from pathlib import Path

import bmesh
import bpy
from mathutils import Matrix

args = sys.argv[sys.argv.index('--') + 1:]
source = Path(args[0])
root = Path(args[1]) if len(args) > 1 else Path(__file__).resolve().parents[1]
destination = root / 'Assets/Art/Models/Furniture/Machines/Atmospherics/Vent&Scrubber.fbx'

LIGHT_SPAN = 0.6             # metres the lights' UVs run 0 to 1 over
VENT_FLOOR_HEIGHT = -0.029   # under the fan (-0.0273), inside the frame (-0.0339)
VENT_FLOOR_HALF = 0.29
DARK_SWATCH = (0.035, 0.97)  # black on Palette05

# The blend's material names -> the slots the prefabs fill.
MATERIALS = {
    'ScrubbingOuterLight': 'LightOuter',
    'ScrubberOuterLight': 'LightOuter',
    'ScrubbingInnerLight': 'LightInner',
    'ScrubbingWaveLight': 'LightWave',
}

bpy.ops.wm.open_mainfile(filepath=str(source))
depsgraph = bpy.context.evaluated_depsgraph_get()


def bake(name, origin):
    """The object's mesh with its modifiers applied, relative to <origin>'s place on the floor."""
    if name not in bpy.data.objects:
        raise SystemExit(f'No {name} object in {source}')
    obj = bpy.data.objects[name]
    mesh = bpy.data.meshes.new_from_object(obj.evaluated_get(depsgraph), depsgraph=depsgraph)
    mesh.transform(Matrix.Translation(-bpy.data.objects[origin].matrix_world.translation) @ obj.matrix_world)
    return mesh


def lay_lights(mesh):
    """Turns the light faces up and lays their UVs flat; other faces are left alone."""
    lights = {i for i, m in enumerate(mesh.materials) if m and m.name.split('.')[0] in MATERIALS}
    bm = bmesh.new()
    bm.from_mesh(mesh)
    uvs = bm.loops.layers.uv.active
    bm.normal_update()
    faces = [f for f in bm.faces if f.material_index in lights]
    bmesh.ops.reverse_faces(bm, faces=[f for f in faces if f.normal.z < 0])
    for face in faces:
        for loop in face.loops:
            loop[uvs].uv = (0.5 + loop.vert.co.x / LIGHT_SPAN, 0.5 + loop.vert.co.y / LIGHT_SPAN)
    bm.to_mesh(mesh)
    bm.free()


def close_bottom(mesh):
    bm = bmesh.new()
    bm.from_mesh(mesh)
    uvs = bm.loops.layers.uv.active
    corners = [bm.verts.new((x * VENT_FLOOR_HALF, y * VENT_FLOOR_HALF, VENT_FLOOR_HEIGHT))
               for x, y in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    plate = bm.faces.new(corners)
    plate.material_index = next(i for i, m in enumerate(mesh.materials) if m.name.startswith('Palette05'))
    for loop in plate.loops:
        loop[uvs].uv = DARK_SWATCH
    bm.to_mesh(mesh)
    bm.free()


def join(target, extra):
    """Adds <extra>, all of it Palette05, to <target>."""
    slot = next(i for i, m in enumerate(target.materials) if m.name.startswith('Palette05'))
    for polygon in extra.polygons:
        polygon.material_index = slot
    extra.materials.clear()
    extra.uv_layers.active.name = target.uv_layers.active.name
    bm = bmesh.new()
    bm.from_mesh(target)
    bm.from_mesh(extra)
    bm.to_mesh(target)
    bm.free()


scrubber = bake('Scrubber', 'Scrubber')
lay_lights(scrubber)
vent = bake('Vent', 'Vent')
lay_lights(vent)
join(vent, bake('VentCutout', 'Vent'))
close_bottom(vent)

meshes = {
    'FloorScrubber': scrubber,
    'FloorScrubberCutout': bake('ScrubberCutout', 'Scrubber'),
    'FloorVent': vent,
    'FloorVentFan': bake('Vent.Fan', 'Vent'),
    'FloorVentCutout': bake('Plane.004', 'Vent'),
}

for obj in list(bpy.data.objects):
    bpy.data.objects.remove(obj)
for mesh in list(bpy.data.meshes):
    if mesh not in meshes.values():
        bpy.data.meshes.remove(mesh)

# One material per name, so none leaves with a `.001`.
for mesh in meshes.values():
    for i, material in enumerate(mesh.materials):
        name = material.name.split('.')[0] if material else 'Palette05'
        name = MATERIALS.get(name, name)
        if not material or material.name != name:
            mesh.materials[i] = bpy.data.materials.get(name) or bpy.data.materials.new(name)

for name, mesh in meshes.items():
    mesh.name = name
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    low, high = min(v.co.z for v in mesh.vertices), max(v.co.z for v in mesh.vertices)
    print(f'MESH {name}: {len(mesh.polygons)} faces, y {low:.4f} to {high:.4f}, slots {[m.name for m in mesh.materials]}')

destination.parent.mkdir(parents=True, exist_ok=True)
bpy.ops.export_scene.fbx(filepath=str(destination), use_selection=True, object_types={'MESH'},
    axis_forward='-Z', axis_up='Y', apply_unit_scale=True, bake_space_transform=True,
    use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False, path_mode='STRIP')
print('EXPORTED', destination)
