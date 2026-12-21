"""One-time migration: copy into HumanTemporary.blend every mesh the game uses that the blend does not already
have, so the blend is the one source of the human and everything it wears (see export_human.py).

What it adds from the old Human.fbx, ClothingTemporary.fbx and HumanHair.fbx, rebound to HumanArmature:
  Body Parts  the dismemberment pieces (arms, hands, legs, feet, head, torso, ears)
  Gore        the ear and eye gore caps
  Organs      the in-body organs
  Underwear   tee, tanktop, boxers, briefs
  Accessories sunglasses, gas mask, trucker cap, both headset pairs, the in-game toolbelt
  Hair        Beard - Danish Full
It also copies back the Hat and Mask shape keys Hair - Fry had in the game, and weights any hair or brow mesh
with no weights 100% to the head bone (Brow - Circles had none).

From the department outfit files (Jobs/*.fbx and the Syndicate hardsuit), it adds every mesh to the blend's
collection for its kind (TYPE_COLLECTIONS: Jumpsuits, Backpacks, Shoes, Gloves, the rest Accessories);
export_human.py writes each back to its file by name (OUTFIT_FILES). The skinned garments are rebound to
HumanArmature; the folded and floor meshes stay static. Each added garment then gets:
  * its weights copied again, from the blend's own fixed object its weights first came from (WEIGHT_SOURCES), so
    it bends like the body and the starter clothing;
  * for garments over the whole body (BODY_GARMENTS), the jumpsuit fixes: jaw keys that move nothing, no finger
    weights on the sleeves, no toe weights or foot spikes on the cuffs.

The security and medical backpacks are not imported: they are the blend's own Misc - Backpack Security and
Medical, which export_human.py exports under the garment names (RENAME), so editing them reaches the game. A copy an
earlier run added is deleted, and an earlier run's Outfits collections are emptied into the type collections and
removed.

Objects that already exist by name are skipped, and the fixes only touch objects added in the same run, so it
is safe to run again. Added objects start hidden.

Run inside Blender with HumanTemporary.blend open (then save), from the Python console:

    p = "D:/Projects/Unity/Projects/SS3D/Tools/human/merge_old_fbx_into_blend.py"; exec(compile(open(p).read(), p, "exec"), {"__file__": p, "__name__": "__main__"})

or headless on a copy:  blender -b copy.blend --python merge_old_fbx_into_blend.py -- --save
"""

import importlib
import os
import re
import subprocess
import sys
import tempfile
from collections import defaultdict

import bmesh
import bpy
from mathutils import Vector, interpolate
from mathutils.bvhtree import BVHTree
from mathutils.kdtree import KDTree

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
sys.path.insert(0, HERE)
import export_human  # noqa: E402  (its OUTFIT_FILES and names; its main only runs as a script)
importlib.reload(export_human)  # Blender keeps modules between console runs
# The last commit that still has the old files, for when they are gone from the working tree.
SOURCE_COMMIT = "a1dc82c39"
ARMATURE = "HumanArmature"

SOURCES = {
    "Assets/Art/Models/Entities/Humanoids/Human/Human.fbx": {
        "Body Parts": ["Human Arm Left", "Human Arm Right", "Human Hand Left", "Human Hand Right",
                       "Human Leg Left", "Human Leg Right", "Human Foot Left", "Human Foot Right",
                       "Human Head", "Human Torso", "Human Ear Left", "Human Ear Right"],
        "Gore": ["Human Ear Gore Left", "Human Ear Gore Right", "Human Eye Gore Left", "Human Eye Gore Right"],
        "Organs": ["HumanAppendix", "HumanBrain", "HumanEyeLeft", "HumanEyeRight", "HumanHeart",
                   "HumanIntestineLarge", "HumanIntestineSmall", "HumanLiver", "HumanLungLeft",
                   "HumanLungRight", "HumanStomach"],
    },
    "Assets/Art/Models/Items/Clothing/ClothingTemporary.fbx": {
        "Underwear": ["Underwear Top - Tee", "Underwear Top - Tanktop", "Underwear Bottom - Boxers",
                      "Underwear Bottom - Briefs"],
        "Accessories": ["Eyewear - Sunglasses", "Facewear - GasMask", "Headwear - Trucker Cap",
                        "Earwear - Headset Left", "Earwear - Headset Right",
                        "Earwear - Security Headset Left", "Earwear - Security Headset Right",
                        "Waist - Toolbelt"],
    },
    "Assets/Art/Models/Entities/Humanoids/Human/HumanHair.fbx": {
        "Hair": ["Beard - Danish Full"],
    },
}
# Shape keys an in-game mesh had that the blend's copy lacks, copied back by vertex position.
RESTORE_KEYS = {"03 Hair - Fry": ("Assets/Art/Models/Entities/Humanoids/Human/HumanHair.fbx", "Hair - Fry")}
COLLECTION_COLOURS ={"Body Parts": "COLOR_02", "Gore": "COLOR_01", "Organs": "COLOR_01", "Underwear": "COLOR_04"}
# Materials the old files named differently from the blend; all map to the same Unity material.
MATERIAL_ALIASES = {"Cut": "Meat"}
SUFFIX = re.compile(r"\.\d{3}$")

