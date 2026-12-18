> Code paths: Assets/Scripts/SS3D/Systems/Construction/ (editor recipes in Editor/ and Editor/Content/)
> Entry points: TileAssemblyHost, ConstructionRecipes, ConstructionPlacementSubSystem, ConstructionApply, ConstructionFloorTiles
> Status: partial
> Verified: 29d6743e7 — 2026-12-14

# Construction

## Overview

Crew repair and rebuild with a welder, a crowbar and stacks of steel sheets, glass sheets and floor tiles ([construction.md](../../design/construction.md) §2–§11). Every construction step lives in the single unified [assembly](assembly.md) recipe graph (`AssemblyRecipes.Steps`), runs through `AssemblyEngine`, and is presented by `AssemblyStepInteraction` via `TileAssemblyHost`. `ConstructionRecipes` is a thin typed lookup over `AssemblyRecipes.Steps` (no duplicated rule table). Almost every step is a target-bound `AssemblyStepInteraction` offered by the held item's `ConstructionTool` or `ConstructionMaterial` marker:

- **On an object:** weld or repair, plate or glaze a girder, weld seams, cut seams, pull a plate, lift a pane, dismantle a girder/window frame, pry a floor tile.
- **On the cell under the hovered floor or plating** (`AssemblyStepRule.ActsOnCell`): "Construct girder" (plain click, priority 35), "Build machine frame" (radial second choice, priority 34, faces builder, places loose `AssemblyFrame` on `FurnitureBase`), "Lay floor tile", "Clear wreckage".
- **Machine frame weld-apart:** `ConstructionWeldMachineFrame` lives directly on `AssemblyNodes.FrameEmpty` (`RequiresUnanchored`, `RequiresEmptyStorage`), handled by `FrameAssembly` itself in [assembly](assembly.md).
- **Hull holes only** (`IsCellAction`): an empty cell has nothing to hover, so `ConstructionPlacementSubSystem` shows a plating ghost and runs the step through its own ServerRpc, timer, and `AssemblyEngine.TryExecute(TileAssemblyHost.ForCell(...))`.

