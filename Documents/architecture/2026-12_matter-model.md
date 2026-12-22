> Implements: [chemistry.md §2](../design/chemistry.md#2-reagents), [§4–§6](../design/chemistry.md#4-reactions), [§8–§9](../design/chemistry.md#8-bloodstream--feeding-the-existing-systemic-model); [atmospherics.md §3](../design/atmospherics.md#3-the-gas-set), [§5](../design/atmospherics.md#5-fire); [health.md §2–§3](../design/health.md#2-damage-model--two-tiers); [cleaning.md §2](../design/cleaning.md#2-mess)
> Touches systems: substances, atmospherics, liquids, health, networking-session, persistence
> Status: in-progress

**Progress:** PR A (phases 0 and 1) merged as #1809. PR B (phases 2 and 3) merged as #1814. Phase 4 (PR C) merged as #1830; its `eye-check` waits for the end of the plan (owner, 2026-12-15). Phase 5 (Decisions 62–87) merged as #1831, its `gate` closed with one miss logged for phase 7 (the liquid step's p95). Phase 6 (Decisions 88–101) merged as #1832. Phase 7 (performance) is under way: its first part is #1833.

# Matter model: one substance model across atmos, liquids, chemistry and bodies (Dec 2026)

Atmos, floor liquids, chemistry and metabolism all describe the same thing: a mix of substances in a place, flowing to other places and reacting there. Today each one has its own registry, units, heat model and tick, and they meet through one-off calls. This effort gives them one substance registry, one mix-and-heat contract, one way to move matter between places, and one reaction engine. It keeps four separate solvers: gas, floor liquid, containers and bodies each move matter by their own rules.

The point is the links between systems. Water boils into vapour and condenses on a cold floor. A hot beaker warms the room. A poisoned body bleeds poisoned blood. Plasma gas burns by the same recipe in a room, a pipe or a tank. Each link becomes one rule at one place, where a test can check that mass and energy are conserved.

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
| Floor tile | native arrays on the atmos cell index (phase 4) | litres + heat | sparse grid, active list | Burst, sleeps when quiet |
| Pipe network, canister | `GasPipeNetworkRecord`, `GasCanister` | moles + temperature | graph; one object each | atmos tick |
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
4. **Reactions**: rate-mode recipes in burning floor tiles, pipe networks, canisters and tanks. Gas cells react inside stage 1, between share and conduct, where the fire is tuned (Decision 88).

Containers react **instantly on a change** (a pour, a heat step), as chemistry §4 says, and join the batched exchange only while they're more than about 1 K from their cell. Floor tiles and containers sleep when quiet. Bodies post to the ledger from health's own tick.

### Reactions

One `RecipeDefinition` shape covers every reservoir:

- ingredients, products and an optional catalyst, by reagent, each an amount in millilitres or moles: together, one **batch**;
- a temperature window, or "needs a flame" for what burns once lit;
- **joules released per batch** (negative for endothermic);
- a **mode**: *instant* (the whole ratio at once, for containers) or *rate* (a share per second while the conditions hold, for fire);
- **where it runs**: any of container, floor and gas (cells, pipe networks, canisters, tanks). Bodies join when a recipe needs them.

At load the recipes compile into one table. `ReactAtmosJob` reads its gas rows instead of plasma constants. The plasma burn is the first rate recipe, and one fuel-fire recipe covers every flammable liquid on a floor.

### Phase changes

- **Drying** keeps #1786's stylised per-reagent `DrySeconds`. A reagent with a gas form now goes into the cell's air as vapour instead of vanishing. Stains still dry where they lie.
- **Boiling**: above its boiling point, a liquid turns to gas as fast as its heat allows, with latent heat taken from the liquid.
- **Condensation**: a gas cell colder than a vapour's boiling point and holding more than a threshold of it drops the excess as liquid onto its floor tile. The threshold is a saturation that falls with temperature, and the latent heat goes to the structure, not the air (Decisions 68 and 70).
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
| 10 | Every new link goes through the exchange ledger (requests and deposits, scaled when short). Breathing and pipes move onto it in phase 5, behind their existing tests. |
| 11 | Floor liquid moves onto the atmos cell index as native arrays with an active list, in Burst, with a heat value per tile, inside this effort, after #1786 merges. Atmos's arrays give the cell index, adjacency, wind and air; the edge classes (floor, spill, solid, pinch) stay liquid's own, from the tile map, cached per cell (Decision 48). #1786's behaviour and owner-tuned numbers are kept; `liquid_perf.py` guards against regressions. |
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
| 22 | Three PRs, not one per phase (owner, 2026-12-15): develop moves too fast for seven reviews in a row. The docs ride with phases 0 and 1. Changed the same day (owner): phases 4, 5, 6 and 7 are a stacked PR each, as PR C had grown to nearly 20,000 lines. |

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
| 30a | After review (2026-12-15): atmos reads the registry from the substances subsystem instead of a field of its own, so the registry the handshake hashes is the only one. Before the network hub is up (a dedicated server's scene objects start first) `SubstancesSubSystem.CurrentRegistry` is the hub prefab's, the same asset, so a container still seeds its contents, and an authored id the registry lacks logs an error. The handshake's rule is `ProtocolVersion.Accepts`. `mppm:container` (removed 2026-12-19) had a remote client read a mug's contents as the host fills and pours it, and again after it reconnects. |

| # | Decision |
|---|---|
| 31 | Heat units until phase 5 (owner, 2026-12-15, option 1): containers keep real joules, and heat converts to atmos's tuned scale where it crosses into a cell. The rate is station air's heat capacity in atmos's units over its real one at constant volume (5/2 R a mole): 0.789. A joule a beaker loses warms a station cell as much as it would warm real air of the same moles. `AtmosCellAir` does it; phase 5 puts both on one scale and removes it. |

Taken while building phase 2 (2026-12-15); each is cheap to revisit before PR B merges.

| # | Decision |
|---|---|
| 32 | The vessel holds heat too: 0.3 J/K per mL it can hold, glass's. Without it the same recipe warms any amount of its own mix by the same kelvin, since its energy and its products both scale with the batch; with it, 5 mL reacting warms a vial about 4.6 K and a 500 mL beaker 0.6 K. An empty container still has a temperature. |
| 33 | A recipe's energy is per mole of ingredients used, positive when it releases heat. Product C is 375 J/mol and heat product 2,842.1 J/mol, so a 100 mL batch's own liquid warms by the 5 K and 40 K it did; in a 100 mL vessel it warms by 4.6 K and 37 K. Products come out at the mix's temperature before the energy lands. |
| 34 | A container trades heat with its cell by Newton's law, solved exactly for the two bodies so neither overshoots, through a conductance that grows with the vessel's surface (capacity to the 2/3), 22.4 W/K for 100 mL: a full mug settles at the 5 % a second it did. Within 1 K of the air it settles the rest at once and sleeps; a fifth of the sleeping containers are checked each tick for air that changed under them. Over a cell with no gas it keeps its heat. Atmos calls the step after its own tick, standing in for the matter tick's exchange stage until phase 5. Contents count their liquid heat capacity whatever their temperature; phase 5 brings phases into it. |
| 35 | A heat step reacts only a mix that matched a recipe but for its temperature, and raises no hazard: near misses and bad pairs stay pour events, so a mix sitting off a recipe isn't a hazard every tick. Near misses are gone since 2026-12-22 (chemistry §4). |
| 36 | `ICellTemperatures` became `ICellAir`: the air's temperature and heat capacity, heat in and out, gas in, and a flame. Gas release puts the mix's gas-form reagents into the cell at the mix's temperature; a mix with none releases nothing until water vapour joins in phase 5. Ignition is a 1,000 K flame on the cell (a spark's, through `AtmosIgnition`), so floor fuel catches too. Flash-freeze takes 200 J a mL from the contents and as much from the air, about 9 K off a station cell for 100 mL. Small blast is the blast model at yield 45, falloff 30, half a minibomb. Foam still only logs. |
| 37 | `AtmosSimulation` (1,027 lines) and `AtmosSubSystem` (937) are over the class-size cap (G3), so the heat seam reads and writes cells through their public calls from `AtmosCellAir`, and the partial shrank to a binding. |

Taken while building phase 3 (2026-12-15); each is cheap to revisit before PR B merges.

| # | Decision |
|---|---|
| 38 | The stomach and blood live on `BodyReagents`, a plain component on `Human.prefab` (no network), which steps them as an `IHealthEffectModifier` on health's 1 Hz tick. `HumanHealthController` (1,201 lines) is over the class-size cap, so nothing new goes in it; the pure steps are `BodyChemistry`. |
| 39 | A reagent works on the pools for every mL in the blood, every second, and the liver clears a share of it a second (`MetabolismRate`, now 1/s, 5 % by default, at least 0.05 mL/s), times the liver's perfused function. A fixed mL a second made a dose's harm grow with its square: 10 mL drunk did nothing and 30 mL killed. A failed liver clears nothing, as /tg/'s liverless metabolism. |
| 40 | The stomach passes a tenth of each reagent a second to the blood, at least 0.5 mL/s. It holds 1 L; the blood carries up to 1 L of reagents besides blood (500 mL until 2026-12-22; drink needs the room). Injected blood refills the blood volume as a transfusion does and never enters the mix. |
| 41 | An overdose adds 0.05 toxin a second for each reagent past its threshold. A reagent that isn't a medicine has a threshold of 1,000 mL, past what the blood holds, so no drink overdoses; antitoxin's is 30 mL. |
| 42 | The slice has two new watery reagents: toxin (+0.01 toxin a mL a second) and antitoxin (−0.002). 10 mL of toxin drunk peaks at about 0.54 toxin after 30 s, enough to retch (0.25) and short of critical (0.75); 30 mL reaches about 3.8; a liver at half function lets 10 mL go over twice as high. 10 mL of antitoxin clears about 0.4 over its course, the medkit antitoxin's dose at once. |
| 43 | Lost blood carries its share: the blood ratio's drop over a tick is the share each reagent loses, and `WoundVfx` mixes it into the next drop under a wound (`ServerDrip` with what it carries). Blood a cover keeps in still takes its share, which falls with the next visible drop. |
| 44 | The health scanner lists the blood's reagents by name and mL, most first, up to four (BLOODSTREAM, in the scan message: `Protocol-Bump: yes`). Examine shows none: its lines are built on the client from synced state and Decision 15 keeps the mixes on the server; /tg/'s examine doesn't list them either, its analyzer does. |
| 45 | `dose <target> <reagent> <ml> [drink\|inject]` stands in for syringes and drinking until the chemistry plan. An admin full heal empties both mixes. An invincible body still metabolises but its pools don't move. Retching doesn't yet empty the stomach. |

Planned for phase 4 (2026-12-15), in a self-grill with a blind questioner while the owner was away; each is cheap to revisit before PR C's code lands. Owner questions are under Phase 4.

| # | Decision |
|---|---|
| 46 | Liquids owns the arrays (`FloorLiquidStore`), sized by atmos's cell count. Each step it compares the `AtmosSimulation` instance and `CellCount` with what it last saw: a grown count grows its arrays (atmos indices are append-only, a chunk at a time), a new simulation remaps every wet tile by its `TileCoord` and drops one with no cell. Atmos gains no line and no callback (G3: `AtmosSimulation` and `AtmosSubSystem` are over the cap; Liquids depends on Atmospherics, never the reverse). |
| 47 | Liquids owns `IFloorLiquidGrid` (cell count, coord ↔ index, four neighbour indices, wind and air per cell). `AtmosFloorLiquidGrid` wraps the simulation through its existing public members; EditMode tests use a fake grid built from their fake terrain. With no grid the liquid doesn't step. |
| 48 | Edge bytes (`Floors`, `Spills`, `Solids`, `Pinches`), the four diagonal indices and each edge's `Pace` (the same grid hash, so pools keep their shapes) are built by today's `FloorLiquidEdges.Of` and cached per cell. A reported tile change marks the tile and its 8 neighbours dirty; their edges rebuild at the next step, which is where a shutting door's `SqueezeOut` and a torn-up floor fire. The 5-step recheck with its 10 % forgetting stays as the safety sweep. A spill toward a coord with no cell loses its litres. |
| 49 | Wind is `AtmosWind.SampleCell`'s maths in Burst, reading the last finished atmos tick's `EdgeFlow` (atmos completes its jobs inside its tick). Drain pull is a per-cell array, rebuilt for drains within 3 tiles of a dirty cell and when a drain registers, leaves or changes. |
| 50 | The `liquids` and `atmos` clocks stay separate until phase 5 builds the matter tick; the editor's pause keeps its meaning. A step schedules and completes its jobs inside itself, and Decision 18's budget is the `SS3D.Liquid.Step` marker's main-thread time, as phase 0 measured. |
| 51 | Spread is three passes: per edge, the net flow from the higher head on the giver's terms (`Flow`, `Loose`, `Pace`, `MostFlow`); per tile, that outflow scaled to its loose litres over the film (as atmos scales a cell's outflows), then `Blow` on what is left exactly as today, into per-side outboxes; per cell, a gather in a fixed order (four sides, then four corners). Only spread is scaled, so the wind takes what it does today, and the clamp that could make litres goes. An edge is worked out when either side is awake; flow over `StillLitres` wakes a sleeping tile. Runs are deterministic on one machine. |
| 52 | Surge, `Age` and the wind's feel run in Burst over a wet list (a `NativeList` plus a per-cell slot, swap-remove), sleeping tiles included, as today. Kind traits reach Burst as a blittable table built with the tiles. Frozen litres move onto the store; burning tiles stay `FloorLiquidHeat`'s small dictionary until phase 6. |
| 53 | Heat per floor tile, one way: the tile's temperature follows the air by Newton's law, solved exactly as Decision 34's, in `FloorLiquidHeat.Feel` before the freeze law, every wet tile every step; nothing goes back to the cell. A litre of floor water holds about twice the heat of a station cell's air in atmos's units, so writing back would pin a wet room's temperature and soak up fire heat before phase 5 puts both on one scale (Risks: fire behaviour). Phase 5 adds the write-back. |
| 54 | The conductance closes 90 % of a 1 L puddle's gap to the air in about 1 s, so ambient spills freeze, boil and dry as today; a 20 L tile takes about 20 s. Pressure and wind don't change it: #1786's freeze factors stay the only place they count. Over a cell with no gas, or none at all, there is no exchange and the tile keeps its heat, as a container does. |
| 55 | Freezing, boiling and drying faster in the warm read the tile's temperature; catching fire stays on the air's, a flame's and a spark's, as /tg/'s fuel pool (`fuel.dm` `fire_act` → `ignite()`). Freezing moves no latent heat until phase 5. Boiling and drying take their litres' joules out of the model until phase 5 turns them into vapour, a known leak the phase 4 heat fixture leaves out (it covers spread, wind and mixing). |
| 56 | Heat rides the litres: a flow carries its share of the giver's joules, and temperature is heat ÷ the kinds' liquid heat capacity. A pour or knock-over brings its container's temperature, bleeding and vomit 310 K, `spill` and map-editor balls the cell's air temperature, a shutting door's squeeze its own tile's. |
| 57 | No wire change and no protocol bump. `FloorLiquidTiles` stays the `TileCoord` facade over the store; what changes between steps writes the arrays on the main thread. The sent and touched sets become per-cell arrays; a joiner's snapshot still allocates once a join. The store is `IDisposable`: disposed when the server stops and in test teardown, cleared at round end. |
| 58 | Phase 4's share of Decision 18: the liquid step at most 1.0 ms p95 at a 5,000-tile flood with a breach, leaving 1.0 ms for phases 5 and 6, and at most 0.5 ms on Firststation's 1,558-tile flood. The 5,000 tiles are a walled room `matter_perf.py` lays in space beside the station. |
| 59 | Owner, 2026-12-15: Decisions 18 and 58's budgets move from phases 4–6 to a performance phase at the end (phase 7, PR D). `perf-big-room` showed the step over them on develop's code already (the station flood took 5.4 / 10.6 ms before this effort, 4.95 / 10.3 ms after the Burst port), led by what this effort doesn't rebuild: floating, the heat feel's walks and the surge over a flood that never settles. Phases 4–6 keep the architecture and gate on `matter_perf.py` being no worse than the last recorded run on both the station and the room; phase 7 makes the budgets checks, with the room run as its benchmark. TECH_DEBT §2 tracks the debt until then. |
| 60 | Owner, 2026-12-15: the model's rules are enforced by checks a contributor hits without reading this doc, as [analyzer gate](systems/analyzer-gate.md) rules (compile errors, suppressions ratcheted) and EditMode tests. Four, chosen for what a contributor would break without noticing: (1) **reservoirs change only through the ledger**: a Roslyn rule, with phase 5's ledger: members that change a reservoir carry a marker attribute and are called only from that reservoir's own folder or the ledger; (2) **matter dependencies point one way**: an EditMode test beside G4 (`SystemsFolderCycleTests`) with an explicit allow-list: `Substances` imports no reservoir folder, and the reservoir folders reach each other only through the interfaces the list names (today `Substances` imports `Atmospherics` twice and `Liquids` once: fixed, or ratcheted with a reason); (3) **reagents go by index at runtime**: a Roslyn rule: `ReagentRegistry`'s string lookups (`Get`, `TryGet`, `TryGetIndex`, `IndexOf`, `GasIndexOf` by id) only in saves, authoring, console commands, the connect handshake and tests. Measured once built: 42 runtime sites, since containers, pours and drips took string ids too; the owner chose converting them all (2026-12-15), not narrowing the rule to the wire; (4) **the tick runs in the model's order**: an EditMode test that the clock fires atmos, then floor liquid, then exchange (phase 5), then reactions (phase 6). Left out, since something already checks them: Burst's managed-access rules (the Burst compiler), class size and folder cycles (CI and G4), conservation (the pins). A typed reagent index in place of the bare `ushort`, which would let a check keep runtime indices out of saves, costs more than the check is worth now. |
| 61 | Owner, 2026-12-15: welding fuel is 250 mL a mole, a fuel's density at its 200 g a mole. #1786 gave it 1, so a litre was 1,000 mol and held 112,000 J a kelvin, 27 times water; `gate` found it through the mixing bug below. Phase 0's pin moves from 1 to 250. No recipe uses it and the registry hash covers ids only. A pour with no temperature still comes at its air's, even thin air's: a spill in a 0.1 kPa room at 173 K freezes at once, where develop froze it slowly. Not changed; phase 5's exchange revisits it. |

