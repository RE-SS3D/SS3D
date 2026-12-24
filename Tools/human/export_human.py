"""Export the whole human from HumanTemporary.blend: the outfit garments go to their own files (OUTFIT_FILES: the
department sets in Jobs/ and the four hardsuit sets, which their Unity importers read one file each), picked by mesh
name, so a garment can sit in any collection; everything else (body, dismemberment pieces, organs, gore, hair, brows,
the starter clothing) goes to Assets/Art/Models/Entities/Humanoids/Human/Human.fbx. Every file holds the same 49-bone
HumanArmature.

Normally run through export_human_to_unity.py, which also checks the result and imports it into Unity. On its own,
headless on the saved blend (the blend is read, never saved):

    blender -b <SS3D-Art>/Assets/Models/Entities/Humanoids/Human/HumanTemporary.blend --python Tools/human/export_human.py -- [--root <folder>]

Files are written at their project paths under --root (default: this checkout).

What the export does to a copy in memory, so the game can use the meshes raw:
  * Names: drops the blend's sort prefixes ("00 Body - ", "02 ", "03 ") and applies RENAME.
  * Splits every "Shoes - " and "Gloves - " mesh into "<name> Left" and "<name> Right" by island, because
    each foot and hand is its own clothing slot.
  * Removes the blend-only shape bones (belly, waist, breast_L ...), moving their weights to the game bone
    they hang from, so every skinned mesh imports with Human.prefab's 49 bones in GAME_BONES order.
  * Copies the body's weights onto the dismemberment pieces (the Body Parts collection), which are cut from
    it, so the living body deforms like the clothing over it; fills any skinned vertex left with no weight
    from its neighbours, since Unity would collapse it to the origin.
  * Gives each mesh named in mesh_frames.json exactly that frame (origin, rotation, scale 1), moving the
    vertices the other way. Prefabs show many of these meshes unskinned (world items, hair styles, organs,
    ears), so their local vertex data must not move between exports. Meshes not in the table keep their
    blend origin and rotation with scale applied; split halves get their bounds centre as origin.
Leaves out the World and Reference collections, and any object whose name says REFERENCE ONLY.
"""

import argparse
import json
import os
import re
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector
from mathutils.kdtree import KDTree

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
HUMAN_FILE = "Assets/Art/Models/Entities/Humanoids/Human/Human.fbx"
# Each outfit file and the meshes written to it, by exported name; every other mesh goes to Human.fbx.
# ClothingImportSetup reads Jobs/<set>.fbx and SyndicateHardsuitSetup the hardsuit files, each finding its garments by
# these names, so a new garment needs its importer to know it as well.
OUTFIT_FILES = {
    "Assets/Art/Models/Items/Clothing/Jobs/Command.fbx": (
        "JumpsuitCaptain", "JumpsuitCaptainFolded", "CapCaptain", "BackpackCommand"),
    "Assets/Art/Models/Items/Clothing/Jobs/Engineering.fbx": (
        "GogglesMeson", "GogglesMesonFolded", "HardHatYellow", "ShoeWorkBoots", "ShoeWorkBootsFolded", "WeldingMask"),
    "Assets/Art/Models/Items/Clothing/Jobs/Janitor.fbx": (
        "BiosuitJanitor", "BiosuitJanitorFolded", "BiosuitJanitorPreview", "BiosuitJanitorHood",
        "BiosuitJanitorHoodWorld"),
    "Assets/Art/Models/Items/Clothing/Jobs/Medical.fbx": (
        "JumpsuitMedical", "JumpsuitMedicalFolded", "LabCoat", "LabCoatFolded", "BackpackMedical"),
    "Assets/Art/Models/Items/Clothing/Jobs/RadiationGear.fbx": (
        "RadiationSuit", "RadiationSuitFolded", "RadiationSuitPreview", "RadiationHood", "RadiationHoodWorld"),
    "Assets/Art/Models/Items/Clothing/Jobs/Security.fbx": (
        "ArmorVestSecurity", "BackpackSecurity", "CapSecurity", "GlassesSecurityHud", "HelmetSecurity"),
    "Assets/Art/Models/Items/Clothing/Jobs/Syndicate.fbx": (
        "ArmorVestSyndicate", "GloveSyndicate", "JumpsuitSyndicate", "JumpsuitSyndicateFolded", "ShoeSyndicateBoots"),
    "Assets/Art/Models/Items/Clothing/Syndicate/SyndicateHardsuit.fbx": (
        "SyndicateHardsuit", "SyndicateHardsuitHelmet", "SyndicateHardsuitItem", "SyndicateMagboots",
        "SyndicateMagbootsItem"),
    "Assets/Art/Models/Items/Clothing/Atmos/AtmosHardsuit.fbx": (
        "AtmosHardsuit", "AtmosHardsuitHelmet", "AtmosHardsuitItem", "AtmosMagboots", "AtmosMagbootsItem"),
    "Assets/Art/Models/Items/Clothing/Engineer/EngineerHardsuit.fbx": (
        "EngineerHardsuit", "EngineerHardsuitHelmet", "EngineerHardsuitItem", "EngineerMagboots", "EngineerMagbootsItem"),
    "Assets/Art/Models/Items/Clothing/Medical/MedicalHardsuit.fbx": (
        "MedicalHardsuit", "MedicalHardsuitHelmet", "MedicalHardsuitItem", "MedicalMagboots", "MedicalMagbootsItem"),
}
FRAMES = os.path.join(HERE, "mesh_frames.json")
ARMATURE = "HumanArmature"
BODY = "Human COMPLETE"
BODY_PARTS_COLLECTION = "Body Parts"
# Human.prefab's shared m_Bones order. The exporter writes clusters depth-first, which must give this.
GAME_BONES = (
    "hips thigh_l lower_leg_l foot_l toes_l thigh_r lower_leg_r foot_r toes_r spine chest neck head "
    "shoulder_r upper_arm_r forearm_r hand_r c_thumb1_r c_thumb2_r c_thumb3_r c_ring1_r c_ring2_r c_ring3_r "
    "c_middle1_r c_middle2_r c_middle3_r c_index1_r c_index2_r c_index3_r hold.r forearm_twist_r "
    "shoulder_l upper_arm_l forearm_l hand_l c_thumb1_l c_thumb2_l c_thumb3_l c_ring1_l c_ring2_l c_ring3_l "
    "c_middle1_l c_middle2_l c_middle3_l c_index1_l c_index2_l c_index3_l hold.l forearm_twist_l").split()
