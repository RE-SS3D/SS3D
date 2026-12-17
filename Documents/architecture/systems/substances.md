> Code paths: Assets/Scripts/SS3D/Systems/Substances/
> Entry points: SubstancesSubSystem, SubstanceContainer, DrinkableContainer, ReactionResolver, TransferSubstanceInteraction, PourSubstanceInteraction
> Status: partial
> Verified: db619de3b — 2026-12-15

# Substances

## Overview

Every substance in the game, gases included, as one `ReagentRegistry` ([matter model](../2026-12_matter-model.md) phase 1), and volume-first liquid vessels with networked mixture entries, pour-triggered fixed-ratio reactions, and container heat in real joules that trades with the cell's air (matter model phase 2). Clean-slate rewrite per [substances-foundation](../../archive/architecture/2026-07_substances-foundation.md). A reagent also says how it lies on a floor ([liquids](liquids.md)), its heat capacity per phase and latent heats, and, for one atmos carries, its gas form (`ReagentGasForm`: look, panel symbol and colour, toxic flag). At runtime and on the wire a reagent is its `ushort` registry index (`MixtureEntry.Reagent`); string ids are for authoring (`AuthoredMixtureEntry`, recipes) and saves. Clients and server compare the registry's `ContentHash` when they connect. Chemistry gameplay (analyzer knowledge, bloodstream, machines) is deferred to MVP2.

## Start here