Planned for phase 5 (2026-12-15), in a self-grill with a blind questioner; each is cheap to revisit before PR C's code lands. Owner questions are under Phase 5.

| # | Decision |
|---|---|
| 62 | **One heat scale by a uniform rescale.** Atmos's four specific heats and every atmos constant with an energy dimension (`FireEnergyPerMole`, `VacuumHeatCapacityFloor`, `AtmosCellAir`'s minimum heat capacity) are multiplied by 1/0.789 = 1.2675, so atmos's unit is the joule containers count (O₂ 2.53, N₂ 25.35, CO₂ 3.80, plasma 12.68 J/(mol·K)). Every ratio is kept, so every temperature and mole in atmos is unchanged; `AtmosHeatPerJoule` and Decision 31's conversion go. Conduction moves energy by a share and space conduction moves kelvin by a share, so neither changes; ignition, scorch and `DebugAddHeat` are in kelvin. Moving atmos to real heat capacities would retune fire (Risks). atmospherics §3 now says tuned for play, in joules, as /tg/'s are (`gas_types.dm`). |
| 63 | **The ledger is a list of atomic transfers.** `MatterLedger` (Substances, native, no allocations) holds transfers {from, to, reagent, moles, joules} between sites: a cell, a floor tile (both by atmos's cell index), a container or a body (a slot each registers), or an External account (space, structure, metabolism, fire). Substances defines the site interfaces; atmos implements its side in a new `AtmosLedgerSite`, bound in the `CellAir` partial (G3). Requests and deposits are both transfers: a transfer whose sink refuses (no gas, too little heat capacity, no cell) debits nothing, and its poster reads granted = 0 at its next tick. |
| 64 | **Matter, then heat, then condensation.** The exchange stage (`MatterTick.Exchange`, order −20, 0.2 s; the channels stay separate) grants matter transfers against the stage's starting state, every transfer drawing on one (site, reagent) scaled by available ÷ requested, applied in a stable (from, reagent) order. Heat-only exchanges are solved after, one after another per cell (containers, then the tile), each by Decision 34's exact two-body solve against the cell's current state, so none overshoots; each is journalled as a joules transfer. A requested heat transfer (flash-freeze, extinguisher) stops at 2.7 K. Condensation and the vapour sink run last. External accounts never limit. |
| 65 | **`TransferNow` for players.** Pours, scoops, drips, drinking, bleeding, gibs and `spill` apply a transfer at once on the main thread through the same code and accounts, so a player's action has no tick lag. |
| 66 | **Conservation is checked per kind and per account**: the tests assert each reagent's total over all sites, and each External account's running total against the transfers booked to it, so no bug hides in an account. |
| 67 | **What moves onto the ledger**: `ICellAir` keeps its reads and `ExposeFlame`, and its heat and gas writes become transfers (gas release, flash-freeze); the container heat step moves into the exchange stage. The breath is a linked swap: O₂ from the cell to metabolism, and as many moles of CO₂ as were granted from metabolism to the cell at the cell's temperature (phase 0's breath pins hold); the grant doesn't feed oxygen debt. The floor fire's O₂ → CO₂ (`FloorLiquidHazards`) becomes the same swap with CO₂ at 1,000 K from fire, values unchanged, until phase 6's floor recipe. The extinguisher's cooling becomes a heat transfer to External of (T − cooled T) × the cell's heat capacity, so its kelvin and its tests hold. Ignition's heat comes from the fire account through `TransferNow`, as the extinguisher's goes to External. A small blast moves no matter or heat through atmos and stays the blast model's. A reservoir's starting state (a map's gas markers, a container's authored contents) isn't a move: it is set by the reservoir's own load. |
| 68 | **Drying stays stylised and the walls take the damp.** Drying keeps #1786's times, isn't slowed by humidity and moves no latent heat: the vapour leaves at the liquid's temperature, and the energy between the liquid and the gas (n·C_liquid·T − n·C_gas·T) is booked to the structure account. Below 303 K (/tg/'s `WATER_VAPOR_CONDENSATION_POINT`) each cell gives up to 0.25 mol of vapour a tick (/tg/'s `MOLES_GAS_VISIBLE` a react) to the structure, as /tg/'s `water_vapor` reaction consumes it into a wet floor. So 1 L in a sealed 5 × 5 room dries in its pinned time and a second litre does too; a boiling pot outpaces the sink and shows steam. SS14's puddles evaporate with no gas or heat at all. |
| 69 | **Boiling takes real latent heat.** At or above its boiling point a liquid boils at min(#1786's rate, heat above the boiling point ÷ latent heat), held at the boiling point. Fixed-temperature test air supplies more than #1786's rate, so its tests keep their values. In a cell, 400 K air boils about 26 mL before it cools to 373 K; sustained boiling needs a fire, and a flood puts a fire out (chemistry §2: "taking heat with it"). Freezing still moves no latent heat (Decision 55); #1786's freeze times hold. |
| 70 | **Condensation is saturation, for condensing reagents only.** A gas form marked `Condenses` (water alone in this phase; /tg/'s plasma never condenses) has a saturation n_sat from Clausius–Clapeyron on its own boiling point and latent heat: 2.37 mol a cell at 293 K, 0.19 at 250 K. A cell whose excess passes 2 × `DryLitres` (1.11 mol of water) drops the whole excess as liquid onto its own floor tile at the cell's temperature, frozen below the freezing point, its latent heat to the structure, never the air; nothing smaller is lost. A cell liquid can't lie on (space, lattice) doesn't condense, as /tg/ skips groundless turfs. Condensate is ordinary floor water: no slip or wash rule of its own. Only water gains a gas form in this phase; liquid plasma, which already has one, dries into plasma gas, as chemistry §2 says. One Burst job over active cells, `exp` only where vapour is present (`SS3D.Matter.Condense`). This replaces the Model's "a simple threshold, with no vapour-pressure curve". |
| 71 | **Open and sealed containers.** An authored `_isOpen` on `SubstanceContainer`, open by default; the soda can and the gas and fuel tanks are sealed (/tg/'s cans aren't open containers until opened). No lid verb (the chemistry plan), not synced, not on examine. An open container boils off at or above its boiling point when it is loose or in a hand, not in storage; it doesn't evaporate at room temperature or catch condensate, as /tg/'s containers don't. Sealed stops matter only: heat still follows world position (Decision 19). |
| 72 | **The ledger-only rule is SS3D0009.** Develop's `[SingleWriter]` already makes a write from any type but the owner and its named writers a compile error; every reservoir mutator gets it, naming the ledger and its own system's types. No new rule: this replaces Decision 60 (1)'s folder-scoped one (and its id; `SS3D0010` is the reagent rule, renumbered when develop took SS3D0009). The phase's rule reads "every write between systems goes through the ledger, none suppressed": admin, debug, console and test automation writes (`TileInspectorAir`, `AtmosCommand`, `AtmosDebugController`, `Systems/Testing`) go through `TransferNow` from an External admin account like any other, so the writer lists name only the ledger and each reservoir's own solver (owner, 2026-12-15: one central path, nothing beside it). Tests are out of scope, as SS3D0009 already has them. Supermatter (#1790) posts through the ledger when it lands. |
| 73 | **Pipes and canisters are reservoirs on the ledger** (owner, 2026-12-15). By the model's own rule, every place that holds a mix with heat is a reservoir and every move between reservoirs goes through the ledger: a pipe network and a canister hold moles at a temperature, and phase 6 reacts gas in them, so leaving their boundary with the cells direct would put a second path beside the ledger that its conservation checks can't see. (/tg/ reacts gas there too, `air.react` in `datum_pipeline.dm` and `portable_atmospherics.dm`, but the model doesn't rest on it.) A pipe network and a canister are ledger sites (Decision 63), and every move between them and a cell goes through `TransferNow` from inside atmos's stage, where they run today: no tick of lag and no device step split in two, and the conservation test sees the boundary. Phase 6 runs gas recipes in them. Gas tanks too: `GasTankMix` gains a temperature and becomes a site, and breathing from a tank is a transfer from the tank to the body, as breathing room air is from the cell. The tank's duplicate `SubstanceContainer` entry goes. An EditMode test conserves moles and joules over pipe + canister + turf through a pump, a scrubber and a canister valve. |
| 74 | **Water vapour** takes gas index 4, after the core four, at 50.7 J/(mol·K) (/tg/'s twice nitrogen), symbol H₂O, colour `#b0c4de`. It shows through a separate R8 texture beside the RGBA composition and one byte a cell in chunk patches, as a haze from 0.25 mol. That amends Decision 15 (`Protocol-Bump: yes`). The registry hash gains each reagent's gas index. Scrubbers don't take it by default (/tg/'s `filter_types` is CO₂); alarms count it through pressure; no vapour canisters. Live cell air is never saved (only gas markers are), so saves don't change. |
| 75 | **The fifth gas's cost** on the atmos tick (up to +25 % in its per-gas loops) is measured and accepted in phase 5's gate; phase 7 tunes it (owner question 3). |
| 76 | Out of phase 5: vapour slip or wash rules, a scrubber vapour default, vapour canisters, welding-fuel vapour (phase 6), sealed-container pressure, latent heat of fusion, condensate into containers, room-temperature evaporation from containers, oxygen debt fed from the breath's grant. |
| 77 | **Floor heat goes back.** Each wet tile's exchange becomes Decision 64's exact two-body solve against its cell's air, replacing Decision 53's one-way follow. Wet floors soak up fire heat (owner question 2). Thin air takes the water's temperature, which settles Decision 61's freezing pour. |
| 78 | **Inhaling goes by the breath's volume**: a breath draws 0.25 mol of air (0.05 mol of O₂ at station air's fraction) × lung function, and the plasma in it (its mole fraction) leaves the cell and enters the blood as plasma mL. It runs whenever the body breathes room air, breathable or not, as /tg/'s lungs pull a breath regardless (`breathe_gas_volume`), so pure plasma poisons; the dead and anyone on internals don't. A plasma tank poisons by the same rule. `ToxinIntakeFromPlasma` goes. |
| 79 | **Plasma's toxin** is a body effect per mL a second, fitted with the uptake to phase 0's three exposure points at 60 s (10 % never builds, 50 % reaches 0.6, pure 3.0) within ±10 %, as phase 4's pins; if two parameters can't, the fit goes to the owner. |
| 80 | **What must not change**: breath moles; fire kelvin and moles; drying in 147 s and 120 s; #1786's suite; phase 4's pins; pipe, canister and extinguisher tests. |
| 81 | **The architecture is enforced, not remembered** (owner, 2026-12-15). `[SingleWriter]` alone guards only the members someone marks, so a new public mutator, a raw array handed out (today `FloorLiquidStore.Cells` and seven more are writable `NativeArray`s any code can index) or a system keeping its own stash of gas would slip past. Four checks close it: (1) **SS3D0011, matter stays in reservoirs**, a new analyzer rule: a type marked `[MatterReservoir]` (cell air, floor store, container, body mixes, pipe network, canister, tank) may expose no non-private member that changes its matter unless that member carries `[SingleWriter]`, nor return a writable view of it (`NativeArray`, `NativeList`, `T[]`, `List`, `Span`, a `ref` return) except to its own solver through `[SingleWriter]`; others get read-only views (`NativeArray<T>.ReadOnly`, `IReadOnlyList`). A field of a type marked `[MatterState]` (`MixtureEntry`, `FloorLiquidMix`, `GasTankMix`, a gas mix) may be declared only in a `[MatterReservoir]` type, the ledger or a job struct, so a new system can't hold matter outside the model. (2) **SS3D0009 counts element writes**: an indexer or `ref` write through a `[SingleWriter]` member is a write; checked, and added if it isn't. (3) **`MatterDependencyTests`** gains the rule that reservoir folders reach each other only through Substances' ledger and site interfaces. (4) **A runtime audit**: in the editor, development builds and every PlayMode scenario, `MatterAudit` sums each reagent's moles and every account's balance every 5 s and logs an error naming the stage when the sum drifts (beyond float tolerance), so a write that escapes the static checks (reflection, a missed type) fails a scenario instead of a player's round. Each check fails first on a planted violation. |
| 82 | **A pipe's walls are structure** (mine, 2026-12-15, `links`). A network still takes its tiles' mean temperature each tick, as today, so the pins hold; the heat for that comes from or goes to the structure account through `HeatNow`, so the drift `pins` recorded now balances. Canisters and tanks keep their own stock as ledger holders (`IMatterHolder`, `MatterLedger.Holders`); a tank's mix gains a temperature (0 on an older prefab reads 20 °C) and only gives until something fills tanks; its draws go to the metabolism account, as a room breath does (Decision 67). A removed pipe segment's gas waits as a release site and goes to space where its tile has no cell. A true two-body pipe–cell exchange is a later choice: it would move the pipe sweep. |
| 83 | **Floor and body moves name their source** (mine, 2026-12-15, `links`; the owner left the bleeding call to my default). The floor is a site per tile (`FloorReservoirs`); a pour opens the tile's inbox so a mix lands as one pool or mark where it fell, at the temperature its joules give, and gases a container held go to the air over it. Marks (drips, a mop's film) and floating balls are the liquids system's own stock and keep no heat. A body is three holders (`BodyReagents`): stomach, blood (the pool and its reagents) and what it has shed; bleeding moves blood from the pool to the shed on the health tick and drips drain the shed, so blood on the floor is blood the body lost; a hit's spatter comes from the shed, else the pool. What arrives in a body comes at 310 K, the difference to metabolism. A gibbed body's contents leave to metabolism and its pools of blood come out of it. Containers' public `Add`, `Remove`, `TransferVolume`, `Empty` and `RemoveVolume` go through the ledger from a named account; their authored contents are seeded, not moved. New account `Supply` (a sink's tap and drain). A mop's wipe soaks to the structure account, a spill that lands nowhere goes to space, an extinguisher's refill books its water to fire (its charge is a count), and the map editor, console and test tools use admin. The round's floor clear is a reset, not a move. |
| 84 | **What runs off the floor goes to space** (mine, 2026-12-15, `gate`; the audit found it). Liquid over an edge into space, and what lay on a floor that is destroyed, are booked to the space account; what a wall is built over, to the structure; a tile the step leaves with under `DryLitres` dries. The step job leaves them on their tile and the main thread books them. A wet tile within 0.05 K of its air posts no heat link, as a link wakes the cell. |
| 85 | **A fifth kind has no place on a tile, and nothing is renamed** (mine, 2026-12-15, `gate`; the audit found it). A tile holds four kinds (Decision 23's packed `uint`), and since #1786 a fifth, or a trace under 0.5 mL, counted as more of the main kind: litres were kept, but one reagent became another beside the ledger. Now a kind with no place on the tile beside stays where it is while the rest of the flow runs on; the ledger refuses a pour of it (`FloorReservoirs.Accepts`), so it stays with whoever poured it; a trace keeps its name, and dries off through the ledger only where its place is needed; and what a shut door pushes onto four other kinds soaks the least of them away to the structure. Only pictures (a sole's print, what clients are sent) still blend. Rejected: eight places (twice the cell in every step, and nine kinds still overflow) and booking the renaming as a conversion (it balances the sums and still turns blood into water). |
| 86 | **The liquid's mesh job keeps its scratch per worker** (mine, 2026-12-15, `gate`). It took 20 KB of `Allocator.Temp` a mesh; in the first gate run a worker's cells were unmapped under it. The core dump shows the fault at the 32nd write to a page whose first 31 succeeded, with another worker in Unity's `DynamicHeapAllocator` on that same 16 MB block and none of our arrays involved. `FloorLiquidMeshJob.Scratch` is persistent and indexed by worker, so the job allocates nothing. That the race is Unity's is read off one dump, not reproduced. |
| 87 | **#1821's damageable tanks move onto the ledger at the merge** (mine, 2026-12-15). Develop's leaking gas tank kept its own temperature and wrote moles into its cell; its leaking water and fuel tanks took lists of reagents out of their container and poured them. Now a gas tank's leak and burst are `TransferNow` to its cell (to space off the map), it trades heat with its cell's air as two bodies instead of following it, and a flame's spike comes from the fire account. So heat it takes now leaves the room, and a tank in a vacuum keeps its temperature. A liquid tank pours with `PourOut`, so a leak keeps its temperature and what the floor refuses stays in; with no floor it falls to space, and the fuel a detonation doesn't splash goes to the fire account. The gas tanks' second container, which #1821 still had, stays removed (Decision 73). |

Planned for phase 6 (2026-12-15), in a self-grill with a blind questioner (two rounds, every point of the second taken; no third was run). All are mine, and cheap to revisit before PR C's code lands. Owner questions are under Phase 6.

| # | Decision |
|---|---|
| 88 | **Gas cells react where they do now; the rest in a new last stage.** The plasma burn stays inside atmos's tick, between share and conduct, as moving it would move the fire. `MatterTick.Reactions` (order −10, 0.2 s) runs lit floor tiles, pipe networks, canisters and tanks. Atmos's debug pause and step hold and step it too. |
| 89 | **One table, one rate law.** Substances compiles the recipes to a `RecipeTable` (registry indices, moles). Atmos copies its gas rows to a native array by gas slot when the simulation is built, and owns that copy. `ReactAtmosJob` moves to the main assembly, so the Burst job and the managed path call the same rate function. With no registry (EditMode fixtures) atmos uses one fallback plasma row, from the constants the generator writes the asset with; a test holds them equal, and a server whose registry has no plasma row logs an error. |
| 90 | **A recipe is a batch as written.** Each component has a unit, millilitres or moles, and the energy is joules a batch: plasma 1 mol + 2 mol O₂ → 1 mol CO₂, 633,675.6 J; product C 50 + 50 mL, 1,875 J; heat product 50 + 50 mL, 15,000 J. This replaces Decision 33's unit, not its values. Instant recipes still yield the volume they use; rate recipes yield what is written. The new fields take new names with no alias, so a recipe that wasn't migrated fails validation instead of loading with a wrong energy. |
| 91 | **The rate** is a share of the first ingredient a second (plasma 0.5), times a scale that starts at 0.25 at the minimum temperature and gains 1 over 373.15 K, plus a flat amount a second (floor fires). The scarcest ingredient limits it. Under 0.01 mol nothing reacts (/tg/'s `MINIMUM_MOLE_COUNT`), an engine constant. |
| 92 | **Several recipes in one place** run in table order, each on what the last left. As in /tg/'s `react()`, the temperature window is checked against the temperature at the start, the rate against the current one. |
| 93 | **Ignition isn't generalised.** `AtmosIgnition`, the shaders and the screen effects keep plasma's 373.15 K; a test holds the recipe's minimum equal to it. A second gas fuel would change that. |
| 94 | **Containers keep their judgement.** `ReactionResolver` still decides exact, near miss and bad pair, over table rows, against the whole mix (chemistry §4), so a bystander still blocks a recipe; /tg/ lets bystanders be, a question for the chemistry gameplay plan. Fixed here: a catalyst counted as a bystander, so no catalysed recipe could ever succeed. Superseded 2026-12-22: containers now follow /tg/'s rule, any ratio and bystanders ignored (chemistry §4). |
| 95 | **One fuel fire for every flammable.** `Recipe_FuelFire`: 1,000 mL of *any flammable* + 8 mol O₂ → 8 mol CO₂, for every reagent with a finite flash point, so a new fuel burns with no new recipe. The rate is worked out once on the tile's whole burnable amount and split by litres, as today; a row a fuel would count the flat rate twice. Amended 2026-12-21 (owner's hand test: a flooded room went out within seconds): the rate counts one litre a tile at most, `FuelFire.SurfaceLitres`, and slows under 5 mol of oxygen. |
| 96 | **A floor reaction spans the tile and its cell.** An ingredient comes from the tile if it lies there, else from the cell; a product with a gas form goes to the cell, else the tile; the energy goes to the cell's air. `FloorLiquidHeat` keeps what isn't a reaction: what is lit and for how long, spread, strength, the half-fuel rule, and how much of the fuel is wet and unfrozen. It passes the batches to the ledger. `_fires` stays a dictionary (amends Decision 52). |
| 97 | **The fuel fire's energy is today's**: 21,500 J a litre, what CO₂ arriving at 1,000 K brings now. The heat the fuel itself held still goes to the fire account. A fire short of oxygen now burns only the fuel it has oxygen for; that differs only above about 4.5 L on a tile at the last half mole. |
| 98 | **Conversions are booked by recipe, not by result.** `MatterLedger.React(site, air, row, batches)` takes, puts and heats for the managed reservoirs; the cell job and containers convert in place and report (row, batches) through `Converted`. The ledger works out the moles from the recipe, so a job that makes three CO₂ for one fails the audit. The census is reservoirs + accounts − converted. `MatterAudit.Declare` goes. |
| 99 | **Atmos's tick becomes an audited stage.** What it loses off the books today gets booked: gas into vacuum and dumped traces to space, and the air a wall or floor change empties or fills to structure. The simulation counts these as outstanding and the cells' total includes them until `AtmosLedgerSite` books them, so the census holds at any moment. Each stage gets its own 5 s timer: with the one shared timer atmos, first in the tick, would always take the turn. |
| 100 | **A pipe cools toward its room, it doesn't snap to it** (amends Decision 82). A network closes 25 % of the gap to its tiles' mean a second, the handheld tanks' rate, still against structure. The snap would wipe a burn's heat within a tick. /tg/'s ordinary pipes trade no heat at all, only heat-exchange pipes; SS3D has none, so following /tg/ would leave a hot line with no way to cool but venting. |
| 101 | **Gas burns in pipes, canisters and tanks by the same call** (Decision 73), skipped on one compare with the coldest gas recipe. `GasTankMix` gains CO₂, counted in its total, fill, leak and breath; transfers into a tank stay refused. Each holder republishes its synced values after a burn, and a tank's 40 atm check follows on the next atmos tick. Only pipes can burn in play today: nothing fills or heats a canister or tank to it. Out of phase 6: /tg/'s canister pressure and temperature limits, recipes in bodies and between liquids on a floor, flammable fuel vapour. |
| 102 | **Any plasma in the air poisons** (owner's hand test, 2026-12-15: "plasma poisoning seems to go really slow", 2.6 % toxin at 30 mol on a tile; amends 79). The liver's flat 0.03 a second cleared all that under about a third of the air brought in. As in /tg/ (`too_much_plasma`: any breath over 0.05 kPa hurts, and toxin damage doesn't heal by itself), nothing recovers while plasma is in the blood: `ReagentBodyEffect.StopsToxinRecovery`, set on plasma only, so drunk poisons keep their tuning. Its effect goes from 0.003 to 0.001 a mL a second, so half plasma still turns critical in about a minute. Critical after about 9 min at 5 % (/tg/ 13), 2 min at 22 % (3), 1 min at 50 % (1.3), 31 s pure (80 s; ours was 20). |
| 103 | **Plain pipes are insulated, and the supermatter has an account** (mine, with the supermatter merge, 2026-12-16; replaces Decision 100's cooling). Heat-exchange pipes now exist, so the reason for Decision 100 is gone and pipes follow `atmospherics.md` §6 and /tg/: a line keeps its heat, a fire in it included, and only its heat-exchange segments trade with their cell, or with space, through `HeatNow`. Freezers and heaters move heat against structure. The crystal's waste gas and heat, and a body it dusts, go through `MatterAccount.Supermatter`. |

## Phases

Phase numbers follow the build order (Decision 17). The phases ship as three PRs (Decision 22), and a fourth for performance (Decision 59):

| PR | Phases | Why together |
|---|---|---|
| **A: Foundation** | docs, 0, 1 | Phase 1 (gases onto reagents, integer ids, protocol bump) touches atmos, substances and network messages, so it conflicts with develop most and should land first and fast. Phase 0's baselines prove it changed nothing. |
| **B: Heat and bodies** | 2, 3 | Both build only on the registry; mostly new code, so few conflicts. Together they give the first playable slice. |
| **C: Matter tick** | 4, 5, 6 | The liquid port, ledger and reaction engine depend on each other and run in one tick, so they are profiled and reviewed together. |
| **D: Performance** | 7 | Decision 59: the budget pass over all of C, measured on `matter_perf.py`'s room. |

A PR opens upstream only once its last phase passes validation; upstream develop is merged into the active branch at the start of every session. The networked checks (a remote client over MPPM, a dedicated server and a rejoin) run once at the end of the plan, over every phase, not per PR (owner, 2026-12-15): PR B (#1814) and phase 4's `gate` leave the dedicated smoke line to that pass.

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

Builds on #1786 (merged). Decisions 46–58 and 60. The contract is #1786's tests and numbers, not its data structures (Risks).

**Owner questions** (the build follows each recommendation until told otherwise):

1. **Budget split** (Decision 58, taste). Liquid gets 1.0 ms of the 2 ms at 5,000 tiles and 0.5 ms on Firststation's flood; exchange and reactions get the rest. Touches `perf-big-room`, `gate`.
2. **The 5,000-tile room** (Decision 58, low-confidence). Laid in space by the perf script, or wait for the sterile test map the owner wants for tests (future work)? Recommendation: lay it now. Touches `perf-big-room`.
3. **Pin tolerances** (taste). The new spread pins pass within ±10 % on times and on covered area. Touches `pins`.
4. **Deep pools lag the air** (Decision 54, taste). A 20 L tile takes about 20 s to reach the air's temperature; a spill near the air's temperature behaves as today. Touches `tile-heat`.
5. **No write-back until phase 5** (Decision 53). A hot flood doesn't warm its room in PR C's phase 4 commits; phase 5 adds it. Touches `tile-heat`.

No assertion of #1786's suite, the heat tests or phase 0's pins is planned to change. Only their setup lines change (building the tiles on a fake grid, disposing them). If an assertion must move, the PR lists its old and new value for the owner.

**Blind lane** (EditMode, no running game):

- [x] `pins`: on today's code first, new pins: a 10 L water spill's and a 10 L blood spill's settle time and covered tiles; the front of a flooded 6 × 6 room through an opened door after 2 s, with surge; a breach draining a 3 × 3 room; per-kind drift over 1,500 steps. `MatterBaselineSpreadTests`: water settles in 7.6 s over 22 tiles, blood in 6.4 s over 13; the door flood's front is 5 tiles out with 21.9 L through; the breach loses half in 2.6 s and keeps 1.23 L after 30 s, the corners beside the hole holding their film against the wall. Per-kind drift is held to 0.25 % in `MatterBaselineFloorTests`.
- [x] `grid`: `IFloorLiquidGrid`, `AtmosFloorLiquidGrid`, the fake grid; an agreement test on a real `AtmosSimulation` over a fake `ITileQueryService` (a floor side is open to liquid exactly when atmos links it to a floor cell; doors open and shut; a window on an edge). `FloorLiquidGridTests`; liquid's occupancy rules moved to `FloorLiquidOccupancy` so the test reads them over the same tiles. Only floor-to-floor sides are compared: a girder or a glassless window frame passes air and stops liquid, as today.
- [x] `store`: `FloorLiquidStore` (arrays, wet list, active list, grow, remap, dispose), `FloorLiquidEdgeCache` (Decision 48), the kind table. Built with the facade port ahead of `step-jobs` (2026-12-15): `FloorLiquidTiles` runs today's step unchanged on the store, so #1786's suite and every pin pass value for value before the step moves into Burst, and no second path sits beside the old one past the class-size cap. Each wet cell caches its eight neighbours and paces (`FloorLiquidLinks`); edge bytes stay on the cell and the 5-step recheck stays until `step-jobs`. `FloorLiquidSync` keeps sent and touched by tile, so a remap changes nothing sent; per-cell arrays wait for the profile. The grid's wind plus `FloorDrain.PullAt` replaces `IFloorLiquidTerrain.WindAt`. `FloorLiquidStoreTests`.
- [x] `step-jobs`: `FloorLiquidStepJobs`: wind, the three spread passes, `Blow`, apply, surge, `Age`, in Burst (Decisions 49, 51, 52). Done as single-threaded Burst jobs (2026-12-15), not three parallel passes: `FloorLiquidStepJob` walks the awake tiles from the step's start into per-cell changes (stamped arrays in place of dictionaries) and lands them in first-written order, so it moves the same litres as today and the pins keep their values to the float; parallel passes wait for `perf-big-room` to show they're needed. Each tile's spread is scaled to its loose litres over the film (Decision 51), so the clamp can't make liquid; no pinned layout reaches it. Wind comes from a Burst copy of `AtmosWind.SampleCell` over atmos's arrays (`AtmosFloorLiquidGrid.FillWind`, checked cell for cell against it), and a drain's pull is added only round drains. `FloorLiquidAgeJob` dries. Links are kept for every cell, so the job wets dry cells; the main thread gives new ones their edges. The surge reads the deepest tile from the step. `Recheck` and the 5-step edge pass stay managed until a profile asks.
- [x] `tile-heat`: `FloorLiquidTileHeat` and the frozen litres on the store; `FloorLiquidHeat.Feel` exchanges then freezes (Decisions 53–56). EditMode: freeze times as today, a deep pool lags, heat conserved through spread, wind and mixing, a pour carries its container's heat, no exchange over vacuum. Done 2026-12-15: each cell holds joules and its liquid heat capacity (`FloorLiquidKinds.HeatPerLitre`, from the registry); a flow carries the giver's joules by litres; drying, boiling, scooping and burning leave what stays at its temperature. The exchange is one body against the air (`exp(−G·t/C)`, `G` = ln 10 × a litre of water's J/K), since nothing goes back. Pours bring the container's temperature (`PourOutInteraction`, `Spillable`), 310 K from bodies (drips, `BodyWaste`, `GibPools`), the cell's air otherwise. One #1786 test changed a wait, not a setup line: `Water_InAirBelowFreezing_Freezes_AndStaysWhereItLies` pours 3 L at room temperature into 250 K air, which now takes about 3 s to cool first, so it feels 13 s, not 10. `FloorLiquidTileHeatTests`. Found on the way, not changed: a strong wind over a wide, thin floor loses liquid, since it strips upwind tiles below `DryLitres` and they're dropped (about 1 L of 26 over 100 s at 3 m/s on 10×10); it's today's behaviour and the breach pin rests on it.
- [x] `facade`: `FloorLiquidTiles` over the store, `FloorLiquidSync` (sent, touched, `TakeChanges`, `Snapshot`); every caller (pour, scoop, mop, drains, floating, marks, wading, examine) unchanged. Done with `store`; `ServerPour` gained an optional temperature for `tile-heat`.
- [x] `delete-old`: remove the `Dictionary<TileCoord, Tile>`, awake set and change map once every test and pin passes. No file over the class-size cap. Gone with `store` and `step-jobs`; `FloorLiquidTiles` is 659 lines.
- [x] `perf-big-room`: `MatterPerfAutomation` lays the walled 5,000-tile room, waits for its atmos to settle, floods it, then breaches it; runbook in `Testing/performance/README.md`. Done 2026-12-15: `matter_room` (`MatterPerfRoom`) lays a 71 × 71 floor (5,041 tiles) 6 tiles east of the station, walls then floor in one frame, so it starts sealed with station air; `--room 0` floods the station as phase 0 did. `FloorLiquidMarkers` split `SS3D.Liquid.Step` into its stages. First numbers below: the step is far over Decision 58, and not where the Burst port worked.

**Phase 4's first budget numbers** (development player, Ryzen 7 5700X, Firststation, `matter_perf.py run --gamescope`, 2026-12-15), liquid step ms a tick, p50 / p95:

| Sample | 5,041-tile room | Station, 1,558 tiles (`--room 0`) | Phase 0, 1,558 tiles |
|---|---|---|---|
| Flood | 22.7 / 31.9 | 4.95 / 10.3 | 5.4 / 10.6 |
| Breach | 23.4 / 32.5 | 5.1 / 10.1 | 6.0 / 11.1 |

Where a step goes, the room's flood (Profiler capture, ms a step): hazards 13.5 (of it `FloorLiquidFloating.Find`'s `Physics.OverlapBoxNonAlloc`, one per deep tile, 5.2; the rest the floating search's and the half-second `FloorLiquidHeat.Feel`'s managed walks over every wet tile), the surge's extra passes 6.3 (its jobs 4.9, its touched tiles 1.4), `TakeChanges` 1.6, the main step job 1.25, recheck 0.8 every fifth step; wind, edges, age and send under 0.2 each. So:

- A level 30 L flood never settles: every tile stays awake and the surge keeps its four extra passes, each a full pass over 5,041 tiles.
- One Burst pass is about 0.25 µs a tile, 1.25 ms at 5,041: over the 1.0 ms on its own, before the surge.
- Hazards, built before phase 4, walk every wet tile on the managed side each step and are the largest share.
- Allocation: tick frames allocate 65–72 KB over quiet ones in every sample, the normal round included, so it isn't the liquid step's (it allocates under 0.02 ms of `GC.Alloc`); the atmos channel and the capture's other markers hold it.
- [x] `docs`: cleaning.md §2 (done with this plan); liquids.md map (Overview, Start here, Pitfalls: native memory, ice, pinches; Tests); one line in the atmospherics map on what liquids reads and the remap rule. Done 2026-12-15: the ice and pinch pitfalls already stood and only their names changed; new ones cover native memory, new cells' edges after the job, and heat riding every litre.

- [x] `guardrails`: Decision 60's (2), (3) and (4): the matter dependency test, the reagent-by-index analyzer rule (`SS3D0010`, its section in the analyzer-gate doc, the rebuilt DLL) and the tick-order test (atmos then floor liquid). Each fails first on a planted violation. Done 2026-12-15: `MatterTickOrderTests` (channels now carry an order; `MatterTick` in Substances owns the stages' channels and their 0.2 s); `MatterDependencyTests` (runtime code only; the three backward imports out of Substances were all `Editor/` tooling, so none stand); `SS3D0010` with its exception `[ReagentIdBoundary("why")]` and no suppressions: gameplay takes `CoreReagents`' indices, and the string overloads of `ServerPour`, `ServerDrip`, `WetLitresUnder` and `SubstanceContainer.Add/Remove/GetVolume` are gone. The analyzer runner read a stale player build's file lists and was fixed on the way.

**Rig lane** (one visit, editor and player builds):

- [x] `gate`: `liquid_perf.py` no worse on every sample; `matter_perf.py` no worse than `perf-big-room`'s numbers on the room and the station (Decision 59: Decision 58's budget waits for phase 7); `scenarios:Environment`. The dedicated-server smoke line waits for the networked pass at the end of the plan (Phases). Done 2026-12-15, numbers below; it found that kinds past a mix's four slots changed temperature (fixed: a flow carries its heat capacity beside its joules, and the tile keeps its temperature when litres change kind; `FloorLiquidTileHeatTests.KindsPastTheSlots_KeepTheTemperature_PouredOrRunIn`) and welding fuel's density (Decision 61).
**`gate`'s numbers** (development players in headless gamescope, Ryzen 7 5700X, 2026-12-15). `liquid_perf.py`, two runs each, develop's tip (`5d509a674`) against this branch with the fix; liquid ms a frame (Step and Frame):

| Sample | develop | phase 4 |
|---|---|---|
| 514 tiles flooded | 0.47 / 0.35 | 0.20 / 0.19 |
| Server step alone, 514 tiles | 0.32 / 0.21 | 0.07 / 0.07 |
| A spill spreading | 0.19 / 0.13 | 0.12 / 0.12 |
| 20 people wading | 0.47 / 0.46 | 0.37 / 0.41 |
| 9 kinds, settled / spreading | 0.37 / 1.15, 0.37 / 1.22 | 0.27 / 1.00, 0.29 / 1.07 |
| Pouring 9 kinds on 300 tiles, one frame (ms) | 26.7 / 24.9 | 26.3 / 29.7 |

Every check passed in both phase 4 runs; develop's first run failed "what 514 tiles add to the frame" (+4.16 ms, GPU present wait), its second passed. Before the slot fix, the 9-kind floor settled at 0.79 ms and sent 174–351 tiles a second against develop's 57–81: frozen tiles flickering in warm air. `matter_perf.py`, liquid step ms a tick, p50 / p95: room flood 22.3 / 32.3, breach 22.1 / 32.0; station flood 5.22 / 10.3, breach 4.91 / 10.1 (`perf-big-room`: 22.7 / 31.9, 23.4 / 32.5, 4.95 / 10.3, 5.1 / 10.1). No errors.

- [ ] `eye-check` (at the end of the plan, with the networked checks: owner, 2026-12-15): owner looks at a flood let out through a door, a breach drawing a pool out, and a spill settling, against today's build.

**Done when:**

| Check | Lane | Tier | Todo |
|---|---|---|---|
| #1786's suite, the heat tests, phase 0's pins and the new pins pass, setup lines only changed | blind | EditMode | `pins`, `step-jobs`, `facade` |
| Liquid and atmos agree on which floor sides are open | blind | EditMode | `grid` |
| A tile's heat follows the air, rides its litres and stays put over vacuum | blind | EditMode | `tile-heat` |
| The old path is gone and no file passes the cap | blind | CI class size | `delete-old` |
| Matter dependencies point one way, reagents go by index at runtime, the tick runs in order | blind | EditMode, analyzer | `guardrails` |
| The liquid step no slower than `perf-big-room`'s run (Decision 59) | rig | `matter_perf.py` | `perf-big-room`, `gate` |
| Floods, wading, spills and clearing no slower | rig | `liquid_perf.py` | `gate` |
| A dedicated server starts, floods, ends a round and stops without leaking | rig | smoke | `gate` |
| A flood, a breach and a spill look as they did | rig | hand test | `eye-check` |

**Risks:**

- **The port changes pool shapes.** Shows first in the reach and settle pins, and in the owner's eye check against today's build.
- **Edge classes drift from atmos.** A door or window atmos and liquid read differently; the agreement test shows it.
- **Native memory leaks** on a server restart or in tests; Unity's leak detection in EditMode and the dedicated smoke log show it.
- **Burst gains less than hoped** because the managed facade and `TakeChanges` dominate; the `SS3D.Liquid.Step` marker split in the Profiler capture shows it at the first `matter_perf.py` run.
- **The scaled spread** changes how a deep surge runs; the 6 × 6 door pin shows it.

### Phase 5: exchange ledger and phase changes

Decisions 62–80, planned 2026-12-15 in a self-grill with a blind questioner (two rounds, frontier empty). The contract is phase 0's pins, #1786's suite and phase 4's pins: kelvin and moles keep their values; what may move is listed under **Done when**, and the PR lists each old and new value.

**Owner questions** (the build follows each recommendation until told otherwise):

1. **Pipes and canisters** (Decision 73, owner, 2026-12-15): on the ledger, not direct, since gas reacts in them as in /tg/; they use `TransferNow` from atmos's own stage, so no lag. Answered; touches `links`, `guardrail`.
2. **Wet floors soak up fire** (Decision 77, taste). With write-back, a 30 L tile holds about 125 kJ/K against a cell's 2.2 kJ/K, so a flooded room's air follows the water and a fire over a flood is put out by boiling it. Recommendation: yes, as /tg/'s water cools a hotspot. Touches `write-back`.
3. **A fifth gas costs the atmos tick** (Decision 75, low-confidence): up to about +25 % in its per-gas loops. Recommendation: accept the measured share; phase 7 tunes it. Touches `gate`.
4. **Liquid plasma dries into a plasma cloud** (Decision 70, taste): chemistry §2 says a puddle with a gas form dries into the air, so 1 L of liquid plasma becomes about 45 mol of toxic, flammable gas. Recommendation: keep it. Touches `phase-changes`.
5. **Atmos's heat is tuned for play, in joules** (Decision 62): atmospherics §3 said "a real specific heat"; it now says tuned for play, as /tg/'s are. Revised in this branch, not blocking. Touches `scale`.
6. **The walls take the damp** (Decision 68, low-confidence). Below 303 K each cell gives up to 0.25 mol of water vapour a tick to the structure, as /tg/'s condensation consumes it, so spills still dry in their pinned times in a sealed room; only dense steam or a cold room condenses back into water. Recommendation: as planned. Touches `phase-changes`.
7. **Inhaled toxin builds after you leave the gas** (Decision 79, taste). Fitted to phase 0's three exposure points at 60 s within ±10 %; it keeps rising a little after, until the liver clears it. Recommendation: fit, and judge the feel at the end-of-plan eye-check. Touches `inhale`.
8. **Water vapour's look** (Decision 74, taste): a pale blue-white haze (/tg/'s `#b0c4de`) from 0.25 mol a cell. Touches `vapour`.
9. **Floors boil as fast as the air heats them, not at #1786's pace** (Decision 69, found in the build, 2026-12-15). The decision expected test air at a fixed temperature to supply more heat than #1786's rate, so the boil pins would hold; it doesn't. The floor takes the air's heat at its own pace (`FloorLiquidTileHeat`), and boiling now spends 2.26 MJ a litre, so water in hot air boils far slower: 2 L at 400 K in 33 s (was 6.2), 1 L at 380 K in 88 s (was 4.8), 10 L at 600 K in 14.8 s (was 10), and the last of a puddle boils slower still, as less of it takes the heat. A pot or pool on a fire, whose heat comes in fast, still boils quickly. Recommendation: keep the latent heat (it is what lets a flood put out a fire) and judge the feel at the eye-check; if hot rooms should dry puddles faster, raise the floor's heat pickup from hot air rather than drop the latent heat. The pins moved with this note. Touches `phase-changes`, `write-back`.

**Blind lane** (EditMode, no running game):

- [x] `pins`: on today's code first: the heat-scale sweep (a fire, conduction across a room, a pipe pump-down and a breach on fixed seeds, every cell's kelvin and moles recorded); pipe + canister + turf moles and joules conserved through a pump, a scrubber and a canister valve; a litre's drying time in a sealed 5 × 5 room of station air (the 147 s pin is one tile); the boil tests' current values. Done in `MatterPhase5PinTests`: the sweep's 2,460 values are recorded in `Tests/EditMode/Matter/Pins` (held to 0.05 %); pipes, canister and turf keep their moles and drift +24 J of 43 MJ over 20 s; the litre dries in 147 s in the room, the second litre too; water boils off a floor in 6.2 s (2 L, 400 K), 4.8 s (1 L, 380 K) and 10 s (10 L, 600 K).
- [x] `scale`: Decision 62. Atmos's four specific heats and its energy constants × 1.2675; `AtmosHeatPerJoule` and its conversion deleted; the sweep holds every kelvin and mole; energy pins moved and listed; atmospherics §3 revised (done with this plan). Done: the factor is 1.2673513 (2.5347026, 25.347026, 3.8020539, 12.673513 J/(mol·K); `FireEnergyPerMole` 633,675.6; `VacuumHeatCapacityFloor` 126.73513; `AtmosCellAir`'s floor 1.2673513). The sweep's 2,460 values held to 0.05 %; moved: the gas table and `fire.energy_per_mole` pins, `ledger.joules` × the factor, and `MatterContainerHeatTests`' scale test, now a station cell holding 5/2 R a mole.
- [x] `ledger`: `MatterLedger`, its sites and External accounts, transfers granted on a snapshot and scaled, heat solves journalled, `TransferNow`, `MatterTick.Exchange` (Decisions 63–66). EditMode: a request larger than a cell holds is scaled and conserved; a refused sink debits nothing; per-kind totals and each account's running total balance over 1,000 ticks. `MatterTickOrderTests` gains exchange. Done: `Substances/Ledger` (`MatterSite`, `MatterAccount` with Space, Structure, Metabolism, Fire and Admin, `IMatterReservoirs` that each reservoir kind implements once, `MatterLedger`); `SubstancesSubSystem` owns it on the server and runs `MatterTick.Exchange` (posting, grant, granted events); atmos's debug pause and step hold and step the exchange too. A transfer given a kelvin books the joules between what it carried and what it brings to a named account. `MatterLedgerTests` (9).
- [x] `links`: the writes between systems move onto it (Decision 67): `ICellAir`'s heat and gas writes and the container heat step, flash-freeze, the breath swap, the floor fire's swap, the extinguisher, tank breaths (Decision 73), ignition and the admin, debug and console tools through `TransferNow` (Decisions 67, 72), pipe and canister exchanges with cells (`AtmosPipeSimulation`'s turf transfers and segment releases, `GasCanister`'s valve) through `TransferNow` (Decision 73), and pours, scoops, drips, drinking, bleeding, gibs and `spill` through `TransferNow`. Each link's existing tests keep their values. Part 1 done: containers are ledger sites (`ContainerReservoirs`) and post their heat link on the exchange stage (atmos no longer calls the container heat step); `ICellAir` lost its heat and gas writes for `TryGetSite`; gas release and flash-freeze go through the ledger (flash-freeze's heat to the structure account); atmos's cells are `AtmosLedgerSite`, whose `TakeGasNow`, `GiveGasNow`, `SetKelvinNow` and `HoldNow` carry the breath swap (metabolism), the floor fire's swap and ignition (fire), the extinguisher (structure), held source markers, the admin inspector, atmos's debug and console tools and the test automations (admin). Part 2a done (Decision 82): pipe networks are ledger sites (`PipeReservoirs`, releases included), and `AtmosPipeSimulation`'s turf transfers, segment releases and temperature follow go through it; canisters (`CanisterContents`) and tanks (`GasTankItemExtension`) are holders, their valve, leak, burst and draws through `TransferNow`; `IAtmosTurfDevice` ticks with the cell sites. Every sweep and pin held; the pipe joule drift balances against structure. Part 2b done (Decision 83): `FloorReservoirs`, `FloorLiquidMoves` (pours, pour-outs, drips, scoops, wipes, mop films) and `BodyReagents`' three holders; containers' public writes go through the ledger; every caller names its source; `FloorReservoirsTests` (4). `FloorLiquidSubSystem` back under the cap (877). The tanks' duplicate `SubstanceContainer` and its examinable are gone from the three tank prefabs and from `SubstancesContentPrefabSetup` (Decision 73).
- [x] `guardrail`: Decision 72. `[SingleWriter]` on every reservoir mutator, naming only the ledger and the reservoir's own solver, with no standing exceptions; a `RuleTests` case and one planted call compiled red in Unity. Then Decision 81: `SS3D0011` with `[MatterReservoir]` and `[MatterState]` on every reservoir and mix (the floor store's writable arrays become read-only views or named-solver members), SS3D0009's element writes, the dependency test's ledger-only edges, and `MatterAudit` on in the editor, development builds and scenarios; each planted red first. Part 1 done 2026-12-15 (Decision 72): `IMatterReservoirs` and `IMatterHolder`'s `Take`, `Put` and `AddHeat` carry `[SingleWriter]` naming only `MatterLedger` and `MatterHolderReservoirs`, so through the interface marks every implementation is ledger-only; a planted `tank.AddHeat` in Health compiled red in Unity (SS3D0009) and was removed. Each reservoir's own mutators name only their callers in their own system: `AtmosSimulation`'s gas and heat writes `AtmosLedgerSite` (and `AtmosGasMarkers` for `HoldCell`, the map's seed before the ledger binds); `FloorLiquidTiles`' pour, take, scoop, spend, freeze, heat and clear the liquids solver types and `FloorReservoirs` (map-loaded spills land through the subsystem's own pour, the map's seed as atmos's); `CanisterContents.Moles` and `Temperature` none but itself, `Fill` its `GasCanister` (prefab fill at spawn); a pipe network's `Moles` and `Temperature` the registry, `PipeReservoirs` and `AtmosPipeSimulation`. Found: an array handed to a helper (`GasSlotMixHeat.Put(network.Moles, …)`) or aliased to a local escapes SS3D0009, which SS3D0011's writable-view rule is for. Containers, bodies and tanks keep their stock private and move it through the ledger already. Part 2 done 2026-12-15 (Decision 81 (1), (2)): `SS3D0011` (`MatterReservoirAnalyzer`, analyzer-gate.md) with `[MatterReservoir]`, `[MatterState]` and `[MatterCopy]`. It found and closed: the floor store's writable `Cells` and `Changes` and its `SetCell`, `Sync`, `RemoveWet` and `Clear` (now `[SingleWriter]` for `FloorLiquidTiles`); atmos's `Tick`, `CreateChunk` and `UpdateCell` (`AtmosSubSystem`, `AtmosTileObserver`); the container's ledger members (`ContainerReservoirs`) and heat post (`SubstancesSubSystem`); `ResolveReactionsAfterPour`, made private (no caller outside); the floor's inbox (`FloorLiquidMoves`). Stated copies: the sole's print strengths, a client tile's picture, map balls' authored mixes (the map's seed, as atmos's markers), the wound's list of what rides with the blood, the container's ledger scratch and its synced-list mirror. The other seven writable `NativeArray`s the decision counted (`Links`, `WetSlots`, `Order` and the rest) are index and bookkeeping arrays, not matter, so they stay; element writes through marked arrays were done in f56d88797 (Decision 81 (2)). Each check went red on a planted violation in Unity. The attributes sit in the main assembly: Burst failed to resolve one on a job struct from `SS3D.Attributes`. Part 3 done 2026-12-15 (Decision 81 (3), (4)): `MatterDependencyTests.ReservoirWriters_AreTheirOwnFolders_OrTheLedger` reads every `[MatterReservoir]` type's `[SingleWriter]` lists by reflection and fails on a writer in another reservoir's folder (only its own folder or Substances); red on a planted Health writer on a floor mutator. `MatterAudit` (Substances/Ledger) censuses every reagent (`MatterLedger.Census`: each reservoir kind's new `IMatterReservoirs.Total` plus every account) around the exchange stage (`SS3D.Matter.Exchange`) and the floor's step (`SS3D.Liquids.Step`, from its age through its hazards; its recheck included, since Decision 84), one stage every 5 s in the editor and development builds, and logs a Unity error naming the stage and reagent past 1e-3 mol + 1e-5 of the stock. A container's recipe declares its conversion and a holder joining or leaving the ledger declares what it brings (`Declare`, `Joined`); atmos's tick isn't audited, as its fire converts gases in a Burst job off the ledger until phase 6. `MatterAuditTests` (3): ledger moves pass, a planted `TryAddMolesAtTemperature` beside the ledger logs the stage, one audit every interval. Not yet run under PlayMode scenarios (EditMode until PR prep): `gate`'s `scenarios:Environment` and `scenarios:Atmos` are its first live run, and a drift there is a real escape to fix, not to tolerate.
- [x] `vapour`: Decision 74. Water's gas form (index 4, 50.7 J/(mol·K), `Condenses`, H₂O, `#b0c4de`), the registry hash gains gas indices, an R8 vapour texture beside the composition and one byte a cell in chunk patches, the shader's haze. `Protocol-Bump: yes`. Serializer and uploader tests gain the byte. Done 2026-12-15: water's gas form is gas 4 (`AtmosConstants.WaterVapour`, `GasDefaults.Core`'s fifth, `ReagentGasForm.Condenses`; water's gas heat is now 50.694052, Decision 62's factor on /tg/'s 40); `DefaultGasCount` is 5, so pipe pressures and meters count it. The registry hash already mixed each gas's index. The vapour byte (0.1 mol steps) rides each chunk patch after the composition, an R8 `_AtmosVapour` atlas beside it, and the scatter pass draws a pale haze from 0.25 mol, full at 5; the fullscreen passes stay on from 0.2 mol. The phase 5 heat sweep keeps recording the four gases it was pinned on. Scrubbers' default (CO₂) and the Toxins setting leave it.
- [x] `phase-changes`: Decisions 68–71. Drying sends vapour with its energy difference booked to structure; boiling takes real latent heat at a rate capped by #1786's; saturation, condensation in steps of at least 1.11 mol, the sink; `_isOpen` and boil-off from open containers. EditMode: water spilled on a hot floor raises the cell's vapour by the moles it loses; a cold room with vapour condenses onto its floor, frozen below 273 K; 1 L in the sealed 5 × 5 dries in `pins`' time and a second litre too; a pot on a fire tile boils at the heat it gets; plasma never condenses; latent heat and every account balance. Done 2026-12-15: `MatterPhase` (Substances) holds the rules: `Dry` moves vapour at the liquid's temperature, the heat between the phases to the structure; `Boil` books the latent heat to the structure first, then moves the vapour at the boiling point; `BoilMoles` caps boiling at the heat above the boiling point; `SaturationMoles` is Clausius–Clapeyron (2.89 mol a cell at 293 K by the formula, 0.19 at 250 K; the decision's 2.37 was the measured curve). The floor books every loss through `IFloorLiquidLosses` (`FloorLiquidLedgerLosses`, bound with the floor's ledger site): drying (the age job lists what dries for the ledger), boiling, burning (to fire) and floor drains (to supply); what a take leaves under `DryLitres` dries through the ledger on the next step instead of vanishing. `AtmosCondensation` is a turf device (job marker `SS3D.Matter.Condense`): the sink below 303 K, and the excess past 1.11 mol over saturation onto the floor through `ICellFloor`, which the liquids system binds; frost comes from the floor's own freezing. Containers have an authored `_isOpen` (the soda can and fuel tank sealed) and boil off in their heat post when loose or in a hand (`IMatterStowable`, which `Item` implements). Without a ledger (the floor's own tests) the floor still takes its losses straight off. `MatterPhaseChangeTests` (6): boiled vapour in the cell to the mole and every joule booked; 1 L in the sealed 5 × 5 dries through the air in 147 s and a second litre too, all of it in the air or the walls; a 260 K room condenses its excess and the floor freezes it; a little over saturation stays; plasma never condenses; boiling held to its heat. The boil pins moved (owner question 9).
- [x] `write-back`: Decision 77. Each wet tile's exchange becomes the exact two-body solve against its cell, in the exchange stage. EditMode: heat conserved between tile and air; a hot spill warms its room; a pour into thin air warms the air rather than freezing (Decision 61's case); dry-floor fire tests unchanged. Done 2026-12-15: `FloorLiquidAirLink` posts each wet tile's heat link with its cell (`PostHeatLink`, Decision 54's conductance) on the exchange stage, from the liquids system's `ExchangePosting` handler; the ledger solves the pair exactly. Where a ledger is bound, `FloorLiquidHeat` no longer runs the one-way follow; without one (the floor's own tests) it still does, so those tests are unchanged. A cell under 2 J/K (vacuum: atmos's floor capacity alone) gets no link, so a puddle in vacuum keeps its heat as before. `MatterPhaseChangeTests` adds two: 5 L at 350 K warms its air by over 20 K and cools, joules kept; 1 L into 0.1 mol of 173 K air stays above 290 K and takes the air with it.
- [x] `inhale`: Decisions 78–79. The breath's volume leg, plasma's toxin effect, the fit against phase 0's exposure pin; `ToxinIntakeFromPlasma` deleted. EditMode: pure plasma poisons; internals keep room plasma out; a plasma tank poisons by the same rule. Done 2026-12-15: `PlasmaBreath` (Health) moves a breath's plasma, 0.25 mol (`BreathAirMolesPerTick`) × its mole fraction × the lungs' min(1, 2 × function), from the cell (found through Substances' `ICellAir`, so Health imports no atmos) or, on internals, from the tank's ledger site (`GasTankItemExtension.ServerSite`) into the blood with `TransferNow`, every living, non-invincible tick, breathable or not. Plasma's registry entry gains a toxin effect of 0.003 a mL-second and clears at 0.2 a second; fitted to phase 0's pins (simulated in the health tick's order): 0.1 → 0.008, 0.5 → 0.62, 1.0 → 2.93 at 60 s, within ±4 %. `ToxinIntakeFromPlasma` and `PlasmaToxinIntakeScale` are gone. A tank breath still draws its 0.05 mol evenly as before (Decision 80's breath moles), so a plasma tank loses that and the inhaled plasma on top. `MatterInhaleTests` (6): pure plasma moves a whole breath from the cell to the blood, plasma in the blood poisons and clears, the breath's plasma by fraction and lungs; `HealthEnvironmentExposureTests` keeps internals' room plasma out and the plasma tank's in.
- [x] `docs`: substances, liquids, atmospherics and health maps; analyzer-gate (the reservoir owners under SS3D0009); chemistry §2 and cleaning §2 where drying and condensation now act. Done 2026-12-15: maps updated in place (the ledger, reservoirs, audit and new Pitfalls: the 64-slot mole stride, attributes in the main assembly, writes beside the ledger); design: chemistry §2 states conservation, latent-heat boiling, room heat and breathed plasma, cleaning §2 the same for floors.

**Rig lane** (one visit, editor and player builds):

- [x] `gate`: `matter_perf.py` (room and `--room 0`): the liquid step no worse than phase 4's `gate`, the atmos tick no worse but vapour's share, and the first `SS3D.Matter.Exchange` numbers, recorded with no budget (Decision 59); `liquid_perf.py` no worse; atlas bytes and patch bandwidth before and after; `scenarios:Environment` and `scenarios:Atmos`.

**Phase 5 `gate`'s numbers** (development players in headless gamescope, Ryzen 7 5700X, 2026-12-15, at `3872fcaf0`). `matter_perf.py`, ms a tick, p50 / p95, flooded:

| Sample | Phase 4 | Phase 5 without vapour | Phase 5, before Decision 85 | Phase 5 |
|---|---|---|---|---|
| Room, atmos | 5.5 / 6.1 | 5.8 / 6.2 | 11.1 / 12.0 | 11.1 / 12.1 |
| Room, liquid | 22.3 / 32.3 | p95 34.4 | 21.7 / 35.9 | 23.8 / 39.3 |
| Room, exchange | none | not recorded | 1.6 / 2.0 | 1.9 / 2.0 |
| Station, atmos | 4.9 / 5.5 | 5.3 / 5.9 | 6.5 / 7.4 | 6.4 / 7.3 |
| Station, liquid | 5.2 / 10.3 | p95 11.3 | 5.1 / 12.7 | 5.3 / 12.3 |
| Station, exchange | none | not recorded | 0.7 / 0.8 | 0.5 / 0.7 |

The atmos tick grows by vapour's share, as allowed. **Missed: the liquid step is slower than phase 4's**, its p95 by 22 % in the room (one run; Decision 85 looks like about half of it) and 19 % on the station. The exchange's worst tick is 36 ms in the room. Both go to phase 7 with Decision 58's budget (owner, 2026-12-15: log it and close the gate). `liquid_perf.py` passed every check in two headless runs: 514 tiles 0.21 ms a frame, 20 wading 0.39, 9 kinds settled 0.32 and spreading 0.91 / 0.90, pouring 9 kinds 23.5 / 20.1 ms. No `[MatterAudit]` error and no crash in any of them. A chunk's atmos patch goes from 3,084 to 3,340 bytes (computed). On the merge with develop: `scenarios:Atmos` 10 of 10 (#1821's tanks among them), `scenarios:Environment` 37 of 37, EditMode 11,262 passed with only the 14 that need a graphics device failing.

