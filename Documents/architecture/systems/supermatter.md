> Code paths: Assets/Scripts/SS3D/Systems/Supermatter/
> Entry points: SupermatterCrystal, SupermatterModel, SupermatterTurfExchange, SupermatterArcResolver, TeslaCoil, EmitterController, SupermatterWarnings
> Status: shipped
> Verified: 4807b54b3 + rig phase (uncommitted) — 2026-12-12

# Supermatter

## Overview

The station's main engine ([electricity.md](../../design/electricity.md) §2), ported from /tg/'s `SM/supermatter.dm` by [supermatter-engine.plan.md](../../archive/plans/supermatter-engine.plan.md). Built so far: the crystal's rules and the crystal on its tile (plan phase 2), emitters, arcs and tesla coils (phase 3), the monitor (phase 4: data and panel), failure (phase 5: warnings, the blast, radiation, the geiger counter, touch-dust), and the rig (phase 6: prefabs, art, sounds, scenarios). Firststation's engine room is the playable one. Not built: heat-exchange pipes don't glow above 500 K (`atmospherics.md` §6), deferred by the owner on 2026-12-14.

`SupermatterModel` is plain C#. One `Step` is one /tg/ `process_atmos` tick (0.5 s): it reads the absorbed gas (`SupermatterGasMix`, the five gases' coefficients from `SupermatterGasTable`), then works out internal energy (MeV), arc transmission and the arc pools (`SupermatterZapAccumulator`), the temperature limit and damage (0 healthy, past 100 the countdown starts), and finally writes waste heat, plasma and O₂ into the absorbed gas (`SupermatterWaste`). Each headline number keeps its named `SupermatterFactorList` for the monitor.

`SupermatterCrystal` (server) registers as an `IAtmosTurfDevice`. Through `SupermatterTurfExchange` it reads 15% of its tile's gas every 0.5 s of atmos time, steps the model on it, and adds only the difference, the waste gas and heat, from the ledger's Supermatter account (`MatterAccount.Supermatter`; [matter model](../2026-12_matter-model.md) Decision 103). A paused atmos holds it. Clients get only the status, integrity in tenths of a percent, a 250 MeV power band, a glow flag and the countdown deadline. `SupermatterCrystalView` turns those into light, emission and hum by /tg/'s formulas (`SupermatterVisuals`), and examine lines come from `ExamineSupermatterKeys`. `SupermatterCountdown` counts 15 s of crystal steps.

Failure (phase 5). After each step `SupermatterWarnings` decides what the crystal says on the radio (`CommsSubSystem.SendDeviceRadio`, sender "Supermatter Monitor"): Engineering from damage 5 at most once a minute, Public from 75 every 30 s, the countdown read out on Public; its times are the crystal's own clock. The alarm level reaches every peer through `RpcAlarm` and `SupermatterCrystalView`'s optional clips. When the countdown ends the crystal raises `Delaminated`, doses everyone within 20 tiles, blasts through `StructuralDamageSubSystem.ResolveBlast` with `SupermatterDelamination.BlastYield` (/tg/'s explosion size mapped by a square root under a 600 cap, falloff 30) and clears its own tile. Each step also pulses radiation (`SupermatterRadiation` threshold and chance, sent through Health's `RadiationPulseWorld`). Touching it dusts: `SupermatterTouchInteraction` (hand or held item) and `SupermatterContact` (a thin shell around the crystal's colliders swept every 0.1 s for bodies and loose items) end in `ServerTouchedBy` (Health's `HumanDusting`, 800 matter) or `ServerConsume` (70 per /tg/ weight class); a `StationBound` item moves away instead.

After every step the crystal fires what `Model.Zaps` discharged through `SupermatterArcResolver`, /tg/'s `supermatter_zap`: coil 70% > grounding rod (always) > living 20% > machine 40% > object, recursion until the arc is under its cutoff, a 5% fork, a 1 s rest for anything hit but a rod. `SupermatterArcWorld` is the live station for it: a physics box around the jump point for targets, Bresenham tile sight that walls and shut doors block and windows don't, coils through `TeslaCoil.ServerTakeArc`, bolted rods through `GroundingRod.ServerTakeArc` (the arc ends there), machines with a `BreakableDevice` damaged above 7000 MeV, bodies through `Electrocution.ServerArcShock`. A tick's bolts reach observers in one `RpcArcs` (at most 20), drawn by `EnergyWeaponVfx`'s `SupermatterArc` style.

