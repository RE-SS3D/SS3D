> Code paths: Assets/Scripts/SS3D/Systems/Supermatter/
> Entry points: SupermatterCrystal, SupermatterModel, SupermatterTurfExchange, SupermatterArcResolver, TeslaCoil, EmitterController
> Status: stub
> Verified: ca1c3aa48 — 2026-12-12

# Supermatter

## Overview

The station's main engine ([electricity.md](../../design/electricity.md) §2), ported from /tg/'s `SM/supermatter.dm` by [supermatter-engine.plan.md](../../plans/supermatter-engine.plan.md). Built so far: the crystal's rules and the crystal on its tile (plan phase 2), emitters, arcs and tesla coils (phase 3), and the monitor (phase 4: data and panel; its console prefab comes with the prefab recipes). Warnings, the blast, radiation and touch-dust come in later phases; there are no prefabs yet.

`SupermatterModel` is plain C#. One `Step` is one /tg/ `process_atmos` tick (0.5 s): it reads the absorbed gas (`SupermatterGasMix`, the four gases' coefficients from `SupermatterGasTable`), then works out internal energy (MeV), arc transmission and the arc pools (`SupermatterZapAccumulator`), the temperature limit and damage (0 healthy, past 100 the countdown starts), and finally writes waste heat, plasma and O₂ into the absorbed gas (`SupermatterWaste`). Each headline number keeps its named `SupermatterFactorList` for the monitor.

`SupermatterCrystal` (server) registers as an `IAtmosTurfDevice`. Through `SupermatterTurfExchange` it takes 15% of its tile's gas every 0.5 s of atmos time, steps the model and gives all of it back with the waste. A paused atmos holds it. Clients get only the status, integrity in tenths of a percent, a 250 MeV power band, a glow flag and the countdown deadline. `SupermatterCrystalView` turns those into light, emission and hum by /tg/'s formulas (`SupermatterVisuals`), and examine lines come from `ExamineSupermatterKeys`. `SupermatterCountdown` counts 15 s of crystal steps and raises `Delaminated`, which nothing handles until the warnings-delam phase.

After every step the crystal fires what `Model.Zaps` discharged through `SupermatterArcResolver`, /tg/'s `supermatter_zap`: coil 70% > living 20% > machine 40% > object, recursion until the arc is under its cutoff, a 5% fork, a 1 s rest for anything hit. `SupermatterArcWorld` is the live station for it: a physics box around the jump point for targets, Bresenham tile sight that walls and shut doors block and windows don't, coils through `TeslaCoil.ServerTakeArc`, machines with a `BreakableDevice` damaged above 7000 MeV, bodies through `Electrocution.ServerArcShock`. A tick's bolts reach observers in one `RpcArcs` (at most 20), drawn by `EnergyWeaponVfx`'s `SupermatterArc` style.

`TeslaCoil` is an `IPowerProducer` on the HV grid. Bolted and on a circuit that takes power (`ElectricitySubSystem.IsOnGrid`), it keeps 25% of an arc in a `TeslaCoilAccumulator` and pays it out on the 0.2 s electricity tick by /tg/'s closed form (τ 25 s). /tg/ watts go to the grid as they are, so 1500 MeV with four coils is ~950 kW (plan **Arc and coil timing**).

