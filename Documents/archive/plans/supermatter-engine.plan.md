---
name: Supermatter engine
overview: The station's main engine as on /tg/ — a supermatter crystal fed by emitters, cooled by a gas loop with heat-exchange pipes and a freezer, paying out through tesla coils, read on a monitor console, and delaminating with warnings, a blast and radiation when neglected
todos:
  - id: design-docs
    content: "blind — design rules from the self-grill into electricity.md §2/§8/§9/§11, atmospherics.md §6, health.md §2/§4/§9, armor.md §3/§5/§8 (done on this branch)"
    status: completed
  - id: catalog
    content: "blind — expected-content-station.md: CE2 note refreshed and linked to this plan; new Station Engineer row ENG18 'Start the supermatter' (later, MVP3); generate_roadmap.py"
    status: completed
  - id: he-pipes
    content: "blind — Atmospherics/Pipes: HE Surface-pipe variant (no junction); GasPipeNetworkRecord keeps its HE segment list, rebuilt with the topology; HE pass after flows: per segment C_part = C_net × segVol/netVol, Q = k × ΔT × C_part·C_cell/(C_part+C_cell), skip |ΔT| < 20 K; vacuum cell = virtual 2.7 K sink with C 7000; indoors through a new AtmosSimulation heat-add API (joules, ActivateRegion); glow state above 500 K (deferred, owner 2026-12-14). EditMode: space cooling rate, indoor exchange both ways, split/join keeps the HE list"
    status: completed
  - id: thermomachine
    content: "blind — Atmospherics/Pipes: AtmosThermomachineController, unary Surface device, target temperature, freezer/heater mode, T1 values (5000 J/K, 73.15–573.15 K), equalises with a virtual body once per atmos tick (tg thermomachine.dm); area-APC consumer on Environment; machine panel with no ID gate (snapshot + GasPanelReadings). EditMode: reaches target, stops unpowered, heater mode"
    status: completed
  - id: connector-port
    content: "blind — Atmospherics/Pipes: ConnectorPort, a unary Surface device (model already in PipeMachinery.fbx); wrench a canister standing on it to fasten (tg portable_atmospherics.dm connect / wrench_act): the canister's gas joins the line as part of its pooled volume and evens out, the canister can't move; wrench again or moving it unfastens. EditMode: fasten pools gas both ways, unfasten splits by volume, one canister per port"
    status: completed
  - id: sm-model
    content: "blind — Systems/Supermatter/SupermatterModel (plain C#): tg five factor lists by name (internal energy, zap, temp limit, damage, waste), O2/N2/CO2/plasma coefficients verbatim, no pluoxium; status codes; 15% absorption; waste heat/plasma/O2; space exposure; external power/damage inputs; zap accumulator. EditMode against hand-computed tg values per factor. Built: SupermatterModel + GasMix, Waste, FactorList, ZapAccumulator (normal and high-energy pools, integrated over real seconds); no waste returned when it took in no gas"
    status: completed
  - id: sm-crystal
    content: "blind — SupermatterCrystal NetworkBehaviour: IAtmosTurfDevice stepping the model every 0.5 s of atmos time (fixed-step accumulator, so atmos pause holds it); remove 15% of the tile, merge back with waste; SyncVars status / integrity (0.1%) / power band / countdown deadline; client view: light range and colour by tg formula, emissive, hum volume; examine bands; `smstatus` console command printing the factors; Tile 'blocks walls' flag + new BuildFailReason so no wall builds on its tile; immovable. Built: SupermatterCrystal (NetworkActor, SceneRegistry), SupermatterTurfExchange shared with the balance tests, SupermatterCountdown (counts crystal steps; raises Delaminated for warnings-delam), SupermatterCrystalView, ExamineSupermatterKeys (table regen in the rig), TileObjectSo.blocksWalls → BuildFailReason.TileBlocksWalls for walls, windows and doors; immovable = no drag or pickup component on the prefab"
    status: completed
  - id: balance-tests
    content: "blind — EditMode on a real AtmosSimulation chamber grid with combustion, the pipe loop, HE and thermomachine models: (1) N2 at 1500 MeV holds integrity; (2) blackout: emitters and freezer off, HE only, integrity stays above 50% while power decays; (3) loop stopped reaches delamination; (4) unfiltered waste ignites the chamber and integrity falls. Tunes the HE constant (target: the standard loop holds 1500 MeV N2 with margin). Built: SupermatterEngineRig + SupermatterBalanceTests, all four pass; HE constant stays at tg's 0.1 (see Balance findings)"
    status: completed
  - id: emitter
    content: "blind — Systems/Supermatter/EmitterController: FloorBolts wrench, no weld; area-APC consumer on Equipment; tg cadence (4 shots 2 s apart, then 2–10 s); Engineering ID lock on the switch, on or off; no unbolting while on; starts off and unlocked; beam through RangedHitscanResolver + EnergyWeaponVfx with an emitter-only mask that passes windows (read the window layer first); 30 burn to people in the beam. Combat seam IHitscanAbsorber the crystal implements: every hit adds damage × 2 power, bullets also damage × 0.2 capped below emergency. EditMode: cadence, lock, power gating. Built: EmitterController (GenericToggle + IToggleLock/IToggleGate, FloorBolts already refuses unbolting while on), EmitterCadence (tg clock keeps running unpowered, so an overdue shot fires when power returns), EmitterBeam (own raycast: windows sit on the Walls layer with walls, so it skips them by tile name; items and triggers pass), RangedWeaponProfile.EmitterBeam, IHitscanAbsorber + HitscanAbsorbers in Combat (player guns feed the crystal too), EnergyWeaponVfx Emitter style; laser.ogg stands in for emitter.ogg. Power comes from a BasicPowerConsumer the prefab phase adds (0.3 kW Equipment)"
    status: completed
  - id: arcs-coils
    content: "blind — zap target registry (coils, machines, living bodies) with tg ladder (coil 70% > mob 20% > machine 40% > object), range 3, tile-grid line of sight, recursion to cutoff, 5% fork, high-power bands (2/3/4 extra zaps, mob damage above 7000 MeV); one batched ObserversRpc per crystal step; ProfilerMarker. TeslaCoil : IPowerProducer with tg accumulator (25% capture, dE/dt = −0.04E − 2000 W closed form), advanced server-only on the electricity tick, /tg/ watts carried over as they are (W → kW for the grid), owner 2026-12-12. Electrocution.ServerArcShock (glove check via IsInsulated, chest burn, sparks). EditMode: ladder, accumulator curve, gloves. Built: SupermatterArcResolver (pure, against ISupermatterArcWorld; a coil that misses its 70% can still be taken as a machine, as in tg; anything hit sits out 1 s), SupermatterArcWorld (targets from a physics box around the jump point instead of a registry: coils, living bodies, anything electric on the furniture or wall-mount layers as machines, items and other furniture as objects; Bresenham tile sight through TileOccupancy.BlocksVision), TeslaCoilAccumulator + TeslaCoil (on a grid = its circuit has a load or storage, ElectricitySubSystem.IsOnGrid), crystal fires arcs after every step and sends one RpcArcs per atmos tick (≤ 20 bolts), EnergyWeaponVfx SupermatterArc style, Electrocution.ServerArcShock. No arc sound yet (art-sound). Glove test left to the rig PlayMode: ServerArcShock reuses IsInsulated as is. See Arc and coil timing"
    status: completed
  - id: bible-card
    content: "blind — UI bible: rework gameplay/new.js `reactor` card into the supermatter monitor (fresh surface, status drawn): rows integrity, internal energy, zap transmission, absorbed moles, temperature vs limit, waste multiplier, each expandable to its factors; gas mix with per-gas effects; states inactive, normal, warning, emergency, delaminating, unpowered; PENDING card for the owner; keep the vs-SS13 comparison against Supermatter.tsx; reuse GasMixBar / GasPanelReadings classes. Drawn 2026-12-12 (surface id kept as `reactor`), pending card `sm-monitor` with 5 questions for the owner; approved 2026-12-12, all five answered with the recommendation (decisions 62–67)"
    status: completed
  - id: monitor-data
    content: "blind — SupermatterMonitorController (MachineInterfaceBehaviour, Equipment consumer, read-only, no ID gate): snapshot with headline values, factor lists and gas composition, sent only while a panel is open; registered in MachineInterfaceNetworkRegistry. EditMode: snapshot from a model state. Built: SupermatterMonitorController (nearest crystal from SceneRegistry, refresh once per crystal step), SupermatterMonitorSnapshot/Builder/Serializer/Mapper/ViewModel in UI/MachineInterface, MachineInterfaceIds.SupermatterMonitor; /tg/'s High Energy Bonus in the builder; Inactive before Notify in SupermatterModel.Status (decision 65); SupermatterMonitorTests"
    status: completed
  - id: warnings-delam
    content: "blind — warning schedule as plain C# (tg _sm_delam.dm): Engineering radio from damage 5, at most every 60 s, sender 'Supermatter Monitor', healing message; Public from 75 about every 30 s; 15 s countdown on Public, aborts below 100; alarm level per status. Blast: tg x = 35 × max(hpg, 0.205) mapped into ResolveBlast yield sublinearly with a cap, DefersBlastDemolition on; crystal despawns. EditMode: schedule, yield curve. Built: SupermatterWarnings (radio lines and the countdown readout on the crystal clock), SupermatterDelamination (yield 600 × √(x/35), falloff 30; cap pending tune), the crystal speaks through SendDeviceRadio, RPCs the alarm level to the view's optional clips, blasts and clears its tile"
    status: completed
  - id: radiation
    content: "blind — Health: Irradiated status with its own rad load (dose by source, decays over ~10 min, antitoxin lowers it), toxin intake that beats liver clearance (~0.4 concentration over ~5 min untreated), burn blister on a random zone every 30–60 s; radiation alert in AtmosAlertStackMapper's sibling; health scanner line. Tile: insulation float on tile object data (wall 0.7, reinforced 0.6, window 0.9, reinforced window 0.8, airlock 0.7, firelock 0.7, girder 0.9, open door 1.0). Supermatter: Bresenham walk over TileMap, tg emit_radiation (range 8, threshold 1 − P/5000 raised by lost integrity, chance 3–40%), tg chance formula; delam irradiates everyone within 20 tiles with no wall check. RadiationProtection component with a BodyZoneMask; immune when worn masks cover all 7 zones. EditMode: insulation, chance, protection, rad load vs clearance. Built: Health/Radiation (RadiationSimulation, BodyRadiation as an IHealthEffectModifier on Human.prefab via HumanRadiationPrefabSetup, RadiationProtection, RadiationPulse, RadiationPulseWorld, IRadiationSensor); TileOccupancy.RadiationAbsorption from the evaluator (names with Reinforced); SupermatterRadiation; HUD alert through AlertStackMapping; scanner sub-title; heal command clears it. Re-doses add up to a full dose (tg skips the already irradiated)"
    status: completed
  - id: geiger
    content: "blind — GeigerCounter item: perceived pulses → danger level 1–4, reset after 5 s without pulses (tg geiger_counter.dm); examine text and click cadence. EditMode: levels. Built: GeigerCounterModel, GeigerCounter (IRadiationSensor in SceneRegistry, synced reading, /tg/ examine lines in ExamineSupermatterKeys, clicks 2/5/10/20 a second with an optional clip); no on/off switch, no scan-a-person; the item prefab comes with prefab-recipes"
    status: completed
  - id: touch-dust
    content: "blind — consume paths: empty-hand interact, item attack (item consumed), body collision (walking, crawling, dragged, thrown), thrown or dropped item; ghosts exempt; matter +800 per body, 70 × size per item. Dust: body replaced by an ash item, inventory destroyed, normal death to ghost. Items/StationBound marker on the nuke disk: refuses destruction and relocates to a random walkable station tile (tg stationloving). EditMode: StationBound relocate rule, matter values. Built: SupermatterTouchInteraction (Touch / Touch with item), SupermatterContact (a shell 8 cm past the crystal's solid colliders, swept every 0.1 s for bodies and loose items), SupermatterConsumption, HumanDusting (death, carried items destroyed, ash item AshPile if it exists, body despawned), StationBound + StationLandingTiles (walkable floor inside an area), the disk marked through StationBoundPrefabSetup. The crystal prefab needs a Selectable for the touch (prefab-recipes)"
    status: completed
  - id: art-sound
    content: "rig — import from SS3D-Art (needs Blender): HEPipes, SupermaterCrystal, Emitter, TeslaCoil, GeigerCounter; stand-ins for the thermomachine, rad suit and hood; /tg/ sounds (hum, alarms, zap, emitter, geiger) with rows in Assets/Art/Sound/ATTRIBUTIONS.md (CC BY-SA 3.0, tg README); art index regen; missing art onto the wishlist. Built 2026-12-12: crystal, emitter, coil, HE pipes, Geiger and ash pile from SS3D-Art; rad suit and hood from the Drive Engineering set through the clothing exporter; the thermomachine stands on the machine frame; /tg/ hum (calm and delamming), four alarms, zap, consume, emitter shot and 16 Geiger samples with ATTRIBUTIONS rows; TeslaCoilZap cut with the coil discharge"
    status: completed
  - id: prefab-recipes
    content: "rig — tier-B static setup classes, no YAML hand edits: SupermatterCrystalSetup, EmitterSetup, TeslaCoilSetup, thermomachine and HE pipe entries in AtmosInlineDeviceSetup's family, SupermatterMonitorSetup (ClassicComputers), GeigerCounterSetup, RadSuitSetup (suit + hood + radiation closet), ash pile; examine strings + AssetDatabasesCodeGenerator; Map Editor catalog regen. Built 2026-12-12 as SupermatterContentPrefabRecipes (menu SS3D/Supermatter/Run Content Prefab Recipes): SupermatterMachineSetup, RadiationGearSetup, AtmosInlineDeviceSetup.Engine (HE pipe, connector port, thermomachine), the canisters' port fastener, sound registration, damage paths through StructuralIntegrityPrefabSetup.SetupFurniture; HE pipe and connector port are indestructible like the rest of the pipe layer"
    status: completed
  - id: monitor-ui-port
    content: "rig, after the owner approves the bible card — SupermatterMonitor UITK panel through MachineUiAssetCatalog, factor rows expandable, gas mix; bible card status → built. Panel built 2026-12-12 (template, USS, SupermatterMonitorBinder, catalog rebuilt) and checked in a look-dev round with a stepped model (artifacts/sm-monitor/); left: the console prefab (SupermatterMonitorSetup in prefab-recipes), then the bible status goes to ported. Console prefab built 2026-12-12 (SupermatterMonitorConsole); bible card ported"
    status: completed
  - id: map-engine-room
    content: "rig — a test engine room the scenarios load (chamber behind reinforced windows seen from the control room, emitters outside firing in, 4 coils inside, loop with pump, filter (plasma and O2 to waste), thermomachine, connector ports with 2 N2 canisters, HE array to space, 2 radiation closets, monitor console). The owner places the engine on Firststation by hand once it works (owner, 2026-12-12); the engine-room SMES there starts partly charged (~10–15 min of station load). 2026-12-12: the scenarios build compact rigs in code on the test room's free floor instead (the room has no six-tile clear run); the full engine room stays for the owner's Firststation placement. 2026-12-14: the owner's engine room is in Firststation.json"
    status: completed
  - id: scenarios
    content: "rig — PlayMode: emitter → crystal → coil → circuit power on the grid; delam: warnings → countdown → ResolveBlast with the resolve frame under 100 ms, every slice within 8 ms and the drain done within 2.5 s at the cap; touch-dust (body and item, disk relocates); HE loop cools a hot canister's gas. MPPM: remote client sees glow, arcs and countdown; remote client in the beam takes the burn. Built 2026-12-12: SupermatterScenarios (category Supermatter: emitter → crystal → coil → SMES and the monitor panel; neglect → countdown → blast; wrench consumed, disk relocated, body dusted to ash; HE run cools a 600 K canister) and mppm:supermatter (SupermatterAutomation: remote client sees glow, arcs, countdown start and abort, and takes the beam's burn). They found and fixed: InSight looping forever on the crystal's own tile, the arc and contact overlap buffers cutting targets in a built room, the ash pile looked up by name instead of id, and BodyRadiation's RequireComponent blocking OfflineHumanoid's strip"
    status: completed
  - id: tune
    content: "rig — check the /tg/ power numbers in play (stations barely draw load today, so no load-matching); set the blast cap from the scenario's drain time; playtest the cold start. Blast cap kept at 600: the big-blast profile drains a 600 blast on Firststation in ~1.0 s, inside the ~2 s target. Owner hand test 2026-12-14: stable with a proper cooling loop, with slack for riskier setups and room for engineers to improve the design; switched on with no cooling it spirals into a delamination, as intended"
    status: completed
  - id: docs-sync
    content: "each PR — update-system-docs: new system map systems/supermatter.md; atmospherics, electricity, health, machine-interface maps; INDEX coverage; CE2 / ENG18 status"
    status: completed
