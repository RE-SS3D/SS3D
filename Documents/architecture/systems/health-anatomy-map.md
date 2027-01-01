> Parent map: [health.md](health.md)
> Code paths: Assets/Scripts/SS3D/Systems/Health/
> Status: partial
> Verified: d870bf98c — 2026-12-02

# Health anatomy map

## Overview

The `Human.fbx` / `Human.prefab` anatomy contract for the health rewrite: which body parts, zones and organs exist and how severing works. Design authority: [health.md](../../design/health.md).

### The model: `Human.fbx`

`Assets/Art/Models/Entities/Humanoids/Human/Human.fbx` holds the whole human on one `HumanArmature`: the body, its dismemberment pieces (`Human Arm Left` …), the ear and eye gore caps, the organs, eyes, brows, the hair and beard `Human.prefab` starts with, and the starter clothing (`Jumpsuit - Grey`, `Shoes - HiTops Left` …). The department outfits live in the same blend, sorted with the rest by kind (Jumpsuits, Outerwear, Hardsuits, Shoes, Headwear …). Every object there is named `Kind - Name` (`Jumpsuit - Captain`, `Body Part - Arm Left`), with ` Folded` on the static form an item takes on the floor; `export_name` and `RENAME` in `Tools/human/export_human.py` turn that into the name the game knows it by, so a rename in the blend needs its row there. The export writes each garment, by exported name, to the file its importer reads: `Assets/Art/Models/Items/Clothing/Jobs/<set>.fbx` and `Syndicate/SyndicateHardsuit.fbx` (`OUTFIT_FILES` in `Tools/human/export_human.py`; [inventory](inventory.md)). Hair and beard styles go to one file each, `Hair/Head/` and `Hair/Facial/` beside `Human.fbx`, which their style prefabs read (`HAIR_FILES`; the three Long Hair lengths share a file). A new style needs its row there. The starter jumpsuits' folded forms (`Clothing/JumpsuitsFolded.fbx`) and the gib chunks (`GibChunks.fbx`) are written as unskinned meshes too (`STATIC_FILES`). The blend's `To Review` collection, old pieces nobody has cleared for the game yet, is never exported. All of it is exported from SS3D-Art's `Assets/Models/Entities/Humanoids/Human/HumanTemporary.blend` by one command, `python Tools/human/export_human_to_unity.py` (options in its docstring), or by double-clicking `ExportHumanToUnity.bat` next to the blend, which asks for this project's folder once and remembers it:

1. Headless Blender runs `Tools/human/export_human.py` on the blend as last saved, into a temporary folder.
2. The run stops if a mesh in a current file is gone from its export, since prefabs would lose it.
3. The exports replace the files.
4. Unity runs `Health/Editor/HumanModelImport.Run` (also **SS3D → Entities → Import Human Model**): it reimports the files and checks the avatar, the bone lists and every reference into them. Only then does it rebuild the meshes derived from them. It runs in the open Editor through the `unity` command line, or in batch mode when Unity is closed. If a check fails, the old files are put back.

`Tools/human/merge_old_fbx_into_blend.py` was the one-time step that copied into the blend what it lacked: the pieces from the old `Human.fbx`, `ClothingTemporary.fbx` and `HumanHair.fbx`, and the outfits, whose weights it copied again from the blend's fixed jumpsuits.