# The collection each outfit garment goes to, by name prefix (first match wins); the rest go to Accessories with the
# blend's other hats, eyewear and masks.
TYPE_COLLECTIONS = (
    ("SyndicateHardsuitHelmet", "Accessories"), ("SyndicateHardsuit", "Jumpsuits"), ("SyndicateMagboots", "Shoes"),
    ("AtmosHardsuitHelmet", "Accessories"), ("AtmosHardsuit", "Jumpsuits"), ("AtmosMagboots", "Shoes"),
    ("EngineerHardsuitHelmet", "Accessories"), ("EngineerHardsuit", "Jumpsuits"), ("EngineerMagboots", "Shoes"),
    ("MedicalHardsuitHelmet", "Accessories"), ("MedicalHardsuit", "Jumpsuits"), ("MedicalMagboots", "Shoes"),
    ("Jumpsuit", "Jumpsuits"), ("LabCoat", "Jumpsuits"), ("ArmorVest", "Jumpsuits"),
    ("Backpack", "Backpacks"), ("Shoe", "Shoes"), ("Glove", "Gloves"))
OLD_OUTFITS = "Outfits"  # where an earlier version of this script put them
# The object each garment's weights were first copied from (Tools/clothing/clothing_manifest.json, last in commit
# 262a741eb), by its name in this blend. The rest kept their own weights or are 100% head.
WEIGHT_SOURCES = {
    "JumpsuitCaptain": "Jumpsuit - Grey", "JumpsuitMedical": "Jumpsuit - Grey", "JumpsuitSyndicate": "Jumpsuit - Grey",
    "LabCoat": "Jumpsuit - Lab Coat", "ArmorVestSyndicate": "Jumpsuit - Body Armor", "BackpackCommand": "Misc - Backpack",
    "ShoeWorkBoots": "Shoes - Jackboots", "ShoeSyndicateBoots": "Shoes - Jackboots", "GloveSyndicate": "Gloves - Insulated",
}
# Garments over the whole body, which get the fixes the blend's jumpsuits had.
BODY_GARMENTS = {"JumpsuitCaptain", "JumpsuitMedical", "JumpsuitSyndicate", "LabCoat", "ArmorVestSecurity", "ArmorVestSyndicate"}
JAW_KEYS = ("Jaw Wide", "Jaw Thin")
MAX_INFLUENCES = 4  # Unity's default skin weights per vertex


def source_file(rel):
    path = os.path.join(REPO, rel)
    if os.path.exists(path):
        return path
    out = os.path.join(tempfile.mkdtemp(), os.path.basename(rel))
    with open(out, "wb") as f:
        f.write(subprocess.check_output(["git", "-C", REPO, "show", f"{SOURCE_COMMIT}:{rel}"]))
    return out


def collection(name, parent=None):
    under = collection(parent) if parent else bpy.data.collections.get("Models") or bpy.context.scene.collection
    col = bpy.data.collections.get(name)
    if col is None:
        col = bpy.data.collections.new(name)
        under.children.link(col)
        if name in COLLECTION_COLOURS:
            col.color_tag = COLLECTION_COLOURS[name]
    return col


def snapshot():
    return {kind: set(getattr(bpy.data, kind)) for kind in ("objects", "meshes", "materials", "images", "armatures", "actions")}


def remove_unused(before):
    # The old files point at textures on their authors' machines; Unity maps the materials by name anyway.
    for img in set(bpy.data.images) - before["images"]:
        if not img.packed_file and not os.path.exists(bpy.path.abspath(img.filepath)):
            for mat in set(bpy.data.materials) - before["materials"]:
                if mat.node_tree:
                    for node in [n for n in mat.node_tree.nodes if getattr(n, "image", None) == img]:
                        mat.node_tree.nodes.remove(node)
            bpy.data.images.remove(img)
    for kind, old in before.items():
        coll = getattr(bpy.data, kind)
        for block in list(set(coll) - old):
            if block.users == 0:
                coll.remove(block)