isProject: false
---

# Supermatter engine

## Implements

- Catalog row **CE2** ([expected-content-station.md](../../milestones/expected-content-station.md), Chief Engineer, slice MVP3), decision 13 (the supermatter, 2026-12-01), and the new Station Engineer row **ENG18** "Start the supermatter" (slice MVP3) this plan adds. No MVP3 gate doc exists yet, so there is no slice **Done when** to quote; this plan's **Done when** stands in until the owner writes one.
- [electricity.md](../../design/electricity.md) §2 (supermatter, emitters, arcs and coils, touching it, the monitor, delamination, radiation), §7 (arc shocks), §8, §9.
- [atmospherics.md](../../design/atmospherics.md) §6 (heat-exchange pipes, thermomachines), §3 (the four gases).
- [health.md](../../design/health.md) §2 (radiation), §4 (turned to ash); [armor.md](../../design/armor.md) §3 (radiation suit).
- [explosives-destruction.md](../../design/explosives-destruction.md) §2 (the blast); [main-hud.md](../../design/main-hud.md) §4 (machine screen), §9 (radiation alert); [construction.md](../../design/construction.md) §2 (wrench to bolt).
- Owner, 2026-12-12: phase order 0–6 agreed; the monitor drafted in the UI bible before any Unity UI.
- Deviates from no design doc. Every rule that goes past them was added to them on this branch (**Design changes**).

