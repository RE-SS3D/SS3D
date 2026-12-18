> Code paths: Assets/Scripts/SS3D/Systems/Substances/
> Entry points: SubstancesSubSystem, MatterLedger, SubstanceContainer, ReactionResolver, PourIntoInteraction, FillFromInteraction, DrinkInteraction
> Status: partial
> Verified: e1aee56e4 — 2026-12-15

# Substances

## Overview

Every substance in the game, gases included, as one `ReagentRegistry` ([matter model](../2026-12_matter-model.md) phase 1), and volume-first liquid vessels with networked mixture entries, pour-triggered fixed-ratio reactions, and container heat in real joules that trades with the cell's air (matter model phase 2). Clean-slate rewrite per [substances-foundation](../../archive/architecture/2026-07_substances-foundation.md). A reagent also says how it lies on a floor ([liquids](liquids.md)), its heat capacity per phase and latent heats, and, for one atmos carries, its gas form (`ReagentGasForm`: look, panel symbol and colour, toxic flag). At runtime and on the wire a reagent is its `ushort` registry index (`MixtureEntry.Reagent`); string ids are for authoring (`AuthoredMixtureEntry`, recipes) and saves. Clients and server compare the registry's `ContentHash` when they connect. Matter moves between reservoirs (cell air, floor, containers, bodies, pipes, canisters, tanks) only through the exchange ledger (`MatterLedger`, matter model phase 5): a site is a `MatterSite` (a reservoir kind and index, or an External account: space, structure, metabolism, fire, admin, supply), a move is `TransferNow` or a posted transfer the exchange stage grants, and every mole and joule leaving or entering the world is booked to an account. Phase changes (`MatterPhase`: drying, boiling with its latent heat, saturation) are its rules too. Chemistry gameplay (analyzer knowledge, bloodstream, machines) is deferred to MVP2.

## Start here