- **Names are references.** Prefabs point at its meshes by fileIDs derived from object names, so renaming an object in the blend breaks every prefab that uses it, unless the export maps it back: `RENAME`, or for hair the second name in `HAIR_FILES`, which is why the hair files still say `03 Hair - Simple 02` where the blend says `Hair - Simple 2`.
- **One bone list.** Every skinned mesh in `Human.fbx` imports with `Human.prefab`'s 49 bones in one order, which is what lets `ClothesDisplayer` swap a clothing mesh onto the human's renderer. The blend has 14 more shape bones (`belly`, `breast_L` …); the export moves their weights to the bone each hangs from, removes them, and stops if the order changes.
- **The radiation suit and the janitor biosuit** (`Jobs/RadiationGear.fbx`, `Jobs/Janitor.fbx`) are in the blend and export like the other sets. The biosuit is the radiation suit's meshes with their UVs on other palette cells, so a shape fix to one has to be copied to the other. Both `.meta` files set `blendShapeNormalImportMode: None`: with `Calculate`, Unity recomputes the normals of the morphed suit at any non-zero Female, Fat or Muscle weight and the crotch shades dark.
- **Slider shading.** `HumanMorphNormals` runs when Unity imports `Human.fbx`, a hair file or an outfit file whose `.meta` says `blendShapeNormalImportMode: Calculate`, and turns each vertex's own normal by as much as the slider turns the surface around it. Unity's `Calculate` alone smooths over hard edges, so a backpack or hardsuit shades wrong even where a slider moves nothing; `None` keeps the normals as they are, so a bigger chest shades flat. Raise its `GetVersion` when its result changes, or Unity keeps the old import.
- **Hair and the face sliders.** A hair or beard prefab draws its mesh with a `SkinnedMeshRenderer` that has no bones, so it hangs off the head as it is and `HumanoidMorphApplier` still sets its `Fat`, `Jaw Wide` and `Jaw Thin`; a plain `MeshRenderer` ignores them and the chin comes through the beard. The mesh must come from a hair file: one from `Human.fbx` is skinned, and draws nothing without its bones. `HumanoidStyleApplier` gives a style it spawns the slider weights the body already has, so the order doesn't matter. Only the sliders: Fry, Anime and Afro 2 also have `Hat` and `Mask` shapes, which squash them under headgear and which nothing in the game drives; `BuiltInHairPrefabSetup` keeps them off on the Fry hair built into `Human.prefab` ([recipes](entities-prefab-recipes.md)). A severed head is the exception: its mesh isn't under the head bone the styles hang from, so `BodyPartLook` applies the sliders after them.
- **Fixed frames.** `Tools/human/mesh_frames.json` holds the origin and rotation of every mesh the game used before the merge, and the export gives each mesh exactly that frame. World items, hair styles, organs and ears draw these meshes with no bones, so their vertices must not move between exports. A mesh not in the table keeps its blend origin with scale applied; split shoe and glove halves are centred on themselves. When a prefab starts drawing such a mesh unskinned, add its frame to the table, or moving its origin in the blend will move it in game. The import report names every mesh that moved.
- **Derived meshes.** The export copies the body's weights onto the dismemberment pieces, so the living body bends like the clothing over it. The gib meshes (`HumanBodyParts/Baked/`, `BodyPartBakeRecipe.BakeAll`) and the jumpsuit ankle and collar meshes (`ClothingPrefabSetup.SetupAll`) are built from those pieces, and `HumanModelImport` rebuilds both after every export. It also bakes the outfit meshes again (`ClothingImportSetup.BakeMeshes`, `SyndicateHardsuitSetup.BakeMeshes`) and leaves the outfit prefabs alone, since their hold points are tuned by hand.

### Body-part tree (Human.prefab)

| Prefab | Anatomy role | Detachable | Maps to zone(s) |
|--------|--------------|------------|-----------------|
| `HumanTorso` | Root | No | Chest (+ Groin via banding) |
| `HumanHead` | Head | Yes | Head |
| `HumanArmLeft` / `HumanArmRight` | Upper limb | Yes | LeftArm / RightArm |
| `HumanHandLeft` / `HumanHandRight` | Hand | Yes (child of arm) | LeftArm / RightArm |
| `HumanLegLeft` / `HumanLegRight` | Upper leg | Yes | LeftLeg / RightLeg |
| `HumanFootLeft` / `HumanFootRight` | Foot mesh | Part of leg tree | LeftLeg / RightLeg |

Each body-part prefab carries **`AnatomyNode`** (replaces legacy `HumanBodypart` scripts). Phase 5b: severance hides the nested subtree on the character and spawns a world **`Item`** copy via `HumanAnatomyController` + `ItemSubSystem`.

As items, body parts keep their meshes under a **`Model`** child, offset so the prefab root is the middle of the part, with the `AttachmentPoint` at that root (2026-12-09). Containers and the root `SkinnedMeshRenderer` stay on the root: `Human.prefab` nests these prefabs, and the living body draws and fills them there. A new body part follows the same layout.

