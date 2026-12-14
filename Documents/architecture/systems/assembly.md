> Code paths: Assets/Scripts/SS3D/Systems/Assembly/ (editor recipes in Editor/)
> Entry points: AssemblyRecipes, AssemblyEngine, IAssemblyHost, AssemblyStepInteraction, FrameAssembly, MachineTeardown, ItemAssembly
> Status: partial
> Verified: 702850b50 — 2026-12-14

# Assembly

## Overview

Tile-independent build-and-transform graph for machine frames ([construction.md](../../design/construction.md) §9a) and item-on-item hand recipes ([crafting.md](../../design/crafting.md) §2a). `AssemblyRecipes` holds the static table of named nodes, circuit board part lists and steps; `AssemblyEngine` evaluates and runs steps against any `IAssemblyHost`. Every step rechecks node, missing count, held item and dry-run placement on the server before spending materials.

Three host components implement `IAssemblyHost`:

- **Machine frame (`FrameAssembly`):** tracks `FrameEmpty` → `FrameWired` → `FrameBoarded` on `AssemblyFrame` (loose by default via `FloorBolts`), stores every spent cable, board and part in a hidden persistent `AttachedContainer`, replicates node/board/stored counts to clients and late joiners, drives `AssemblyVisuals` (`Wires` on `FrameWired|FrameBoarded`, `CircuitBoard` on `FrameBoarded`), and swaps to the board's machine when bolted and screwdriver-finished.
- **Finished machine teardown (`MachineTeardown`):** sits beside `MaintenancePanel`; with the panel open, a crowbar empties every machine-owned container (`ReleaseForDestruction`), swaps to a bolted wired `AssemblyFrame` holding 5 cable, and drops the board and parts.
- **Item (`ItemAssembly`):** plain component on hand-crafted items (`SteelRod`, `WiredRod`); the item's catalog name is its node, and completing a step replaces the item in the same hand/container or floor spot.

First content: cell charger and microwave boards/frames, capacitor, wired rod, and makeshift spear (`MeleeWeaponProfile.MakeshiftSpear`). `ElectricalCable` stacks to 30 and carries `FixedStackWeight` so a coil weighs 0.3 at any length.

## Start here

- `AssemblyRecipes.cs` / `AssemblyRule.cs` / `AssemblyNodes.cs` / `AssemblyNames.cs` — recipe graph, board part tables, catalog names
- `AssemblyEngine.cs` / `IAssemblyHost.cs` — pure step validation and atomic execution
- `AssemblyStepInteraction.cs` — timed (or instant at 0 s) `DelayedInteraction` (`IToolInteraction`, `IHeldItemInteraction`)
- `AssemblyToolCheck.cs` / `AssemblyToolKind.cs` — shared tool and selected-hand resolver (world and HUD radial)
- `FrameAssembly.cs` / `AssemblyVisuals.cs` — machine frame host, persistence (`assemblyFrame`), examine, visuals seam
- `MachineTeardown.cs` — finished-machine teardown host
- `ItemAssembly.cs` — item-on-item host
- `AssemblyCircuitBoard.cs` / `AssemblyExamineKeys.cs` — circuit board parts examine and localization keys
- Editor: `AssemblyContentPrefabRecipes` (**SS3D → Assembly → Run Content Prefab Recipes**) runs `AssemblyExamineRecipe`, `AssemblyFrameRecipe`, `AssemblyItemRecipe`, `AssemblyMachineTeardownRecipe` and regenerates `Items.cs` (`Items.asset` only)

## Extension points

- **New machine:** add an `AssemblyBoardRecipe` row in `AssemblyRecipes.Boards`, wire `MaintenancePanel` + `MachineTeardown` in `AssemblyMachineTeardownRecipe`, add the board prefab in `AssemblyItemRecipe`, and add size/weight rows in `ItemSizeWeightTable`.
- **New hand recipe:** add `AssemblyStepRule` rows in `AssemblyRecipes.Steps` and attach `ItemAssembly` to intermediate item prefabs via `AssemblyItemRecipe`.
- **Stage visuals:** `AssemblyFrameRecipe` wires `Wires` (`FrameWired|FrameBoarded`) and `CircuitBoard` (`FrameBoarded`) on `AssemblyVisuals`; add `InstalledPart` entries (`(InstalledPart, Key, MinCount, Target)`) when individual part models arrive. `FrameAssembly.StateChanged` drives them on server, clients and late joiners.
- **Construction weld-apart veto:** `Assembly` implements `Construction`'s `IDeconstructGate` so `Construction` never imports `Assembly` (`SystemsFolderCycleTests`).

