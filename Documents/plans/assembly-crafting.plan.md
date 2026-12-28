---
name: Assembly - machine frames and hand recipes
overview: A build-and-transform system that isn't tied to tiles. First content is a machine frame whose circuit board picks the machine (cell charger or microwave), and a makeshift spear made item on item. Walls move over in a later plan.
todos:
  - id: assembly-core
    content: "blind: recipe graph, host interface, timed step verb and tool check, with EditMode tests on a fake host"
    status: completed
  - id: frame-host
    content: "blind: machine frame host (stored nodes, hidden container, save, examine, visuals hook, swap to machine)"
    status: completed
  - id: teardown-host
    content: "blind: take a finished machine back to a wired frame"
    status: completed
  - id: frame-cell-rows
    content: "blind: Build machine frame and Weld apart rows in construction, plus the gate, facing and layer fixes"
    status: completed
  - id: item-host
    content: "blind: item host and the two spear steps"
    status: completed
  - id: content-recipes
    content: "blind: prefab recipes (editor code), coil weight rule, item weights, examine strings"
    status: completed
  - id: system-docs
    content: "blind: system map for assembly and doc sync (update-system-docs)"
    status: completed
  - id: art-boards
    content: "rig: import CircuitBoards from SS3D-Art"
    status: completed
  - id: wiring
    content: "rig: run the recipes, codegen, asset audit, check the looks"
    status: completed
  - id: scenarios
    content: "rig: PlayMode scenarios, MPPM remote client and late joiner, hand checks"
    status: completed
---

# Assembly: machine frames and hand recipes

## Implements

- **Milestone slice:** none. The user asked to leave milestones alone.
- **Catalog:** AST10 (makeshift spear). No row covers machine frames.
- **Design:** [construction.md](../design/construction.md) §3, §9, §9a (new), §14; [crafting.md](../design/crafting.md) §2a (new).
- **Deviations:** none beyond the revisions under **Design changes**.

## Starting state

- Walls are a rule table (`Systems/Construction/ConstructionRecipes.cs`) applied only to tile cells and placed tile objects. `ConstructionStepInteraction` is the timed verb.
- There is no item-on-item crafting. `MachineFrame` is an inert prop, mapped 40 times as a stand-in (Firststation 36, classic-ministation 3, ministation 1).
- No circuit board or capacitor items. A capacitor mesh is in `MachineParts.fbx`, spear meshes are in `SteelRod&MakeshiftSpears.fbx`, and the board art is not imported.
- Reusable: `FloorBolts`, `Draggable`, `MaintenancePanel`, `AttachedContainer` with `ContainerContentsSetup` (saves stack counts), `DelayedInteraction`, `ConstructionTool`.
- The working tree on `develop` had unrelated uncommitted changes when this was written, including `Assets/DefaultPrefabObjects.asset`. Start the build from a clean branch off `develop`.

## Shape

New folder `Systems/Assembly/`. The core knows nothing about tiles: a **recipe graph** of named nodes and steps, and a **host** that says which node it is at. A step is *(node, what you hold, seconds, outcome)*. Several steps can leave one node, which is what makes recipes branch.

- **Order** matters along steps, because each one moves to a different node.
- **Inside a board's part list** order doesn't matter. The board is what picks the machine, as in /tg/.

| Host | Where its node lives | Used by |
|---|---|---|
| Frame host | Synced on the object; materials in a hidden container | Machine frame |
| Item host | The item's own identity; a step swaps the item | Rod, wired rod |
| Teardown host | The finished machine's panel | Cell charger, microwave |
| Tile host | Transient adapter over placed tiles and hull cells (`TileAssemblyHost`) | Walls, windows, girders, floors, hull holes, wreckage |

`Construction` depends one-way on `Assembly` (`SystemsFolderCycleTests` G4 clean): all construction steps (walls, windows, girders, floors, hull holes, wreckage, repairs) and machine-frame/item steps now share the single `AssemblyRecipes` graph, `AssemblyEngine`, and `AssemblyStepInteraction`. The old `ConstructionRule`, `ConstructionStepInteraction`, and `IDeconstructGate` were removed.

## Owner questions

