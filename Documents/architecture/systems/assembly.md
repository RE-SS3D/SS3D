> Code paths: Assets/Scripts/SS3D/Systems/Assembly/ (editor recipes in Editor/)
> Entry points: AssemblyRecipes, AssemblyEngine, IAssemblyHost, AssemblyStepInteraction, FrameAssembly, FurnitureAssembly, MachineTeardown, ItemAssembly
> Status: partial
> Verified: 77eafc63d — 2026-12-14

# Assembly

## Overview

Single unified build-and-transform graph for walls, windows, girders, floors, hull holes, wreckage, machine frames ([construction.md](../../design/construction.md) §2–§11), and item-on-item hand recipes ([crafting.md](../../design/crafting.md) §2a). `AssemblyRecipes` holds the single static table of named nodes, circuit board part lists, and steps; `AssemblyEngine` evaluates and runs every step against any `IAssemblyHost` (`ITileAssemblyHost` for tile/cell outcomes); `AssemblyStepInteraction` is the single timed/instant interaction class for every step. Every step rechecks node, integrity/reinforced/panel/anchor/storage gates, missing count, held item and dry-run placement on the server before spending materials.

Five host implementations participate in the unified graph:

- **Tile & cell (`TileAssemblyHost` in `Systems/Construction/`):** lightweight adapter over hovered walls, windows, girders, floors, plating, wreckage, and hull holes (`ConstructionPlacementSubSystem`); handles dual-grid wall name resolution, carried `ObjectSetup`, `KeepWreckage()`, and returns.
- **Freestanding furniture (`FurnitureAssembly`):** reusable `ITileAssemblyHost` + `IExamineContentProvider` for all 6 table prefabs (`TableFrameSteel`, `TableSteel`, `TableGlass`, `TableFrameWood`, `TableWood`, `TablePoker`), all 3 office chair colors (`OfficeChair*`), `DinnerBooth`, and all 48 locker prefabs (19 constructible + 29 deconstruct-only). Reads identity from `PlacedTileObject` (falling back to prefab `name` before spawn), anchoring from `FloorBolts`, open/lock state from `Locker`, container emptiness from owned `AttachedContainer`s, examine hints declaratively from `AssemblyFurnitureRecipes` / `AssemblyFurnitureFamilies` (zero per-variant switch), and tabletop surface clutter from `SceneRegistry<Item>` bounds checks; preserves position, `Direction`, and yaw across replacements and returns primary + secondary materials.
- **Machine frame (`FrameAssembly`):** tracks `FrameEmpty` → `FrameWired` → `FrameBoarded` on `AssemblyFrame` (loose by default via `FloorBolts`), stores every spent cable, board and part in a hidden persistent `AttachedContainer`, replicates node/board/stored counts to clients and late joiners, drives `AssemblyVisuals` (`Wires` on `FrameWired|FrameBoarded`, `CircuitBoard` on `FrameBoarded`), handles `ConstructionWeldMachineFrame` directly on `FrameEmpty` when unbolted and empty, and swaps to the board's machine when bolted and screwdriver-finished.
- **Finished machine teardown (`MachineTeardown`):** sits beside `MaintenancePanel`; with the panel open and the machine stopped (`!IsRunning` via `GenericToggleInteractionTarget`), a crowbar empties every machine-owned container (`ReleaseForDestruction`), swaps to a bolted wired `AssemblyFrame` holding 5 cable, and drops the board and parts.
- **Item (`ItemAssembly`):** plain component on craftable items and material stacks (`SteelSheet`, `SteelRod`, `WiredRod`, `GlassSheet`, `WoodLog`, `WoodPlank`); supports both single-item replacement (`ConsumeAndBecome`) and stack-aware multi-output conversions (`CraftStack`, `SelfStack`, partial consumption, stack-limit merging via `AssemblyItemSpawner.DeliverStack`).

Content: cell charger, microwave, jukebox, P.A.C.M.A.N. generator, and cargo pad circuit boards/machines; material-driven steel/glass (`2 SteelRod` frame) and wood/poker (`2 WoodPlank` frame + `FloorTileCarpet`) table chains; declarative `AssemblyFurnitureFamilies` covering 3 office chair colors, dinner booth, and all 48 lockers (19 constructible non-secure + 29 deconstruct-only secure/departmental/reinforced); `FloorTileCarpet` (reusing `FancyCarpetRed` mesh/material); `SteelRod` as a `ConstructionMaterial`; capacitor, wired rod, makeshift spear (`MeleeWeaponProfile.MakeshiftSpear`); and steel/wood/glass material conversions. `ElectricalCable` stacks to 30 and carries `FixedStackWeight` so a coil weighs 0.3 at any length.