## Pitfalls

- **HUD radial passes `Hand` as `InteractionEvent.Source`, not the held `Item`:** checking `Source as Item` breaks item-on-item recipes from the inventory radial. Always resolve the held item through `AssemblyToolCheck.GetHeldItem` (reads the acting hand's `ItemInHand`).
- **Containers merge equal stacks (wiring cable vs board cable parts):** a microwave frame holds 5 wiring cables plus 2 cable parts as one 7-cable stack. Always count installed parts through `AssemblyRecipes.GetInstalledPartCount` (subtracts `BaseStoredCount`), never raw container stack counts, or crowbar reversal strips the frame's wiring.
- **Target-bound verbs under held construction tools/stacks stay yellow without `IHeldItemInteraction`:** `Crowbar` and `GlassSheet` carry `IOutlineSourceExtension`, making hover outlines tool-only. `AssemblyStepInteraction` implements `IHeldItemInteraction` so frames and machines light green.
- **Held target items fail `RangeCheck`:** colliders are disabled in hand, so `AssemblyStepInteraction` allows items held in either hand of the acting body via `AssemblyToolCheck.IsItemInActorHands` before falling back to `RangeCheck`.
- **Do not add fields to `Item.cs` for stack weight:** `Item.cs` is already over the 900-line class-size guardrail; per-stack fixed weight lives on the plain marker component `FixedStackWeight` read by `ItemWeight.WithContents`.
- **Namespace shadows `System.Reflection.Assembly` inside `SS3D.Systems.*`:** code in any sibling `SS3D.Systems.*` namespace must qualify `System.Reflection.Assembly` instead of bare `Assembly`.
- **EditMode calls to `IsServerInitialized` on unspawned `NetworkBehaviour` throw `NullReferenceException`:** guard server checks on `FrameAssembly` through `NetworkObject != null && NetworkObject.IsSpawned && IsServerInitialized` so EditMode examine/visuals tests work without a live network manager.
- **Regenerate `Items.asset` codegen alone, not all databases:** running `AssetDatabasesCodeGenerator.GenerateAssetDatabasesCode()` rewrites `Sounds.cs` and unrelated `ObjectAssetReference` assets; call `itemsDb.GenerateDatabaseCode()` directly on `Items.asset`.

## Tests

- EditMode: `AssemblyGraphTests` (graph reachability, reverses, unique node+input, branching boards, microwave cable release, lost race / refused placement spends nothing, spear chain, teardown gate), `AssemblyFrameAndConstructionTests` (girder vs frame priority, `ReplacesExisting` turf-only, builder facing, `FixedStackWeight`, spear profile, examine and visuals)
- PlayMode: `AssemblyScenarios` (`scenarios:Assembly` — full build loose/facing/bolt-gate/working cell charger/teardown/unwire/weld-apart, half-built frame destruction drop, `ObjectSetup` save/load with stack counts, makeshift spear on floor and in off-hand via `InteractInHand`); `ConstructionScenarios` (`scenarios:Construction` — walls and floors regression); `FirststationScenarios` (Zero skipped tiles/items on Firststation)
- Multiplayer: `mppm:assembly` (`Testing/multiplayer/mppm/assembly-{host,client}.txt` + `AssemblyAutomation` — remote client spear + boarded frame build, hidden stored items, disconnect/rejoin late-joiner state & examine replication, finish into `PowerCellCharger`)

## Depends on / Used by

- **Depends on:** [construction](construction.md) (`ConstructionTool`, `ConstructionApply`, `ConstructionToolAudio`, `IDeconstructGate`), [furniture](furniture.md) (`FloorBolts`, `Draggable`), [inventory](inventory.md) (`Item`, `AttachedContainer`, `ContainerContentsSetup`, `FixedStackWeight`), [tile](tile.md) (`TileSubSystem`, `PlacedTileObject`), [examine](examine.md), [interactions-framework](interactions-framework.md), `Engineering` (`MaintenancePanel`)
- **Used by:** no other runtime `Systems/*` folder (one-way dependency, G4 clean)

## Related docs

- Design: [construction.md](../../design/construction.md) §9a, [crafting.md](../../design/crafting.md) §2a
- Plan: [assembly-crafting.plan.md](../../plans/assembly-crafting.plan.md)