def rebind(o, arm, col, static=False):
    """Moves an imported mesh into col on HumanArmature, keeping where it is. A static mesh gets no Armature
    modifier and no parent, so it exports unskinned."""
    mw = o.matrix_world.copy()
    o.parent = None
    for vg in o.vertex_groups:
        base = SUFFIX.sub("", vg.name)
        if base != vg.name and base not in o.vertex_groups:
            vg.name = base
    if not static:
        mods = [m for m in o.modifiers if m.type == 'ARMATURE']
        if not mods:
            mods = [o.modifiers.new("Armature", 'ARMATURE')]
        for m in mods:
            m.object = arm
        o.parent = arm
        o.matrix_parent_inverse = arm.matrix_world.inverted()
    o.matrix_world = mw
    for slot in o.material_slots:
        if slot.material is None:
            continue
        base = SUFFIX.sub("", slot.material.name)
        base = MATERIAL_ALIASES.get(base, base)
        if base != slot.material.name and base in bpy.data.materials:
            slot.material = bpy.data.materials[base]
    for c in list(o.users_collection):
        c.objects.unlink(o)
    col.objects.link(o)
    o.hide_set(True)


def import_missing(arm):
    added = []
    for rel, groups in SOURCES.items():
        wanted = {name: col for col, names in groups.items() for name in names if name not in bpy.data.objects}
        if not wanted:
            continue
        before = snapshot()
        for o in bpy.context.selected_objects:
            o.select_set(False)
        bpy.ops.import_scene.fbx(filepath=source_file(rel))
        new = set(bpy.data.objects) - before["objects"]
        keep = {}
        for o in new:
            base = SUFFIX.sub("", o.name)
            if o.type == 'MESH' and base in wanted and base not in keep:
                keep[base] = o
        for o in new:
            if o not in keep.values():
                bpy.data.objects.remove(o, do_unlink=True)
        for base, o in keep.items():
            o.name = base
            rebind(o, arm, collection(wanted[base]))
            added.append(base)
        remove_unused(before)
        missing = sorted(set(wanted) - set(keep))
        if missing:
            print(f"merge: {rel} lacks {missing}")
    return added


def restore_keys():
    from mathutils.kdtree import KDTree
    restored = []
    for target_name, (rel, source_name) in RESTORE_KEYS.items():
        t = bpy.data.objects.get(target_name)
        if t is None:
            continue
        before = snapshot()
        for o in bpy.context.selected_objects:
            o.select_set(False)
        bpy.ops.import_scene.fbx(filepath=source_file(rel))
        new = set(bpy.data.objects) - before["objects"]
        src = next((o for o in new if o.type == 'MESH' and SUFFIX.sub("", o.name) == source_name), None)
        keys = src.data.shape_keys if src else None
        have = set(t.data.shape_keys.key_blocks.keys()) if t.data.shape_keys else set()
        missing = [k for k in (keys.key_blocks if keys else []) if k != keys.reference_key and k.name not in have]
        if missing:
            tree = KDTree(len(src.data.vertices))
            for v in src.data.vertices:
                tree.insert(src.matrix_world @ v.co, v.index)
            tree.balance()
            match = [tree.find(t.matrix_world @ v.co)[1] for v in t.data.vertices]
            to_target = t.matrix_world.to_3x3().inverted() @ src.matrix_world.to_3x3()
            if t.data.shape_keys is None:
                t.shape_key_add(name="Basis", from_mix=False)
            basis = t.data.shape_keys.reference_key
            for k in missing:
                nk = t.shape_key_add(name=k.name, from_mix=False)
                for i, j in enumerate(match):
                    nk.data[i].co = basis.data[i].co + to_target @ (k.data[j].co - keys.reference_key.data[j].co)
                restored.append(f"{target_name}: {k.name}")
        for o in new:
            bpy.data.objects.remove(o, do_unlink=True)
        remove_unused(before)
    return restored


def rig_unweighted_head_meshes(arm):
    fixed = []
    for name in ("Hair", "Brows"):
        col = bpy.data.collections.get(name)
        for o in (col.objects if col else []):
            if o.type != 'MESH' or any(v.groups for v in o.data.vertices):
                continue
            g = o.vertex_groups.get("head") or o.vertex_groups.new(name="head")
            g.add(range(len(o.data.vertices)), 1.0, 'REPLACE')
            if not any(m.type == 'ARMATURE' for m in o.modifiers):
                o.modifiers.new("Armature", 'ARMATURE').object = arm
            fixed.append(o.name)
    return fixed


# ---------------------------------------------------------------- outfits

def type_collection(name):
    return collection(next((c for prefix, c in TYPE_COLLECTIONS if name.startswith(prefix)), "Accessories"))


