"""Blender: blender -b -t 1 --python Tools/export_firelock.py -- <SS3D-Art>/Assets/Models/Structures/Doors/Firelock.blend

Exports SS3D-Art's two firelocks to Assets/Art/Models/Structures/Doors/, each as its rig, its skinned mesh and its one
action baked as the clip `Open` (latches flip, the top half telescopes into the bottom, then the stack sinks about
1.07 m into the floor, leaving a 9 cm lip):
- Firelock.fbx: `Firelock` on `FirelockArmature`.
- FirelockGlass.fbx: `FirelockWindow` on `FirelockWindowArmature`, the same shutter with a window.

The file's `Airlock` (the old external airlock model) and its modelers-kit room planes are not exported: each job
opens the file afresh and keeps only its own rig, mesh and action. The window rig's action has no slot assigned in the
.blend, so it would export without motion; each job assigns the action's slot. The actions also key the rig's object
transform at the origin, which brings the window rig (2 m aside in the .blend) to the origin too. Leave those keys in:
removing them cost the front shutter's top and latch their motion in the FBX. The .blend is not saved.

Unity side: FireSafetySetup (SS3D.Systems.StructuralDamage.Editor) builds both prefabs and their Opening/Closing clips.
"""
import sys
from pathlib import Path
import bpy

source = Path(sys.argv[sys.argv.index('--') + 1])
root = Path(__file__).resolve().parents[1]
doors = root / 'Assets/Art/Models/Structures/Doors'

JOBS = [
    ('Firelock', 'FirelockArmature', 'Firelock'),
    ('FirelockWindow', 'FirelockWindowArmature', 'FirelockGlass'),
]

for mesh_name, rig_name, out_name in JOBS:
    bpy.ops.wm.open_mainfile(filepath=str(source))
    scene = bpy.context.scene
    mesh = bpy.data.objects[mesh_name]
    rig = bpy.data.objects[rig_name]
    action = rig.animation_data.action
    for obj in list(bpy.data.objects):
        if obj not in (rig, mesh):
            bpy.data.objects.remove(obj)
    for other in list(bpy.data.actions):
        if other is not action:
            bpy.data.actions.remove(other)

    if rig.animation_data.action_slot is None:
        rig.animation_data.action_slot = action.slots[0]
    action.name = 'Open'
    scene.frame_start, scene.frame_end = (int(f) for f in action.frame_range)

    bpy.ops.object.select_all(action='DESELECT')
    for obj in (rig, mesh):
        obj.hide_set(False)
        obj.hide_viewport = False
        obj.select_set(True)
    bpy.context.view_layer.objects.active = rig
    destination = doors / (out_name + '.fbx')
    bpy.ops.export_scene.fbx(
        filepath=str(destination), use_selection=True, object_types={'ARMATURE', 'MESH'},
        axis_forward='-Z', axis_up='Y', apply_scale_options='FBX_SCALE_UNITS',
        use_mesh_modifiers=False, mesh_smooth_type='FACE', add_leaf_bones=False, use_armature_deform_only=True,
        bake_anim=True, bake_anim_use_all_actions=False, bake_anim_use_nla_strips=False,
        bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.0, path_mode='STRIP')
    print('EXPORTED', destination.relative_to(root))
