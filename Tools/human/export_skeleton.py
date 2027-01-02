"""Export the human skeleton, what is left of a dusted person, bound to the bones of the human it is left by.

    blender -b --factory-startup --python-exit-code 1 --python Tools/human/export_skeleton.py -- <SS3D-Art>/Assets/Models/Entities/Humanoids/Skeleton/Skeleton.blend

Writes Assets/Art/Models/Entities/Humanoids/Skeleton/Skeleton.fbx: one `Skeleton` mesh in its `Palette05` material and the
49-bone HumanArmature of Human.fbx, which is read, never written. The source stands on a rig of its own in the same T-pose,
each joint within 5 cm of the human's, so its bones are only renamed (`thigh.l` to `thigh_l`, the jaw to the head) and
nothing is posed again, except that each finger bone is moved onto the human's joint, or the tips stick out of the hand
the skeleton stands in while its person turns to ash. The run stops if the two rigs have drifted further apart than that, or a bone has no match.
Unity side: HumanSkeleton.prefab draws it (Documents/architecture/systems/health-gib.md).
"""
import os
import sys

import bpy
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import export_human  # noqa: E402

TARGET = "Assets/Art/Models/Entities/Humanoids/Skeleton/Skeleton.fbx"
NAME = "Skeleton"
SOURCES = ("Skeleton", "SkeletonJaw")
MATERIAL = "Palette05"

# The source's bones the human has under another name; the rest only swap `.l` for `_l`.
BONES = {"Hips": "hips", "jaw": "head"}

# How far a source joint may be from the human's, in metres.
MOST_APART = 0.05


def human_bone(name):
    return BONES.get(name, name.replace(".l", "_l").replace(".r", "_r"))


def check_rigs(source, human):
    for bone in source.data.bones:
        name = human_bone(bone.name)
        if name not in human.data.bones:
            raise SystemExit(f"export: the human has no bone {name!r} for {bone.name!r}")
        apart = (source.matrix_world @ bone.head_local - human.matrix_world @ human.data.bones[name].head_local).length
        # The jaw hangs off the head, and the fingers only follow the hand.
        if bone.name != "jaw" and not name.startswith("c_") and apart > MOST_APART:
            raise SystemExit(f"export: {bone.name!r} is {apart:.3f} m from the human's {name!r}: pose the source again")


def seat_fingers(mesh, source, human):
    """Moves each finger bone onto the human's joint; the mesh is in world space."""
    shifts = {}
    for group in mesh.vertex_groups:
        name = human_bone(group.name)
        if name.startswith("c_"):
            shifts[group.index] = (human.matrix_world @ human.data.bones[name].head_local
                                   - source.matrix_world @ source.data.bones[group.name].head_local)
    for vertex in mesh.data.vertices:
        shift = sum((shifts[g.group] * g.weight for g in vertex.groups if g.group in shifts), Vector())
        vertex.co += shift


def rename_groups(mesh):
    for group in list(mesh.vertex_groups):
        name = human_bone(group.name)
        if name == group.name:
            continue
        if name in mesh.vertex_groups:
            raise SystemExit(f"export: two groups of {mesh.name!r} become {name!r}")
        group.name = name


def main():
    blend = sys.argv[sys.argv.index("--") + 1]
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=os.path.join(export_human.REPO, export_human.HUMAN_FILE))
    human = bpy.data.objects[export_human.ARMATURE]
    for o in [o for o in bpy.data.objects if o != human]:
        bpy.data.objects.remove(o)

    with bpy.data.libraries.load(blend) as (_, into):
        into.objects = ["SkeletonArmature", *SOURCES]
    source, *meshes = into.objects
    for o in into.objects:
        bpy.context.scene.collection.objects.link(o)
    bpy.context.view_layer.update()
    check_rigs(source, human)

    for o in meshes:
        world = o.matrix_world.copy()
        o.parent = None
        o.modifiers.clear()
        o.data.transform(world)
        o.matrix_world.identity()
        seat_fingers(o, source, human)
        rename_groups(o)
        o.select_set(True)
    skeleton = meshes[0]
    bpy.context.view_layer.objects.active = skeleton
    bpy.ops.object.join()
    bpy.data.objects.remove(source)

    skeleton.name = skeleton.data.name = NAME
    skeleton.parent = human
    skeleton.modifiers.new("Armature", "ARMATURE").object = human
    names = {m.name.split(".")[0] for m in skeleton.data.materials if m}
    if names != {MATERIAL}:
        raise SystemExit(f"export: expected only {MATERIAL}, found {names}")
    for o in human, skeleton:
        o.hide_set(False)
    path = os.path.join(export_human.REPO, TARGET)
    export_human.write([human, skeleton], path)
    lowest, highest = (f(v.co.z for v in skeleton.data.vertices) for f in (min, max))
    print(f"export: wrote {len(skeleton.data.vertices)} vertices, {lowest:.3f} to {highest:.3f} m, to {TARGET}")


main()