## Starting state

- No crystal, emitter, coil, radiation, heat-exchange pipe or thermomachine exists. Only O₂, N₂, CO₂ and plasma exist (`Assets/Content/Systems/Atmospherics/Gases/`).
- Pipe networks held a temperature, but `AtmosPipeSimulation.UpdateNetworkTemperatures` reset it each tick to the average of the cells the pipes ran through, so every pipe was a free, unlimited heat exchanger. Phase 1 makes pipes insulated, as /tg/'s are, and only heat-exchange segments trade heat. Pipe rupture is designed (`atmospherics.md` §8) but not built.
- The engine builds on these:
  - `IAtmosTurfDevice`, the pipe devices and canisters, and plasma combustion.
  - `IPowerProducer` and the cable grid, SMES and area APCs with load shedding.
  - The machine-interface framework.
  - `StructuralDamageSubSystem.ResolveBlast` with `DefersBlastDemolition`.
  - `RangedHitscanResolver` and `EnergyWeaponVfx`.
  - `Electrocution` (`IsInsulated`), `FloorBolts`, and `CommsSubSystem.SendDeviceRadio`.
  - `BodyZoneMask`, and the toxin pool with liver clearance.
  - The radiation alert icon (`Assets/Art/Icons/Alerts/radiation-trefoil.png`).