- `Assets/Scripts/SS3D/Systems/Substances/SubstancesSubSystem.cs` — registry + resolver + container heat: `TickContainerHeat`, which atmos calls after its tick, steps the awake containers and checks a fifth of the sleeping ones
- `Assets/Scripts/SS3D/Systems/Substances/SubstanceContainer.cs` — SyncList mixture; server-only `InitialMixture` seed; `Take(ml)` hands out what it removes. `_poursByHand` off leaves out Pour and Transfer, for something that holds liquid but isn't a vessel (the mop). `_startsSealed` locks it once it is filled (the soda cans): while `Locked`, which is synced, nothing is added, poured, transferred, scooped, thrown out or spilt, until `SetLocked(false)`. Server heat in joules (`HeatJoules`, `HeatCapacity`), synced as `TemperatureKelvin`; `Add(reagent, ml, kelvin)` brings the liquid's own heat, the two-argument `Add` comes in at the air's temperature. Its hazards act on the air (`RaiseHazard`)
- `Assets/Scripts/SS3D/Systems/Substances/DrinkableContainer.cs` — a container drunk from by hand (the soda cans on `SodaCanGeneric`, the mug, the bucket, the handheld gas tanks; not the fuel and water tanks, which are furniture, nor the mop): to the hand holding it, **Open** while sealed (`Interactions/OpenContainerInteraction.cs`), then **Drink** (`Interactions/DrinkInteraction.cs`), which puts `_sipMl` (50 mL), no more than the stomach has room for, into the body's stomach (`BodyReagents.ServerIngest`, [health](health.md)). Both run on E and from the item's menu, Help intent only. The server applies them when the clip shows them (0.9 s and 1 s, `InteractionAnimation`); the clip is the item's own or its kind's (`ItemActionClips`, [entities](entities.md)). Whether it is open is not saved: a spawned can is full and sealed
- `Assets/Scripts/SS3D/Systems/Substances/ContainerHeat.cs` — pure heat math: contents' and vessel's heat capacity, conductance, the exact two-body exchange step
- `Assets/Scripts/SS3D/Systems/Substances/LiquidSurface.cs` — the liquid seen in an open container: a disc that rises as it fills, in the mix's colour (the bucket)
- `Assets/Scripts/SS3D/Systems/Substances/ReagentDefinition.cs` / `ReagentRegistry.cs` — the one substance record and registry: index ↔ id (`IndexOf`, `Get(ushort)`, `IdOf`), gas indices (`Gases`, `GetGas`, `TryGetGasIndex`) and `ContentHash`
- `Assets/Scripts/SS3D/Systems/Substances/ReagentBodyEffect.cs` — what a reagent in the blood does: a `BodyPool` (toxin, oxygen debt, blood) moved per mL a second; read with `MetabolismRate` (share cleared a second) and `OverdoseThresholdMl` by [health](health.md)'s `BodyChemistry`
- `Assets/Scripts/SS3D/Systems/Substances/ReagentGasForm.cs` / `GasVisualProfile.cs` — a reagent's gas form and its look in the atmos passes
- `Assets/Scripts/SS3D/Systems/Substances/MixtureEntry.cs` — `MixtureEntry` (index + mL, runtime and SyncList) and `AuthoredMixtureEntry` (string id + mL, prefabs)
- `Assets/Scripts/SS3D/Systems/Substances/ReagentContentHash.cs` — gives `ProtocolVersion.ContentHashSource` the hub prefab's registry hash
- `Assets/Scripts/SS3D/Systems/Substances/ICellAir.cs` — the cell's air as a container sees it: temperature and heat capacity, heat in and out (real J), gas in, flame; atmos fills `SubstancesSubSystem.CellAir` once up (`AtmosCellAir`, which converts heat to atmos's scale)
- `Assets/Scripts/SS3D/Systems/Substances/FloorLiquidTraits.cs` — a reagent's look and behaviour on a floor (`ReagentDefinition.Floor`); read by [liquids](liquids.md)
- `Assets/Scripts/SS3D/Systems/Substances/ReagentIds.cs` — ids that code names (blood, water, vomit, urine, feces, welding_fuel, oil)
- `Assets/Scripts/SS3D/Systems/Substances/ReactionResolver.cs` — recipes and incompatible pairs compiled to indices when built; indexed match / near-miss / incompatible. A match returns `EnergyJoules` (the recipe's `EnergyPerMole` times the moles of ingredients used); a near miss on temperature alone sets `AwaitsTemperature`
- `Assets/Scripts/SS3D/Systems/Substances/Interactions/TransferSubstanceInteraction.cs` — Tier 2 armed transfer
- `Assets/Scripts/SS3D/Systems/Substances/Interactions/PourSubstanceInteraction.cs` — Tier 3 Combine pour
- `Assets/Scripts/SS3D/Systems/Substances/SubstanceContainerExaminable.cs` — free properties only (color / approx volume / temp band)
- `Assets/Content/Systems/Substances/CoreReagentRegistry.asset` — core reagents + vertical-slice recipes
- Editor: `SS3D/Substances/Run Content Prefab Recipes` (`SubstancesContentPrefabRecipes`) runs `SubstancesContentPrefabSetup` and `HumanSubstanceContainerStrip`; `ReagentRegistryGenerator` has no menu item (called from batch or the recipes)

## Extension points

- Add reagents/recipes via `ReagentRegistryGenerator` / registry asset; the hub's `SubstancesSubSystem` and `AtmosSubSystem` both hold `CoreReagentRegistry`. Set **Floor** on the asset too, or it pools like water in its own colour; the generator writes the reagent fields and gas forms and leaves **Floor** alone.
- A new gas: a reagent with its gas form enabled. It takes the next gas index after the core four; atmos's arrays, panels, scrubbers and map editor pick it up. Adding or reordering reagents changes the content hash, so old clients are refused.
- Code that holds an id string (`ReagentIds`) adds through `SubstanceContainer.Add(string, …)`, which resolves it; hot or networked paths keep the `ushort`.
- Hazards: gas release, ignition and flash-freeze act on the air through `ICellAir` inside `SubstanceContainer.RaiseHazard`; the static `SubstanceContainer.HazardOccurred` fires after for other systems (structural damage's `ContainerBlast` turns `SmallBlast` into a blast, and `LiquidContainerDamageLink` detonates a flammable storage tank on its own `Ignition` hazard even when no atmos cell air is present). Foam has no consumer yet.
- Prefab consumers: register on `SubstancesContentPrefabSetup` / Human strip on `HumanPrefabRecipes`.

## Pitfalls

- **GC on mixture views:** do not call `List.AsReadOnly()` per hot read — container caches the view; mutators use `_working` / `_entries` directly.
- **Never seed `InitialMixture` from Unity `Start` on clients:** SyncVar/SyncList writes must be server-only (`OnStartServer`). Pure clients writing fail the smoke denylist.
- **Never save a reagent index:** saves keep string ids, as an index moves when the registry is reordered. Gas marker fractions are saved by slot with the payload's `gasIds` beside them (`SavedGasMarkerChunkPayload.RecordsFor`).
- **Substances doesn't reach into atmos or tile:** atmos depends on the registry, so a `using SS3D.Systems.Atmospherics` here adds a Systems folder cycle (G4, `SystemsFolderCycleTests`). Go through `ICellAir` or a seam like it.
- **Heat is real joules here, tuned units in atmos:** never post container heat to a cell except through `ICellAir`, which converts (matter model Decision 31). A recipe's energy is per mole of ingredients, so changing its ingredients' mL per mole or heat capacity changes how much it warms.
- **Change a container's contents through its methods:** each one keeps the heat in step (what leaves takes its share, what comes in brings its own); writing the SyncList directly leaves the heat capacity stale.
- **A recipe naming a reagent the registry lacks never reacts:** the resolver skips it with a warning when built, instead of failing on every pour.
- **Namespace is `SS3D.Systems.Substances`** (folder under `Systems/Substances/`). Legacy `SS3D.Substances` enum/SO stack is gone.

## Tests

- EditMode: `SubstanceContainerTests` (capacity, proportional removal, exact recipe yield and energy, heat-gated near-miss awaiting temperature, incompatible-pair hazard).
- EditMode `MatterContainerHeatTests` (phase 2): the same reaction warms a vial more than a beaker; a hot mug warms its cell by what it loses, in atmos's units at the air scale; the exchange never overshoots; a vacuum cell takes no heat; an exotherm passes the flash point and the flame ignites a plasma cell; gas release and flash-freeze on a cell. Networked transfer/pour interactions have no automated coverage.
- EditMode `MatterBaselineContainerTests` ([matter model](../2026-12_matter-model.md) phase 0): every reagent's molar mass, mL a mole and boiling, freezing and flash points, and what the two real recipes do to a 100 mL batch (+5 K and +40 K over the batch's own heat capacity, 100 mL out, the cold near miss releasing gas).
- EditMode `DrinkableContainerTests`: the soda cans start sealed and carry `DrinkableContainer` and `Spillable`, the mug, bucket and gas tanks carry `DrinkableContainer`, the shared and own clip names, and when the effect lands. Opening, drinking and replication have no automated coverage.
- EditMode `MatterRegistryTests` (phase 1): the core gases in their atmos slots with the old gas table's numbers and looks, heat for every phase, index round-trip, the content hash, floor kinds after a reorder, gas marker saves by id. `TestReagentRegistry` builds a throwaway registry for mixture tests.

## Depends on / Used by

- **Depends on:** [interactions-framework](interactions-framework.md), [inventory](inventory.md), [examine](examine.md), [health](health.md) (`BodyReagents`, what is drunk), [networking-session](networking-session.md) (the content hash)
- **Used by:** mug/soda/tank prefabs; [cleaning](cleaning.md) (the mop, bucket and sink); [liquids](liquids.md) (floor traits, pouring a container out); chemistry gameplay (deferred MVP2). [atmospherics](atmospherics.md) (its gases are reagents; it provides `ICellAir` and calls the container heat step); [structural destruction explosives](structural-destruction-explosives.md) (a container's small blast). Health blood is `SystemicPools`, not this container.

## Related docs

- Effort: [2026-12_matter-model.md](../2026-12_matter-model.md) — in progress
- Effort: [2026-07_substances-foundation.md](../../archive/architecture/2026-07_substances-foundation.md) — shipped
- Plan: [substances_foundation_implementation.plan.md](../../archive/plans/substances_foundation_implementation.plan.md)
- Design (read-only): [Documents/design/chemistry.md](../../design/chemistry.md)