## Start here

- `AssemblyRecipes.cs` / `AssemblyFurnitureRecipes.cs` / `AssemblyFurnitureFamily.cs` / `AssemblyCraftingRecipes.cs` / `AssemblyRule.cs` / `AssemblyNodes.cs` / `AssemblyNames.cs` — single unified recipe graph (walls, windows, floors, hull, wreckage, tables, declarative furniture variant families, frames, teardown, items, material conversions)
- `AssemblyEngine.cs` / `IAssemblyHost.cs` — pure step validation and atomic execution (`IAssemblyHost` + `ITileAssemblyHost`, including `RequiresOpen`, `RequiresUnlocked`, `RequiresClearSurface`, `IsRunning`, `SelfStack`, `CraftStack`)
- `AssemblyStepInteraction.cs` — single timed/instant `DelayedInteraction` (`IToolInteraction`, `IHeldItemInteraction`, `IRadialCategoryProvider`) with repeating work-cue hook and `MenuOnly` factory
- `AssemblyRadialCategories.cs` / `AssemblyItemIconCache.cs` — declarative arbitrary-depth radial category segments (`Build` → `Structures` / `Furniture` → `Seating` / `Lockers` → `Wardrobes` (`Classic`/`Bright`) & `Utility` (`Hazard`/`General`) / `Machines` / `Materials`, decoupled from radial UI, ≤ 5 petals per wheel) and client-side cached 3D preview sprite renderer
- `AssemblyToolCheck.cs` / `AssemblyToolKind.cs` / `AssemblyToolAudio.cs` / `AssemblyWorkVfxKind.cs` — shared tool/floor-tile resolver (including `Wrench`, `Hatchet`), `/tg/` tool audio table, work-cue VFX classifier, and consumable hand-hiding predicate (`ShouldHideHeldItem`)
- `Systems/Inventory/Containers/HeldItems.cs` — the acting hand and held item of an interaction. It sits below `Assembly` so other systems can ask without depending on it; `AssemblyToolCheck` forwards to it.
- `AssemblyItemSpawner.cs` — stack-limit-aware `DeliverStack`, `GiveOrDrop`, `SpawnDropped`, `TrySpawnIntoContainer`
- `FurnitureAssembly.cs` — shared freestanding furniture host (`ITileAssemblyHost`, clutter/open/lock/storage gates, examine hints)
- `FrameAssembly.cs` / `AssemblyVisuals.cs` — machine frame host (`ITileAssemblyHost`), persistence (`assemblyFrame`), examine, stage visuals (`Wires`, `CircuitBoard`)
- `MachineTeardown.cs` — finished-machine teardown host
- `ItemAssembly.cs` — item-on-item and material-stack crafting host
- `AssemblyCircuitBoard.cs` / `AssemblyExamineKeys.cs` — circuit board parts examine and localization keys
- Editor: `AssemblyContentPrefabRecipes` (**SS3D → Assembly → Run Content Prefab Recipes**) runs `AssemblyExamineRecipe`, `AssemblyFrameRecipe`, `AssemblyFurnitureRecipe`, `AssemblyItemRecipe`, `AssemblyMachineTeardownRecipe` and regenerates `Items.cs` (`Items.asset` only)

## Extension points