`TeslaCoil` is an `IPowerProducer` on the HV grid. Bolted and on a circuit that takes power (`ElectricitySubSystem.IsOnGrid`), it keeps 25% of an arc in a `TeslaCoilAccumulator` and pays it out on the 0.2 s electricity tick by /tg/'s closed form (τ 25 s). /tg/ watts go to the grid as they are, so 1500 MeV with four coils is ~950 kW (plan **Arc and coil timing**).

`EmitterController` fires on `EmitterCadence` (/tg/'s 10 s, then bursts of four 2 s apart with 2–10 s between) while it is on, bolted and its APC powers it. `EmitterBeam` resolves the shot: windows, items and triggers pass, a body takes `RangedWeaponProfile.EmitterBeam` (30 burn, laser armour), an `IHitscanAbsorber` (the crystal) swallows it. An Engineering ID locks the switch both ways (`IToggleLock` on `GenericToggleInteractionTarget`). Player guns feed the crystal through the same `IHitscanAbsorber` seam in `RangedShotResolver`; the crystal registers in `SceneRegistry<IHitscanAbsorber>` while spawned on the server.

Content (phase 6). `SupermatterContentPrefabRecipes` (menu **SS3D/Supermatter/Run Content Prefab Recipes**) builds every prefab from a template, tier B: `SupermatterMachineSetup` (crystal, emitter, tesla coil, grounding rod, monitor console under `Furniture/Machines/Engineering`), `RadiationGearSetup` (Geiger counter, ash pile, radiation suit and hood protection) and `AtmosInlineDeviceSetup.Engine` (heat-exchange pipe, connector port, and the freezer and heater: one `AtmosThermomachineController` from SS3D-Art's `ThermoMachines` (`PipeCooler`, `PipeHeater`, and the `PipeFlange` both carry on their port side), starting at its coldest or hottest target; both sit on the pipe layer like the connector port, so the run behind draws into their port and no pipe fits under them, and carry `ThermomachineInterfaceController`, the pump panel in its `PumpRegulation.Temperature` mode, readings in K with °C beside them; its Turn on / Turn off verb names itself from the machine through `ToggleInteraction.Device`; their PaletteEmission slots, the freezer's beacon and the displays, glow only while they run) and the heat-exchange junction (`HEPipeMerger.fbx`); it registers the two sounds played by id (`SupermatterAudioTrackIds`) and gives the new furniture its damage path through `StructuralIntegrityPrefabSetup.SetupFurniture`. The crystal plays /tg/'s calm hum, swapped for the delamming hum below 66.7% integrity (`SupermatterVisuals.Delamming`), its four alarms and a zap on every `ArcsDrawn`; consuming something plays /tg/'s consume sound.

## Start here

- `Assets/Scripts/SS3D/Systems/Supermatter/SupermatterModel.cs`: the /tg/ step, factor names, status codes
- `Assets/Scripts/SS3D/Systems/Supermatter/SupermatterConstants.cs`: every /tg/ number in one place
- `Assets/Scripts/SS3D/Systems/Supermatter/SupermatterTurfExchange.cs`: intake and return on the turf grid; `IsSpaced`
- `Assets/Scripts/SS3D/Systems/Supermatter/SupermatterCrystal.cs`: the NetworkActor, SyncVars, countdown, examine
- `Assets/Scripts/SS3D/Systems/IngameConsoleSystem/Commands/SupermatterStatusCommand.cs`: `smstatus` prints every factor (`SupermatterReport`)
- `Assets/Scripts/SS3D/Systems/Supermatter/SupermatterArcResolver.cs`: the arc ladder; `SupermatterArcWorld.cs` for the live targets and sight
- `Assets/Scripts/SS3D/Systems/Supermatter/TeslaCoil.cs` and `TeslaCoilAccumulator.cs`: arcs to grid power
- `Assets/Scripts/SS3D/Systems/Supermatter/GroundingRod.cs`: soaks up every arc that reaches it, so the coils' 75% leftover doesn't find the engineers
- `Assets/Scripts/SS3D/Systems/Supermatter/EmitterController.cs`, `EmitterCadence.cs`, `EmitterBeam.cs`: the emitter; its lamp is an `AtmosRunningGlow`, dark off, amber on but unable to fire, green while firing (/tg/ `emitter_+lp` / `emitter_+a`)
- `Assets/Scripts/SS3D/Systems/Supermatter/SupermatterWarnings.cs`, `SupermatterDelamination.cs`: radio schedule, countdown readout, blast size
- `Assets/Scripts/SS3D/Systems/Supermatter/SupermatterRadiation.cs`: /tg/ `emit_radiation` threshold and chance; the pulse itself is Health's (`Systems/Health/Radiation/`)
- `Assets/Scripts/SS3D/Systems/Supermatter/SupermatterContact.cs`, `SupermatterTouchInteraction.cs`, `SupermatterConsumption.cs`: touch-dust
- `Assets/Scripts/SS3D/UI/MachineInterface/SupermatterMonitorController.cs` and `SupermatterMonitorSnapshotBuilder.cs`: the monitor's data

`SupermatterMonitorController` (in `UI/MachineInterface`) is the monitor console: read-only, no ID gate, an Equipment consumer. It reads the nearest crystal (`SceneRegistry<SupermatterCrystal>`) and, while a panel is open, sends a `SupermatterMonitorSnapshot` once per crystal step. `SupermatterMonitorSnapshotBuilder` turns the model into display units (factors per second, integrity as damage negated, arc power in W with /tg/'s monitor-only High Energy Bonus above 5000 MeV); `SupermatterMonitorSnapshotMapper` gives the rows, tones and wording of the UI bible's approved card, and `SupermatterMonitorBinder` draws them in `SupermatterMonitorInterface.uxml`. Status puts Inactive before Notify while the crystal has no energy (owner, plan decision 65).

## Extension points

- Feed the crystal through the model: `AbsorbProjectile` (emitter beams and bullets), `AddMatter` (consumed things), `AddExternalPower` and `AddExternalDamage`. All of them apply on the next step.
- Arcs read `Model.Zaps` after each step: `NormalZapEnergy`, and `HighZapCount` with `HighZapEnergy(i)`, cutoff and range. Energy is in joules, integrated over real seconds.
- A new arc target: make `SupermatterArcWorld.TryClassify` know it (it reads components off the collider's parents). Anything electric on the furniture or wall-mount layers is already a machine.
- Anything else that should swallow shots: implement `Combat.IHitscanAbsorber`; player guns and emitters both look for it.
- `SupermatterCrystal.Delaminated` (server) fires before the blast, while the crystal still stands; `AlarmSounded` fires on every peer with a warning.
- Anything that must survive being consumed: add `Inventory.Items.StationBound` (through `StationBoundPrefabSetup`).
- Its tile refuses walls, windows and doors through `TileObjectSo.blocksWalls` on the crystal's furniture asset (`BuildFailReason.TileBlocksWalls`). Keep drag and pickup components off the prefab so it stays immovable.

## Pitfalls

- **A creature or the borg touching the crystal isn't dusted:** `SupermatterContact` looks for a `HumanHealthController` or a loose `Item` only. Every body can turn to ash through `Entity.TryServerDust`, so the check should ask for `Entity`.
- **The model mutates the arrays it's given.** `Step` writes waste into `absorbedMoles` and `temperature`, so pass a copy of anything you need afterwards.
- **No gas means no waste.** /tg/ would add waste to an empty mix. Here a crystal in vacuum or on space takes no damage from heat and creates no gas, but it still takes space-exposure damage.
- **Without rods, coils pass arcs to people.** A coil keeps 25% and the rest jumps on up to 7 tiles at room pressure, through windows; only a rod outranks a body. An engine room needs rods near its coils. Hit 2026-12-13 on the owner's test rig.
- **Arcs see by tiles, not by physics.** `SupermatterArcWorld.InSight` walks `TileOccupancy.BlocksVision`, so a glass door or window never hides a coil, and a wall mount on the wall's own tile counts as seen from the room.
- **Windows share the Walls layer with walls.** `EmitterBeam` tells them apart by tile name (`TileOccupancyEvaluator.IsWindow`); a layer mask can't pass glass.
- **The crystal must block cover casts.** `RangedHitscanResolver` checks cover on Default and Walls; the crystal prefab's collider has to sit on one of them, or a shot at someone behind it hits them through it.
- **A vacuum cell isn't touched.** `TryAddMolesAtTemperature` promotes a Vacuum cell to Active, so the exchange skips the intake and return on a cell without a floor.

- **Radio channel ids are channel asset names.** `SendDeviceRadio` drops a line silently on an unknown or non-radio channel; the warnings use `Engineering` and `Public` (General), heard only on headsets that carry them and by ghosts.
- **The crystal's box is taller than the shard.** The emitter fires from its lens at 1.21 m (`EmitterController.MuzzleOffset`) and the shard is 1.08 m tall, so `SupermatterMachineSetup` raises the box to a quarter metre above the muzzle; lower it and beams fly over the crystal.
- **The contact shell follows the crystal's colliders.** Without one it falls back to a 1.1 m box; a collider much smaller than the tile lets people stand closer, one larger than the tile dusts people on the next tile.
- **A target on the crystal's own tile is always in sight.** `InSight` steps before it compares, so it returns early when both ends are the same tile; without that check, an item lying on the crystal hung the server (found by the touch scenario, 2026-12-12).
- **Overlap buffers grow.** A built room's floors, walls and pipes alone can fill a fixed `OverlapBoxNonAlloc` buffer and cut the coil from the arc candidates; `SupermatterArcWorld` and `SupermatterContact` double theirs and ask again.
- **A delamination at a paused atmos waits.** The countdown counts crystal steps, so pausing atmos holds it, warnings included.

## Tests

- `Tests/EditMode/Supermatter/SupermatterModelTests.cs`: every factor against hand-computed /tg/ values
- `Tests/EditMode/Supermatter/SupermatterCrystalTests.cs`: atmos-time stepping, gas returned, countdown, spaced, visuals
- `Tests/EditMode/Supermatter/SupermatterArcResolverTests.cs`: ladder, cutoff, the 1 s rest, no coils, rods sparing bodies, and the whole chain from power to coil output on /tg/'s timing
- `Tests/EditMode/Supermatter/TeslaCoilAccumulatorTests.cs`, `EmitterCadenceTests.cs`, `EmitterControllerTests.cs`: coil curve, firing clock, power gating and the switch lock
- `Tests/EditMode/Supermatter/SupermatterMonitorTests.cs`: snapshot from a model, the High Energy Bonus against /tg/'s numbers, wire format, the card's rows and states
- `Tests/EditMode/Supermatter/SupermatterWarningsTests.cs`: radio schedule, countdown readout, blast size against /tg/
- `Tests/EditMode/Supermatter/SupermatterTouchTests.cs`: matter values, the disk's landing rule, the contact shell
- `Tests/EditMode/RadiationTests.cs`: the crystal's threshold and chance, with Health's radiation
- `Tests/PlayMode/Scenarios/SupermatterScenarios.cs` (category `Supermatter`): the real prefabs on the test room's free floor: emitter → crystal → coil → SMES and the monitor panel; neglect → countdown → blast; a wrench consumed, the disk relocated, a body dusted to ash; a grounding rod catching the crystal's arcs; an HE run cooling a 600 K canister
- `mppm:delam-perf` (`Systems/Testing/DelamPerfAutomation.cs`): Firststation's engine delaminates through its blast and demolition with a remote client watching, without errors, and writes the frames
- Performance, in a player build: `Testing/performance/delam_perf.py` ([runbook](../../../Testing/performance/README.md), Delamination) measures the engine running hot, the blast frame, the demolition drain and the aftermath on Firststation
- `Tests/EditMode/Supermatter/SupermatterBalanceTests.cs` with `SupermatterEngineRig`: a real chamber with combustion and an HE loop. The 1500 MeV N₂ engine holds, a blackout doesn't delaminate, a stopped loop or unfiltered waste ends badly. With `RealDevices` the loop runs on the vents', scrubbers', pump's and filter's own rules: a chamber at 500 kPa recovers once its vents check their pipe, and is lost while they wait for a 200 kPa room. The findings are in the plan's **Balance findings**.

## Depends on / Used by

- Depends on: [atmospherics](atmospherics.md) (turf grid, pipe HE and thermomachine for the loop), [tile](tile.md) (`PlacedTileObject`, build refusal, occupancy for arc sight), [examine](examine.md), [electricity](electricity.md) (coil producer, emitter power, `IsOnGrid`), [combat](combat.md) (`IHitscanAbsorber`, beam damage, energy VFX), Engineering (`Electrocution`), [id-access](id-access.md) (emitter lock), [chat-audio-screens](chat-audio-screens.md) (warnings on the radio), [structural destruction](structural-destruction-explosives.md) (the blast), [health](health.md) (radiation pulse, dusting), [inventory](inventory.md) (`StationBound`).
- Used by: the console (`smstatus`), the monitor ([machine-interface](machine-interface.md)).

## Related docs

- [supermatter-engine.plan.md](../../archive/plans/supermatter-engine.plan.md)
- Design: [electricity.md](../../design/electricity.md) §2, §8; [atmospherics.md](../../design/atmospherics.md) §6
