"""Blender: blender -b -t 1 --python Tools/export_newairlocks.py -- <path>/newairlocks.blend

Exports the skinned doors from the owner's newairlocks.blend, each with its rig and its one open action, to
Assets/Art/Models/Structures/Doors/:
- EmergencyAirlock.fbx: `emergency airlock` on `emergency airlock armature` (the external airlock: the door sinks
  into the floor). Shape key MaintPanelOff opens its wire hatch.
- SecureAirlock.fbx / SecureMaintAirlock.fbx: `Secure Airlock` / `Secure Maint Airlock` on Armature.001 / .002
  (four leaves fold into the frame). Shape keys On, Accepted, Denied (the indicator) and MaintPanelOff.

Each rig is moved to the origin and loses any object-level keys (where it sits in the .blend is not part of the
door's motion), and every shape key is set to 0 so the bind pose is the closed, hatch-shut door. The .blend is not
saved. The FBX also bakes flat shape-key curves into the clip; the Unity recipes drop them, or the animator would
hold the indicator and hatch at 0 after the first open.

Unity side: ExternalAirlockSetup (SS3D.Systems.StructuralDamage.Editor) builds the external airlock from
EmergencyAirlock.fbx. The secure airlocks' prefabs were built once by hand from the external airlock's pattern.
"""
import sys
from pathlib import Path
import bpy

source = Path(sys.argv[sys.argv.index('--') + 1])
root = Path(__file__).resolve().parents[1]
doors = root / 'Assets/Art/Models/Structures/Doors'

JOBS = [
    ('emergency airlock', 'emergency airlock armature', 'EmergencyAirlock'),
    ('Secure Airlock', 'Armature.001', 'SecureAirlock'),
    ('Secure Maint Airlock', 'Armature.002', 'SecureMaintAirlock'),
]

bpy.ops.wm.open_mainfile(filepath=str(source))
scene = bpy.context.scene
for mesh_name, rig_name, out_name in JOBS:
    mesh = bpy.data.objects[mesh_name]
    rig = bpy.data.objects[rig_name]
    action = rig.animation_data.action
    for layer in action.layers:
        for strip in layer.strips:
            for bag in strip.channelbags:
                for curve in [c for c in bag.fcurves if not c.data_path.startswith('pose.bones')]:
                    bag.fcurves.remove(curve)
    rig.location = (0, 0, 0)
    rig.rotation_euler = (0, 0, 0)
    mesh.location = (0, 0, 0)
    mesh.show_only_shape_key = False
    for key in mesh.data.shape_keys.key_blocks[1:]:
        key.value = 0
    action.name = out_name + 'Open'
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
        use_mesh_modifiers=False, mesh_smooth_type='FACE', add_leaf_bones=False, use_armature_deform_only=False,
        bake_anim=True, bake_anim_use_all_bones=True, bake_anim_use_all_actions=False, bake_anim_use_nla_strips=False,
        bake_anim_force_startend_keying=True, bake_anim_step=1.0, bake_anim_simplify_factor=0.0, path_mode='STRIP')
    print('EXPORTED', destination.relative_to(root))
