"""Blender: blender -b --factory-startup -t 1 --python Tools/export_gravity_generator.py -- <GravityGenerator.blend> [<repo root>] [--preview <png>]
Exports the gravity generator (SS3D-Art's Assets/Models/Furniture/Machines/Engineering/GravityGenerator.blend) to
Assets/Art/Models/Furniture/Machines/Engineering/GravityGenerator.fbx. The blend holds one pillar, `GravityGenerator`;
the machine is three of them standing round a centre in a T, 90 degrees apart, each with its glowing panel (the
pillar's -Y side) facing out (owner, 2026-12-20: three pointing outward, in a T rather than a V). Two stand opposite each
other on the left and right and the third at the back, so the front is open and the core between them shows. The three are baked into one mesh in world space with its
origin at the centre of the 3 x 3 tile footprint and the floor at z = 0, so Unity places it at the footprint's middle.
The front is Blender -Y. The blend's floor, walls and arrows are its staging and stay behind. The materials keep
their names (`Palette05`, `Palette05 Emission`, `Palette05 Glass`): the prefab recipe maps them onto the station
palette, and the emission submesh is the strips the generator lights.
With --preview, renders the result from above and the front to that path (no FBX written) to check the layout;
--top looks straight down instead, front at the bottom.
Unity side: GravityGeneratorPrefabSetup builds Assets/Content/WorldObjects/Furniture/Machines/Engineering/GravityGenerator.prefab.
"""
import math
import sys
from pathlib import Path

import bmesh
import bpy
from mathutils import Matrix, Vector

args = sys.argv[sys.argv.index('--') + 1:]
preview = None
top = '--top' in args
if top:
    args.remove('--top')
if '--preview' in args:
    i = args.index('--preview')
    preview = Path(args[i + 1])
    args = args[:i] + args[i + 2:]
source = Path(args[0])
root = Path(args[1]) if len(args) > 1 else Path(__file__).resolve().parents[1]
destination = root / 'Assets/Art/Models/Furniture/Machines/Engineering/GravityGenerator.fbx'

# Distance from the machine's centre to each pillar's origin, metres. The pillars' outer edges stay inside the
# footprint's 1.5 m half-width.
PILLAR_RADIUS = 0.95
# Where each pillar stands, as the turn from the front (Blender -Y), counter-clockwise seen from above: the T's left
# and right arms and its stem at the back. (0, 120, 240) was the first, V-shaped layout.
PILLAR_ANGLES = (90.0, 180.0, 270.0)

bpy.ops.wm.open_mainfile(filepath=str(source))
if 'GravityGenerator' not in bpy.data.objects:
    raise SystemExit(f'No GravityGenerator object in {source}')

pillar = bpy.data.objects['GravityGenerator']
depsgraph = bpy.context.evaluated_depsgraph_get()
evaluated = pillar.evaluated_get(depsgraph)
base = bpy.data.meshes.new_from_object(evaluated, depsgraph=depsgraph)
base.transform(pillar.matrix_world)

# The pillar's own footprint, to report how far it reaches from the centre.
xs = [v.co.x for v in base.vertices]
ys = [v.co.y for v in base.vertices]
zs = [v.co.z for v in base.vertices]
print('PILLAR_BOUNDS', (min(xs), max(xs)), (min(ys), max(ys)), (min(zs), max(zs)))

combined = bmesh.new()
for degrees in PILLAR_ANGLES:
    angle = math.radians(degrees)
    # Rotate about the pillar's own origin, then push it out along the way its front (-Y) now faces.
    rotation = Matrix.Rotation(angle, 4, 'Z')
    outward = rotation @ Vector((0.0, -PILLAR_RADIUS, 0.0))
    placed = base.copy()
    placed.transform(Matrix.Translation(outward) @ rotation)
    combined.from_mesh(placed)
    bpy.data.meshes.remove(placed)

reach = max(math.hypot(v.co.x, v.co.y) for v in combined.verts)
print('REACH_FROM_CENTRE', round(reach, 3))

mesh = bpy.data.meshes.new('GravityGenerator')
combined.to_mesh(mesh)
combined.free()
for material in base.materials:
    mesh.materials.append(material)
bpy.data.meshes.remove(base)

for obj in list(bpy.data.objects):
    bpy.data.objects.remove(obj)

machine = bpy.data.objects.new('GravityGenerator', mesh)
bpy.context.scene.collection.objects.link(machine)

if preview is not None:
    palette = root / 'Assets/Art/Textures/World/Palette05.png'
    for image in bpy.data.images:
        image.filepath = str(palette)
        image.reload()
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_EEVEE'
    scene.render.resolution_x = 900
    scene.render.resolution_y = 900
    if scene.world is None:
        scene.world = bpy.data.worlds.new('w')
    scene.world.use_nodes = True
    scene.world.node_tree.nodes['Background'].inputs[0].default_value = (0.25, 0.27, 0.3, 1)
    sun = bpy.data.objects.new('sun', bpy.data.lights.new('sun', 'SUN'))
    sun.data.energy = 3
    sun.rotation_euler = (math.radians(50), 0, math.radians(30))
    scene.collection.objects.link(sun)
    floor = bpy.data.meshes.new('floor')
    floor.from_pydata([(-1.5, -1.5, 0), (1.5, -1.5, 0), (1.5, 1.5, 0), (-1.5, 1.5, 0)], [], [(0, 1, 2, 3)])
    scene.collection.objects.link(bpy.data.objects.new('floor', floor))
    camera = bpy.data.objects.new('cam', bpy.data.cameras.new('cam'))
    scene.collection.objects.link(camera)
    scene.camera = camera
    if top:
        camera.location = (0.0, 0.0, 7.0)
        camera.rotation_euler = (0.0, 0.0, 0.0)
    else:
        camera.location = (3.6, -4.6, 3.4)
        camera.rotation_euler = (Vector((0, 0, 0.9)) - camera.location).to_track_quat('-Z', 'Y').to_euler()
    scene.render.filepath = str(preview)
    bpy.ops.render.render(write_still=True)
    print('PREVIEW', preview)
    raise SystemExit(0)

bpy.ops.object.select_all(action='DESELECT')
machine.select_set(True)
bpy.context.view_layer.objects.active = machine
destination.parent.mkdir(parents=True, exist_ok=True)
bpy.ops.export_scene.fbx(filepath=str(destination), use_selection=True, object_types={'MESH'},
    axis_forward='-Z', axis_up='Y', apply_unit_scale=True, bake_space_transform=True,
    use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False, path_mode='STRIP')
print('EXPORTED', destination)