None open. Answered by the user on 2026-12-14:

- **No milestone work.** Focus on the mechanics.
- **Underlying systems only.** No map edits and no cargo pack. Test by debug spawning (console `spawn <item> [hand]`, admin). The map developer adds content to official maps after the PR is accepted.
- **Where unsure, match tgstation**, then SS14.
- A new frame is **not bolted** and faces the builder, who bolts it. It can be pulled while loose.
- Fitting a board or part takes 1 s.
- No part meshes for now; examine says it. Models for the in-between stages come later, so the code must allow them.

## Design changes

| Change | Where | Source |
|---|---|---|
| Machine frames: steps, reverses, what a frame tells you, first machines | construction.md §9a (new) | /tg/ `machine_frame.dm`, `constructable_frame.dm`, `_machinery.dm`, `machine_circuitboards.dm`, `circuitboard.dm` |
| Machine fabrication leaves "out of scope"; screwdriver steps allowed for frames | construction.md intro, §1, §2, §13, §14 | same |
| Cutting a frame apart is not slower than building it | construction.md §9a, exception to §9 | /tg/ `constructable_frame.dm` (2 s) |
| Item-on-item recipes and the spear | crafting.md §2a (new) | /tg/ `melee_weapon.dm`, `weaponry/melee/spear.dm` |

## Decision log

| # | Decision | Tag | Source |
|---|---|---|---|
| 1 | First content is the machine frame; walls move later | taste | asked the user, 2026-12-14 |
| 2 | Recipes are C# tables, like walls | taste | asked the user, 2026-12-14 |
| 3 | First machines: cell charger and microwave (microwave stays decorative) | taste | asked the user, 2026-12-14 |
| 4 | The item-side proof is the makeshift spear | taste | asked the user, 2026-12-14 |
| 5 | The board picks the machine; parts go in any order | tg | `code/game/machinery/machine_frame.dm` |
| 6 | Charger parts: capacitor. Microwave: micro laser, matter bin, capacitor, 2 cable, 2 glass. No tiers | tg | `code/game/objects/items/circuitboards/machines/machine_circuitboards.dm` |
| 7 | Frame costs 5 steel, 2.5 s | SS14 | `Resources/Prototypes/Recipes/Construction/Graphs/machines/machine.yml` |
| 8 | Frame is a radial verb next to Construct girder, which stays the plain click | SS3D | construction.md §3 (no build menu), §11 |
| 9 | Wiring 5 cable 2 s; crowbar and wirecutters reverse the steps | tg | `code/game/machinery/machine_frame.dm` |
| 10 | Screwdriver finish 0.5 s, crowbar 2 s | SS14 | `Resources/Prototypes/Recipes/Construction/Graphs/machines/machine.yml` |
| 11 | Board and part insert 1 s | taste | the user, 2026-12-14 |
| 12 | Cable coil stacks to 30 and starts full | tg | `code/__DEFINES/construction/material.dm` `MAXCOIL` |
| 13 | Board can be in while unbolted; welding an empty frame needs it unbolted, 2 s | tg | `code/game/machinery/constructable_frame.dm`; `machine_frame.dm` `can_be_unfasten_wrench` |
| 14 | ~~The screwdriver finish needs the frame bolted~~ Superseded by PR 1883: boards /tg/ marks `needs_anchored = FALSE` finish loose, at the tile the frame stands on (`TileRelocation.TryGetWorkCell`) | tg | `machine_frame.dm` `install_board` |
| 15 | Teardown: panel open, crowbar, leaves a wired frame as bolted as the machine was (PR 1883; it used to always bolt); containers empty first | tg | `code/game/machinery/_machinery.dm` `handle_deconstruct` |
| 16 | A built machine starts with only what went in; no vendors or consoles. PR 1883 adds the SMES and dispensers, which keep the cells that went in (`IFrameBuiltMachine`) | adaptation | `SmesBattery.PackStartingCells` and vendor stock would mint items |
| 17 | The buildable frame is a new asset (`AssemblyFrame`, shown as "Machine frame"); PR 1883 retired the inert `MachineFrame` stand-ins, which load as `AssemblyFrame` | adaptation | `Tools/map_import/classic_ministation.py` maps consoles onto `MachineFrame` |
| 18 | Every material spent on a frame is a stored item; destruction drops it | adaptation | `StructuralDamageService.RemoveDestroyed` already releases furniture containers |
| 19 | Targets offer the verbs and read the selected hand; inputs get no marker components | SS3D | interactions-framework |
| 20 | An item in either of your hands counts as in reach | SS3D | interactions-framework Pitfalls (`HandheldLight.CanSwitch`) |
| 21 | Welder and crowbar through `ConstructionTool.Is`; screwdriver and wirecutters by asset id | SS3D | `ConstructionTool`, `MaintenancePanel.IsHolding` |
| 22 | Spear: 15 cable on a rod (2 s), then a shard (instant) | adaptation | /tg/ cable restraints cost 15 cable (`code/modules/power/cable.dm`); SS3D has none |
| 23 | Spear melee: the kitchen knife's brute damage (12), slash, slower swing (windup 0.15 s, recovery 1 s; was 0.35 and 0.8 until the owner's quicker hits, 2026-12-25), one-handed; no extra reach | taste | left to us by the user; /tg/ spear force 10 (`code/game/objects/items/weaponry/melee/spear.dm`) |
| 24 | New frame is loose and faces the builder; the builder wrenches it down | taste | the user, 2026-12-14 |
| 25 | No map or cargo content; test by debug spawn | taste | the user, 2026-12-14 |
| 26 | A full coil weighs what one coil weighs today (0.3), not 30 times that | tg | a coil is a small item at any length (`code/game/objects/items/stacks/`); confirm there when building |
| 27 | No part meshes yet; node and installed parts replicate and drive a visuals component with no entries | taste | the user, 2026-12-14 |