The arm, hand, leg, foot and torso items are baked from the human itself (`Health/Editor/BodyPartBakeRecipe.BakeAll`, rerunnable, tier B). The `Model`'s child is a `SkinnedMeshRenderer` drawing the body's own mesh (`HumanBodyParts/Baked/`), skinned to only the part's own bones. Those bones are children named `Bone <human bone>`, so a name search on a living body never finds them. Each jointed segment (upper arm and forearm; thigh and shin; hips, spine and chest; the hand) has a collider fitted to its share of the mesh. Every segment below the first is a rigidbody on a `CharacterJoint`, so a part on the floor, thrown or held flops (`BodyPartBones`). Only the part's root is networked, and each machine swings the bones itself. The same recipe makes four items a gib throws: `HumanArmLeftHand`, `HumanArmRightHand`, `HumanLegLeftFoot`, `HumanLegRightFoot` (registered items). Their two meshes are joined through a bone both are bound to, by bind pose. The head isn't baked: it keeps its static mesh and gets a `Bone head` at the body's head bone, where the gib puts it. Every part prefab keeps its body part's skinned mesh on its root, unbound, for the living body that nests it. The recipe turns that copy off in the part prefabs and keeps it on in the humans, and `BodyPartLook` removes it from a loose part, since showing an item turns its renderers back on. The holder always sits on the `Model`, and the `Model`'s place is the part's pivot, which a rebake keeps. `BodyPartLook` (a networked `CharacterAppearance`) gives a loose part its body's skin and eye colour, shape and height. On the head it also removes the default hair and eyebrows and grows the body's own hair, beard and eyebrows on `Bone head`. It bloodies the part too (a synced amount, `GibVfxCatalog`'s `SeveredBlood` or `GibbedBlood`): the station shader's blood ([rendering](rendering.md), `StationBlood.hlsl`) lays blotches over the part and soaks it solid near its cuts. The bake stores the cuts on the part's `BodyPartLook` (the middle of each `HumanCut` cap; the head's neck cap) and writes each baked mesh's rest pose into uv3, so the blood stays put as the part bends. The height scales the part about its first bone. A severed drop, the severed head and every gibbed part copy it. The recipe takes `BodyPartLook` back off the parts nested in `Human.prefab` and `TestHuman.prefab`; their holders are switched off there, so the living body has no part bones.

### Severance (Phase 5b)

| Zone | Anatomy root | World drop item |
|------|--------------|-----------------|
| Head | `HumanHead` | `Items.HumanHead` (an item; losing it is brain death, [health.md](../../design/health.md) §4) |
| LeftArm / RightArm | `HumanArmLeft/Right` | matching body-part item |
| LeftLeg / RightLeg | `HumanLegLeft/Right` | matching body-part item |

Chest and Groin are not severable. Reattachment deferred to Phase 7c surgery.

On the body, `HumanAnatomyController.ApplyVisualSeverance` turns off the part's renderers and colliders and collapses the zone's bone under `HumanArmature` (`head`, `upper_arm_l/r`, `thigh_l/r`) to a scale of 0.001. Clothes need the collapse: one jumpsuit mesh spans five zones, and gloves and shoes sit outside the part, so hiding the part alone left the sleeve, trouser leg, glove and shoe standing. This is a stopgap until the body has proper stumps (owner, 2026-12-15). The body still stands and walks as if the leg were there.

Trigger: zone at **Disabled** + a slash melee hit (`CanSever` on `MeleeDamagePacket`, derived from `BruteType.Slash`) or admin `sever` command (`force` skips the Disabled check). A severed arm or leg takes its share of blood capacity with it (arm 5 %, leg 16 %; `HealthSimulation.BloodCapacity`); the head is excluded.

### Skeleton colliders → `BodyZone`

Armature colliders in Human.prefab carry **`ZoneTargetCollider`**:

| Collider bone | `BodyZone` |
|---------------|------------|
| `head` | Head |
| `chest`, `spine` | Chest |
| `BodyColliderArm_l`, `upper_arm_l`, `forearm_l`, `hand_l` | LeftArm |
| `BodyColliderArm_r`, `forearm_r`, `hand_r` | RightArm |
| `BodyColliderLeg_l`, `lower_leg_l`, `thigh_l`, `foot_l` | LeftLeg |
| `BodyColliderLeg_r`, `thigh_r`, `foot_r` | RightLeg |

**Groin zone:** `BodyZone.Groin` has **no dedicated collider**. Lower-chest/spine hits resolve to Groin via `ZoneTargetResolver` vertical banding (`GroinTorsoBandFraction` = 0.35) — shipped Phase 4.

Physics layer: **`BodyParts`** (name-based via `HealthLayers`; index may differ per project) for combat/medical raycast.

### Organs

| Organ | FBX mesh | Prefab | Phase | Gameplay role |
|-------|----------|--------|-------|---------------|
| Brain | Yes | `HumanBrain` | 2 | Consciousness; sole death trigger |
| Heart | Yes | `HumanHeart` | 2 | Circulation; cardiac arrest at 0% |
| Lungs ×2 | Yes | `HumanLungLeft/Right` | 2 | O2 intake |
| Liver | Yes | `HumanLiver` | 2 (shipped) | Toxin clearance; inline on Human.prefab + item prefab |
| Kidneys | **No mesh** | **No prefab** | interim | Renal clearance derived from liver until art ships |
| Eyes ×2 | Yes | `HumanEye` | 7+ | Vision — deferred |
| Stomach | Yes | `HumanStomach` | deferred | Hunger (existing alert) |
| Intestines, Appendix | Yes | Yes | deferred | None in v1 |

Each wired organ prefab carries **`OrganInstance`** (replaces legacy `Heart`/`Lungs`/`Brain` pulse scripts).

Surgical access: chest (heart, lungs, liver); head (brain) per [surgery.md](../../design/surgery.md) §2.

## Start here

Files are under `Assets/Scripts/SS3D/Systems/Health/`; prefabs under `Assets/Content/WorldObjects/Entities/Humanoids/Human/` (`HumanBodyParts/`, `HumanOrgans/`).

| File | Role |
|------|------|
| `HumanHealthController.cs` | Server 1 Hz tick, zone damage, pools, snapshot SyncVar |
| `HealthSimulation.cs` | Pure pool math + critical/death checks (EditMode tested) |
| `ZoneTargetCollider.cs` | Collider → zone mapping |
| `AnatomyNode.cs` | Body-part tree anchor; severed visual state |
| `HumanAnatomyController.cs` | Zone → anatomy map, sever visuals, world drops, brain death with the head |
| `OrganInstance.cs` | Organ registration |
| `WoundVfx.cs` | Bleed VFX: bone anchors; intensity/cadence from snapshot bleed rates |
| `BodyPartBones.cs` | A loose part's baked bones: `FindBone`, `PoseLike` (bend as a body stood), `Refit` (joints take the bones as they are) |
| `BodyPartLook.cs` | A loose part's look from its body (`ServerCopy`), synced; height scales about the first bone; a head's hair, beard and eyebrows; blood; drops the root's unbound mesh copy |
| `Editor/BodyPartBakeRecipe.cs` | Bakes the part items from `Human.prefab` (meshes, bones, colliders, joints, combined items); `BodyPartCuts` finds where a piece was cut off, `BodyPartItemRegistry` registers the new items, and `HumanBodyPartsPrefabSetup` (also in Run All Human Prefab Recipes) sets the human prefabs after it |
| `Editor/HumanModelImport.cs` | The Unity half of `Tools/human/export_human_to_unity.py`: reimports `Human.fbx` and the outfit files, checks the avatar, bone lists and every reference into them, then reruns the gib bake, the jumpsuit ankle and collar meshes and the outfit mesh bakes; **SS3D → Entities → Import Human Model** |
| `Editor/HumanMorphNormals.cs` | Import step that shades the body sliders of `Human.fbx` and the outfit files |

## Extension points

### Asset gaps

| Gap | V1 approach |
|-----|-------------|
| Kidneys missing from FBX | Renal clearance = liver function × `RenalClearanceFactor` (0.5), added in `HealthSimulation.LiverClearance` |
| Ears not wired in Human.prefab | Out of scope v1 |
| Wound blendshapes on FBX | Bleed particles + material tint first; art pass later |

## Depends on / Used by

- **Depends on:** [entities](entities.md) (`Human.prefab` nested body-part prefabs, `CharacterAppearance`), items (`ItemSubSystem` world drops)
- **Used by:** [health](health.md), [combat](combat.md) (zone raycasts), dev console `sever`

## Related docs

- Plan: [health_implementation_plan.md](../../plans/health_implementation_plan.md)
- Design: [health.md](../../design/health.md)
- HUD zones: [main-hud.md](../../design/main-hud.md) §5–6
