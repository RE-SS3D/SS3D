> Code paths: Assets/Scripts/SS3D/Systems/Assembly/ (editor recipes in Editor/)
> Entry points: AssemblyRecipes, AssemblyEngine, IAssemblyHost, AssemblyStepInteraction, FrameAssembly, FurnitureAssembly, MachineTeardown, ItemAssembly
> Status: partial
> Verified: 76b8e7bb4 — 2026-12-14

# Assembly

## Overview

Single unified build-and-transform graph for walls, windows, girders, floors, hull holes, wreckage, machine frames ([construction.md](../../design/construction.md) §2–§11), and item-on-item hand recipes ([crafting.md](../../design/crafting.md) §2a). `AssemblyRecipes` holds the single static table of named nodes, circuit board part lists, and steps; `AssemblyEngine` evaluates and runs every step against any `IAssemblyHost` (`ITileAssemblyHost` for tile/cell outcomes); `AssemblyStepInteraction` is the single timed/instant interaction class for every step. Every step rechecks node, integrity/reinforced/panel/anchor/storage gates, missing count, held item and dry-run placement on the server before spending materials.

Five host implementations participate in the unified graph:

- **Tile & cell (`TileAssemblyHost` in `Systems/Construction/`):** lightweight adapter over hovered walls, windows, girders, floors, plating, wreckage, and hull holes (`ConstructionPlacementSubSystem`); handles dual-grid wall name resolution, carried `ObjectSetup`, `KeepWreckage()`, and returns.
- **Freestanding furniture (`FurnitureAssembly`):** reusable `ITileAssemblyHost` + `IExamineContentProvider` for tables (`TableFrameSteel`, `TableSteel`, `TableGlass`, `TableFrameWood`, `TableWood`), office chairs (`OfficeChair*`), `Locker`, and `DinnerBooth`. Reads identity from `PlacedTileObject`, anchoring from `FloorBolts`, open/lock state from `Locker`, container emptiness from owned `AttachedContainer`s, and tabletop surface clutter from `SceneRegistry<Item>` bounds checks; preserves position, `Direction`, and yaw across replacements and returns primary + secondary materials.
- **Machine frame (`FrameAssembly`):** tracks `FrameEmpty` → `FrameWired` → `FrameBoarded` on `AssemblyFrame` (loose by default via `FloorBolts`), stores every spent cable, board and part in a hidden persistent `AttachedContainer`, replicates node/board/stored counts to clients and late joiners, drives `AssemblyVisuals` (`Wires` on `FrameWired|FrameBoarded`, `CircuitBoard` on `FrameBoarded`), handles `ConstructionWeldMachineFrame` directly on `FrameEmpty` when unbolted and empty, and swaps to the board's machine when bolted and screwdriver-finished.
- **Finished machine teardown (`MachineTeardown`):** sits beside `MaintenancePanel`; with the panel open and the machine stopped (`!IsRunning` via `GenericToggleInteractionTarget`), a crowbar empties every machine-owned container (`ReleaseForDestruction`), swaps to a bolted wired `AssemblyFrame` holding 5 cable, and drops the board and parts.
- **Item (`ItemAssembly`):** plain component on craftable items and material stacks (`SteelSheet`, `SteelRod`, `WiredRod`, `GlassSheet`, `WoodLog`, `WoodPlank`); supports both single-item replacement (`ConsumeAndBecome`) and stack-aware multi-output conversions (`CraftStack`, `SelfStack`, partial consumption, stack-limit merging via `AssemblyItemSpawner.DeliverStack`).

Content: cell charger, microwave, jukebox, P.A.C.M.A.N. generator, and cargo pad circuit boards/machines; steel and wood table chains, 3 office chair colors, ordinary locker, dinner booth; capacitor, wired rod, makeshift spear (`MeleeWeaponProfile.MakeshiftSpear`); and steel/wood/glass material conversions. `ElectricalCable` stacks to 30 and carries `FixedStackWeight` so a coil weighs 0.3 at any length.

## Start here