- `Assets/Scripts/SS3D/Systems/Substances/SubstancesSubSystem.cs` — registry, resolver, the ledger and the exchange stage (`RunExchange`: containers' heat post, `ExchangePosting`, `Exchange`, `ExchangeGranted`); holds `CellAir` and `CellFloor`, the seams atmos and liquids fill
- `Assets/Scripts/SS3D/Systems/Substances/Ledger/MatterLedger.cs` — the exchange ledger: `TransferNow`, `HeatNow`, `Post`/`PostHeatLink`/`PostHeat` with `Granted`, accounts (`AccountMoles`, `AccountJoules`), `Census`; `MatterSite.cs` the site and account ids
- `Assets/Scripts/SS3D/Systems/Substances/Ledger/IMatterReservoirs.cs` / `IMatterHolder.cs` — a reservoir kind as the ledger sees it (moles of an index and joules); `ContainerReservoirs`, `MatterHolderReservoirs` (canisters, tanks, body sites register here)
- `Assets/Scripts/SS3D/Systems/Substances/Ledger/MatterAudit.cs` / `MatterAuditTurns.cs` — the run-time census around atmos's tick, the floor step, the exchange and the reactions stage, each every 5 s; `MatterReservoirAttribute.cs` the SS3D0011 marks
- `Assets/Scripts/SS3D/Systems/Substances/RecipeDefinition.cs` / `RecipeTable.cs` / `ReactionRate.cs` — every reaction in the game: a recipe is a batch as written (mL or moles, joules a batch), instant or by rate, and where it runs; the table compiles them once, and the rate law is shared by atmos's Burst job and the managed places
- `Assets/Scripts/SS3D/Systems/Substances/Ledger/GasReactionStage.cs` — the gas recipes in pipe networks, canisters and tanks (`IReactiveReservoirs`), on `MatterTick.Reactions`; `MatterLedger.React` runs a recipe, `Converted` books one a reservoir ran on its own contents
- `Assets/Scripts/SS3D/Systems/Substances/MatterPhase.cs` — drying, boiling (`BoilMoles`, `Boil`), `SaturationMoles`; `ICellFloor.cs` the floor under the air (condensation); `IMatterStowable.cs` whether a container is packed away (no boiling off)
- `Assets/Scripts/SS3D/Systems/Substances/SubstanceContainer.cs` — SyncList mixture; server-only `InitialMixture` seed. Every change goes through the ledger: `Add(from, reagent, ml, kelvin)` and `Remove(to, …)` against an account, `TransferVolume` to another container and `TransferToSite` to another reservoir (a drink to a stomach) move only what pours (`LooseVolumeMl`: above its freezing point), `RemoveVolume`/`Empty` to an account. `BatchPut` holds the sync, the change event and the reaction until the scope closes, so a pour of several reagents is judged as one mix. Authored per vessel: `_poursByHand` (off leaves out the hand verbs: the mop), `_refillable` and `_drainable` (`CanTakeIn`, `CanGiveOut`, both needing it open), `_startsOpen` (synced `IsOpen`; a sealed can opens for good with `ServerOpen`, and doesn't boil off till then), `_drinkGulpMl`, and the pour amounts `_transferStepsMl` with `_defaultStepIndex` (synced `StepIndex`, `TransferAmountMl`; `PourSteps` the pure stepping and labels). `ServerPoured` fires after a hand pour, for the slosh ([liquids](liquids.md)). Server heat in joules, synced as `TemperatureKelvin`. Its hazards act on the air (`RaiseHazard`)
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
- `Assets/Scripts/SS3D/Systems/Substances/ReactionResolver.cs` — what a container's mix does, over the table's container rows: match / near-miss / incompatible, against the whole mix (its catalyst aside). A match returns its row and batches; a near miss on temperature alone sets `AwaitsTemperature`
- `Assets/Scripts/SS3D/Systems/Substances/Interactions/PourIntoInteraction.cs` — the held vessel's amount into the clicked one (a click); `FillFromInteraction.cs` the clicked one's into the held (menu only). Each says how much went, or why nothing did (`PourLines`: full, sealed, frozen)
- `Assets/Scripts/SS3D/Systems/Substances/Interactions/DrinkInteraction.cs` — `DrinkInteraction` (a gulp into the actor's stomach through `IIngestor`, which [health](health.md)'s `BodyReagents` implements) and `OpenSealInteraction`; `HeldVessel.cs` finds the held vessel for these
- `Assets/Scripts/SS3D/Systems/Substances/Interactions/PourAmountInteractions.cs` — the pour amount: `SetPourAmountInteraction` (one per step, in the Amount category of the wheel and the item row), `StepPourAmountInteraction` (the use key's next step on any vessel with more than one amount; Drink sits below it, so the use key drinks only from an opened can) and `KeyStepPourAmountInteraction` (the two pour amount keys, [inputs](inputs.md)); each says the new amount
- `Assets/Scripts/SS3D/Systems/Substances/SubstanceContainerExaminable.cs` — free properties only: colour, how full in words (`FillBand`), temperature band, how much it pours at a time
- `Assets/Content/Systems/Substances/CoreReagentRegistry.asset` — core reagents + vertical-slice recipes
- Editor: `SS3D/Substances/Run Content Prefab Recipes` (`SubstancesContentPrefabRecipes`) runs `SubstancesContentPrefabSetup` and `HumanSubstanceContainerStrip`; `ReagentRegistryGenerator` has no menu item (called from batch or the recipes)

## Extension points

- Add reagents/recipes via `ReagentRegistryGenerator` / registry asset; the hub's `SubstancesSubSystem` and `AtmosSubSystem` both hold `CoreReagentRegistry`. Set **Floor** on the asset too, or it pools like water in its own colour; the generator writes the reagent fields and gas forms and leaves **Floor** alone.
- A new gas: a reagent with its gas form enabled. It takes the next gas index after the core four; atmos's arrays, panels, scrubbers and map editor pick it up. Adding or reordering reagents changes the content hash, so old clients are refused.
- Code that holds an id string (`ReagentIds`) resolves it once at a `[ReagentIdBoundary]` (SS3D0010) and keeps the `ushort`; gameplay uses `CoreReagents`.
- A new reservoir: implement `IMatterReservoirs` (a kind) or `IMatterHolder` (one site, through `MatterHolderReservoirs`) including `Total` for the census, mark the type `[MatterReservoir]` and its mutators `[SingleWriter]` naming the ledger or its own solver (SS3D0009, SS3D0011), and move matter in or out only with `TransferNow` from a site or an account.
- Hazards: gas release, ignition and flash-freeze act on the air through `ICellAir` inside `SubstanceContainer.RaiseHazard`; the static `SubstanceContainer.HazardOccurred` fires after for other systems (structural damage's `ContainerBlast` turns `SmallBlast` into a blast, and `LiquidContainerDamageLink` detonates a flammable storage tank on its own `Ignition` hazard even when no atmos cell air is present). Foam has no consumer yet.
- Prefab consumers: register on `SubstancesContentPrefabSetup` / Human strip on `HumanPrefabRecipes`.

## Pitfalls

- **GC on mixture views:** do not call `List.AsReadOnly()` per hot read — container caches the view; mutators use `_working` / `_entries` directly.
- **Never seed `InitialMixture` from Unity `Start` on clients:** SyncVar/SyncList writes must be server-only (`OnStartServer`). Pure clients writing fail the smoke denylist.
- **Never save a reagent index:** saves keep string ids, as an index moves when the registry is reordered. Gas marker fractions are saved by slot with the payload's `gasIds` beside them (`SavedGasMarkerChunkPayload.RecordsFor`).
- **Substances doesn't reach into atmos or tile:** atmos depends on the registry, so a `using SS3D.Systems.Atmospherics` here adds a Systems folder cycle (G4, `SystemsFolderCycleTests`). Go through `ICellAir` or a seam like it.
- **Heat is joules here and in atmos** (matter model Decision 62): never post container heat to a cell except through `ICellAir`. A recipe's energy is joules a batch, so changing a reagent's heat capacity changes how much it warms.
- **A pour lands as one mixture:** move several reagents into a container inside its `BatchPut`, or the resolver judges each share alone (the first share of a premix near-misses). `TransferVolume`, `MoveShare` and the scoop already do.
- **What is frozen doesn't pour:** `LooseVolumeMl` counts what is above its freezing point at the container's temperature; a hand pour, a drink and a pour onto the floor leave the rest. An unknown reagent counts as loose.
- **Change a container's contents through its methods:** each goes through the ledger and keeps the heat in step; writing the SyncList directly leaves the heat capacity stale and the census short (`MatterAudit` logs it).
- **Matter appearing or vanishing logs `[MatterAudit] <stage> changed reagent …`:** something wrote a reservoir beside the ledger (a raw array handed to a helper escapes SS3D0009). Move it with `TransferNow`. A recipe is booked by what it should convert, so one a reservoir runs wrongly drifts too.
- **No Unity API in the ledger's static state:** a station load registers reservoirs off the main thread, so a static initializer reading `Debug.isDebugBuild` or `Application` throws `TypeInitializationException` and the round never starts (player builds only; the editor loads on the main thread). Use compile symbols.
- **Matter attributes stay in the main assembly:** Burst fails with `Unable to resolve type SS3D.Attributes.MatterStateAttribute` when the attribute on a job struct lives in `SS3D.Attributes`.
- **Never hardcode a reaction:** author a recipe. `MatterDependencyTests` fails on a new file that reaches the fire or metabolism account.
- **A recipe from before joules a batch is refused:** `_joulesPerBatch` is NaN until written, so `RecipeTable` warns and leaves it out; rerun `ReagentRegistryGenerator`.
- **A recipe naming a reagent the registry lacks never reacts:** the resolver skips it with a warning when built, instead of failing on every pour.
- **Namespace is `SS3D.Systems.Substances`** (folder under `Systems/Substances/`). Legacy `SS3D.Substances` enum/SO stack is gone.

## Tests

- EditMode: `SubstanceContainerTests` (capacity, proportional removal, exact recipe yield and energy, heat-gated near-miss awaiting temperature, incompatible-pair hazard).
- EditMode `MatterContainerHeatTests` (phase 2): the same reaction warms a vial more than a beaker; a hot mug warms its cell by what it loses, in atmos's units at the air scale; the exchange never overshoots; a vacuum cell takes no heat; an exotherm passes the flash point and the flame ignites a plasma cell; gas release and flash-freeze on a cell. Pours through the server interaction pipeline are covered on a host by the PlayMode `LiquidTransferScenarios`. Nothing checks a pour, the open state or the pour amount on a remote client; `mppm:container` covers the contents reaching one.
- EditMode `MatterBaselineContainerTests` ([matter model](../2026-12_matter-model.md) phase 0): every reagent's molar mass, mL a mole and boiling, freezing and flash points, and what the two real recipes do to a 100 mL batch (+5 K and +40 K over the batch's own heat capacity, 100 mL out, the cold near miss releasing gas).
- EditMode (phase 5): `MatterLedgerTests`, `FloorReservoirsTests`, `MatterPhaseChangeTests` (boiling, drying, condensation, floor-air heat), `MatterInhaleTests`, `MatterAuditTests`, `MatterDependencyTests` (folders import downward; writers are their own folder or the ledger), `MatterPhase5PinTests`.
- EditMode (phase 6): `RecipeTableTests`, `ReactionBalanceTests` and `HolderReactionTests` (moles and joules of a reaction on a floor, in a closed place, a pipe, a canister and a tank), `AtmosTickAuditTests` (fire, breach and wall changes on the books), `MatterPhase6PinTests`.
- EditMode `VesselPrefabTests`: beaker, large beaker, drinking glass and shaker are open items with their capacity, amounts and default, drinkable only at the bar, and a hidden surface.
- EditMode `LiquidTransferTests` (liquid transfer PR1): a premix poured or seeded in one batch is judged whole and the per-reagent control near-misses; a pour moves the least of amount, what pours and room; frozen shares stay; a drink moves cola into the stomach with the census unchanged and stops at its room; a container that leaves full balances the audit; sealed and tank flags; the pour amount's default, stepping and labels; examine's fill bands; the item row's Back cell.
- EditMode `MatterRegistryTests` (phase 1): the core gases in their atmos slots with the old gas table's numbers and looks, heat for every phase, index round-trip, the content hash, floor kinds after a reorder, gas marker saves by id. `TestReagentRegistry` builds a throwaway registry for mixture tests.

## Depends on / Used by

- **Depends on:** [interactions-framework](interactions-framework.md), [inventory](inventory.md), [examine](examine.md), [networking-session](networking-session.md) (the content hash)
- **Used by:** mug/soda/tank prefabs; [cleaning](cleaning.md) (the mop, bucket and sink); [liquids](liquids.md) (floor traits, pouring a container out); chemistry gameplay (deferred MVP2). [atmospherics](atmospherics.md) (its gases are reagents; it provides `ICellAir` and calls the container heat step); [structural destruction explosives](structural-destruction-explosives.md) (a container's small blast). [health](health.md) (bodies' blood and stomach are ledger sites; breathing and bleeding move through it).

## Related docs

- Effort: [2026-12_matter-model.md](../2026-12_matter-model.md) — in progress
- Effort: [2026-07_substances-foundation.md](../../archive/architecture/2026-07_substances-foundation.md) — shipped
- Plan: [substances_foundation_implementation.plan.md](../../archive/plans/substances_foundation_implementation.plan.md)
- Design (read-only): [Documents/design/chemistry.md](../../design/chemistry.md)