- **New furniture variant:** add a `FurnitureVariantSpec` row to the matching family in `AssemblyFurnitureFamilies.Families` (`AssemblyFurnitureFamily.cs`) and re-run **SS3D → Assembly → Run Content Prefab Recipes** (`AssemblyFurnitureRecipe` automatically iterates `AllTargets()`). `InteractionAnimation.ChooseClip` prefix-matches `AssemblyBuild*`, `AssemblyDismantle*`, `AssemblyTable*`, `AssemblyCraft*`, `AssemblyReinforce*`, `AssemblyWeldRods*`, and `AssemblyChopWood*` to `WallWork`, so adding a cosmetic variant requires zero gameplay-code, host, animation, or radial UI changes.
- **New machine:** add an `AssemblyBoardRecipe` row in `AssemblyRecipes.Boards`, wire `Selectable` + `MaintenancePanel` + `MachineTeardown` in `AssemblyMachineTeardownRecipe`, add the board prefab in `AssemblyItemRecipe`, add size/weight rows in `ItemSizeWeightTable`, and register collision audio in `AudioContentPrefabRecipes`.
- **New hand/material recipe:** add `AssemblyStepRule` rows in `AssemblyCraftingRecipes.Steps` (`Outcome = CraftStack` or `ConsumeAndBecome`, optional `AllowSelfTarget` + `MenuOnly` + `CategoryPath`) and attach `ItemAssembly` to input item prefabs via `AssemblyItemRecipe`.
- **A step that ends in something that isn't an item:** `Outcome = BecomeThing`; whoever owns the thing registers its name in `AssemblySpawns` ([bots](bots.md)).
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
- **Floor crafting vs in-hand crafting delivery:** `ItemAssembly.TryCraftStack` delivers crafted stacks into hands/containers only when the host item was already in a container/hand (`previousContainer != null`); items crafted on the floor drop their output physically at `worldPosition`. On a failed delivery, `TryCraftStack` refunds the consumed host count so materials are not lost.
- **Central category registry (`AssemblyRadialCategories`):** like `AssemblyRecipes` (plan decision 2), `AssemblyRadialCategories` is a single static registry edited whenever a new radial subgroup is introduced; adding variants to an existing family/category requires no edits there.

## Tests

- EditMode: `AssemblyFurnitureVariantTests` (parameterized `TestCaseSource` across all 52 registered furniture variants verifying prefab wiring, recipes, material conservation, non-lockable build safeguard, examine hints, and animations; folder-wide prefab completeness audit ensuring zero unlisted furniture prefabs; nested radial ≤ 6-petal wheel compactness & singleton flattening), `AssemblyGraphTests` (graph reachability incl. deconstruct-only roots, reverses, unique node+input, branching boards, microwave cable release, lost race / refused placement spends nothing, spear chain, teardown gate + running-machine refusal, `2 SteelRod` steel table & `FloorTileCarpet` poker table chains + clutter gate + multi-returns, office chairs, dinner booth, locker gates, material stack conversions & conservation), `AssemblyFrameAndConstructionTests` (girder vs frame priority, `ReplacesExisting` turf-only, builder facing, `FixedStackWeight`, spear profile, examine and visuals, nested `Build` → `Furniture` → `Seating` / `Lockers` radial tree, `FurnitureAssembly` examine hints, animations), `AssemblyWorkFeedbackTests`
- PlayMode: `AssemblyScenarios` & `FurnitureAndCraftingAssemblyScenarios` (`scenarios:Assembly` — 4 machine-frame/spear scenarios + 2 consolidated furniture/crafting/radial scenarios covering 5-level multi-scale radial UI, 49→50+1 `DeliverStack` overflow, `2 SteelRod` table build/clutter/swap/dismantle, `TablePoker` + `FloorTileCarpet`, `LockerWardrobeRed` guards/dismantle, and `PacManGenerator` running-teardown guard); `ConstructionScenarios` (`scenarios:Construction` — walls and floors regression)
- Multiplayer: `mppm:assembly` (`Testing/multiplayer/mppm/assembly-{host,client}.txt` + `AssemblyAutomation` — remote client spear + boarded frame build, hidden stored items, disconnect/rejoin late-joiner state & examine replication, finish into `PowerCellCharger`, remote client in-hand nested radial `SteelRod` conversion + `2 SteelRod` steel table build/top/remove/dismantle)

## Depends on / Used by

- **Depends on:** [furniture](furniture.md) (`FloorBolts`, `Draggable`), [inventory](inventory.md) (`Item`, `AttachedContainer`, `ContainerContentsSetup`, `FixedStackWeight`, `StorageAudio`), [tile](tile.md) (`TileSubSystem`, `PlacedTileObject`, `ExperimentalWallRules`, `WindowFrameRules`), [examine](examine.md), [interactions-framework](interactions-framework.md), [audio](audio.md), `Engineering` (`MaintenancePanel`)
- **Used by:** [construction](construction.md) (`TileAssemblyHost`, `ConstructionRecipes`, `ConstructionInteractions`, `ConstructionPlacementSubSystem`, `ConstructionToolAudio` — one-way dependency, G4 clean)

## Related docs

- Design: [construction.md](../../design/construction.md) §9a, [crafting.md](../../design/crafting.md) §2a
- Plan: [assembly-crafting.plan.md](../../plans/assembly-crafting.plan.md)
