> Code paths: Assets/Scripts/SS3D/Systems/Botany/
> Entry points: PlantTray, PlantCatalog, GrowthRules, GenomeRules, Biogenerator, SeedExtractor
> Status: partial
> Verified: 22ecb9035 — 2026-12-29

# Botany

## Overview

Crops in hydroponics trays, and the genes they pass on ([botany.md](../../design/botany.md)). The server steps each tray every 20 s with plain rules that know nothing of Unity objects; peers get one small struct per tray and draw from it. Every seed packet, piece of produce and graft carries a `SeedGenome`. Built: 28 species, tending, harvest, drift, mutation, cross-pollination, trait genes, grafting, the seed extractor, the biogenerator, the plant analyzer, the MegaSeed vendor, the Botanist and hydroponics on Firststation. Not built: what the design's §10 leaves out.

**A tray's liquids are its own vessel's** (`SubstanceContainer`), so what a plant drinks goes through the matter ledger. Water is the water; every other reagent in there counts as nutriment, up to 20 mL. `BasinLiquid` ([liquids](liquids.md)) draws it in the tray.

**A lamp is always there.** Each lens is its own mesh over an open socket, so `PlantTray` swaps its material (`PaletteEmission`, `PaletteLampOff`) and never hides it.

**What grows moves in `TrayGreenery`,** on each peer: it eases the plant from one look's height to the next, and scales ten tufts (`TrayWeeds.asset`, one mesh each) up and down one by one. It runs no frame while nothing moves, and for its first half second it shows everything as it stands, so a late joiner sees no sprouting.

**The plant bag is two components:** `GatherBag` ([disposal](disposal.md)), which the trash bag shares, and `PlantBag`, its `IGatherFilter`. `PlantBagContents` on the container keeps other things out by hand too.

**The machines' monitors** are material slots of their models: the extractor's slot 1 (`SeedExtractorScreen.mat`), the biogenerator's 2 and 3 (`BiogeneratorScreen.mat`, `BiogeneratorScreenSmall.mat`) ([rendering](rendering.md), `StationScreen.shader`). The loops are drawn in the UI bible (`gameplay/console-screens.js`: `seed-extractor`, `biogenerator`, `biogenerator-biomass`).

## Start here

- `TrayState.cs`: the server's record of one tray (age, health, weeds, pests, toxicity) and its lights
- `GrowthRules.cs`: one step of it, pure; `GenomeRules.cs`: drift, mutation, harvest, seeds, grafts and gene shears, pure
- `SeedGenome.cs`, `PlantTrait.cs`, `PlantTraits.cs`: the nine numbers, the genes, and which of them can be cut
- `PlantSpecies.cs`, `PlantCatalog.cs` (`Assets/Resources/PlantCatalog.asset`): one asset a crop in `Assets/Content/Data/Botany/`; a species' network id is its place in the catalog plus one, so only ever append
- `TrayChemistry.cs`: what each reagent does in a tray, resolved once per registry
- `PlantTray.cs`: the server adapter, the synced `TrayView`, and the lights; `TrayGreenery.cs`: the plant and the weeds; `TrayVerbs.cs`: everything a hand does at it, on `TrayWorkVerb` (takes a moment) or `BotanyVerb` (at once)
- `SeedPacket.cs`, `Produce.cs`, `PlantGraft.cs`: the items (`IGenomeCarrier`); `PlantBag.cs`; `PlantGlow.cs`: the light a glowing gene gives, `ItemGlow.cs`: off while its item is stored or its holder is stowed (`BodyLight`)
- `SeedExtractor.cs`, `SeedStore.cs` (its piles, pure; kept on the server as genomes, not items), `Biogenerator.cs` (a [chemistry](chemistry.md) `VesselMachine`), `BiogeneratorRules.cs`
- Panels: `UI/MachineInterface/BiogeneratorInterfaceController.cs`, `SeedExtractorInterfaceController.cs`, `PlantAnalyzerInterfaceController.cs`, opened on a target by `PlantScanInteraction`

## Extension points

- **A new crop:** a `PlantSpecies` asset with its growing looks, ripe and dead looks, produce and packet prefabs; append it to the catalog. Put `EdibleItemExtension`, `Produce` and a `SubstanceContainer` on the produce. Then its rows in `ItemSizeWeightTable` and `AudioContentPrefabRecipes`, and the design's §4 table. Wild ones (`Wild`) are what weeds can turn into.
- **A new gene:** a `PlantTrait` flag, its name in `PlantTraits`, and its effect in the rules or in `Produce`. The analyzer and gene shears list it by themselves.
- **A new fertiliser:** its entry in `TrayChemistry`; for the biogenerator to make it, a row in `BiogeneratorRules.Products`.
- **Testing by hand:** no console command; in a test call `PlantTray.ServerStep`.

## Pitfalls

- **`HydroponicsTray.fbx` has wrong mesh bounds:** they reach 0.3 m under the model, but its vertices start at 0. Place things by the vertices. The model, the lenses and the plants all share the tray's origin, on the floor.
- **Nothing here may use `ActionMessages`:** it adds a folder cycle (`SystemsFolderCycleTests`). Lines go through `BotanyLines` and `INarratedInteraction`. So does anything that uses it, `Furniture` included, which is why `PlantBag` is no subclass of `GatherBag`.
- **A vendor row takes the map item, not the item reference:** `VendingMachineController` products are `ItemObjectSo` from `Data/TileMap/Resources/Items`. An `ObjectAssetReference` of the same name leaves the row empty with no error, and the vendor sells "Unknown".
- **Item size and glow go through `Item`:** picking an item up or putting it down gives it back its rest scale, so `Produce` sets that (`SetRestScale`), not the transform's. Storing an item hides its renderers and leaves its lights on, so `ItemGlow` puts produce's out.
- **A graft placed from the map editor has no genes:** only `ServerSet` gives it some, and the tray's verbs are offered only for one that has them.
- **Growing trays aren't saved:** a map save keeps the tray, not the plant or its liquids' changes (design §10).
- **A tray without power is a dark one:** its plant loses health, so a test tray needs the room's APC or it dies.

- **Seeds in an extractor go with it:** they are not saved with a map, and a destroyed machine doesn't drop them.
- **The art's monitors have no texture coordinates:** `SeedProcessorV2.blend` and `Biogenerator.blend` put the whole glass on one palette cell, so a fresh export needs its emission faces unwrapped flat from the front, or the screen is one colour.

## Tests

- EditMode: `BotanyRulesTests` (every growth and genetics rule), `BotanyContentTests` (each species' looks, produce, packet and reagents), `BotanyMachineTests` (extractor, biogenerator, panels' snapshots, vendor, the tray's foot, lenses and water).
- PlayMode `BotanyScenarios` (`scenarios:Botany`): water, feed, plant, grow, harvest, extract and grind by hand on the real prefabs.

## Depends on / Used by

- **Depends on:** [substances](substances.md) (vessels, ledger, registry), [chemistry](chemistry.md) (`VesselMachine`), [inventory](inventory.md) (items, hands), [electricity](electricity.md) (`PowerGate`), [interactions-framework](interactions-framework.md), [hunger](hunger.md) (`IBiteListener`: eating produce feeds its reagents)
- **Used by:** [machine-interface](machine-interface.md) (three panels), the Botanist ([gamemodes-roles-traits](gamemodes-roles-traits.md))

## Related docs

- Design: [botany.md](../../design/botany.md); plan: [botany.plan.md](../../archive/plans/botany.plan.md)
- [INDEX.md](../INDEX.md)
