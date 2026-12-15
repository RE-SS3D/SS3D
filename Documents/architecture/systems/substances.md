> Code paths: Assets/Scripts/SS3D/Systems/Substances/
> Entry points: SubstancesSubSystem, SubstanceContainer, ReactionResolver, TransferSubstanceInteraction, PourSubstanceInteraction
> Status: partial
> Verified: cf0add59d — 2026-12-11

# Substances

## Overview

Volume-first liquid vessels with networked mixture entries, pour-triggered fixed-ratio reactions, and container temperature. Clean-slate rewrite per [substances-foundation](../../archive/architecture/2026-07_substances-foundation.md). A reagent also says how it lies on a floor ([liquids](liquids.md)). Chemistry gameplay (analyzer knowledge, bloodstream, machines) is deferred to MVP2.

## Start here

- `Assets/Scripts/SS3D/Systems/Substances/SubstancesSubSystem.cs` — registry + resolver + temperature tick + hazard stub
- `Assets/Scripts/SS3D/Systems/Substances/SubstanceContainer.cs` — SyncList mixture; server-only `InitialMixture` seed; `Take(ml)` hands out what it removes. `_poursByHand` off leaves out Pour and Transfer, for something that holds liquid but isn't a vessel (the mop)
- `Assets/Scripts/SS3D/Systems/Substances/LiquidSurface.cs` — the liquid seen in an open container: a disc that rises as it fills, in the mix's colour (the bucket)
- `Assets/Scripts/SS3D/Systems/Substances/ReagentDefinition.cs` / `ReagentRegistry.cs` — shared reagent record (atmos §3 fields included)
- `Assets/Scripts/SS3D/Systems/Substances/FloorLiquidTraits.cs` — a reagent's look and behaviour on a floor (`ReagentDefinition.Floor`); read by [liquids](liquids.md)
- `Assets/Scripts/SS3D/Systems/Substances/ReagentIds.cs` — ids that code names (blood, water, vomit, urine, feces)
- `Assets/Scripts/SS3D/Systems/Substances/ReactionResolver.cs` — indexed recipe match / near-miss / incompatible
- `Assets/Scripts/SS3D/Systems/Substances/Interactions/TransferSubstanceInteraction.cs` — Tier 2 armed transfer
- `Assets/Scripts/SS3D/Systems/Substances/Interactions/PourSubstanceInteraction.cs` — Tier 3 Combine pour
- `Assets/Scripts/SS3D/Systems/Substances/SubstanceContainerExaminable.cs` — free properties only (color / approx volume / temp band)
- `Assets/Content/Systems/Substances/CoreReagentRegistry.asset` — core reagents + vertical-slice recipes
- Editor: `SS3D/Substances/Run Content Prefab Recipes` (`SubstancesContentPrefabRecipes`) runs `SubstancesContentPrefabSetup` and `HumanSubstanceContainerStrip`; `ReagentRegistryGenerator` has no menu item (called from batch or the recipes)

## Extension points

- Add reagents/recipes via `ReagentRegistryGenerator` / registry asset; assign registry on hub `SubstancesSubSystem`. Set **Floor** on the asset too, or it pools like water in its own colour; the generator writes the reagent fields and leaves **Floor** alone.
- Wire hazard consumers to the static `SubstanceContainer.HazardOccurred` (only `SubstancesSubSystem`'s logging stub listens today).
- Prefab consumers: register on `SubstancesContentPrefabSetup` / Human strip on `HumanPrefabRecipes`.

## Pitfalls

- **GC on mixture views:** do not call `List.AsReadOnly()` per hot read — container caches the view; mutators use `_working` / `_entries` directly.
- **Never seed `InitialMixture` from Unity `Start` on clients:** SyncVar/SyncList writes must be server-only (`OnStartServer`). Pure clients writing fail the smoke denylist.
- **Namespace is `SS3D.Systems.Substances`** (folder under `Systems/Substances/`). Legacy `SS3D.Substances` enum/SO stack is gone.

## Tests

- EditMode: `SubstanceContainerTests` (capacity, proportional removal, exact recipe yield and thermal delta, heat-gated near-miss, incompatible-pair hazard). Networked transfer/pour interactions have no automated coverage.
- EditMode `MatterBaselineContainerTests` ([matter model](../2026-12_matter-model.md) phase 0): every reagent's molar mass, mL a mole and boiling, freezing and flash points, and what the two real recipes do to a 100 mL batch (+5 K and +40 K, 100 mL out, the cold near miss releasing gas).

## Depends on / Used by

- **Depends on:** [interactions-framework](interactions-framework.md), [inventory](inventory.md), [atmospherics](atmospherics.md) (ambient T sample), [examine](examine.md)
- **Used by:** mug/soda/tank prefabs; [cleaning](cleaning.md) (the mop, bucket and sink); [liquids](liquids.md) (floor traits, pouring a container out); chemistry gameplay (deferred MVP2). Health blood is `SystemicPools`, not this container. `GasDefinition.LinkedReagent` bridges atmos gases.

## Related docs

- Effort: [2026-07_substances-foundation.md](../../archive/architecture/2026-07_substances-foundation.md) — shipped
- Plan: [substances_foundation_implementation.plan.md](../../archive/plans/substances_foundation_implementation.plan.md)
- Design (read-only): [Documents/design/chemistry.md](../../design/chemistry.md)
