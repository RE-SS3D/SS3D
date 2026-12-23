---
name: Plasma ignition
overview: Sparks and blasts set plasma alight, using /tg/'s hotspot rule, so a plasma leak can become a fire without debug tools
todos:
  - id: ignite
    content: "AtmosIgnition: /tg/ hotspot_expose rule (O2 > 0.5 mol, plasma > 0.5 mol, source above 373 K) starts the existing burn on a cell"
    status: completed
  - id: sparks
    content: "Electricity Sparks.ServerEmit: spark crackle + ServerSparked event at 1000 K that atmos listens to; electrocution and a breaking BreakableDevice spark"
    status: completed
  - id: lights
    content: "A light that breaks while lit sparks; a broken light with power sparks again every 3-9 min (/tg/ broken_sparks)"
    status: completed
  - id: blasts
    content: "A blast exposes every tile its fireball reaches to 1000 K"
    status: completed
  - id: docs
    content: "Tests, design atmospherics.md §5 sources, system maps"
    status: completed
  - id: welder
    content: "A lit welder is an open flame at 700 K: its tile's air while held or loose, spilled fuel where the flame is down at it, and a strike on a tank"
    status: completed
isProject: false
---

# Plasma ignition

SS3D already burns plasma: `ReactAtmosJob` reacts plasma with oxygen on any cell above 373 K, and the heat spreads to the next cell through heat sharing. Nothing in play heats a cell, though, so a fire can start only from the debug tools. This plan adds the first ignition sources (`design/atmospherics.md` §5 "Sources"). Fire alarms, firelocks and extinguishers stay in catalog row ATM6.

## /tg/ reference

| What | /tg/ | Where |
|------|------|-------|
| Ignition rule | `turf.hotspot_expose(temperature, volume)`: a fire starts if the tile holds more than 0.5 mol of O₂ and more than 0.5 mol of plasma, and the source is hotter than `PLASMA_MINIMUM_BURN_TEMPERATURE` (373.15 K) | `modules/atmospherics/environmental/LINDA_fire.dm` |
| Sparks | `do_sparks` → `hotspot_expose(1000, 100)` on each tile a spark touches | `effects_sparks.dm` `affect_location` |
| Broken light | sparks when it breaks while on; then `broken_sparks` repeats every 3-9 min while it is broken and powered | `power/lighting/light.dm`, `__DEFINES/lights.dm` |
| Explosions | heavy and medium floor damage calls `hotspot_expose(1000, CELL_VOLUME)` | `game/turfs/open/floor.dm` `ex_act` |
| Gunshots | ordinary rounds never ignite; only incendiary ammo does | `projectile/bullets/_incendiary.dm` |
| Open flames | lit welder, lighter, cigarette: `open_flame` → 700 K | `game/objects/items.dm` |

## Design

- **One entry point.** `AtmosSubSystem.ServerExposeHeat(coord, temperature)` applies /tg/'s rule. When it passes and the cell is below ignition temperature, the cell is raised to the source's temperature (1000 K for sparks and blasts) and the existing burn takes over. /tg/ starts a separate hotspot burning at the source's temperature over part of the tile; SS3D simulates whole cells, so it heats the whole cell. A cell raised only just past ignition doesn't work: its cool neighbours take the heat before the burn starts.
- **Sparks are electrical.** `Electricity/Sparks.ServerEmit(position)` plays the spark crackle and raises the `ServerSparked` event at 1000 K. Atmospherics listens for it. Atmospherics already depends on Electricity, so the sources need no reference to Atmospherics and no folder pair is added (`SystemsFolderCycleTests`).
- **What sparks in this slice:**
  - an electrocution (`Electrocution`, airlock and vendor shocks);
  - a `BreakableDevice` breaking (the APC), which already shows sparks. `_sparksOnBreak` turns it off for what has no wiring: gas canisters set it off (`GasCanisterPrefabSetup`), as /tg/'s `canister_break()` doesn't spark;
  - a light breaking while lit, and a broken light that still has power, every 3-9 min.