Wall stages are tile identity, not per-object state: `SteelGirder` → `SteelGirderPlated` → `SteelWall`, or girder → `SteelWindow`. A step replaces the tile, so stages sync, save and reach late joiners. On a map tagged `experimental_walls` ([tile](tile.md) dual-grid walls) the ladder ends in `DualGridSteelWall` / `DualGridSteelWindow` instead (`ConstructionApply.ResultNameFor` → `ExperimentalWallRules.ForMap`), and the deconstruction steps take those under their classic names (`ExperimentalWallRules.ClassicFor`). The reinforced dual-grid walls are refused like the classic ones, and the experimental glass panel is listed in `NotDeconstructible`. A dual-grid window whose glass broke stands as its empty frame (`WindowFrameRules`): glass sheets glaze it back into the window (`GlazeFrame`, the girder's cost and time) and a welder dismantles it for two steel sheets (`DismantleFrame`). The reinforced frame takes no glass, since no step builds a reinforced window; a welder cuts it away in 20 s instead (`DismantleFrameReinforced`, the one step on a reinforced tile, owner 2026-12-06), so the breach it leaves can be sealed. A stage step carries the wall's setup (`ObjectSetup.Capture`) into the next stage, so a panelled frame keeps its panels when glazed; the steps that would drop panelling refuse panelled walls instead. Materials are checked at start and spent only at completion; a cancelled step costs time, never sheets. Each laid floor has its own tile item (`ConstructionFloorTiles`): prying returns the floor's kind, and that kind lays the same floor back. Floors with no tile item refuse the crowbar.

**Wall panelling** (`WallPanels`) is the one per-object layer: the 2021 classic wall panels on any side of a plain wall or window that faces a room. Use a floor tile on the side (grey for metal, dark, white for light, wood; split metal, dark or light from the radial menu) and a crowbar used on the wall from any side pries one off and hands its tile back: the clicked face first, then any other panelled one, including a side a neighbouring wall has since covered (`WallPanels.PrySide`). One tile covers what one panel wraps: a straight face, both faces of an outside corner, the three of a wall end, the four of a pillar (wood has no split). The pieces follow the wall's shape (ported from Deluxe's WallTrim): the wall's `TileAdjacencyView` tells `IAdjacencyViewListener`s after every reshape, and the pieces are rebuilt as children of the wall, stretched from the classic 2.07 m to RE:SS3D's height, or left at classic height when the player picks Classic walls (the holder follows `ClassicWallHeight.Changed`). An inside corner gets a filler piece when the wall either arm joins is panelled facing into it. Sides are one SyncVar (a byte each) and saved as the wall's setup (`IPersistentSetup`). A panelled wall or window refuses deconstruction until the panelling is off, and examine says so. Reinforced walls take no panels (their ribs stand proud of a panel). Wall mounts carry a `WallMountStandoff`: a mount on a panelled side stands out by the panel's depth (9.5 cm) and goes back when it's pried off, placed from the tile's centre so server, clients and a mount's NetworkTransform agree; `WallPanels` tells the mounts on its tile whenever its sides change. On a dual-grid wall the mount also comes in to the thinner face and a light comes down to classic height ([tile](tile.md), dual-grid walls). Meshes: `WallPanels.fbx` (metal) and `WoodWallPanels.fbx` (wood, from `wood planks.blend`; the left window end post is the right one mirrored) → `WallPanelPieces` asset, both set up by `WallPanelRecipe.SetupAll`. The map editor fits and strips panels face by face from Upper › Wall Panels (see [tile](tile.md)); its preview draws through `WallPanels.SetPreview`, reached as Tile's `IWallPanelSides` (the `WallPanelKind` enum and the walls by cell live in Tile's `WallPanelSides`, so the map editor needs nothing from Construction) without touching the synced sides. On the experimental dual-grid walls the same component draws no pieces: it hands a panel key to the wall, which merges shells cut from its own kit (see [tile](tile.md), Dual-grid walls).

Feedback: a UI Toolkit progress ring on every delayed interaction (`DelayedProgressRingSubSystem`, [interactions-runtime](interactions-runtime.md)) with a cancel reason; the hover outline, green only for what the held tool or stack can do ([interactions-runtime](interactions-runtime.md)); floor work kneels and wall work holds a two-handed loop for the step's timer ([entities](entities.md)); stack counts on the HUD hand and gear slots ([inventory](inventory.md)). Design deviations: [construction-mvp1](../2026-11_construction-mvp1.md) "Deviations from design".

## Start here

- `TileAssemblyHost.cs`: `ITileAssemblyHost` adapter feeding placed tiles and hull-hole cells into `AssemblyEngine` and `AssemblyStepInteraction`
- `ConstructionRecipes.cs`: `ConstructionStep` enum, typed lookup into `AssemblyRecipes.Steps`, and `NotDeconstructible` wall coverage notes
- `ConstructionObjectRules.cs`: which placed object a tile step acts on, and `CellFailure` for blocked cell steps
- `ConstructionCellRules.cs`: cell shape and validity (hull hole, bare plating, clear floor, wreckage), shared client/server
- `ConstructionInteractions.cs`: discovers `AssemblyStepInteraction`s via `TileAssemblyHost` for tools, materials, and hover outlines
- `ConstructionApply.cs`: server tile mutation helpers (`TryApplyCell`, `TryApplyObject`, `Repair`, `GiveReturns`, `ResultNameFor`, `ReturnNameFor`)
- `ConstructionPlacementSubSystem.cs`: hull-hole ghost (`ConstructionGhostPresenter`), cell ServerRpc and timer, work-cue RPCs (`.Cues.cs`, registered onto `AssemblyToolAudio`); client presentation in `ConstructionWorkCuePlayer` and `ConstructionWorkVfx` (rising `CollapseDust` smoke, `DebrisSpriteVfx` material particles, and `RendererHiding.Reason.InUse` consumable hiding while keeping tools visible)
- `ConstructionFloorTiles.cs`: floor ↔ tile item kinds and `NotPryable`
- `ConstructionTool.cs`, `ConstructionMaterial.cs`, `ConstructionInput.cs`: held-item markers
- `WallPanels.cs`, `WallPanelPieces.cs`: wall panelling (fit, pry, pieces per wall shape); editor `WallPanelRecipe`
- Editor: `ConstructionContentPrefabRecipes` (menu **SS3D → Construction → Run Content Prefab Recipes**) runs `ConstructionItemRecipe`, `ConstructionHubRecipe`, `GirderStageRecipe`, `FloorTileItemRecipe`, `ConstructionReinforcedRecipe`

## Extension points

- **New step:** add an `AssemblyStepRule` row in `AssemblyRecipes.Steps` (and a `ConstructionStep` entry in `ConstructionRecipes` if needed by cell RPCs). Map its generic name to a clip in `InteractionAnimation.ChooseClip` (floor work `Kneel`, wall work `WallWork`); `ConstructionRecipesTests.EveryRule_HasABodyAnimation` enforces it.
- **New floor tile:** add a `Kinds` row (and run the recipes menu to build the item) or a `NotPryable` row with a reason. **New wall tile:** a deconstruction rule, `TileObjectSo.reinforced`, or a `NotDeconstructible` row. `ConstructionCoverageTests` fails until one is done.
- **New tool or material:** a `ConstructionInput` value plus the marker's kind; markers are added by `ConstructionItemRecipe`, never by hand on the prefab.
- **Stage prefabs:** built by `GirderStageRecipe` from the girder, never edited as YAML.
- **A system that `Assembly` depends on and needs its tool sounds or item spawner** (disposal building does): use `ConstructionToolAudio` and `ConstructionDrops`, the forwarding facades, so it adds no folder cycle; ask what a hand holds through `HeldItems` and `ConstructionTool.Is`.

## Pitfalls

- **Catalog names are reference names, not asset file names.** `GenericObjectSo.NameString` is the prefab's `ObjectAssetReference` name: the carpet floor is `FancyCarpetRed`, dirt is `TileDirt1`, the grey floor's asset is `TIleGrey` but its name is `TileGrey`. A table keyed on file names silently matches nothing; `ConstructionCoverageTests` catches floors and walls.
- **Stage prefabs contain only the meshes they show.** A disabled child layer is one more renderer for FishNet's host cache and the map editor's bulk writers to get wrong.
- **A non-airtight wall must also clear its edges.** Atmos flow reads `BlockedEdges`, so a girder gets `BlockedEdges = 0`, not only `IsAirtight = false`; `TileUnderfloorVisibility` treats only airtight walls as covering, or plating disappears under an open girder.
- **The ladder names the classic walls.** A map tagged `experimental_walls` refuses `SteelWall` and `SteelWindow` (`WallSetNotForThisMap`), so a step that read `rule.ResultName` directly welded for its full time there and built nothing. Resolve a result through `ConstructionApply.ResultNameFor`, and match a named target through `ExperimentalWallRules.ClassicFor`. `ConstructionLadderTests.EveryResult_IsBuildableOnBothWallSets` guards the results.
- **Wreckage is not a target.** It has no collider or `Selectable`; "Clear wreckage" is offered on the plating or floor under it, and placement goes through `TileSubSystem.KeepWreckage()` so construction does not delete it (the Map Editor still does).
- **Area ids do not replicate.** The hull-hole ghost reads green over open space on a client; the server refuses "Outside the station" and the label shows it briefly.
- **Turf-only replacement on `ClearFloor`:** `ConstructionCellRules.ReplacesExisting` must check `rule.Layer == TileLayer.Turf`, or a `FurnitureBase` rule (`BuildMachineFrame`) on a floored cell would set `replaceExisting: true` and overwrite existing furniture.
- **Pulled furniture returns:** a loose placed object stays registered on its old tile cell until bolted; `ConstructionApply.TryApplyObject` clears at `GridWorld(target)` but drops returns at `target.transform.position`.

## Tests

- EditMode: `ConstructionRecipesTests` (every name resolves, prefabs match recipes, every rule has a clip), `ConstructionCoverageTests` (floors, tile items, walls), `ConstructionFloorHullTests`, `ConstructionLadderTests`, `ConstructionDeconstructionTests`
- PlayMode: `scenarios:Construction` (`ConstructionScenarios`): weld cracked plating and re-tile, patch a hull hole in magboots and hold air, clear wreckage and rebuild a wall that blocks air
- Outstanding: a separate-client multiplayer check of the ghost, ring, cancel reasons, stage swaps, wreckage and work poses

## Depends on / Used by

Depends on [assembly](assembly.md) (unified recipe graph, `AssemblyEngine`, `AssemblyStepInteraction`, `AssemblyToolAudio`), [tile](tile.md) (placement, `BuildChecker`, `TileObjectSo.airtight` / `blocksVision` / `reinforced`, wreckage), [structural-destruction](structural-destruction.md) (integrity stages, repair to Intact), [interactions-framework](interactions-framework.md) and [interactions-runtime](interactions-runtime.md) (delayed interactions, cancel reasons, outline), [inventory](inventory.md) (stacks, `Item.TryConsume`), [atmospherics](atmospherics.md) (re-seal through the tile observer), [entities](entities.md) (held work poses). Used by the M8 hull patch and M10 in [mvp1-nuke-ops](../../milestones/mvp1-nuke-ops.md).

## Related docs

- Design: [construction.md](../../design/construction.md), [explosives-destruction.md](../../design/explosives-destruction.md) §3
- Effort: [construction-mvp1](../2026-11_construction-mvp1.md)