`EmitterController` fires on `EmitterCadence` (/tg/'s 10 s, then bursts of four 2 s apart with 2–10 s between) while it is on, bolted and its APC powers it. `EmitterBeam` resolves the shot: windows, items and triggers pass, a body takes `RangedWeaponProfile.EmitterBeam` (30 burn, laser armour), an `IHitscanAbsorber` (the crystal) swallows it. An Engineering ID locks the switch both ways (`IToggleLock` on `GenericToggleInteractionTarget`). Player guns feed the crystal through the same `IHitscanAbsorber` seam in `CombatInteractionNetwork`.

## Start here

- `Assets/Scripts/SS3D/Systems/Supermatter/SupermatterModel.cs`: the /tg/ step, factor names, status codes
- `Assets/Scripts/SS3D/Systems/Supermatter/SupermatterConstants.cs`: every /tg/ number in one place
- `Assets/Scripts/SS3D/Systems/Supermatter/SupermatterTurfExchange.cs`: intake and return on the turf grid; `IsSpaced`
- `Assets/Scripts/SS3D/Systems/Supermatter/SupermatterCrystal.cs`: the NetworkActor, SyncVars, countdown, examine
- `Assets/Scripts/SS3D/Systems/IngameConsoleSystem/Commands/SupermatterStatusCommand.cs`: `smstatus` prints every factor (`SupermatterReport`)
- `Assets/Scripts/SS3D/Systems/Supermatter/SupermatterArcResolver.cs`: the arc ladder; `SupermatterArcWorld.cs` for the live targets and sight
- `Assets/Scripts/SS3D/Systems/Supermatter/TeslaCoil.cs` and `TeslaCoilAccumulator.cs`: arcs to grid power
- `Assets/Scripts/SS3D/Systems/Supermatter/EmitterController.cs`, `EmitterCadence.cs`, `EmitterBeam.cs`: the emitter
- `Assets/Scripts/SS3D/UI/MachineInterface/SupermatterMonitorController.cs` and `SupermatterMonitorSnapshotBuilder.cs`: the monitor's data

`SupermatterMonitorController` (in `UI/MachineInterface`) is the monitor console: read-only, no ID gate, an Equipment consumer. It reads the nearest crystal (`SceneRegistry<SupermatterCrystal>`) and, while a panel is open, sends a `SupermatterMonitorSnapshot` once per crystal step. `SupermatterMonitorSnapshotBuilder` turns the model into display units (factors per second, integrity as damage negated, arc power in W with /tg/'s monitor-only High Energy Bonus above 5000 MeV); `SupermatterMonitorSnapshotMapper` gives the rows, tones and wording of the UI bible's approved card, and `SupermatterMonitorBinder` draws them in `SupermatterMonitorInterface.uxml`. Status puts Inactive before Notify while the crystal has no energy (owner, plan decision 65).

## Extension points

- Feed the crystal through the model: `AbsorbProjectile` (emitter beams and bullets), `AddMatter` (consumed things), `AddExternalPower` and `AddExternalDamage`. All of them apply on the next step.
- Arcs read `Model.Zaps` after each step: `NormalZapEnergy`, and `HighZapCount` with `HighZapEnergy(i)`, cutoff and range. Energy is in joules, integrated over real seconds.
- A new arc target: make `SupermatterArcWorld.TryClassify` know it (it reads components off the collider's parents). Anything electric on the furniture or wall-mount layers is already a machine.
- Anything else that should swallow shots: implement `Combat.IHitscanAbsorber`; player guns and emitters both look for it.
- Hook the blast to `SupermatterCrystal.Delaminated` (server).
- Its tile refuses walls, windows and doors through `TileObjectSo.blocksWalls` on the crystal's furniture asset (`BuildFailReason.TileBlocksWalls`). Keep drag and pickup components off the prefab so it stays immovable.

## Pitfalls

- **The model mutates the arrays it's given.** `Step` writes waste into `absorbedMoles` and `temperature`, so pass a copy of anything you need afterwards.
- **No gas means no waste.** /tg/ would add waste to an empty mix. Here a crystal in vacuum or on space takes no damage from heat and creates no gas, but it still takes space-exposure damage.
- **Arcs see by tiles, not by physics.** `SupermatterArcWorld.InSight` walks `TileOccupancy.BlocksVision`, so a glass door or window never hides a coil, and a wall mount on the wall's own tile counts as seen from the room.
- **Windows share the Walls layer with walls.** `EmitterBeam` tells them apart by tile name (`TileOccupancyEvaluator.IsWindow`); a layer mask can't pass glass.
- **The crystal must block cover casts.** `RangedHitscanResolver` checks cover on Default and Walls; the crystal prefab's collider has to sit on one of them, or a shot at someone behind it hits them through it.
- **A vacuum cell isn't touched.** `TryAddMolesAtTemperature` promotes a Vacuum cell to Active, so the exchange skips the intake and return on a cell without a floor.

## Tests

- `Tests/EditMode/Supermatter/SupermatterModelTests.cs`: every factor against hand-computed /tg/ values
- `Tests/EditMode/Supermatter/SupermatterCrystalTests.cs`: atmos-time stepping, gas returned, countdown, spaced, visuals
- `Tests/EditMode/Supermatter/SupermatterArcResolverTests.cs`: ladder, cutoff, the 1 s rest, no coils, and the whole chain from power to coil output on /tg/'s timing
- `Tests/EditMode/Supermatter/TeslaCoilAccumulatorTests.cs`, `EmitterCadenceTests.cs`, `EmitterControllerTests.cs`: coil curve, firing clock, power gating and the switch lock
- `Tests/EditMode/Supermatter/SupermatterMonitorTests.cs`: snapshot from a model, the High Energy Bonus against /tg/'s numbers, wire format, the card's rows and states
- `Tests/EditMode/Supermatter/SupermatterBalanceTests.cs` with `SupermatterEngineRig`: a real chamber with combustion and an HE loop. The 1500 MeV N₂ engine holds, a blackout doesn't delaminate, a stopped loop or unfiltered waste ends badly. The findings are in the plan's **Balance findings**.

## Depends on / Used by

- Depends on: [atmospherics](atmospherics.md) (turf grid, pipe HE and thermomachine for the loop), [tile](tile.md) (`PlacedTileObject`, build refusal, occupancy for arc sight), [examine](examine.md), [electricity](electricity.md) (coil producer, emitter power, `IsOnGrid`), [combat](combat.md) (`IHitscanAbsorber`, beam damage, energy VFX), Engineering (`Electrocution`), [id-access](id-access.md) (emitter lock).
- Used by: the console (`smstatus`), the monitor ([machine-interface](machine-interface.md)); later radiation.

## Related docs

- [supermatter-engine.plan.md](../../plans/supermatter-engine.plan.md)
- Design: [electricity.md](../../design/electricity.md) §2, §8; [atmospherics.md](../../design/atmospherics.md) §6