## Phases

### Blind lane

**`assembly-core`**
- `AssemblyRecipes`: the static table. Requirements are a tool, an item with a count, a circuit board, or a part the board lists. Outcomes are go to a node, become another asset, or release what is stored.
- `IAssemblyHost`: node, board, stored count per asset, store, release by (asset, count), set node, replace itself, anchored, position. Containers merge equal stacks, so hosts count by asset, not by stack.
- `AssemblyStepInteraction : DelayedInteraction, IToolInteraction, IHeldItemInteraction`. The marker keeps verbs lit under a held tool or stack.
- One tool check over `ToolKind` (decision 21), reading the actor's selected hand so it works from the world and from the HUD radial.
- At completion the server rechecks node, missing count and held item, dry-runs any placement, and only then spends. A lost race spends nothing. One action inserts the smaller of held and missing; the 5 and 15 cable steps need the full amount.

**`frame-host`**
- `FrameAssembly` (`NetworkBehaviour`): nodes Empty, Wired, Boarded; a hidden `AttachedContainer`. Spent cable, board and parts are stored there.
- Node saves as `IPersistentSetup`; contents save through the container. Map authors place empty frames only.
- Examine: the next step, the missing parts, "bolt it down first". A board's examine lists its parts.
- **Visuals are for later, so leave the seam:** node and installed parts are synced to clients with a change event, and `AssemblyVisuals` maps (node or part) to GameObjects. Ship it with no entries and leave the prefab's child meshes as they are. Item nodes already show their own model.
- Finishing places the machine at the frame's registered cell with the frame's facing.