- Art: SS3D-Art has `SupermaterCrystal`, `Emitter`, `EmitterReflectors`, `TeslaCoil`, `HEPipes`, `HEArray` and `GeigerCounter` (.blend files, not imported). `ClassicComputers.fbx` is in game. There's no art for a thermomachine or a radiation suit, and no supermatter, emitter or zap sounds.
- The UI bible's `gameplay/new.js` has a `reactor` card drawn for the reactor design that decision 13 replaced. `ss13.js` already compares it with /tg/'s `Supermatter.tsx`.

## Owner questions

Answered by the owner on 2026-12-12. All the recommendations hold, with these specifics:

1. **The engine becomes the round opener: yes.** The engine-room SMES starts partly charged, with about 10–15 minutes of station load. PACMANs and solars stay as backup. This changes ENG1's MVP2 opener (decision 8). Touches `map-engine-room`.
2. **Map: Firststation.** The owner places the engine there by hand once it works. Agents build only the scenarios' test engine room. Touches `map-engine-room`, `scenarios`.
3. **Blast cap: agreed.** A plasma delamination wrecks Engineering and breaches the hull but doesn't end the station. The cap is what drains within ~2 s. Touches `warnings-delam`, `tune`.
4. **Power: rough /tg/ numbers.** Stations barely draw any load yet, so there's nothing to match against. /tg/ watts carry over unchanged. Touches `arcs-coils`, `tune`.
5. **Radiation as its own condition: agreed.** Touches `radiation`.
6. **Emitter lock on or off: agreed.** Touches `emitter`.
7. **Cuts: agreed.**
8. **2 N₂ canisters, wrenched onto connector ports.** Connector ports aren't built yet, so they join phase 1 (`connector-port`) and are written into `atmospherics.md` §6. Touches `connector-port`, `map-engine-room`.

None is open.

## Design changes

| Doc § | Rule | Source |
|---|---|---|
| electricity.md §2 | The supermatter is the station's main engine; generators and solar are baseline and backup | tg station_engineer.dm job text; decision 13 |
| electricity.md §2 | The crystal is fixed and nothing can be built on its tile. It cycles a share of its chamber's air and returns it with plasma and O₂ waste. N₂ runs it cool but adds no power, CO₂ stops power draining, O₂ strengthens arcs, plasma runs it hot and dirty. Too many moles, too much power or exposure to space wear integrity down | tg `SM/supermatter.dm` process_atmos, `SM/supermatter_gas.dm` |
| electricity.md §2 | Emitters: bolted with a wrench (no weld), powered from the APC's Equipment channel, beams pass glass and burn anyone in them, Engineering ID lock, no unbolting while on; every shot feeds the crystal, bullets also damage it | tg `singularity/emitter.dm`, `beams.dm` PASSGLASS, `SM/supermatter_hit_procs.dm`; weld cut by `construction.md` §2 |
| electricity.md §2 | Arcs: coils catch them and feed the network; without a coil an arc goes to a person, machine or object and its power is lost. An arc on a person is a shock that insulated gloves stop | tg `SM/supermatter.dm` supermatter_zap, `tesla/coil.dm`, `human_defense.dm` siemens |
| electricity.md §2 | Touching it turns you to ash with your belongings. Items are consumed and feed it. The nuke disk relocates instead | tg `datums/components/supermatter_crystal.dm`, `stationloving.dm` |
| electricity.md §2 | The monitor is a console anyone can read, with factor breakdowns and the gas mix. It needs power | tg `Supermatter.tsx`, `sm_monitor.dm` |
| electricity.md §2 | Warnings on Engineering about once a minute, then on common radio, then a 15 s countdown that can abort | tg `supermatter_delamination/_sm_delam.dm`, `supermatter.dm` count_down |
| electricity.md §2 | The blast scales with how hot the gas ran it, but a plasma delamination doesn't destroy the whole station. No crystal is left | tg `delamination_effects.dm` (scaling, qdel); cap is taste (owner question 3) |
| electricity.md §2 | Delamination irradiates everyone near, walls or not. A running crystal radiates constantly; walls stop most of it from a healthy crystal, glass less | tg `supermatter_extra_effects.dm` emit_radiation, `DEF radiation.dm`, `delamination_effects.dm` |
| electricity.md §8 | The crystal's readout is glow, light, sound and examine text; the monitor is a machine screen; radiation alert while irradiated | tg light/overlay states; `main-hud.md` §9 |
| electricity.md §9, §11 | Integration rows for the loop, blast and touch. The supermatter and radiation lines are removed from out of scope; /tg/ extras listed instead | this plan |
| atmospherics.md §6 | Heat-exchange pipes: Surface pipes that trade heat with a room or with space, joined to plain pipes only by a junction (decision 11), glow when hot (deferred by the owner 2026-12-14) | tg `pipes/heat_exchange/he_pipes.dm`, `heat_exchanging/junction.dm` |
| atmospherics.md §6 | Connector ports: a wrench fastens a canister on a port; its gas joins the line; it can't move while fastened | tg `portable/portable_atmospherics.dm` connect, wrench_act |
| atmospherics.md §6 | Thermomachines: freezer or heater on the Surface line, powered on Environment, open to anyone who can reach them | tg `unary_devices/thermomachine.dm` (no req_access); Environment channel is an adaptation (C3) |
| health.md §2 | Radiation leaves you irradiated: toxin outpaces the liver, burn blisters, wears off over minutes, antitoxin shortens it, a scanner shows it. No mutations | tg `status_effects/debuffs/radiation.dm`; own condition is an adaptation (owner question 5) |
| health.md §4 | Turned to ash: instant death, nothing left; not a gib | tg `mob/living/death.dm` dust |
| health.md §9 | Radiation damage removed from out of scope; genetic damage and mutations stay out | — |
| armor.md §3, §5, §8 | Radiation suit and hood protect only together (every body part covered); hardsuits give none; radiation closets hold a suit, a hood and a geiger | tg `subsystem/radiation.dm` wearing_rad_protected_clothing, `suits/utility.dm` radiation, `closets/utility_closets.dm` radiation |

