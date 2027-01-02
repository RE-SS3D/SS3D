"""Blender: blender -b --disable-autoexec --python Tools/export_mulebot.py -- <SS3D-Art root>

Exports the one-tile MULEbot (SS3D-Art's Entities/Sillicon/Robots/MuleBotMini.blend) as an FBX without a rig, leaving the
studio planes behind. The source is one mesh; its six wheels become objects of their own, pivoted on their axles, so
MuleLook can turn them.

Unity-side recipe: SS3D -> NPC -> Run MULEbot Recipe.
"""
import sys
from pathlib import Path
import bmesh
import bpy
from mathutils import Vector

NAME = 'MuleBotMini'
WHEEL_TOP = 0.29    # nothing else ends this low, m
WHEEL_INSIDE = 0.25  # and this far out, m

source = Path(sys.argv[sys.argv.index('--') + 1])
root = Path(__file__).resolve().parents[1]
bpy.ops.wm.open_mainfile(filepath=str(source / f'Assets/Models/Entities/Sillicon/Robots/{NAME}.blend'))
scene = bpy.context.scene
bot = bpy.data.objects[NAME]
for obj in list(bpy.data.objects):
    if obj != bot:
        bpy.data.objects.remove(obj)


def islands(mesh):
    """The mesh's loose parts, as sets of vertex indices."""
    left = set(mesh.verts)
    while left:
        part, edge = set(), [left.pop()]
        while edge:
            vertex = edge.pop()
            part.add(vertex)
            for link in vertex.link_edges:
                other = link.other_vert(vertex)
                if other in left:
                    left.remove(other)
                    edge.append(other)
        yield part


def is_wheel(part):
    return max(v.co.z for v in part) < WHEEL_TOP and min(abs(v.co.x) for v in part) > WHEEL_INSIDE


mesh = bmesh.new()
mesh.from_mesh(bot.data)
wheels = {}
for part in islands(mesh):
    if is_wheel(part):
        middle = sum((v.co for v in part), Vector()) / len(part)
        row = min((-0.34, 0.0, 0.34), key=lambda y: abs(y - middle.y))
        wheels.setdefault((middle.x > 0, row), []).extend(v.index for v in part)
mesh.free()
assert len(wheels) == 6, wheels.keys()

made = []
for number, key in enumerate(sorted(wheels)):
    mine = set(wheels[key])
    wheel = bpy.data.objects.new(f'Wheel{number}', bot.data.copy())
    scene.collection.objects.link(wheel)
    mesh = bmesh.new()
    mesh.from_mesh(wheel.data)
    bmesh.ops.delete(mesh, geom=[v for v in mesh.verts if v.index not in mine], context='VERTS')
    low = Vector(min(v.co[i] for v in mesh.verts) for i in range(3))
    high = Vector(max(v.co[i] for v in mesh.verts) for i in range(3))
    axle = (low + high) / 2
    bmesh.ops.translate(mesh, verts=mesh.verts, vec=-axle)
    mesh.to_mesh(wheel.data)
    mesh.free()
    wheel.location = axle
    made.append(wheel)

taken = {index for part in wheels.values() for index in part}
mesh = bmesh.new()
mesh.from_mesh(bot.data)
bmesh.ops.delete(mesh, geom=[v for v in mesh.verts if v.index in taken], context='VERTS')
mesh.to_mesh(bot.data)
mesh.free()
bot.name = 'Body'

bpy.ops.object.select_all(action='DESELECT')
for obj in [bot, *made]:
    obj.select_set(True)
bpy.context.view_layer.objects.active = bot
destination = root / f'Assets/Art/Models/Entities/Sillicon/Robots/{NAME}.fbx'
bpy.ops.export_scene.fbx(filepath=str(destination), use_selection=True, object_types={'MESH'},
    axis_forward='-Z', axis_up='Y', apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS',
    bake_space_transform=True, bake_anim=False, path_mode='STRIP')
print('EXPORTED', destination.relative_to(root), [(o.name, len(o.data.vertices), tuple(round(v, 3) for v in o.location)) for o in [bot, *made]])
