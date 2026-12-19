"""Blender: blender -b --disable-autoexec --python Tools/export_cleanbot.py -- <SS3D-Art root>

Exports the Cleanbot (SS3D-Art's Entities/Sillicon/Robots/CleanBot.blend) as a rigged FBX with three clips, keeping
the armature and its six meshes and leaving the studio planes behind.

The source is saved with the arm lowered so the brush touches the floor, and the whole bot turned on its chassis.
Its actions are retargeted from another rig and hold the arm up at rest height. So: the pose kept is the saved
one with the chassis square again (Idle), and each clip is an action's movement from its own first frame laid over
that pose: ".003"'s arm sweep (Clean; only the servo's turn, so the brush stays down) and ".005", the running hum
(Drive).

Unity-side recipe: SS3D -> NPC -> Run Cleanbot Recipes.
"""
import sys
from pathlib import Path
import bpy
from mathutils import Matrix

# Clip: the source action's number, and the bones taken from it (None: all).
CLIPS = {'Clean': ('.003', ('arm.servo',)), 'Drive': ('.005', None)}
ARMATURE = 'CleanBotArmature'

source = Path(sys.argv[sys.argv.index('--') + 1])
root = Path(__file__).resolve().parents[1]
bpy.ops.wm.open_mainfile(filepath=str(source / 'Assets/Models/Entities/Sillicon/Robots/CleanBot.blend'))
scene = bpy.context.scene
armature = bpy.data.objects[ARMATURE]
kept = [armature] + [o for o in armature.children if o.type == 'MESH']
for obj in list(bpy.data.objects):
    if obj not in kept:
        bpy.data.objects.remove(obj)
# Unity would import a mesh's shape keys (the bucket's fluid level) as blend shapes with their own clips.
for obj in kept[1:]:
    if obj.data.shape_keys:
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.shape_key_remove(all=True, apply_mix=True)

bones = armature.pose.bones
saved = {bone.name: bone.matrix_basis.copy() for bone in bones}
idle = {name: pose if name.startswith(('arm.', 'brush')) else Matrix.Identity(4) for name, pose in saved.items()}


def sample(number, taken):
    """The bones' poses on every frame of the source action whose name ends with number; untaken bones at rest."""
    action = next(a for a in bpy.data.actions if a.name.endswith(number))
    armature.animation_data.action = action
    armature.animation_data.action_slot = action.slots[0]
    first, last = (int(f) for f in action.frame_range)
    frames = []
    for frame in range(first, last + 1):
        for bone in bones:
            bone.matrix_basis.identity()
        scene.frame_set(frame)
        frames.append({bone.name: bone.matrix_basis.copy() if taken is None or bone.name in taken else Matrix.Identity(4)
                       for bone in bones})
    armature.animation_data.action = None
    return frames


def bake(name, frames):
    """A new action holding the idle pose plus each frame's movement since the first."""
    action = bpy.data.actions.new(name)
    armature.animation_data.action = action
    previous = {}
    for index, frame in enumerate(frames):
        for bone in bones:
            bone.matrix_basis = idle[bone.name] @ frames[0][bone.name].inverted() @ frame[bone.name]
            if bone.name in previous and bone.rotation_quaternion.dot(previous[bone.name]) < 0:
                bone.rotation_quaternion.negate()
            previous[bone.name] = bone.rotation_quaternion.copy()
            bone.rotation_mode = 'QUATERNION'
            for path in ('location', 'rotation_quaternion', 'scale'):
                bone.keyframe_insert(path, frame=index + 1)
    armature.animation_data.action = None
    return action


if not armature.animation_data:
    armature.animation_data_create()
armature.animation_data_clear()
armature.animation_data_create()
sampled = {name: sample(*clip) for name, clip in CLIPS.items()}
rest = {bone.name: Matrix.Identity(4) for bone in bones}
sampled = {'Idle': [rest, rest], **sampled}
actions = [bake(name, frames) for name, frames in sampled.items()]
for action in actions:
    track = armature.animation_data.nla_tracks.new()
    track.name = action.name
    strip = track.strips.new(action.name, 1, action)
    strip.action_slot = action.slots[0]
for bone in bones:
    bone.matrix_basis = idle[bone.name]
scene.frame_set(1)

bpy.ops.object.select_all(action='DESELECT')
for obj in kept:
    obj.select_set(True)
bpy.context.view_layer.objects.active = armature
destination = root / 'Assets/Art/Models/Entities/Sillicon/Robots/CleanBot.fbx'
destination.parent.mkdir(parents=True, exist_ok=True)
bpy.ops.export_scene.fbx(filepath=str(destination), use_selection=True, object_types={'ARMATURE', 'MESH'},
    axis_forward='-Z', axis_up='Y', apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS',
    add_leaf_bones=False, bake_anim=True, bake_anim_use_nla_strips=True, bake_anim_use_all_actions=False,
    bake_anim_force_startend_keying=True, path_mode='STRIP')
print('EXPORTED', destination.relative_to(root))