## Decision log

| # | Decision | Tag | Source |
|---|---|---|---|
| 1 | Done when: two engineers start a cold engine in ~10 min; it carries the load and recharges the SMES; neglect brings warnings, countdown, blast and radiation | taste | electricity.md §2; tg `jobs/job_types/station_engineer.dm` |
| 2 | Engine-room SMES starts partly charged so the engine is the opener; PACMANs and solars stay | owner | owner 2026-12-12; tg `power/smes.dm` smes/engineering |
| 3 | In scope: explosive delam, emitters, coils, 4 gases, CO₂ decay negation, space exposure, touch-dust, continuous and delam radiation, high-power zap bands with mob damage above 7000 MeV | tg | `SM/` files |
| 4 | Out: singularity, tesla and cascade delams; anomalies; hallucination and psychologist; pull; diode disks; sliver; destabilizing crystal; explosive and stun zaps; coil discharge (grounding rods were cut here, then added 2026-12-13: see 35); other gases; pluoxium; shard | taste / SS3D | electricity.md §11; atmospherics.md §3, §12 |
| 5 | Phase order kept; phases 1 and 2 built together as EditMode models, the heat sink tuned against the crystal model | taste | — |
| 6 | Readout between phases: examine bands, glow, light, `smstatus` | taste | — |
| 7 | HE pipes and a freezer both; freezer power is an intended stake | tg | `thermomachine.dm`, `he_pipes.dm` |
| 8 | HE on a vacuum tile: virtual 2.7 K sink, C 7000, coefficient 0.1; in the pipe pass, not the sim | tg + adaptation | `he_pipes.dm`, `datum_pipeline.dm` temperature_interact |
| 9 | HE indoors: per-segment share of the pooled network, ΔT < 20 K skipped, heat into the cell through a new heat-add API | tg + adaptation | `datum_pipeline.dm` |
| 10 | Port the formula with SS3D volumes, tune one constant against a balance target | taste | — |
| 11 | HE pipe is a Surface variant; network keeps an HE segment list rebuilt with the topology. Superseded 2026-12-13: the owner asked for /tg/'s junction, the only link between HE and plain pipes | adaptation | atmospherics.md §6 line naming vs tg `heat_exchange/junction.dm` |
| 12 | Thermomachine: unary Surface device, heater mode, T1 values; SS3D-Art's freezer and heater models as two prefabs of one machine, starting cold or hot like /tg/'s subtypes (owner, 2026-12-13) | tg + taste | `thermomachine.dm` |
| 13 | Thermomachine on the Environment channel so it outlasts the emitters in a brownout | adaptation | electricity map shed order; challenge C3 |
| 14 | Thermomachine panel has no ID gate | tg | `thermomachine.dm` (no req_access) |
| 15 | HE glow above 500 K in; burning someone buckled to it out; no ignition from hot pipes | tg + taste | `he_pipes.dm` |
| 16 | Pipe rupture stays unbuilt; risk | SS3D | atmospherics.md §8 |
| 17 | Pure `SupermatterModel` with tg's five factor lists | tg | `SM/supermatter.dm` calculate_* |
| 18 | One `IAtmosTurfDevice` registration, stepping every 0.5 s of atmos time; atmos pause holds it | tg + implementation | `controllers/subsystem/air.dm` wait 0.5 s |
| 19 | 15% intake, merged back with waste; mole thresholds unchanged (2.5 m³ cell = 2500 L) | tg | `SM/supermatter.dm`, `supermatter_variants.dm` |
| 20 | O₂/N₂/CO₂/plasma coefficients verbatim; no pluoxium | tg + adaptation | `SM/supermatter_gas.dm` |
| 21 | New folder `Systems/Supermatter`, one-way into Atmospherics, Electricity, StructuralDamage, Comms, Health, Combat, Engineering, IdAccess, Tile, Items; seams in the lower folders | SS3D | `SystemsFolderCycleTests` |
| 22 | Space exposure ports; closed-turf melt replaced by a build refusal on the crystal's tile | tg + adaptation | `SM/supermatter.dm`; `BuildChecker` |
| 23 | Crystal immovable | tg | `supermatter_variants.dm` |
| 24 | Empty loop, 2 N₂ canisters wrenched onto connector ports | owner | owner 2026-12-12; tg `portable_atmospherics.dm` wrench_act |
| 25 | Synced: status, integrity, power band, countdown deadline; factors and gas mix only in the monitor snapshot; late joiners see the countdown, not past arcs | implementation | — |
| 26 | tg light and colour scaling and hum in phase 2; alarms phase 5; rays shader with the monitor; tg sounds under CC BY-SA 3.0 in ATTRIBUTIONS.md | tg | `SM/supermatter.dm` lights; tg README line 62 |
| 27 | Emitter bolted with a wrench, no weld | adaptation | construction.md §2 vs `emitter.dm` |
| 28 | Emitter Engineering lock works on or off; locked blocks the toggle; no unbolting while on; starts off and unlocked | tg + taste | `emitter.dm` togglelock, default_unfasten_wrench |
| 29 | Emitter is an area-APC consumer on Equipment | adaptation | electricity map (consumers on area APCs) |
| 30 | Cadence 4 × 2 s then 2–10 s; hitscan + energy VFX; 30 burn in the beam; laser armour applies | tg | `emitter.dm` fire_beam, `beams.dm` emitter |
| 31 | Beam passes glass via an emitter-only mask; window layer read in phase 3 | tg | `beams.dm` PASSGLASS |
| 32 | Combat `IHitscanAbsorber` seam; all hits add damage × 2 power, bullets damage × 0.2 below emergency | tg | `SM/supermatter_hit_procs.dm` eat_bullets |
| 33 | Coil is an `IPowerProducer` with tg's accumulator at 25%, advanced server-only on the electricity tick | tg | `tesla/coil.dm`, `energy_accumulator.dm` |
| 34 | /tg/ watts carried over unchanged; no load matching while stations draw little | owner | owner 2026-12-12 |
| 35 | Arc ladder coil 70% > rod (always) > mob 20% > machine 40% > object, range 3. Rods added 2026-12-13: without them the coils' leftover shocked the owner through the windows at 1.1 MW | tg + owner | `SM/supermatter.dm` supermatter_zap, `tesla/coil.dm` grounding_rod |
| 36 | Arc on a mob is a shock through `Electrocution.ServerArcShock`; insulated gloves block it | tg | `SM/supermatter.dm:1068`, `human_defense.dm:385` |
| 37 | Worst case ~10.4 zaps/s, one batched RPC per step (~2/s, ≤ 0.5 KB) per observer in range | tg + implementation | `supermatter_extra_effects.dm` handle_high_power |
| 38 | No coils: arcs go to people and machines, no power | tg | `supermatter_zap` |
| 39 | Monitor is a ClassicComputers console with a machine screen; no conflict with electricity.md §8 | SS3D | electricity.md §8 |
| 40 | Monitor is read-only, open to all, no bell, Engineering only | tg + adaptation | `sm_monitor.dm` |
| 41 | Monitor on Equipment power, no battery | tg | console power |
| 42 | Monitor rows and factor drop-downs as tg, without the absorption-ratio row | tg | `Supermatter.tsx` |
| 43 | Monitor drafted by replacing the bible's `reactor` card, PENDING, with the vs-SS13 comparison | SS3D | ui-bible README |
| 44 | Warnings: Engineering radio from damage 5 (60 s), Public from 75 (~30 s), 15 s countdown on Public that aborts below 100 | tg | `_sm_delam.dm`, count_down |
| 45 | Blast: tg x, mapped sublinearly with a cap; deferred demolition; resolve frame < 100 ms, slices ≤ 8 ms, drain ≤ 2.5 s | taste | `delamination_effects.dm`; structural-destruction-explosives map |
| 46 | After a delam no crystal is left | tg | `delaminate()` qdel |
| 47 | Continuous pulse with tg line insulation (Bresenham over TileMap; values on tile object data) plus delam irradiation within 20 tiles, no wall check | tg | `supermatter_extra_effects.dm`, `window.dm`, DEF radiation |
| 48 | Irradiated is its own Health condition with a rad load, toxin intake above liver clearance, burn blisters, antitoxin lowers it | adaptation | `HealthConstants.LiverClearanceRate`; challenge C2 |
| 49 | `RadiationProtection` with a `BodyZoneMask`; immune when all 7 zones are covered; suit + hood; hardsuits zero | tg + adaptation | `subsystem/radiation.dm:153`, `suits/utility.dm:214` |
| 50 | Radiation closet: 1 geiger, 1 suit, 1 hood; two in Engineering; geigers only there | tg | `closets/utility_closets.dm:142`. Owner 2026-12-13: closet not needed for now; the suit, hood and geiger are placed as items |
| 51 | Geiger shows danger 1–4, resets after 5 s | tg | `geiger_counter.dm` |
| 52 | Radiation HUD alert while irradiated; health scanner reports it | SS3D + tg | main-hud.md §9 |
| 53 | Touch-dust triggers: interact, item attack, any body collision, thrown or dropped item; ghosts exempt; ash item; inventory destroyed; +800 per body, 70 × size per item | tg + adaptation | `components/supermatter_crystal.dm`, `death.dm:101` |
| 54 | Items `StationBound` marker on the nuke disk relocates it to a random station tile; steal items are dusted | tg | `stationloving.dm`, `nuclear_authentication_disk.dm:25`, `objective_items.dm:611` |
| 55 | Layout: chamber behind reinforced windows, emitters outside, coils inside, HE array on the hull | taste | vision.md §3 |
| 56 | All sabotage levers physical; none traitor-only; Engineering access is the gate | SS3D + tg | electricity.md §2 |
| 57 | Engineering access for the room door and emitter lock; the monitor is open; ENG18 added at MVP3 (was ENG17 until develop's power-cell row took it) | tg + low-confidence | `emitter.dm` ACCESS_ENGINE_EQUIP |
| 58 | Firststation, placed by the owner by hand; agents build a scenario test room | owner | owner 2026-12-12 |
| 59 | Edge cases: no power keeps it inert; breach causes space-exposure damage; simultaneous toggles, last wins; closed valve causes heat damage; remote client in the beam takes the hit; ghosts exempt; dragged body dusted | tg | per Q49 |
| 60 | Tests: EditMode models and real-AtmosSimulation balance tests; PlayMode wiring only; MPPM for remote visuals and the beam | implementation | testing philosophy |
| 61 | Tier-B setup classes for every prefab; imports by phase; Blender needed | SS3D | agent-first composition |
| 62 | Monitor card `sm-monitor` approved as drawn | owner | owner 2026-12-12 |
| 63 | Temperature and its limit share one row, the limit a tick on the bar | owner | owner 2026-12-12; tg `Supermatter.tsx` has two |
| 64 | Arc power always neutral blue, not /tg/'s red below 1 MW | owner | owner 2026-12-12 |
| 65 | Status: Inactive wins over Notify while the crystal has no energy (damage states still come first) | owner | owner 2026-12-12; tg `get_status` order differs |
| 66 | Factors shown per second (two steps), not per tick | owner | owner 2026-12-12 |
| 67 | Arc power adds /tg/'s High Energy Bonus row above 5000 MeV | owner + tg | owner 2026-12-12; tg `sm_ui_data` |
| 68 | Tesla delamination (a roaming energy ball when the crystal delams above 5000 MeV, /tg/ `tesla` delam) wanted as a follow-up effort, not this plan; grounding rods still catch every arc, as in /tg/ | owner | owner 2026-12-13; tg `supermatter_delamination/common_delams.dm` (`/datum/sm_delam/tesla`), `delamination_effects.dm` |

## Phases

**Blind** (no running game; EditMode; buildable without the editor):

1. `design-docs`, `catalog` (done on this branch).
2. Heat sink and crystal together: `he-pipes`, `thermomachine`, `connector-port`, `sm-model`, `sm-crystal`, then `balance-tests`.
3. Feed and output: `emitter`, `arcs-coils`.
4. Monitor: `bible-card` first (owner review), then `monitor-data`.
5. Failure: `warnings-delam`, `radiation`, `geiger`, `touch-dust`.

Each blind step ends with `Testing/ui/validate.sh --steps compile,editmode`, and one PR per numbered step from 2 onwards.

**Rig** (one batch on the owner's machine, Unity editor):

6. `art-sound`, `prefab-recipes`, `monitor-ui-port` (after the card is approved), `map-engine-room` (the test room), `scenarios`, `tune`. Then `validate.sh` with the scenario and mppm steps, plus `visual` for the crystal, the monitor and the HE glow.

`docs-sync` runs with every PR.

## Done when

| Check | Lane | Tier | Todos |
|---|---|---|---|
| A 1500 MeV N₂ engine holds integrity in a working loop | blind | EditMode (real AtmosSimulation) | `sm-model`, `he-pipes`, `thermomachine`, `balance-tests` |
| A blackout with only the HE loop doesn't delaminate a running engine | blind | EditMode | `balance-tests` |
| Stopping the loop, or leaving waste unfiltered, ends in a delamination | blind | EditMode | `balance-tests` |
| Emitter shots raise the crystal's energy; coils put that energy on the grid and the SMES charges | rig | PlayMode | `emitter`, `arcs-coils`, `scenarios` |
| Warnings reach Engineering, then Public; the countdown aborts on recovery; the blast fires within frame budget | blind + rig | EditMode schedule + PlayMode blast | `warnings-delam`, `scenarios` |
| Radiation: walls stop most of it from a healthy crystal; a suit and hood together protect; irradiation wears off and antitoxin shortens it | blind | EditMode | `radiation` |
| Touching it dusts a body and consumes an item; the disk relocates | blind + rig | EditMode + PlayMode | `touch-dust`, `scenarios` |
| A remote client sees the glow, arcs and countdown, and takes the beam's burn | rig | MPPM | `sm-crystal`, `arcs-coils`, `scenarios` |
| The monitor shows integrity, energy, arc power, moles, temperature against the limit, waste, factor breakdowns and the gas mix | blind + rig | bible card approved + EditMode snapshot + visual | `bible-card`, `monitor-data`, `monitor-ui-port` |
| Canisters wrenched onto connector ports fill the loop | blind + rig | EditMode + PlayMode | `connector-port`, `scenarios` |
| Two engineers start a cold engine on Firststation within ~10 min, and it carries the load | rig | hand test (no automated tier can judge a cold start by players) | `map-engine-room`, `tune` |

## Balance findings

From `SupermatterBalanceTests` and a throwaway probe on the same rig (3×3 N₂ chamber at 200 mol a tile, 1500 mol N₂ loop, 20 HE segments in space, a volume pump at 500 L/s, freezer at 73 K), 2026-12-12:

| Setup | Result |
|---|---|
| HE + freezer + filter, 1500 MeV | holds; chamber 288 K against a 626 K limit, loop 120 K, integrity 100% after 10 min |
| Freezer only, no HE, 1500 MeV | holds; chamber 256 K |
| HE only (freezer lost), emitters still firing | the crystal's tile reaches 373 K, waste plasma ignites, chamber burns at ~1150 K; integrity 84% at 6 min, 57% at 15 min |
| HE run of 10, 20 or 40 segments | barely differs: the pump's throughput and the waste fire limit the loop, not the pipe area |
| Blackout (emitters and freezer off) | power decays to ~225 MeV in 10 min, integrity 100% |
| Loop stopped (pump, filter, freezer off) | waste ignites within a minute; delamination at ~13 min |
| Filter off, loop running | the crystal's tile ignites at ~5 min; integrity below 90% at ~6.5 min |

So the HE constant stays at /tg/'s 0.1. The freezer is what keeps the waste below ignition, which matches decision 7 (freezer power is an intended stake): in a brownout, engineers have minutes to stop the emitters. SS3D's fire energy (`AtmosFluxConstants.FireEnergyPerMole`, 500 kJ) dwarfs the crystal's own waste heat (~76 kW at 1500 MeV), so ignition decides most outcomes.

On the matter ledger ([matter model](../../architecture/2026-12_matter-model.md)), same rig, 2026-12-16. The first table holds to within a few kelvin, so no value changed beyond the heat sinks' capacities, scaled ×1.267 with the gases' specific heats. New interactions, from a throwaway probe at 1500 MeV:

| Setup | Result |
|---|---|
| Emitters holding 2500 MeV or more, same loop | waste ignites; integrity 56% after 12 min at 2500 MeV, 32% at 5000; delamination at ~10 min at 9000 |
| 10 L of water boiled into a healthy chamber | chamber peaks at 318 K, the steam condenses, no harm |
| 20 L boiled into a healthy chamber | waste ignites; integrity 75% after 10 min |
| A bucket (5 L) on the floor of a chamber burning since the freezer stopped | boiling takes ~250 K out of it for a few minutes, integrity 66% against 60% at 15 min |
| 20 L on that floor | steam becomes a third of the mix, the crystal makes far more heat and waste: delamination ~6 min later, with the freezer back on or the emitters off as well |
| Filtered waste into one canister for 15 min | freezer on: 121 K, 5.9 MPa of unburnt plasma and oxygen (1:3.6). Freezer off: 340 K, 11.8 MPa, nearing the 373 K at which gas now burns in a canister too |

Canisters still have no pressure or temperature limit (matter model Decision 101 left /tg/'s out), so a warmed waste canister would burn without bursting.

## Arc and coil timing

Checked against tgstation @ 2118c24 (sparse clone, 2026-12-12) and an EditMode run of the whole chain (`SupermatterArcResolverTests.Engine_At1500MeV_WithFourCoils_RampsToAboutAMegawatt`):

- **Arc energy is integrated over `SSmachines` time**, not per atmos tick: `process_atmos` (every 0.5 s) adds `power × rate × Δt` where Δt is the `SSmachines` seconds since the last add (2 s chunks). Over time that is `power × rate` joules per real second, which is what `SupermatterZapAccumulator` integrates per 0.5 s step. Same for the high-energy pool.
- **A normal arc fires when `last_power_zap + (4 − P/1000) s < world.time`** and takes 10% of the pool. Atmos ticks quantise it: every 3.5 s at 1000 MeV, 3 s at 1500. The pool settles at ten intervals' worth, so the arc stream takes ~30 s to reach steady strength (90% after ~66 s at 1500 MeV). While the crystal is at 0 MeV, /tg/ keeps resetting `last_power_zap`, so the first arc after waking comes a full interval later; ported.
- **The coil releases with a 25 s time constant:** from a steady input it puts out 50% after ~17 s and 90% after ~58 s. /tg/'s `energy_accumulator.dm` header says 40 s and 2 min; that matches an older 4%-per-2 s-tick release, not the closed form it now runs with `seconds_per_tick` in seconds. The digest repeated the header; the closed form is what's ported.
- **Together** (pool lag on top of the coil): about half of steady output after ~45 s and 90% after ~2 min, so the header's numbers happen to describe the whole engine.
- **Output:** four coils inside range keep ~60% of the arcs (each takes 25%, the arc passes 75% on until it falls under 240 kJ). At 1500 MeV on N₂ (1.56 MW of arcs) that is ~0.95 MW, i.e. ~950 kW on the grid per decision 34.
- Coil and emitter run on SS3D's 0.2 s electricity tick instead of /tg/'s 2 s `SSmachines`; the coil's closed form makes that exact, and the emitter only gains resolution.

## Risks

1. **Art imports need Blender,** which the rig host doesn't have. Shows early: the first `art-sound` attempt. Stand-ins keep every blind step unblocked.
2. **Balance in SS3D units:** /tg/'s numbers assume its pipe volumes, and with /tg/ watts the engine will dwarf today's station load. Shows early: `balance-tests` failing to hold 1500 MeV with a reasonable HE run.
3. **CO₂ without its pluoxium cost** may make a CO₂ engine trivially safe and strong. Shows early: a balance-test variant with CO₂.
4. **A hot loop can't rupture** (`atmospherics.md` §8 is unbuilt), so over-pressurising has no penalty. Shows early: playtesters running the loop at extreme pressure.
5. **A burning chamber decides the outcome** (Balance findings): a lost freezer means a fire, not a slow warm-up. Shows early: the playtest brownout.
6. **Arc and radiation cost at Metastation scale** (line walks and target searches each step). Shows early: the ProfilerMarkers in `arcs-coils` and `radiation` during the MPPM run.

## Implementation notes

Phase 5 (failure), 2026-12-12, where the build went past or around the todos:

- **Re-doses add up.** /tg/ ignores a pulse on someone already irradiated; here each pulse adds a quarter dose up to a full one, so standing in the beam keeps the load up instead of letting a first light dose run out.
- **Radiation toxin comes in as a health modifier.** `HumanHealthController` is over the class-size cap, so `BodyRadiation` is its own component and adds its toxin after the liver's clearance each tick; the pool reads one tick's clearance high while irradiated (health map Pitfalls).
- **The HUD reads the local player's flag statically** (`BodyRadiation.LocalPlayerIrradiated`), like invincibility, so `MainHudSubSystem` (over the cap too) didn't grow.
- **Insulation is derived, not authored:** the occupancy evaluator gives walls, windows, doors and girders /tg/'s values and finds reinforced ones by name, so no tile asset changed.
- **The geiger has no on/off switch and no scan-a-person**; it always reads.
- **Touch-dust by contact is a shell sweep**, not a collision callback: walls of the crystal's own colliders grown by 8 cm, checked every 0.1 s on the server, catches walking, crawling, dragged and thrown bodies and loose items alike.
- **Ash needs the `AshPile` item** from `prefab-recipes`; until then a dusted body leaves nothing.

Close-out, 2026-12-14:

- **Firststation carries the engine.** The owner built the engine room by hand; it replaced `Firststation.json`, and the scenarios keep their compact rigs built in code. `delam_perf.py` (`Testing/performance/`) measures a delamination on it.
- **Tune signed off by the owner's hand test:** with a proper cooling loop the engine runs stable with slack for riskier setups, and switched on with no cooling it spirals into a delamination, which is the intent. /tg/'s power numbers stay.
- **HE pipes don't glow above 500 K yet** (`atmospherics.md` §6). Deferred by the owner to a follow-up; the engine works without it.
- **Big blasts** got one distant boom heard through walls and a station-wide shake for a devastating blast (/tg/ `shake_the_room`), in place of a burst of per-tile break sounds; see the structural-destruction map.
