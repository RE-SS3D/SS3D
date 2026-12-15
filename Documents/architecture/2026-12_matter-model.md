> Implements: [chemistry.md §2](../design/chemistry.md#2-reagents), [§4–§6](../design/chemistry.md#4-reactions), [§8–§9](../design/chemistry.md#8-bloodstream--feeding-the-existing-systemic-model); [atmospherics.md §3](../design/atmospherics.md#3-the-gas-set), [§5](../design/atmospherics.md#5-fire); [health.md §2–§3](../design/health.md#2-damage-model--two-tiers); [cleaning.md §2](../design/cleaning.md#2-mess)
> Touches systems: substances, atmospherics, liquids, health, networking-session, persistence
> Status: in-progress

**Progress:** Phases 0 and 1 done on `feature/matter-model` (PR A, the foundation; Decisions 23–30 were taken during phase 1 with the owner away and await their review). Phases 2 and 3 done on `feature/matter-model-heat` (PR B, stacked on PR A); Decisions 32–45 were taken while building them and await review. PR B opens once its scenarios pass and PR A merges. #1786 (floor liquids for every reagent) merged on 2026-12-15, so phase 4 is unblocked.

# Matter model: one substance model across atmos, liquids, chemistry and bodies (Dec 2026)

Atmos, floor liquids, chemistry and metabolism all describe the same thing: a mix of substances in a place, flowing to other places and reacting there. Today each one has its own registry, units, heat model and tick, and they meet through one-off calls. This effort gives them one substance registry, one mix-and-heat contract, one way to move matter between places, and one reaction engine. It keeps four separate solvers: gas, floor liquid, containers and bodies each move matter by their own rules.

The point is the links between systems. Water boils into vapour and condenses on a cold floor. A hot beaker warms the room. A poisoned body bleeds poisoned blood. Plasma burns by the same recipe in a room, a puddle or a tank. Each link becomes one rule at one place, where a test can check that mass and energy are conserved.

## Starting state (2026-12-14, develop `0e60c6045`)

- **Registries.** `ReagentRegistry` (`CoreReagentRegistry.asset`) holds 13 reagents and 2 recipes. Each `ReagentDefinition` has molar mass, mL per mole, boiling, freezing and flash points, metabolism rate and overdose threshold. Atmos has its own four `GasDefinition` assets (O₂, N₂, CO₂, plasma), each with molar mass and specific heat. `GasDefinition.LinkedReagent` exists but is unset in all four. `AtmosConstants.MaxGasTypes` is 64.
- **Units.** Atmos moves moles at a cell temperature. Containers hold `MixtureEntry { string ReagentId, float VolumeMl }`. Floor liquid holds litres.
- **Heat.** Atmos conserves energy with specific heat per gas. A container's temperature is a `SyncVar` that lerps toward the cell's temperature (`SubstanceContainer.TickTemperature`), reading atmos but never writing back. A recipe changes it by a flat `_thermalDeltaKelvin`, whatever the volume. Floor liquid has no temperature.
- **Reactions.** `ReactionResolver` matches container recipes on a pour, gated by temperature. `ReactAtmosJob` hardcodes one gas reaction, the plasma burn. The two share nothing.
- **Bodies.** `SystemicPools` is three unitless floats: blood ratio, oxy debt and toxin. There is no bloodstream mix, stomach or kidney. The only toxin source is plasma in the air, as a formula (`HealthEnvironmentExposure.ToxinIntakeFromPlasma`, mole fraction × 0.08). `MetabolismRate` and `OverdoseThresholdMl` are never read.
- **Links that exist.** Breathing takes 0.05 mol of O₂ from the cell and puts the same moles of CO₂ back (`HumanHealthController.ApplyBreathExchange`); it is the only exchange that conserves mass. Pipes move moles to and from turf by direct calls. Floor liquid reads wind by `AtmosWind.Sample` per tile. Container hazards (`HazardKind`: foam, gas release, ignition, flash-freeze, small blast) reach only a logging stub.
- **No phase change anywhere.** No evaporation, boiling, condensation, smoke or vapour. Boiling points are unused.
- **Ticks.** Atmos ticks every 0.2 s (share gas → react → conduct heat). Floor liquid steps every 0.2 s on the server main thread, keyed by `TileCoord` in a dictionary. Containers tick every frame in `SubstancesSubSystem.Update`. Health ticks on its own.
- **#1786** (merged 2026-12-15, after this starting state) turns floor liquid from gib blood into any reagent. It keeps up to four kinds a tile as a byte index into `ReagentRegistry`, adds drying, footprints, mopping and deep pools, and hooks fire, freezing, drains and breaches to atmos one by one (`FloorLiquidFire`, `FloorLiquidHeat`, `FloorLiquidHazards`).

## Model

### Reservoirs

A **reservoir** is a place that holds a mix. Each kind keeps the layout and unit that suit it:

| Reservoir | Storage | Unit inside | Shape | Ticks |
|---|---|---|---|---|
| Gas cell | atmos native arrays | moles + temperature | dense grid | Burst, every tick |
| Floor tile | native arrays on the atmos cell index (phase 3) | litres + heat | sparse grid, active list | Burst, sleeps when quiet |
| Pipe network | `GasPipeNetworkRecord` | moles + temperature | graph | atmos tick |
| Container | `SubstanceContainer` | mL + heat | one object each | on change; heat while off ambient |
| Stomach, blood | body mixes on the health controller | mL | two per body | health tick |

### Substances

The reagent is the only substance definition. A reagent may carry **gas-phase data** (specific heat as a gas, visual profile, toxicity, panel colour and symbol). When the registry is built, every reagent with gas-phase data gets a compact **gas index** (at most 64), which is what atmos arrays use. `GasDefinition` stops being a separate asset.

Each reagent also gets heat capacity per phase and latent heat of vaporisation and fusion. A liquid below its freezing point is **frozen**: a flag on the liquid, not a solid item.

At runtime every reservoir and every network message names a reagent by its `ushort` **registry index**. String ids are for authoring and for saves only. Clients check a hash of the registry when they connect.

### The mix contract

Inside a reservoir, a mix is whatever layout that reservoir uses. Between reservoirs, matter always moves as **(reagent index, moles, joules)**. Temperature is derived: heat ÷ heat capacity. Reagents already carry molar mass and mL per mole, so converting is cheap.

### The exchange ledger

Links between reservoirs don't call each other directly. Each link posts to a ledger:

- a **request**: "take up to X mol of reagent r from cell n", answered with what was actually taken;
- a **deposit**: "put Y mol and Z J into cell n" (or a floor tile or container).

The exchange stage grants requests in a fixed order, scaling them down when a reservoir can't cover them, as edge flow already scales a cell's outflows. A requester reads what it got on the next tick. The ledger is the one place a conservation test can check every boundary.

### The matter tick

Every 0.2 s, in this order:

1. **Atmos**: share gas, react, conduct heat (as today).
2. **Floor liquid**: spread, wind, drying.
3. **Exchange**: grant the ledger. This covers evaporation, boiling, condensation, venting container heat, bleeding onto the floor, breathing and inhaling.
4. **Reactions**: rate-mode recipes in every reservoir that has matching contents.

Containers react **instantly on a change** (a pour, a heat step), as chemistry §4 says, and join the batched exchange only while they're more than about 1 K from their cell. Floor tiles and containers sleep when quiet. Bodies post to the ledger from health's own tick.

### Reactions

One `RecipeDefinition` shape covers every reservoir:

- ingredients, products and an optional catalyst, by reagent;
- a temperature window;
- **energy released per mole** (negative for endothermic);
- a **mode**: *instant* (the whole ratio at once, for containers) or *rate* (a share per second while the conditions hold, for fire);
- **where it runs**: any of container, floor, gas and body.

At load the recipes compile into a Burst table. `ReactAtmosJob` reads that table instead of its plasma constants. The plasma burn is the first rate recipe, and fuel pools burning is a floor recipe instead of `FloorLiquidFire`'s hook.

### Phase changes

- **Drying** keeps #1786's stylised per-reagent `DrySeconds`. A reagent with a gas form now goes into the cell's air as vapour instead of vanishing. Stains still dry where they lie.
- **Boiling**: above its boiling point, a liquid turns to gas as fast as its heat allows, with latent heat taken from the liquid.
- **Condensation**: a gas cell colder than a vapour's boiling point and holding more than a threshold of it drops the excess as liquid onto its floor tile, giving the latent heat back to the air. A simple threshold, with no vapour-pressure curve.
- **Freezing**: below the freezing point a liquid is frozen and doesn't run (#1786's `FloorLiquidHeat` behaviour, now driven by the tile's own heat).
- **Open and sealed**: every container exchanges heat with its cell. Only an open container exchanges matter (evaporation, boiling off, condensation). A sealed container that boils doesn't pressurise or burst in this effort.

**Water vapour** joins the gas set as the fifth gas.

### Bodies

Each body gets two reagent mixes next to `SystemicPools`:

- **Stomach**: drinks and pills go here. It passes reagents to the blood at a slower, per-reagent rate (chemistry §9).
- **Blood**: injection goes here directly. While a reagent is there it applies its effect to the existing pools for every mL, and the liver clears its `MetabolismRate` share a second, scaled by the liver's function (chemistry §8, health §3). Going over `OverdoseThresholdMl` feeds the toxin pool.

The blood ratio stays a `SystemicPools` value, so health's blood bands (85/80/60/40 %) and their tests don't move. Bleeding takes a proportional share of the blood mix with it: the blood on the floor carries what the body carried.

Once metabolism works, inhaled toxic gas goes into the blood through the lungs as moles of that reagent, instead of the mole-fraction formula. It is tuned so a standard plasma exposure ends at today's toxin level. Antitoxin then treats inhaled and drunk poison the same way.

### Networking and saves

- **Network:** containers sync (`ushort`, mL) entries plus temperature; floor liquid syncs as #1786 does; stomach and blood are server-only and show through the health scanner and examine (chemistry §11). Nothing else new.
- **Saves:** reagents are always saved by string id. A runtime index is never written, so reordering the registry can't corrupt a map. Saved atmos gas data maps through the reagent id on load. No schema version bump unless a phase needs one.

## Decisions

Settled in an implementation grill on 2026-12-14/15.

| # | Decision |
|---|---|
| 1 | Scope: build the substrate plus one tested end-to-end slice per link. Chemistry gameplay (dispenser, analyzer, syringes, pills, IVs), virology, botany, food and foam stay out and get their own plans on top. |
| 2 | Phases: liquid ↔ gas for every reagent with a gas form; frozen is a flag on a liquid, not a solid item. /tg/'s `water_vapor` gas and SS14's evaporating puddles are the precedent. Design changes below. |
| 3 | Between reservoirs, matter moves as moles and joules. Each reservoir keeps its own unit inside and for display. |
| 4 | Heat is real energy: heat capacity per phase, energy per mole per reaction, latent heat. Replaces the flat `_thermalDeltaKelvin`. |
| 5 | The reagent is the single substance root, with optional gas-phase data. Atmos gives gas-capable reagents a compact index (≤64). `GasDefinition` as a separate asset goes away. |
| 6 | `ushort` registry index at runtime and on the network; string ids in authoring and saves; registry hash checked at connect. |
| 7 | Bodies get stomach and blood reagent mixes next to `SystemicPools`. The blood ratio stays a pool. Bleeding carries a proportional share of the blood mix. |
| 8 | /tg/-style metabolism: per-reagent rate, liver function scales toxin clearance, stomach feeds blood more slowly. Kidneys and per-organ metabolizers can come later through the same contract. |
| 9 | One ordered matter tick at 0.2 s: atmos → floor liquid → exchange → reactions. Containers react on change and leave the per-frame loop; quiet containers and tiles sleep. |
| 10 | Every new link goes through the exchange ledger (requests and deposits, scaled when short). Breathing and pipes move onto it in phase 4, behind their existing tests. |
| 11 | Floor liquid moves onto the atmos cell index as native arrays with an active list, in Burst, with a heat value per tile, inside this effort, after #1786 merges. #1786's behaviour and owner-tuned numbers are kept; `liquid_perf.py` guards against regressions. |
| 12 | One recipe asset with an instant or rate mode and the reservoirs it runs in, compiled to a Burst table. The plasma burn is the first rate recipe; existing fire tests must pass unchanged before `ReactAtmosJob`'s hardcoded path is deleted. |
| 13 | Drying stays stylised but sends vapour to the air; boiling uses latent heat; condensation is a threshold. Water vapour is added as a gas. |
| 14 | Inhaled toxic gas reaches the toxin pool through the blood once metabolism lands, tuned to today's exposure. |
| 15 | No new network sync beyond the id change; stomach and blood are server-only. |
| 16 | Saves keep string ids; no schema bump unless a phase needs one. |
| 17 | Phase order puts the body (phase 3 below) before the liquid port: it has the most gameplay value and needs only the registry and heat. |
| 18 | Budget: liquid + exchange + reactions at most 1 ms per server tick in a normal round, at most 2 ms with a 5,000-tile flood and a breach, and 0 allocations a tick. Measured in phase 0, enforced from phase 4. |
| 19 | Every container exchanges heat with its cell; only an open one exchanges matter. No pressurised or bursting containers in this effort. |
| 20 | This effort wires gas release (gas into the cell through the ledger), ignition (the existing hotspot path), flash-freeze (heat out of the cell through the ledger) and small blast (the existing blast model, small yield). Foam stays in the chemistry gameplay plan. |
| 21 | The design changes below go in the same branch as this doc. |
| 22 | Three PRs, not one per phase (owner, 2026-12-15): develop moves too fast for seven reviews in a row. The docs ride with phases 0 and 1. |

Taken while building phase 1 (2026-12-15), with the owner away; each is cheap to revisit before PR A merges.

| # | Decision |
|---|---|
| 23 | A floor tile's kind stays a byte, the registry index plus one: a tile packs four kinds in one `uint` on the wire, and the registry holds 20 reagents. It widens with phase 4's native arrays if the registry passes 254. |
| 24 | Plasma's molar mass is the gas's 78, which atmos reads; the plasma reagent's 40 was read by nothing. The phase 0 pin moved with it, and gained nitrogen and carbon dioxide. |
| 25 | Liquid and solid heat capacities and latent heats are real-world J/mol. A gas atmos carries keeps its tuned specific heat as its gas heat capacity (oxygen 2, nitrogen 20, carbon dioxide 3, plasma 10), which the fire is tuned on; other reagents' gas heat capacity is real. Phase 5 must reconcile the two scales before water vapour joins: evaporating a mole of water takes 40,650 J, while a standard cell holds about 0.6 MJ in atmos's units. |
| 26 | A gas index is a reagent's place among the gas reagents in registry order. The core four come first, in `AtmosConstants`' order, as fire and breathing read them by constant; atmos logs an error at start if they don't. Carbon dioxide's freezing and boiling points are both 195 K: it sublimes. |
| 27 | Gas marker saves keep their fractions by slot and gain the reagent id of each slot (`gasIds`), so a map loads alike after the gases are reordered; a map saved before has the core order. Map-editor liquid balls already save string ids and stay that way on the wire, as editor traffic. |
| 28 | The registry hash travels in its own broadcast before the hello, like the identity, since the hello and result can't gain fields. A client refused at its own protocol reads it as a content mismatch. |
| 29 | Substances no longer reaches into atmos or tile: atmos reads the registry, so the reverse would add a Systems folder cycle. Containers read the air temperature through `ICellTemperatures` (phase 2's `ICellAir`), which atmos provides; `GasVisualProfile` moved to substances with the gas form. |
| 30 | String ids stay on the container's API at the edges (`Add(string, …)`), for code that names a reagent by `ReagentIds`; the mix, the SyncList and the resolver go by index. |
| 30a | After review (2026-12-15): atmos reads the registry from the substances subsystem instead of a field of its own, so the registry the handshake hashes is the only one. Before the network hub is up (a dedicated server's scene objects start first) `SubstancesSubSystem.CurrentRegistry` is the hub prefab's, the same asset, so a container still seeds its contents, and an authored id the registry lacks logs an error. The handshake's rule is `ProtocolVersion.Accepts`. `mppm:container` has a remote client read a mug's contents as the host fills and pours it, and again after it reconnects. |

| # | Decision |
|---|---|
| 31 | Heat units until phase 5 (owner, 2026-12-15, option 1): containers keep real joules, and heat converts to atmos's tuned scale where it crosses into a cell. The rate is station air's heat capacity in atmos's units over its real one at constant volume (5/2 R a mole): 0.789. A joule a beaker loses warms a station cell as much as it would warm real air of the same moles. `AtmosCellAir` does it; phase 5 puts both on one scale and removes it. |

Taken while building phase 2 (2026-12-15); each is cheap to revisit before PR B merges.

| # | Decision |
|---|---|
| 32 | The vessel holds heat too: 0.3 J/K per mL it can hold, glass's. Without it the same recipe warms any amount of its own mix by the same kelvin, since its energy and its products both scale with the batch; with it, 5 mL reacting warms a vial about 4.6 K and a 500 mL beaker 0.6 K. An empty container still has a temperature. |
| 33 | A recipe's energy is per mole of ingredients used, positive when it releases heat. Product C is 375 J/mol and heat product 2,842.1 J/mol, so a 100 mL batch's own liquid warms by the 5 K and 40 K it did; in a 100 mL vessel it warms by 4.6 K and 37 K. Products come out at the mix's temperature before the energy lands. |
| 34 | A container trades heat with its cell by Newton's law, solved exactly for the two bodies so neither overshoots, through a conductance that grows with the vessel's surface (capacity to the 2/3), 22.4 W/K for 100 mL: a full mug settles at the 5 % a second it did. Within 1 K of the air it settles the rest at once and sleeps; a fifth of the sleeping containers are checked each tick for air that changed under them. Over a cell with no gas it keeps its heat. Atmos calls the step after its own tick, standing in for the matter tick's exchange stage until phase 5. Contents count their liquid heat capacity whatever their temperature; phase 5 brings phases into it. |
| 35 | A heat step reacts only a mix that matched a recipe but for its temperature, and raises no hazard: near misses and bad pairs stay pour events, so a mix sitting off a recipe isn't a hazard every tick. |
| 36 | `ICellTemperatures` became `ICellAir`: the air's temperature and heat capacity, heat in and out, gas in, and a flame. Gas release puts the mix's gas-form reagents into the cell at the mix's temperature; a mix with none releases nothing until water vapour joins in phase 5. Ignition is a 1,000 K flame on the cell (a spark's, through `AtmosIgnition`), so floor fuel catches too. Flash-freeze takes 200 J a mL from the contents and as much from the air, about 9 K off a station cell for 100 mL. Small blast is the blast model at yield 45, falloff 30, half a minibomb. Foam still only logs. |
| 37 | `AtmosSimulation` (1,027 lines) and `AtmosSubSystem` (937) are over the class-size cap (G3), so the heat seam reads and writes cells through their public calls from `AtmosCellAir`, and the partial shrank to a binding. |

Taken while building phase 3 (2026-12-15); each is cheap to revisit before PR B merges.

| # | Decision |
|---|---|
| 38 | The stomach and blood live on `BodyReagents`, a plain component on `Human.prefab` (no network), which steps them as an `IHealthEffectModifier` on health's 1 Hz tick. `HumanHealthController` (1,201 lines) is over the class-size cap, so nothing new goes in it; the pure steps are `BodyChemistry`. |
| 39 | A reagent works on the pools for every mL in the blood, every second, and the liver clears a share of it a second (`MetabolismRate`, now 1/s, 5 % by default, at least 0.05 mL/s), times the liver's perfused function. A fixed mL a second made a dose's harm grow with its square: 10 mL drunk did nothing and 30 mL killed. A failed liver clears nothing, as /tg/'s liverless metabolism. |
| 40 | The stomach passes a tenth of each reagent a second to the blood, at least 0.5 mL/s. It holds 1 L; the blood carries up to 500 mL of reagents besides blood. Injected blood refills the blood volume as a transfusion does and never enters the mix. |
| 41 | An overdose adds 0.05 toxin a second for each reagent past its threshold. A reagent that isn't a medicine has a threshold of 1,000 mL, past what the blood holds, so no drink overdoses; antitoxin's is 30 mL. |
| 42 | The slice has two new watery reagents: toxin (+0.01 toxin a mL a second) and antitoxin (−0.002). 10 mL of toxin drunk peaks at about 0.54 toxin after 30 s, enough to retch (0.25) and short of critical (0.75); 30 mL reaches about 3.8; a liver at half function lets 10 mL go over twice as high. 10 mL of antitoxin clears about 0.4 over its course, the medkit antitoxin's dose at once. |
| 43 | Lost blood carries its share: the blood ratio's drop over a tick is the share each reagent loses, and `WoundVfx` mixes it into the next drop under a wound (`ServerDrip` with what it carries). Blood a cover keeps in still takes its share, which falls with the next visible drop. |
| 44 | The health scanner lists the blood's reagents by name and mL, most first, up to four (BLOODSTREAM, in the scan message: `Protocol-Bump: yes`). Examine shows none: its lines are built on the client from synced state and Decision 15 keeps the mixes on the server; /tg/'s examine doesn't list them either, its analyzer does. |
| 45 | `dose <target> <reagent> <ml> [drink\|inject]` stands in for syringes and drinking until the chemistry plan. An admin full heal empties both mixes. An invincible body still metabolises but its pools don't move. Retching doesn't yet empty the stomach. |

## Phases

Phase numbers follow the build order (Decision 17). The phases ship as three PRs (Decision 22):

| PR | Phases | Why together |
|---|---|---|
| **A: Foundation** | docs, 0, 1 | Phase 1 (gases onto reagents, integer ids, protocol bump) touches atmos, substances and network messages, so it conflicts with develop most and should land first and fast. Phase 0's baselines prove it changed nothing. |
| **B: Heat and bodies** | 2, 3 | Both build only on the registry; mostly new code, so few conflicts. Together they give the first playable slice. |
| **C: Matter tick** | 4, 5, 6 | The liquid port, ledger and reaction engine depend on each other and share Decision 18's budget, so they are profiled and reviewed together. |

A PR opens upstream only once its last phase passes validation; upstream develop is merged into the active branch at the start of every session.

### Phase 0: baselines

- [x] EditMode conservation fixtures: total moles and energy in a sealed atmos room over N ticks; total litres on a sealed floor (after #1786); a container's heat through a pour. In `Tests/EditMode/Matter/` (`MatterBaseline*Tests`); each pin logs `[matter-pin] name=value`.
- [x] A server benchmark in `Testing/performance/`: a 5,000-tile flood with a breach, plus a normal round, reporting the liquid step, atmos tick and allocations. Records Decision 18's numbers on today's code. `matter_perf.py` and `MatterPerfAutomation` ([runbook](../../Testing/performance/README.md#matter-budget)). Firststation has only 1,558 floor tiles within reach of the spawn, so the 5,000-tile point waits for a bigger map; the numbers below are at 1,558.
- [x] Pin today's behaviour that later phases must keep: plasma fire spread and burn numbers, breath exchange, toxin from plasma exposure over 60 s, #1786's drying times. Also the gas table, every reagent's physical numbers and the floor catalog's tuned numbers, which phase 1 moves.

**Checks:** EditMode; targeted perf run.

**Today's budget numbers** (development player, Ryzen 7 5700X, Firststation, `matter_perf.py run --gamescope`, 2026-12-15), per server tick, p50 / p95; the last column is what a frame a tick fired in allocated over a quiet one:

| Sample | Atmos tick | Floor liquid step | Allocated |
|---|---|---|---|
| Normal round | 5.0 / 5.6 ms | 0 | 62 KB |
| 1,558 tiles flooded | 4.9 / 5.5 ms | 5.4 / 10.6 ms | 137 KB |
| The same, hull breached beside it | 5.0 / 5.6 ms | 6.0 / 11.1 ms | 93 KB |

Decision 18 asks at most 1 ms in a normal round, 2 ms with a 5,000-tile flood and a breach, and nothing allocated. Today's step is five times over at a third of that flood, and the atmos tick alone takes 5 ms on Firststation. Phase 4 has the most to win; the allocations are not yet split between the two channels (the run's Profiler captures can).

**What the baselines found** (constraints for later phases):

- The plasma burn releases exactly 500,000 J per mole burned, and one tick burns an eighth of a cell's plasma at 10 mol with 40 mol O₂ (1.25 mol, the cell to 1,350 K). Phase 6's rate recipe carries both.
- A breath keeps the cell's temperature, not its energy: CO₂ goes back at the air's temperature, and its specific heat (3) isn't O₂'s (2). Phase 5 moves the breath onto the ledger as moles and joules; it must keep the pinned moles and decide which of the two it keeps.
- A healthy liver clears the toxin of air up to about 37 % plasma: 10 % never builds, 50 % reaches 0.6 in a minute and pure plasma 3.0. Decision 14's tuning starts from these.
- A sealed floor keeps its total litres to within 0.001 %, but each kind drifts by up to 0.2 % as tiles mix (water −0.11 %, welding fuel +0.21 % over 1,500 steps). Phase 4 must do no worse, and the ledger's conservation checks need per-kind totals, not only the floor's.
- A litre of water on one tile dries in 147 s against its `DrySeconds` of 120, since it dries off its surface; what stains dries in exactly its own.
- Every reagent liquid at room temperature is a floor kind, plasma and the test precursors included; untuned ones dry up in 120 s.

### Phase 1: one registry, integer ids

- [x] Gas-phase data on `ReagentDefinition`. Move O₂, N₂, CO₂ and plasma onto reagents, keeping each gas's current molar mass and specific heat exactly.
- [x] Registry build gives the compact gas index; atmos reads it instead of `GasDefinition`. Delete `GasDefinition` and the gas assets.
- [x] Heat capacity per phase and latent heats on every reagent; values for the current 13 reagents and the four gases.
- [x] `ushort` reagent index in `MixtureEntry`, `SubstanceContainer`'s SyncList, floor liquid kinds (a byte, index + 1: Decision 23) and network messages. String ids stay in saves (Decision 27).
- [x] Registry hash in the connect handshake, rejected the same way as a protocol mismatch.

**Checks:** EditMode (registry build, index round-trip, save by string id loads after the registry is reordered); `scenarios:Atmos`; phase 0's atmos fixtures unchanged. `Protocol-Bump: yes`. `MatterRegistryTests` covers the first three.

### Phase 2: real heat in containers

- [x] A container stores heat; temperature is heat ÷ heat capacity of its contents and vessel (Decision 32).
- [x] Recipes release energy per mole instead of `_thermalDeltaKelvin`. Convert the two existing recipes so a 100 mL batch matches today's change in Kelvin (Decision 33).
- [x] Containers leave `SubstancesSubSystem.Update`: they react on change and exchange heat with their cell on the matter tick while more than 1 K off, posting the heat to the cell (venting, chemistry §5). Decisions 31, 34, 35.
- [x] Wire the hazards (Decision 20): gas release, ignition, flash-freeze, small blast (Decision 36).

**Checks:** EditMode (the same reaction warms a 5 mL vial more than a 500 mL beaker; a hot container warms its cell by the same energy it loses; an exotherm past the flash point ignites the cell). `scenarios:Environment`. `MatterContainerHeatTests` covers the three, the air scale, the hazards' effect on a cell and a vacuum cell.

### Phase 3: stomach, blood, metabolism

- [x] Stomach and blood mixes on the body, server-only (`BodyReagents`, Decision 38). `ServerIngest` and `ServerInject`, with the `dose` console command until the chemistry plan adds syringes (Decision 45).
- [x] Metabolism on health's tick: per-reagent share, effects on the existing pools, liver scaling, overdose into toxin (Decisions 39–41).
- [x] Reagent effects as data (`ReagentBodyEffect`: pool, amount per mL per second) on the reagent. No parallel effect system (chemistry §1).
- [x] Bleeding takes a proportional share of the blood mix into the floor liquid it already drips (Decision 43).
- [x] The health scanner lists what's metabolising (chemistry §11); examine doesn't (Decision 44).
- [x] One end-to-end slice: drink a toxin, toxin rises; inject an antitoxin, it falls (Decision 42).

**Checks:** EditMode (metabolism rates, liver scaling, overdose, bleed carry); a PlayMode scenario for the slice; health's existing fixtures unchanged. `MatterBodyChemistryTests` covers the first and the slice; `MedicalScenarios.DrunkToxin_RaisesToxin_AndAnInjectedAntitoxin_BringsItDown` runs it through the console on a host.

### Phase 4: floor liquid on the atmos index

Builds on #1786 (merged).

- [ ] Floor tiles as native arrays on atmos cell indices with an active list; wind, temperature and edge openness read from atmos arrays, not per-tile calls. One topology: atmos neighbours plus #1786's corner pinch as a liquid-only rule.
- [ ] Spread as per-edge flux (one flow per edge, then each tile gathers), in Burst.
- [ ] Heat per floor tile; freezing driven by it.
- [ ] Remove the `Dictionary<TileCoord, Tile>` path once the fixtures and `liquid_perf.py` match.

**Checks:** phase 0's floor conservation fixture; #1786's EditMode suite; `liquid_perf.py` (floods, wading, spill, clearing) no worse than before; Decision 18's budget at a 5,000-tile flood.

### Phase 5: exchange ledger and phase changes

- [ ] The ledger and exchange stage, in the matter tick order.
- [ ] Evaporation (drying into vapour), boiling with latent heat, condensation, for floor tiles and open containers.
- [ ] Water vapour as a gas, with its look in the atmos visuals.
- [ ] Breathing and pipes move onto the ledger.
- [ ] Inhaled toxic gas goes into the blood (Decision 14), tuned against phase 0's plasma exposure pin.

**Checks:** EditMode (a ledger request larger than a cell holds is scaled and conserved; water spilled on a hot floor raises the cell's vapour by the moles it loses; a cold room with vapour condenses onto the floor; latent heat balances); `scenarios:Environment`; breath and plasma exposure pins.

### Phase 6: one reaction engine

- [ ] Instant and rate modes, and reservoir flags, on `RecipeDefinition`; compile to a Burst table at load.
- [ ] Plasma burn as a rate gas recipe; `ReactAtmosJob` reads the table. Delete the hardcoded path once phase 0's fire pins pass unchanged.
- [ ] Fuel pools burning as a floor recipe, replacing `FloorLiquidFire`'s hook.
- [ ] Container recipes run through the same table (instant mode).

**Checks:** phase 0's fire pins; #1786's fire tests; EditMode recipe matching across reservoirs; Decision 18's budget.

## Risks

- **#1786 is large.** Phase 4 rebuilds its sim. Keep its tests and numbers as the contract, not its data structures.
- **Fire tuning.** The plasma burn is tuned, and design §5 rules depend on it. Phase 6 must not change fire behaviour; that's why the hardcoded path stays until the pins pass.
- **Registry migration touches assets.** Moving gases onto reagents changes asset references across atmos prefabs and content. Do it with an editor script, not hand YAML edits, and check that every gas-reading prefab still resolves.
- **Toxin feel.** Routing inhaled plasma through the blood makes toxin build after leaving the gas. Tune against the phase 0 pin and playtest before calling phase 5 done.

## Design changes

Made in the same branch, each with its precedent:

- [chemistry.md](../design/chemistry.md) §2 and §13: reagents can be liquid or gas, and a liquid can be frozen (/tg/ `water_vapor`, SS14 puddle evaporation). §5: a reaction's magnitude is energy, so the same reaction warms a small vial more than a big beaker. §6: gas release applies to any reagent with a gas form.
- [atmospherics.md](../design/atmospherics.md) §3: water vapour joins the gas set (/tg/ `water_vapor`: wet, slippery floors and condensation).
- [health.md](../design/health.md) §2: toxic gas reaches the toxin pool through the bloodstream and metabolism.
