> Code paths: Assets/Scripts/SS3D/Systems/Supermatter/
> Entry points: SupermatterCrystal, SupermatterModel, SupermatterTurfExchange
> Status: stub
> Verified: ca1c3aa48 — 2026-12-12

# Supermatter

## Overview

The station's main engine ([electricity.md](../../design/electricity.md) §2), ported from /tg/'s `SM/supermatter.dm` by [supermatter-engine.plan.md](../../plans/supermatter-engine.plan.md). Built so far: the crystal's rules and the crystal on its tile (plan phase 2). Emitters, arcs and coils, the monitor, warnings, the blast, radiation and touch-dust come in later phases; there is no prefab yet.

`SupermatterModel` is plain C#. One `Step` is one /tg/ `process_atmos` tick (0.5 s): it reads the absorbed gas (`SupermatterGasMix`, the four gases' coefficients from `SupermatterGasTable`), then works out internal energy (MeV), arc transmission and the arc pools (`SupermatterZapAccumulator`), the temperature limit and damage (0 healthy, past 100 the countdown starts), and finally writes waste heat, plasma and O₂ into the absorbed gas (`SupermatterWaste`). Each headline number keeps its named `SupermatterFactorList` for the monitor.

`SupermatterCrystal` (server) registers as an `IAtmosTurfDevice`. Through `SupermatterTurfExchange` it takes 15% of its tile's gas every 0.5 s of atmos time, steps the model and gives all of it back with the waste. A paused atmos holds it. Clients get only the status, integrity in tenths of a percent, a 250 MeV power band, a glow flag and the countdown deadline. `SupermatterCrystalView` turns those into light, emission and hum by /tg/'s formulas (`SupermatterVisuals`), and examine lines come from `ExamineSupermatterKeys`. `SupermatterCountdown` counts 15 s of crystal steps and raises `Delaminated`, which nothing handles until the warnings-delam phase.

## Start here

- `Assets/Scripts/SS3D/Systems/Supermatter/SupermatterModel.cs`: the /tg/ step, factor names, status codes
- `Assets/Scripts/SS3D/Systems/Supermatter/SupermatterConstants.cs`: every /tg/ number in one place
- `Assets/Scripts/SS3D/Systems/Supermatter/SupermatterTurfExchange.cs`: intake and return on the turf grid; `IsSpaced`
- `Assets/Scripts/SS3D/Systems/Supermatter/SupermatterCrystal.cs`: the NetworkActor, SyncVars, countdown, examine
- `Assets/Scripts/SS3D/Systems/IngameConsoleSystem/Commands/SupermatterStatusCommand.cs`: `smstatus` prints every factor (`SupermatterReport`)

## Extension points

- Feed the crystal through the model: `AbsorbProjectile` (emitter beams and bullets), `AddMatter` (consumed things), `AddExternalPower` and `AddExternalDamage`. All of them apply on the next step.
- Arcs read `Model.Zaps` after each step: `NormalZapEnergy`, and `HighZapCount` with `HighZapEnergy(i)`, cutoff and range. Energy is in joules, integrated over real seconds.
- Hook the blast to `SupermatterCrystal.Delaminated` (server).
- Its tile refuses walls, windows and doors through `TileObjectSo.blocksWalls` on the crystal's furniture asset (`BuildFailReason.TileBlocksWalls`). Keep drag and pickup components off the prefab so it stays immovable.

## Pitfalls

- **The model mutates the arrays it's given.** `Step` writes waste into `absorbedMoles` and `temperature`, so pass a copy of anything you need afterwards.
- **No gas means no waste.** /tg/ would add waste to an empty mix. Here a crystal in vacuum or on space takes no damage from heat and creates no gas, but it still takes space-exposure damage.
- **A vacuum cell isn't touched.** `TryAddMolesAtTemperature` promotes a Vacuum cell to Active, so the exchange skips the intake and return on a cell without a floor.

## Tests

- `Tests/EditMode/Supermatter/SupermatterModelTests.cs`: every factor against hand-computed /tg/ values
- `Tests/EditMode/Supermatter/SupermatterCrystalTests.cs`: atmos-time stepping, gas returned, countdown, spaced, visuals
- `Tests/EditMode/Supermatter/SupermatterBalanceTests.cs` with `SupermatterEngineRig`: a real chamber with combustion and an HE loop. The 1500 MeV N₂ engine holds, a blackout doesn't delaminate, a stopped loop or unfiltered waste ends badly. The findings are in the plan's **Balance findings**.

## Depends on / Used by

- Depends on: [atmospherics](atmospherics.md) (turf grid, pipe HE and thermomachine for the loop), [tile](tile.md) (`PlacedTileObject`, build refusal), [examine](examine.md).
- Used by: the console (`smstatus`); later the monitor, emitters, coils and radiation.

## Related docs

- [supermatter-engine.plan.md](../../plans/supermatter-engine.plan.md)
- Design: [electricity.md](../../design/electricity.md) §2, §8; [atmospherics.md](../../design/atmospherics.md) §6