- **Blasts** expose each tile their fireball covers (`BlastFlameTiles`, the tiles the blast's force reached) to 1000 K. StructuralDamage already depends on Atmospherics, so it calls atmos directly.
- **The flamethrower** (owner, 2026-12-09, pulled forward from the open-flames slice): every spray ray exposes the tiles it crosses, sampled every 0.5 m, and every burning napalm patch exposes its own tile each napalm tick. Both use `NapalmSprayRules.FlameTemperature`, /tg/ `default_ignite`'s `(tank temperature × 2) + 380` with a room-temperature tank (≈966 K). Combat and Atmospherics share an assembly, so `NapalmSubSystem` calls `AtmosSubSystem.ServerExposeHeat` directly.
- **The lit welder** (owner, 2026-12-21). `WeldingTool` calls `ServerExposeHeat` every half second at `AtmosIgnition.OpenFlameTemperature` (700 K, /tg/ `open_flame`) while it is in a hand or lying loose, and a swing exposes the point it is aimed at (the first surface along the aim), out to the arm's reach. Both pass `openFlame`, so `AtmosIgnition.Exposed` carries the flame's height. Air is per cell, so plasma catches whatever the height. Spilled fuel catches only within `FloorLiquidHeat.FlameReach` (0.35 m) of the pool's surface, so a welder held over a puddle leaves it (owner, 2026-12-21); where on the tile the flame is doesn't count. The tank links ignore it, or a welder in hand would heat the holder's own gas tank and set off a fuel tank by standing beside it. A tank takes the flame only from a strike (`BreakableDevice.ServerTouchFlame`), as /tg/'s `welder_act`.
- **Fire scorches the room** (owner, 2026-12-09: floors plus lower walls, cosmetic for now, building with exposure). `AtmosScorch` keeps a 0..1 char level per cell on the server: full after 4 s of full flame (burn intensity 0.1 counts as full; the reaction peaks near 0.05) and, from air above 600 K, after 30 s at 2000 K. It keeps its own set of hot cells, because a room that has evened out hot leaves the simulation's active list. Once a second the changed cells go to clients through a `SyncDictionary` (`AtmosSubSystem.Scorch.cs`): late joiners get the whole set as initial state, and a fire costs only the cells it changes (the whole-set RPC came to 8 KB/s per client for one room); map reset and removed cells clear it. /tg/ burns a floor outright where a hotspot fills it (`burn_tile`, pried up without a tile back); that repair loop is left for later.
- **Fire soots people** (owner, 2026-12-09: cosmetic; skin soot follows burn damage for now). Garments build soot from burning or hot air at the wearer's tile and from napalm on a zone, and keep it when taken off (`ClothSoot` on the item). See `CharacterSoot` in [health](../../architecture/systems/health.md). /tg/ instead damages clothing (`fire_act` burn damage, then the `item_damage` overlay and shredding); clothing wear is left for later.
- **Plasma lies on the floor** (owner idea, 2026-12-09). Cold plasma was invisible: its only look was emission above ignition temperature. It now has a violet haze that pools at the floor and rises as more collects (`GroundPool` in [atmospherics](../../architecture/systems/atmospherics.md)), visible from half a mole in a tile like /tg/'s `MOLES_GAS_VISIBLE`. Each march step counts the share of its height under the layer top, so a film a few centimetres thick doesn't flicker between the six steps. Thresholds and colour await the owner's look.
- **Bullets don't ignite** (owner decision 2026-12-08, matching /tg/). Shooting out a light can still start a fire, through the light's own spark.

## Owner decisions (2026-12-08)

- Sources: sparks and blasts. Open flames (welder, flamethrower) are a later slice; the flamethrower was pulled in on 2026-12-09, and the welder on 2026-12-21 with its on/off switch.
- Ordinary gunshots never ignite, even where they spark on steel.

## Out of scope

- Lighters and cigarettes (there are none yet).
- Incendiary ammo.
- Fire alarms, firelocks and extinguishers (ATM6).
- Sparks igniting people or items (/tg/ `sparks_touched`).

## Implementation notes

- **The burn starts at the source's temperature, not just past ignition.** A cell lifted 1 K past 373 K loses that heat to its cool neighbours before the burn step runs, and never catches. /tg/'s hotspot burns at the source's temperature too.
- **Only `BreakableDevice`s with wiring spark.** `_sparksOnBreak` defaults on; gas canisters turn it off (/tg/ `canister_break()` doesn't spark), or a plasma canister shot until it bursts would light its own gas. Done when #1702 merged into this branch, 2026-12-09.
- **Not yet checked in game:** a shot-out light in a plasma-filled room, an electrified airlock, an APC breaking and a C4 blast all need the owner's hand test.