- `AssemblyRecipes.cs` / `AssemblyFurnitureRecipes.cs` / `AssemblyCraftingRecipes.cs` / `AssemblyRule.cs` / `AssemblyNodes.cs` / `AssemblyNames.cs` — single unified recipe graph (walls, windows, floors, hull, wreckage, furniture, frames, teardown, items, material conversions)
- `AssemblyEngine.cs` / `IAssemblyHost.cs` — pure step validation and atomic execution (`IAssemblyHost` + `ITileAssemblyHost`, including `RequiresOpen`, `RequiresUnlocked`, `RequiresClearSurface`, `IsRunning`, `SelfStack`, `CraftStack`)
- `AssemblyStepInteraction.cs` — single timed/instant `DelayedInteraction` (`IToolInteraction`, `IHeldItemInteraction`, `IRadialCategoryProvider`) with repeating work-cue hook and `MenuOnly` factory
- `AssemblyRadialCategories.cs` / `AssemblyItemIconCache.cs` — declarative radial category segments (`Build` → `Structures` / `Furniture` / `Office chairs` / `Machines` / `Materials`, decoupled from radial UI) and client-side cached 3D preview sprite renderer
- `AssemblyToolCheck.cs` / `AssemblyToolKind.cs` / `AssemblyToolAudio.cs` / `AssemblyWorkVfxKind.cs` — shared tool/floor-tile resolver (including `Wrench`, `Hatchet`), `/tg/` tool audio table, work-cue VFX classifier, and consumable hand-hiding predicate (`ShouldHideHeldItem`)
- `AssemblyItemSpawner.cs` — stack-limit-aware `DeliverStack`, `GiveOrDrop`, `SpawnDropped`, `TrySpawnIntoContainer`
- `FurnitureAssembly.cs` — shared freestanding furniture host (`ITileAssemblyHost`, clutter/open/lock/storage gates, examine hints)
- `FrameAssembly.cs` / `AssemblyVisuals.cs` — machine frame host (`ITileAssemblyHost`), persistence (`assemblyFrame`), examine, stage visuals (`Wires`, `CircuitBoard`)
- `MachineTeardown.cs` — finished-machine teardown host
- `ItemAssembly.cs` — item-on-item and material-stack crafting host
- `AssemblyCircuitBoard.cs` / `AssemblyExamineKeys.cs` — circuit board parts examine and localization keys
- Editor: `AssemblyContentPrefabRecipes` (**SS3D → Assembly → Run Content Prefab Recipes**) runs `AssemblyExamineRecipe`, `AssemblyFrameRecipe`, `AssemblyFurnitureRecipe`, `AssemblyItemRecipe`, `AssemblyMachineTeardownRecipe` and regenerates `Items.cs` (`Items.asset` only)

## Extension points

- **New furniture:** add declarative `AssemblyStepRule` rows in `AssemblyFurnitureRecipes.Steps` (with `CategoryPath` under `AssemblyRadialCategories.BuildFurniture` or a subcategory), add prefab path to `AssemblyFurnitureRecipe.Targets`, and map step names in `InteractionAnimation.ChooseClip`. No new host component or radial UI code needed.
- **New machine:** add an `AssemblyBoardRecipe` row in `AssemblyRecipes.Boards`, wire `Selectable` + `MaintenancePanel` + `MachineTeardown` in `AssemblyMachineTeardownRecipe`, add the board prefab in `AssemblyItemRecipe`, add size/weight rows in `ItemSizeWeightTable`, and register collision audio in `AudioContentPrefabRecipes`.
- **New hand/material recipe:** add `AssemblyStepRule` rows in `AssemblyCraftingRecipes.Steps` (`Outcome = CraftStack` or `ConsumeAndBecome`, optional `AllowSelfTarget` + `MenuOnly` + `CategoryPath`) and attach `ItemAssembly` to input item prefabs via `AssemblyItemRecipe`.
- **Stage visuals:** `AssemblyFrameRecipe` wires `Wires` (`FrameWired|FrameBoarded`) and `CircuitBoard` (`FrameBoarded`) on `AssemblyVisuals`; add `InstalledPart` entries (`(InstalledPart, Key, MinCount, Target)`) when individual part models arrive. `FrameAssembly.StateChanged` drives them on server, clients and late joiners.
- **New tile/wall/floor step:** add an `AssemblyStepRule` row in `AssemblyRecipes.Steps` (and a `ConstructionStep` entry if referenced by `ConstructionRecipes.Get` / cell RPC) and map its generic name in `InteractionAnimation.ChooseClip`.
- **One-way dependency (`Construction → Assembly`):** `Assembly` never imports `Construction`; repeating welder/crowbar work cues (`AssemblyToolAudio.BeginWorkCue`/`EndWorkCue`) and the floor-tile item matcher (`AssemblyToolCheck.FloorTileAssetMatcher`) are registered by `Construction` at startup (`SystemsFolderCycleTests` G4 clean).

## Pitfalls