SKIP_COLLECTIONS = {"World", "Reference"}
REFERENCE_MARK = "REFERENCE ONLY"  # in an object name: kept in the blend for placement, never exported
# Blend name -> exported name. The two department backpacks are the blend's own backpacks, exported under their
# garment names, so they land in their outfit files (OUTFIT_FILES) and editing them updates the game's items.
RENAME = {"Misc - Backpack": "Back - Backpack", "Shoes - Rubber boots": "Shoes - Rubber Boots",
          "Misc - Backpack Security": "BackpackSecurity", "Misc - Backpack Medical": "BackpackMedical"}
SPLIT_PREFIXES = ("Shoes - ", "Gloves - ")


def parse_args():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    p = argparse.ArgumentParser()
    p.add_argument("--root", default=REPO)
    return p.parse_args(argv)


def export_name(name):
    name = re.sub(r"^\d\d ", "", name)
    name = re.sub(r"^Body - ", "", name)
    return RENAME.get(name, name)


def skipped(o):
    return any(c.name in SKIP_COLLECTIONS for c in o.users_collection) or REFERENCE_MARK in o.name.upper()


def unhide_all():
    def walk(lc):
        if lc.collection.name not in SKIP_COLLECTIONS:
            lc.exclude = False
            lc.hide_viewport = False
        for c in lc.children:
            walk(c)
    walk(bpy.context.view_layer.layer_collection)
    for c in bpy.data.collections:
        c.hide_viewport = False
        c.hide_select = False


def rename_all(objs):
    final = {}
    for o in objs:
        n = export_name(o.name)
        if n in final:
            raise SystemExit(f"export: {o.name!r} and {final[n].name!r} both export as {n!r}; delete one "
                             "(merge_old_fbx_into_blend.py deletes the copies an earlier merge added)")
        final[n] = o
    for i, o in enumerate(objs):
        o.name = f"__export_{i}"
    for n, o in final.items():
        o.name = n
        if o.name != n:
            raise SystemExit(f"export: name {n!r} is taken by another object")


def islands(mesh):
    parent = list(range(len(mesh.vertices)))

    def find(i):
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i
    for e in mesh.edges:
        a, b = find(e.vertices[0]), find(e.vertices[1])
        if a != b:
            parent[a] = b
    return [find(i) for i in range(len(mesh.vertices))]


def keep_vertices(o, keep):
    bm = bmesh.new()
    bm.from_mesh(o.data)
    bm.verts.ensure_lookup_table()
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not keep[v.index]], context='VERTS')
    bm.to_mesh(o.data)
    bm.free()