def exported_by_others():
    """Names blend objects export under other than their own (export_human.RENAME), such as the department backpacks."""
    return {n for o in bpy.data.objects if (n := export_human.export_name(o.name)) != o.name}


def import_outfits(arm):
    """Every mesh of each outfit file the blend lacks, into its type collection. A garment that one of the blend's own
    objects exports as is not imported."""
    taken = exported_by_others()
    added = []
    for rel in export_human.OUTFIT_FILES:
        before = snapshot()
        for o in bpy.context.selected_objects:
            o.select_set(False)
        bpy.ops.import_scene.fbx(filepath=source_file(rel))
        new = set(bpy.data.objects) - before["objects"]
        keep = {}
        for o in new:
            base = SUFFIX.sub("", o.name)
            if base in taken:
                continue
            if o.type == 'MESH' and base not in keep and (base == o.name or base not in bpy.data.objects):
                keep[base] = o
        for o in new:
            if o not in keep.values():
                bpy.data.objects.remove(o, do_unlink=True)
        for base, o in keep.items():
            o.name = base
            if o.data.shape_keys:  # the files store every key at 100%; the blend keeps them at 0, as Unity does
                for key in o.data.shape_keys.key_blocks:
                    key.value = 0.0
            rebind(o, arm, type_collection(base), static=not any(m.type == 'ARMATURE' for m in o.modifiers))
            added.append(o)
        remove_unused(before)
    return added


def drop_copies():
    """Deletes an object named like what another object exports as: a copy an earlier run imported (BackpackSecurity
    next to Misc - Backpack Security). The export would refuse both."""
    report = []
    for name in sorted(exported_by_others()):
        copy = bpy.data.objects.get(name)
        if copy is None:
            continue
        mesh = copy.data
        bpy.data.objects.remove(copy, do_unlink=True)
        if mesh is not None and mesh.users == 0:
            bpy.data.meshes.remove(mesh)
        report.append(f"deleted {name}, a copy of the blend's own")
    return report


def sort_old_outfits():
    """Moves the garments out of an earlier run's Outfits collections into their type collections, and removes those."""
    outfits = bpy.data.collections.get(OLD_OUTFITS)
    if outfits is None:
        return []
    moved = []
    for col in list(outfits.children) + [outfits]:
        for o in list(col.objects):
            target = type_collection(o.name)
            if o.name not in target.objects:
                target.objects.link(o)
            col.objects.unlink(o)
            moved.append(f"{o.name} -> {target.name}")
        if col != outfits:
            bpy.data.collections.remove(col)
    bpy.data.collections.remove(outfits)
    return [f"moved out of {OLD_OUTFITS}: {', '.join(moved)}"] if moved else [f"removed the empty {OLD_OUTFITS}"]


def bone_weights(o, v, bones):
    return {o.vertex_groups[g.group].name: g.weight for g in v.groups
            if g.weight > 0 and o.vertex_groups[g.group].name in bones}


def normalized(w, floor=0.01):
    w = {k: x for k, x in w.items() if x > 0}
    total = sum(w.values())
    if total <= 0:
        return {}
    w = {k: x / total for k, x in w.items() if x / total >= floor}
    total = sum(w.values())
    return {k: x / total for k, x in w.items()}


def write_weights(o, i, w, bones):
    for name in [o.vertex_groups[g.group].name for g in o.data.vertices[i].groups]:
        if name in bones:
            o.vertex_groups[name].remove([i])
    for name, x in w.items():
        (o.vertex_groups.get(name) or o.vertex_groups.new(name=name)).add([i], x, 'REPLACE')


def adjacency(mesh):
    near = defaultdict(set)
    for e in mesh.edges:
        a, b = e.vertices
        near[a].add(b)
        near[b].add(a)
    return near