- **HUD radial passes `Hand` as `InteractionEvent.Source`, not the held `Item`:** checking `Source as Item` breaks item-on-item recipes from the inventory radial. Always resolve the held item through `AssemblyToolCheck.GetHeldItem` (reads the acting hand's `ItemInHand`).
- **Containers merge equal stacks (wiring cable vs board cable parts):** a microwave frame holds 5 wiring cables plus 2 cable parts as one 7-cable stack. Always count installed parts through `AssemblyRecipes.GetInstalledPartCount` (subtracts `BaseStoredCount`), never raw container stack counts, or crowbar reversal strips the frame's wiring.
- **Target-bound verbs under held construction tools/stacks stay yellow without `IHeldItemInteraction`:** `Crowbar` and `GlassSheet` carry `IOutlineSourceExtension`, making hover outlines tool-only. `AssemblyStepInteraction` implements `IHeldItemInteraction` so frames and machines light green.
- **Held target items fail `RangeCheck`:** colliders are disabled in hand, so `AssemblyStepInteraction` allows items held in either hand of the acting body via `AssemblyToolCheck.IsItemInActorHands` before falling back to `RangeCheck`.
- **Do not add fields to `Item.cs` for stack weight:** `Item.cs` is already over the 900-line class-size guardrail; per-stack fixed weight lives on the plain marker component `FixedStackWeight` read by `ItemWeight.WithContents`.
- **Namespace shadows `System.Reflection.Assembly` inside `SS3D.Systems.*`:** code in any sibling `SS3D.Systems.*` namespace must qualify `System.Reflection.Assembly` instead of bare `Assembly`.
- **EditMode calls to `IsServerInitialized` on unspawned `NetworkBehaviour` throw `NullReferenceException`:** guard server checks on `FrameAssembly` through `NetworkObject != null && NetworkObject.IsSpawned && IsServerInitialized` so EditMode examine/visuals tests work without a live network manager.
- **Regenerate `Items.asset` codegen alone, not all databases:** running `AssetDatabasesCodeGenerator.GenerateAssetDatabasesCode()` rewrites `Sounds.cs` and unrelated `ObjectAssetReference` assets; call `itemsDb.GenerateDatabaseCode()` directly on `Items.asset`.
- **Teardown targets need `Selectable` and new board items need `AudioContentPrefabRecipes`:** `PrefabTests.InteractionTargetsHaveSelectableForShaderPicking` fails if a machine prefab (like `CargoPad`) lacks `Selectable` alongside `MaintenancePanel`/`MachineTeardown`, and `ItemCollisionAudioTests` requires every item prefab to be listed in `AudioContentPrefabRecipes`.
- **Floor crafting vs in-hand crafting delivery:** `ItemAssembly.TryCraftStack` delivers crafted stacks into hands/containers only when the host item was already in a container/hand (`previousContainer != null`); items crafted on the floor drop their output physically at `worldPosition`.

## Tests

- EditMode: `AssemblyGraphTests` (graph reachability, reverses, unique node+input, branching boards, microwave cable release, lost race / refused placement spends nothing, spear chain, teardown gate + running-machine refusal, steel/wood table chains + clutter gate + multi-returns, office chairs, dinner booth, locker open/unlocked/empty/unbolted gates, material stack conversions & conservation), `AssemblyFrameAndConstructionTests` (girder vs frame priority, `ReplacesExisting` turf-only, builder facing, `FixedStackWeight`, spear profile, examine and visuals, nested `Build` → `Furniture` → `Office chairs` radial tree, `FurnitureAssembly` examine hints, animations), `AssemblyWorkFeedbackTests`
- PlayMode: `AssemblyScenarios` & `FurnitureAndCraftingAssemblyScenarios` (`scenarios:Assembly` — full machine frame & cell charger lifecycle, `PacManGenerator` build + running teardown refusal + teardown, live nested radial navigation + steel table swap/clutter/orientation, wood log/table/chair/locker chains, in-hand & floor material stack conversions, multi-scale nested radial UI geometry + preview icons); `ConstructionScenarios` (`scenarios:Construction` — walls and floors regression)
- Multiplayer: `mppm:assembly` (`Testing/multiplayer/mppm/assembly-{host,client}.txt` + `AssemblyAutomation` — remote client spear + boarded frame build, hidden stored items, disconnect/rejoin late-joiner state & examine replication, finish into `PowerCellCharger`, remote client in-hand nested radial stack conversion + steel table build/top/remove/dismantle)

## Depends on / Used by

- **Depends on:** [furniture](furniture.md) (`FloorBolts`, `Draggable`), [inventory](inventory.md) (`Item`, `AttachedContainer`, `ContainerContentsSetup`, `FixedStackWeight`, `StorageAudio`), [tile](tile.md) (`TileSubSystem`, `PlacedTileObject`, `ExperimentalWallRules`, `WindowFrameRules`), [examine](examine.md), [interactions-framework](interactions-framework.md), [audio](audio.md), `Engineering` (`MaintenancePanel`)
- **Used by:** [construction](construction.md) (`TileAssemblyHost`, `ConstructionRecipes`, `ConstructionInteractions`, `ConstructionPlacementSubSystem`, `ConstructionToolAudio` — one-way dependency, G4 clean)

## Related docs

- Design: [construction.md](../../design/construction.md) §9a, [crafting.md](../../design/crafting.md) §2a
- Plan: [assembly-crafting.plan.md](../../plans/assembly-crafting.plan.md)