**`teardown-host`**
- `MachineTeardown` beside a `MaintenancePanel`. Crowbar with the panel open: empty every container (`ReleaseForDestruction`, so the charger's cell drops), swap to a wired `AssemblyFrame` **and bolt it** (the prefab starts loose), put 5 new cable in its container, drop the board and listed parts. Mapped machines behave the same.

**`frame-cell-rows`**
- Two `ConstructionRecipes` rows with new `ConstructionStep` values: build (clear floor, 5 steel) and weld apart (returns 5). Weld apart must not require Intact.
- `IDeconstructGate` in `Construction`: refuses unless the frame is empty and unbolted.
- Fixes these rows need: `ConstructionCellRules.ReplacesExisting` must apply to the turf layer only, or a frame could replace furniture; `ConstructionApply.TryApplyCell` always places north; returns must drop at the frame's actual position, not its registered cell (a pulled frame stays registered on its old cell until bolted).
- The frame prefab's `FloorBolts` starts unbolted (`_boltedByDefault` off); the wrench verb and pulling already exist.
- The construction name audit stays red until `wiring` creates `AssemblyFrame`.

**`item-host`**
- `ItemAssembly` (plain component): the item's asset is its node. A step deletes it and spawns the result in the same hand or spot. Steps: 15 cable on a rod, a glass shard on a wired rod.

**`content-recipes`**
- Editor recipes for: `AssemblyFrame` (variant of `MachineFrame` with the host, `Draggable`, `FloorBolts` starting loose, container); charger and microwave boards; `Capacitor`; `WiredRod`; `MakeshiftSpear` with a `MeleeWeaponItemExtension` (decision 23); `MaintenancePanel` and `MachineTeardown` on the two machines; `ItemAssembly` on rod and wired rod; `ElectricalCable` stack 30 (start 30). `ElectricalWire` is untouched.
- Refer to new assets by name, as `ConstructionNames` does, so the code compiles before codegen.
- Size and weight rows in `ItemSizeWeightTable`, and examine strings. `ItemWeight` multiplies by stack count, so the coil needs a per-item "one weight per stack" rule (decision 26).

**`system-docs`**: a system map for assembly and the INDEX rows, after the build.

### Rig lane

One batch, in this order: `art-boards`, `wiring`, `scenarios`. Test content comes from the `spawn` console command; frames come from 5 steel.
- `art-boards` downloads from RE-SS3D/SS3D-Art; see [art-asset-index.md](../art-asset-index.md).
- `wiring` runs the recipes and codegen. New prefabs and new `NetworkBehaviour`s need `Protocol-Bump: yes`; the finished feature takes `Version-Bump: minor`.

## Done when

| Check | Lane | Tier | Todos |
|---|---|---|---|
| Every node is reachable, every frame step has its reverse, no two steps share a node and input | blind | EditMode | `assembly-core` |
| A charger board and a microwave board lead to different machines; a wrong part offers no verb | blind | EditMode | `assembly-core`, `frame-host` |
| A refused placement or a lost race spends nothing; microwave cable parts and wiring cable release correctly | blind | EditMode | `assembly-core` |
| 5 sheets, cable, board, parts, screwdriver gives a charger that charges a cell | rig | PlayMode | `frame-cell-rows`, `frame-host`, `wiring`, `scenarios` |
| Teardown returns exactly the board, parts and cable, and drops the charger's cell; an empty frame cuts back to 5 sheets | rig | PlayMode | `teardown-host`, `frame-cell-rows`, `scenarios` |
| A half-built frame that is destroyed drops its contents | rig | PlayMode | `frame-host`, `scenarios` |
| A half-built frame survives a station save and load with its stack counts | rig | PlayMode | `frame-host`, `scenarios` |
| Rod, cable, shard gives a spear, both on the floor and in the other hand | rig | PlayMode | `item-host`, `wiring`, `scenarios` |
| A remote client does both recipes; a late joiner sees the frame's state and examine | rig | MPPM | `scenarios` |
| Walls and floors build as before | rig | EditMode, scenario | `frame-cell-rows` |
| A new frame is loose, can be pulled, and is bolted with a wrench; only a loose-finishing board finishes it loose (PR 1883) | rig | PlayMode | `frame-cell-rows`, `frame-host`, `scenarios` |
| The held spear reads correctly; examine tells each frame stage | rig | hand test | `art-boards`, `wiring` |

## Risks

| Risk | Early sign |
|---|---|
| The frame-to-machine swap fails after materials are spent | EditMode refusal case; PlayMode finish on a blocked cell |
| Stored items inside a placed object show, can be picked, or don't reach late joiners | MPPM late joiner |
| A verb on an item component with no network state doesn't resolve on the server for a remote client; make it a `NetworkBehaviour` if so | MPPM spear as a client |
| Changed spawnables and mapped machine prefabs break old clients or saved stations | Load Firststation after `wiring` and read the load report |
| Making cable a stack changes something that assumed one coil per item | Cargo, loadout and weight tests after `content-recipes` |
