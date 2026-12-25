"""Blender: blender -b -t 1 --python Tools/export_airlocks.py -- <SS3D-Art>/Assets/Models/Structures/Doors/Airlocks.blend

Exports SS3D-Art's department airlocks to Assets/Art/Models/Structures/Doors/SS13Airlocks.fbx: every door leaf, plus
the pieces all doors share:
- AirlockPanel: the hatch cover, whose blend shapes are the door's indicator.
- AirlockWires: the board, wires, bolts and fuse behind the cover. Its origin is the cover's, so in Unity it takes the
  cover's position and rotation. No leaf holds a copy: a leaf keeps only the hatch's empty frame.
- AirlockWeld: the weld beads.

Unity finds the meshes by object name, so keep the names. The .blend is not saved.

Unity side: WirePanelPrefabSetup puts the wires on the doors, AirlockSkinSetup (SS3D.Systems.StructuralDamage.Editor)
builds the skins.
"""
import re
import sys
from pathlib import Path
import bpy

source = Path(sys.argv[sys.argv.index('--') + 1])
root = Path(__file__).resolve().parents[1]
destination = root / 'Assets/Art/Models/Structures/Doors/SS13Airlocks.fbx'
SHARED = {'AirlockPanel', 'AirlockWires', 'AirlockWeld'}

bpy.ops.wm.open_mainfile(filepath=str(source))
bpy.ops.object.select_all(action='DESELECT')
names = set()
for obj in bpy.data.objects:
    if obj.type == 'MESH' and (obj.name in SHARED or re.fullmatch(r'Airlock\w*[LR]', obj.name)):
        obj.hide_set(False)
        obj.hide_viewport = False
        obj.select_set(True)
        names.add(obj.name)

missing = SHARED - names
if missing:
    raise SystemExit(f'{source.name} has no {", ".join(sorted(missing))}')

bpy.ops.export_scene.fbx(
    filepath=str(destination), use_selection=True, object_types={'MESH'},
    axis_forward='-Z', axis_up='Y', bake_space_transform=True, apply_scale_options='FBX_SCALE_UNITS',
    use_mesh_modifiers=False, mesh_smooth_type='FACE', bake_anim=False, path_mode='STRIP')
print('EXPORTED', len(names), 'meshes to', destination.relative_to(root))