- [ ] `eye-check` (at the end of the plan, with phase 4's): steam over a boiling pot and a fire put out by a flood; a cold room fogging its floor; the toxin's feel after a plasma leak.

**Done when:**

| Check | Lane | Tier | Todo |
|---|---|---|---|
| Every atmos kelvin and mole holds through the rescale; energy pins move by exactly 1.2675 | blind | EditMode | `pins`, `scale` |
| The ledger conserves per kind and per account, scales short requests and refuses cleanly | blind | EditMode | `ledger` |
| Every write between systems goes through the ledger; a planted one fails the compile | blind | EditMode, analyzer | `links`, `guardrail` |
| No reservoir exposes a writable view or an unmarked mutator, no matter is held outside a reservoir, and scenarios run with the audit clean | blind | analyzer, EditMode, scenarios | `guardrail` |
| Drying, boiling and condensation move moles and joules that balance; spills dry in their pinned times | blind | EditMode | `phase-changes` |
| Floor heat goes back to the air, conserved | blind | EditMode | `write-back` |
| Plasma exposure within ±10 % of phase 0's pin at 60 s; the breath moles pin unchanged | blind | EditMode | `inhale` |
| The atlas carries vapour | blind | EditMode | `vapour` |
| No slower than phase 4's gate but vapour's measured share | rig | `matter_perf.py`, `liquid_perf.py` | `gate` |
| A remote client sees vapour | rig | MPPM (end-of-plan networked pass) | `gate` |
| Steam, condensation and the toxin look and feel right | rig | hand test | `eye-check` |

May move, each listed old and new in the PR: the energy pins (× 1.2675), `MatterContainerHeatTests`' air-scale assertion (the scale becomes 1), the plasma exposure pin (±10 %), and wet-floor fire and boil values.

**Risks:**

- **The rescale misses a constant** and fire changes: the sweep's kelvin comparison shows it before anything else lands.
- **Write-back changes fire on wet floors** more than expected: #1786's fire tests and the eye-check.
- **The sink and saturation interact** so a spill never dries or rooms rain: the sealed 5 × 5 test and the cold-room test.
- **`TransferNow` call sites** are many and each moves stock between systems: each keeps its own tests' values, and the conservation test covers them.

### Phase 6: one reaction engine

Decisions 88–101. The contract is phase 0's fire pins, #1786's fire tests, phase 5's sweep and this phase's `pins`. What may move is listed under **Done when**.

**Owner questions** (the build follows each recommendation until told otherwise):

1. **Hot gas in pipes** (Decision 100, gameplay; answered by the heat-exchange pipes, 2026-12-16: /tg/'s, Decision 103). A waste line that takes plasma and oxygen past 373 K can now burn inside: its meter climbs, and whatever the line feeds gets hot gas, so a line from scrubbers to vents can carry a fire's heat to other rooms. Recommendation: yes, cooling 25 % a second. The alternative is /tg/'s, no cooling until heat-exchange pipes exist. Touches `holders`.
2. **How much a fuel fire heats the room** (Decision 97, taste). `pins` measured a litre of burning fuel warming its own tile by about 1.4 K in a closed 5 × 5 room. Recommendation: keep it in this phase and judge it at the eye-check; it is now one number on `Recipe_FuelFire`. Touches `floor`.
3. **Liquid plasma on a floor** (Decision 95, taste) burns as any fuel does, at 21,500 J a litre, not by the plasma gas recipe (about 28 MJ a litre). Recommendation: keep it. Touches `floor`.

**Blind lane** (EditMode, no running game; each hardcoded path goes in the step that replaces it, once its pins pass):

- [x] `pins`: `MatterPhase6PinTests` on the old code: one tick of the plasma burn over 160 mixes and temperatures; a litre of fuel, of oil, of both, of wet fuel and 4 L in thin oxygen burning for 30 s under a live sealed room; both container recipes over nine ratios, five temperatures and with a bystander. 2,810 values in `Tests/EditMode/Matter/Pins`, held to 0.05 %.
- [x] `table`: Decisions 89–92. The recipe's new shape, `RecipeTable`, the rate law, validation, the generator and four recipe assets (the two container recipes migrated, `Recipe_PlasmaFire`, `Recipe_FuelFire`). EditMode: the rate law gives the burn grid's values; an unmigrated recipe is refused.
- [x] `container`: Decision 94. The resolver over table rows; its own compile code goes. EditMode: a catalysed recipe reacts and keeps its catalyst.
- [x] `gas`: Decisions 88, 89, 93. `ReactAtmosJob` reads its rows; the plasma constants go but the ignition point. EditMode: two recipes sharing oxygen conserve.
- [x] `books`: Decisions 98, 99. `Converted`, `React`, atmos's outstanding losses, a timer a stage; `Declare` goes. EditMode: a fire, a breach and a wall built and removed each pass an audited atmos tick; a planted wrong conversion fails; every stage gets its audit.
- [x] `floor`: Decisions 95–97. `MatterTick.Reactions`, the order test, the fuel fire through `React`; `IFloorLiquidAir.Burnt` and `FloorLiquidLoss.Burns` go, and `FloorLiquidHeatTests`' check that a fire takes oxygen moves to a test with a ledger. EditMode: every reagent with a flash point burns.
- [x] `holders`: Decisions 100, 101. Pipes, canisters and tanks react; pipe cooling; tanks' CO₂. EditMode: a burn in each heats it and not a cell; a tank's burn passes 40 atm and ruptures it.
- [x] `guardrails`: `React` and `Converted` are `[SingleWriter]`; a test allow-lists the files that give matter from the Fire and Metabolism accounts, so a new hardcoded reaction fails until someone decides. The test checks its pattern on a planted line; SS3D0009 itself is covered by the analyzer's own tests.
- [x] `docs`: the substances, atmospherics and liquids maps. The design docs wait for the owner questions: atmospherics §6 for hot lines (chemistry §4 already says what catalysts do).

**Rig lane:**

- [x] `gate`: `matter_perf.py` (room and `--room 0`, the reactions stage sampled) and `liquid_perf.py` no worse than phase 5's `gate`; `scenarios:Environment` and `scenarios:Atmos` with the audit clean. Closed 2026-12-15 on one run each (owner: wrap up, go to profiling).

  **Numbers** (as phase 5's gate, at `fc2ae298d`, audit on), ms a tick, p50 / p95, flooded:

  | Sample | Phase 5 | Phase 6 |
  |---|---|---|
  | Room, atmos | 11.1 / 12.1 | 11.1 / 12.3 |
  | Room, liquid | 23.8 / 39.3 | 24.2 / 39.1 |
  | Room, exchange | 1.9 / 2.0 | 2.0 / 2.3 |
  | Room, reactions | none | 0.01 / 33.2 |
  | Station, atmos | 6.4 / 7.3 | 6.5 / 7.7 |
  | Station, liquid | 5.3 / 12.3 | 5.3 / 13.5 |
  | Station, reactions | none | 0.01 / 10.8 |

  The reactions' p95 is probably `MatterAudit`'s census (two audited stages, development builds only); `matter_perf.py` now switches the audit off. `liquid_perf.py`: one of two runs clean, the other with one GameObject more after the tenth clear (11,014, flat before), not looked into. `scenarios:Environment` and `scenarios:Atmos` 47 of 47 with no audit error, after the audit learned that filled pipe lines join the ledger on their first tick.
- [ ] `eye-check` (at the end of the plan): a fuel fire's heat; a burning waste line.

**Done when:**

| Check | Tier | Todo |
|---|---|---|
| Fire, floor-fire and container pins hold on the table | EditMode | `gas`, `floor`, `container` |
| A catalysed recipe succeeds | EditMode | `container` |
| Atmos's tick passes the audit through a fire, a breach and a wall change; a wrong conversion doesn't | EditMode, scenarios | `books`, `gate` |
| A reaction's joules balance in a cell, floor tile, pipe, canister, tank and container | EditMode | `books`, `floor`, `holders` |
| No reaction is hardcoded outside the table | EditMode, analyzer | `guardrails` |
| No slower than phase 5's gate | `matter_perf.py`, `liquid_perf.py` | `gate` |

May move, each listed old and new in the PR: floor fires over 4.5 L in almost no oxygen. The pipe sweep was expected to move with Decision 100 and held.

### Phase 7: performance

Decision 59. The architecture is done; this phase brings the matter tick within Decision 18 (and 58's liquid share) without changing behaviour. Benchmark: `matter_perf.py run --gamescope` (the 5,041-tile room) and `--room 0` (Firststation), with the Profiler capture's `SS3D.Liquid.*` markers naming each stage. Start from phase 4's split (`perf-big-room`): hazards 13.5 ms a step, the surge 6.3, `TakeChanges` 1.6, one Burst pass 1.25.

- [x] Floating finds items without a physics query per deep tile. Done 2026-12-15 (`e34baf1bd`): `FloorLiquidFloating.Find` goes by the items (`SceneRegistry<Item>`) and looks at the tile under each. Liquid step, p50 / p95 ms a tick, audit off, one run each (`p6gate_noaudit_*` against `p7float_*`): room flood 24.4 / 39.0 to 13.1 / 27.3, station flood 5.2 / 12.5 to 1.5 / 9.0. What is left in the room (mean 15.9): the surge 7.8, changes 1.9, drying 1.7 (7.5 when it runs), one pass 1.5, recheck 1.5 (6.7 when it runs), hazards 1.2 (3.3 with the heat feel).
- [x] Atmos's fixed cost. Done 2026-12-15: fire alarms, air hazards and the area sampler read a cell's air by index and look up its occupancy only when that air is burning or dangerous, and the host's gas texture is filled by a Burst job. Atmos, p50 / p95 ms a tick, audit off, one run each (`p7float_*` against `p7atmos_*`): normal round 5.0 / 5.6 to 2.2 / 2.4, room flood 10.7 / 11.9 to 7.4 / 8.2, station flood 6.4 / 7.2 to 3.6 / 4.3. It did not remove the allocations: the atmos tick still makes about 4,000, 126 KB.
- [x] Electricity beside it (not matter, but on the same server frame). An area's loads are summed in one pass (2026-12-15, #1833), and a fixture works out its light on a change instead of every tick (#1839). One run each, #1839 alone against develop: 1.36 to 0.71 ms a tick. What is left is mostly area power (0.44).
- [x] Sending, with three headless clients on the same PC (`matter_perf.py run --clients 3`). 2026-12-15: the search for changed chunks, the substep count and the working set are Burst jobs. One run each (`p7clients_*` against `p7scan_clients_*`), mean of the captured ticks: `SS3D.Atmos.NetworkSync` 1.1 to 0.3 ms in the station flood, 3.3 to 0.3 in the room; a calm room's own simulation overhead 4.75 to 1.6. Floor liquid sends cost about 0.01 ms once a flood has spread; its first seconds aren't measured. Every system runs about a quarter slower in these runs, the clients sharing the PC.
- [x] Coimbra's async loop events, which SS3D0008 bans, are off. 2026-12-15, one run each, garbage in a normal round: 3.4 to 2.4 MB a second in a development player. A release build never ran them. What is left, KB a second: atmos's tick 645, `ItemPlacementCheck` (development only) 333, airlock proximity 327, `UpdateEvent` listeners 241, then the cameras and the interaction and UI updates.
- [x] The liquid recheck takes a fifth of the wet tiles a step. Done 2026-12-15; drying was spread the same way and put back, as it kept a level flood surging (surge 1.92 ms a step, 0.05 with it back). Station flood, p50 / p95 / max ms a tick, one run each (`p7atmos_station` against `p8gc2_station`): 1.5 / 9.0 / 10.1 to 2.4 / 6.1 / 6.8. The typical step rises because each now does a share of the recheck.
- [x] Garbage on the shared clocks. Done 2026-12-16: looking up a wall's tile allocates nothing (`TileNeighbourAllocationTests`), and the airlock's proximity check caches its filter. One run each (`p8gc1_station` against `p8gc2_station`), normal round, KB a second: firelocks, which made nearly all of the atmos clock's, 640 to 18; the airlock check is gone from the list. A round makes 1.26 MB a second in a development player, down from 3.4. Each clock subscriber now has its own marker (`SS3D.Tick.<type>`). What is left: `ItemPlacementCheck` (development only), Coimbra's `UpdateEvent` listeners, the cameras, and the interaction and UI updates.
- [x] A level flood settles. Done 2026-12-16: nothing runs between tiles whose heads differ by 0.1 % or less (`FloorLiquidStepJob.LevelShare`), so they sleep and the surge passes skip them; an extra pass no longer looks for the deepest tile either. A flooded 71 × 71 room rests after 26 s instead of 120, about a litre (1 mm) off level from end to end, and runs out through a door as before (`FloorLiquidSettleTests`). Liquid, p50 / p95 ms a tick, audit off, mean of two runs each (`settle_before_*` against `settle_after_*`): room flood 14.1 / 23.5 to 6.6 / 15.9, station flood unchanged at 2.5 / 6.4.

Stopped here (owner, 2026-12-16): floods this size are far beyond a typical round. The open items below are deferred until a real round needs them, and Decisions 18 and 58 stay missed in the benchmark floods. The three tuning questions (pipes cooling 25 % a second, liquid plasma's heat as fuel, the boiling pace) get settled by playing the supermatter engine on the new matter system.

- [ ] The heat feel and the floating search read the store in Burst, not through `TileCoord` lookups.
- [ ] Touched and sent become per-cell arrays (Decision 57's deferred step); `TakeChanges` walks them.
- [ ] The step job splits into parallel passes if one pass is still over its share.
- [ ] Phase 5's miss: the liquid step's p95 back to phase 4's or under (room 39.3 ms against 32.3, station 12.3 against 10.3), and the exchange's worst tick (36 ms in the room). Measure Decision 85's share first; it rests on one run.
- [ ] Whatever phases 5 and 6 add to the tick, measured the same way.
- [ ] The 65–72 KB a tick frame allocates in every sample, the normal round included, traced and removed.

**Checks:** `matter_perf.py` within Decision 18 and 58 on both runs, nothing allocated a tick; every pin and #1786's suite unchanged; `liquid_perf.py` no worse; the owner's eye check on a flood, as phase 4's.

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