def split_sides(o):
    """Left is +X in the blend (the character faces -Y)."""
    roots = islands(o.data)
    sums = {}
    for v, r in zip(o.data.vertices, roots):
        s = sums.setdefault(r, [Vector(), 0])
        s[0] += o.matrix_world @ v.co
        s[1] += 1
    left = [sums[r][0].x / sums[r][1] > 0 for r in roots]
    halves = []
    for side, flag in (("Left", True), ("Right", False)):
        h = o.copy()
        h.data = o.data.copy()
        for c in o.users_collection:
            c.objects.link(h)
        keep_vertices(h, [s == flag for s in left])
        h.name = f"{o.name} {side}"
        halves.append(h)
    bpy.data.objects.remove(o, do_unlink=True)
    return halves


def strip_shape_bones(arm, objs):
    game = set(GAME_BONES)
    missing = game - {b.name for b in arm.data.bones}
    if missing:
        raise SystemExit(f"export: HumanArmature lacks {sorted(missing)}")
    target = {}
    for b in arm.data.bones:
        if b.name in game:
            continue
        p = b.parent
        while p is not None and p.name not in game:
            p = p.parent
        if p is None:
            raise SystemExit(f"export: bone {b.name!r} has no game-bone ancestor")
        target[b.name] = p.name
    for o in objs:
        for src, dst in target.items():
            g = o.vertex_groups.get(src)
            if g is None:
                continue
            d = o.vertex_groups.get(dst) or o.vertex_groups.new(name=dst)
            for v in o.data.vertices:
                for e in v.groups:
                    if e.group == g.index and e.weight > 0:
                        d.add([v.index], e.weight, 'ADD')
            o.vertex_groups.remove(g)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode='EDIT')
    for name in target:
        arm.data.edit_bones.remove(arm.data.edit_bones[name])
    bpy.ops.object.mode_set(mode='OBJECT')
    order = []

    def walk(b):
        order.append(b.name)
        for c in b.children:
            walk(c)
    for b in arm.data.bones:
        if b.parent is None:
            walk(b)
    if order != GAME_BONES:
        raise SystemExit(f"export: bone order {order} differs from GAME_BONES")
    return sorted(target)


def copy_body_weights(objs):
    """The dismemberment pieces are cut from the body; give them the body's current weights so the living body
    deforms like the clothing weighted against it. Vertices off the body (ear tips, cut caps) keep theirs."""
    body = bpy.data.objects.get(BODY)
    if body is None:
        raise SystemExit(f"export: no {BODY!r} mesh")
    names = {g.index: g.name for g in body.vertex_groups}
    weights = [{names[g.group]: g.weight for g in v.groups if g.weight > 0} for v in body.data.vertices]
    tree = KDTree(len(body.data.vertices))
    for v in body.data.vertices:
        tree.insert(body.matrix_world @ v.co, v.index)
    tree.balance()
    report = {}
    for o in objs:
        if not any(c.name == BODY_PARTS_COLLECTION for c in o.users_collection):
            continue
        matched = 0
        for v in o.data.vertices:
            _, j, dist = tree.find(o.matrix_world @ v.co)
            if dist > 1e-5:
                continue
            for gi in [g.group for g in v.groups]:
                o.vertex_groups[gi].remove([v.index])
            for name, w in weights[j].items():
                (o.vertex_groups.get(name) or o.vertex_groups.new(name=name)).add([v.index], w, 'REPLACE')
            matched += 1
        report[o.name] = f"{matched}/{len(o.data.vertices)}"
    return report


def fill_unweighted(o, bones):
    """Unity collapses a skinned vertex with no weights to the origin. Give each one the average of its weighted
    neighbours, spreading inward; an island with no weighted neighbour takes the nearest weighted vertex's."""
    if not any(m.type == 'ARMATURE' for m in o.modifiers):
        return 0
    is_bone = {g.index: g.name in bones for g in o.vertex_groups}
    weights = [{g.group: g.weight for g in v.groups if g.weight > 0 and is_bone.get(g.group)} for v in o.data.vertices]
    todo = [i for i, w in enumerate(weights) if not w]
    if not todo or len(todo) == len(weights):
        return 0  # fully weighted, or a rigid piece the old files also shipped unweighted
    adjacent = [[] for _ in weights]
    for e in o.data.edges:
        a, b = e.vertices
        adjacent[a].append(b)
        adjacent[b].append(a)

    def assign(i, sources):
        acc = {}
        for w in sources:
            total = sum(w.values())
            for gi, x in w.items():
                acc[gi] = acc.get(gi, 0) + x / total / len(sources)
        for gi, x in acc.items():
            o.vertex_groups[gi].add([i], x, 'REPLACE')
        return acc
    count = len(todo)
    while todo:
        step = [(i, [weights[n] for n in adjacent[i] if weights[n]]) for i in todo]
        step = [(i, s) for i, s in step if s]
        if not step:
            break
        for i, sources in step:
            weights[i] = assign(i, sources)
        todo = [i for i in todo if not weights[i]]
    if todo:
        tree = KDTree(len(weights))
        for i, w in enumerate(weights):
            if w:
                tree.insert(o.data.vertices[i].co, i)
        tree.balance()
        for i in todo:
            weights[i] = assign(i, [weights[tree.find(o.data.vertices[i].co)[1]]])
    return count