def copy_weights(o, source, bones):
    """Each vertex takes the weights at the nearest point of the source's surface, interpolated over that face
    (a Data Transfer with nearest-face interpolation, without operators so it runs in the console too), keeps its
    MAX_INFLUENCES strongest, and a vertex left with none takes its nearest weighted neighbour's."""
    bm = bmesh.new()
    bm.from_mesh(source.data)
    bm.transform(source.matrix_world)
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    bm.verts.ensure_lookup_table()
    bm.faces.ensure_lookup_table()
    tree = BVHTree.FromBMesh(bm)
    source_weights = [bone_weights(source, v, bones) for v in source.data.vertices]
    result = []
    for v in o.data.vertices:
        location, _, face, _ = tree.find_nearest(o.matrix_world @ v.co)
        corners = bm.faces[face].verts
        acc = defaultdict(float)
        for corner, share in zip(corners, interpolate.poly_3d_calc([c.co for c in corners], location)):
            for name, x in source_weights[corner.index].items():
                acc[name] += x * share
        strongest = dict(sorted(acc.items(), key=lambda kv: -kv[1])[:MAX_INFLUENCES])
        result.append(normalized(strongest))
    bm.free()
    weighted = [i for i, w in enumerate(result) if w]
    if len(weighted) < len(result):
        kd = KDTree(len(weighted))
        for i in weighted:
            kd.insert(o.data.vertices[i].co, i)
        kd.balance()
        for i, w in enumerate(result):
            if not w:
                result[i] = result[kd.find(o.data.vertices[i].co)[1]]
    for g in [g for g in o.vertex_groups if g.name in bones]:
        o.vertex_groups.remove(g)
    for i, w in enumerate(result):
        write_weights(o, i, w, bones)


def rebuild_weights(o, drop, is_bad, bones):
    """Strips the drop groups; a vertex where is_bad(weights) held is refilled from its clean neighbours,
    spreading inward. Returns how many vertices changed."""
    near = adjacency(o.data)
    weights, bad, stripped = {}, set(), set()
    for v in o.data.vertices:
        w = bone_weights(o, v, bones)
        if is_bad(w):
            bad.add(v.index)
        if any(n in drop for n in w):
            stripped.add(v.index)
        weights[v.index] = normalized({n: x for n, x in w.items() if n not in drop})
    known, pending = set(range(len(o.data.vertices))) - bad, set(bad)
    while pending:
        step = {}
        for i in pending:
            sources = [weights[j] for j in near[i] if j in known and weights[j]]
            if sources:
                acc = defaultdict(float)
                for w in sources:
                    for n, x in w.items():
                        acc[n] += x / len(sources)
                step[i] = normalized(acc)
        if not step:
            break
        weights.update(step)
        known |= step.keys()
        pending -= step.keys()
    changed = stripped | (bad - pending)
    for i in changed:
        write_weights(o, i, weights[i], bones)
    return len(changed)


def share(w, names):
    total = sum(w.values())
    return sum(x for n, x in w.items() if n in names) / total if total > 0 else 0.0


def flatten_jaw_keys(o):
    """A garment has no jaw: its jaw keys copied the body's chin onto the zipper and collar."""
    keys = o.data.shape_keys
    moved = 0
    for name in JAW_KEYS:
        key = keys.key_blocks.get(name) if keys else None
        if key is None or key == key.relative_key:
            continue
        for a, b in zip(key.data, key.relative_key.data):
            if (a.co - b.co).length > 1e-6:
                a.co = b.co.copy()
                moved += 1
    return moved


def fix_outfits(added):
    bones = set(bpy.data.objects[ARMATURE].data.bones.keys())
    fingers = {b for b in bones if b.startswith("c_")}
    toes, feet = {"toes_l", "toes_r"}, {"foot_l", "foot_r"}
    report = []
    for o in added:
        if o.name in WEIGHT_SOURCES:
            copy_weights(o, bpy.data.objects[WEIGHT_SOURCES[o.name]], bones)
            report.append(f"{o.name}: weights from {WEIGHT_SOURCES[o.name]}")
        if o.name in BODY_GARMENTS:
            jaw = flatten_jaw_keys(o)
            hands = rebuild_weights(o, fingers, lambda w: share(w, fingers) > 0.1, bones)
            cuffs = rebuild_weights(o, toes, lambda w: share(w, toes) > 0 or share(w, feet) > 0.3, bones)
            report.append(f"{o.name}: jaw keys reset on {jaw} vertices, finger weights off {hands}, toe and foot spikes off {cuffs}")
    return report


def main():
    if bpy.context.object and bpy.context.object.mode != 'OBJECT':
        bpy.ops.object.mode_set(mode='OBJECT')
    arm = bpy.data.objects[ARMATURE]
    added = import_missing(arm)
    restored = restore_keys()
    rigged = rig_unweighted_head_meshes(arm)
    outfits = import_outfits(arm)
    fixed = fix_outfits(outfits)
    tidied = drop_copies() + sort_old_outfits()
    print(f"merge: added {len(added)}: {added}")
    print(f"merge: restored shape keys: {restored}")
    print(f"merge: weighted to head: {rigged}")
    print(f"merge: added {len(outfits)} outfit meshes: {[o.name for o in outfits]}")
    for line in fixed + tidied:
        print(f"merge: {line}")
    if "--save" in sys.argv:
        bpy.ops.wm.save_mainfile()


if __name__ == "__main__":
    main()
