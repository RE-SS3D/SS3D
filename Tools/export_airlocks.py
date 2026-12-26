"""Blender: blender -b -t 1 --python Tools/export_airlocks.py -- <SS3D-Art>/Assets/Models/Structures/Doors/Airlocks.blend

Exports SS3D-Art's department airlocks to Assets/Art/Models/Structures/Doors/SS13Airlocks.fbx: every door leaf, plus
the pieces all doors share:
- AirlockPanel: the hatch cover, whose blend shapes are the door's indicator.
- AirlockWires: the board, wires, bolts and fuse behind the cover. Its origin is the cover's, so in Unity it takes the
  cover's position and rotation. No leaf holds a copy: a leaf keeps only the hatch's empty frame.
- AirlockWeld: the weld beads.

The shuttle's hull airlock goes to ShuttleAirlock.fbx beside it, from AirlockShuttle.R and .L, whose hatch sits where the
department doors' does. Its leaves are named as AirlockSkinSetup looks them up (R is Blender +X). Slot 0 is the door,
slot 1 only the lights over it, which the game colours.

Unity finds the meshes by object name, so keep the names. The .blend is not saved.

Unity side: WirePanelPrefabSetup puts the wires on the doors, AirlockSkinSetup (SS3D.Systems.StructuralDamage.Editor)
builds the skins.
"""
import re
import sys
from pathlib import Path

import bmesh
import bpy

source = Path(sys.argv[sys.argv.index('--') + 1])
root = Path(__file__).resolve().parents[1]
doors = root / 'Assets/Art/Models/Structures/Doors'
destination = doors / 'SS13Airlocks.fbx'
shuttle_destination = doors / 'ShuttleAirlock.fbx'
SHARED = {'AirlockPanel', 'AirlockWires', 'AirlockWeld'}
SHUTTLE = {'AirlockShuttle.R': 'AirlockShuttleR', 'AirlockShuttle.L': 'AirlockShuttleL'}
SHUTTLE_SLOTS = ('Palette05', 'Palette05 Emission')

bpy.ops.wm.open_mainfile(filepath=str(source))
bpy.ops.object.select_all(action='DESELECT')
names = set()
for obj in bpy.data.objects:
    if obj.type == 'MESH' and (obj.name in SHARED or re.fullmatch(r'Airlock\w*[LR]', obj.name)):
        obj.hide_set(False)
        obj.hide_viewport = False
        obj.select_set(True)
        names.add(obj.name)

missing = (SHARED - names) | (SHUTTLE.keys() - bpy.data.objects.keys())
if missing:
    raise SystemExit(f'{source.name} has no {", ".join(sorted(missing))}')

bpy.ops.export_scene.fbx(
    filepath=str(destination), use_selection=True, object_types={'MESH'},
    axis_forward='-Z', axis_up='Y', bake_space_transform=True, apply_scale_options='FBX_SCALE_UNITS',
    use_mesh_modifiers=False, mesh_smooth_type='FACE', bake_anim=False, path_mode='STRIP')
print('EXPORTED', len(names), 'meshes to', destination.relative_to(root))

# The shuttle's leaves, each around its own origin, with its modifiers applied.
bpy.ops.object.select_all(action='DESELECT')
depsgraph = bpy.context.evaluated_depsgraph_get()
for source_name, name in SHUTTLE.items():
    built = bmesh.new()
    built.from_mesh(bpy.data.objects[source_name].evaluated_get(depsgraph).to_mesh())
    mesh = bpy.data.meshes.new(name)
    built.to_mesh(mesh)
    built.free()
    for slot in SHUTTLE_SLOTS:
        mesh.materials.append(bpy.data.materials[slot])
    leaf = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(leaf)
    leaf.select_set(True)

bpy.ops.export_scene.fbx(
    filepath=str(shuttle_destination), use_selection=True, object_types={'MESH'},
    axis_forward='-Z', axis_up='Y', apply_unit_scale=True, bake_space_transform=True,
    use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False, path_mode='STRIP')
print('EXPORTED', len(SHUTTLE), 'meshes to', shuttle_destination.relative_to(root))