def reframe(o, frame, split):
    old = o.matrix_world.copy()
    if frame is not None:
        new = Matrix(frame)
        source = "table"
    else:
        loc, rot, _ = old.decompose()
        if split and o.data.vertices:
            ws = [old @ v.co for v in o.data.vertices]
            loc = (Vector(map(min, zip(*ws))) + Vector(map(max, zip(*ws)))) / 2
        new = Matrix.LocRotScale(loc, rot, None)
        source = "bounds" if split else "blend"
    o.parent = None
    o.data.transform(new.inverted() @ old, shape_keys=True)
    o.matrix_world = new
    return source


def target_files(objs):
    """The project path each mesh is written to: the outfit file that lists its exported name, else Human.fbx."""
    by_name = {name: rel for rel, names in OUTFIT_FILES.items() for name in names}
    files = {}
    for o in objs:
        files.setdefault(by_name.get(export_name(o.name), HUMAN_FILE), []).append(o)
    missing = sorted(set(by_name) - {export_name(o.name) for o in objs})
    if missing:
        raise SystemExit(f"export: the outfit files need meshes the blend lacks: {missing} "
                         "(run merge_old_fbx_into_blend.py)")
    return files


def write(arm, objs, path):
    for o in bpy.context.selected_objects:
        o.select_set(False)
    arm.select_set(True)
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = arm
    os.makedirs(os.path.dirname(os.path.abspath(path)), exist_ok=True)
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={'ARMATURE', 'MESH'},
        use_mesh_modifiers=False, mesh_smooth_type='FACE', add_leaf_bones=False, bake_anim=False,
        use_armature_deform_only=False, apply_scale_options='FBX_SCALE_UNITS')


def main():
    args = parse_args()
    if bpy.context.object and bpy.context.object.mode != 'OBJECT':
        bpy.ops.object.mode_set(mode='OBJECT')
    unhide_all()
    arm = bpy.data.objects[ARMATURE]
    arm.hide_set(False)
    arm.data.pose_position = 'REST'
    objs = [o for o in bpy.context.scene.objects if o.type == 'MESH' and not skipped(o)]
    files = target_files(objs)
    for o in objs:
        o.hide_set(False)
        o.hide_select = False
        if o.data.users > 1:
            o.data = o.data.copy()
    rename_all(objs)
    split = set()
    for o in list(objs):
        if o.name.startswith(SPLIT_PREFIXES):
            objs.remove(o)
            members = next(m for m in files.values() if o in m)
            members.remove(o)
            halves = split_sides(o)
            objs += halves
            members += halves
            split.update(h.name for h in halves)
    stripped = strip_shape_bones(arm, objs)
    parts = copy_body_weights(objs)
    bones = set(arm.data.bones.keys())
    filled = {o.name: n for o in objs if (n := fill_unweighted(o, bones))}
    frames = json.load(open(FRAMES))
    sources = {o.name: reframe(o, frames.get(o.name), o.name in split) for o in objs}
    absent = sorted(set(frames) - set(sources))
    if absent:
        raise SystemExit(f"export: the game uses meshes the blend lacks: {absent} (run merge_old_fbx_into_blend.py)")
    for rel, members in sorted(files.items()):
        write(arm, members, os.path.join(args.root, rel))
    print(f"export: removed shape bones {stripped}")
    print(f"export: body weights copied to {parts}")
    print(f"export: filled unweighted vertices {filled or 'none'}")
    for name in sorted(sources):
        o = bpy.data.objects[name]
        rigged = any(m.type == 'ARMATURE' for m in o.modifiers)
        keys = len(o.data.shape_keys.key_blocks) - 1 if o.data.shape_keys else 0
        print(f"export: {name!r:42} {len(o.data.vertices):5} verts {keys:2} keys "
              f"{'skinned' if rigged else 'static '} frame={sources[name]}")
    for rel, members in sorted(files.items()):
        print(f"export: wrote {len(members)} meshes to {rel}")


if __name__ == "__main__":
    main()
