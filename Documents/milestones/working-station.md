> Goal: The station is a machine the crew keeps alive: air, power, fire, liquids and structure react to each other, and everything that breaks can be repaired
> Status: in-progress
> Depends on: —
> Current focus: W3 power — cable that can be laid and cut, broken APCs that can be repaired, generators that need fuel
> Roadmap: A working station — Keep air, power, fire and structure in check, and take apart, rebuild or sabotage any of it
> Pillars: 2, 5 — [vision.md](../design/vision.md) §2

# A working station

## Playable definition

**Done when**, on an official map and without an admin:

1. A blast opens a room to space, takes out its cables and pipes, and breaks its APC.
2. The room loses air, light and power, and nothing outside it is affected except through the parts that were hit.
3. An engineer with the tools from a locker brings all of it back: hull, floor, walls, pipes, cable, APC, air.
4. If nobody looks after the power supply, the station goes dark within a shift.
5. A plasma fire is held by firelocks and put out, and a person on fire can put themselves out.

Today step 3 fails: a destroyed hull tile takes its cables with it for the rest of the round, and a broken APC stays broken.

This goal belongs to no single job. Engineers do most of it, but a doctor mixing medicine, a janitor mopping a spill and an assistant hacking a door use the same simulation.

## Dependency tree

```mermaid
flowchart TD
  finish[W0_Break_it_and_bring_it_back]
  air[W1_Air_and_breaches]
  gas[W2_Gas_network]
  power[W3_Power_and_light]
  engine[W4_Supermatter]
  fire[W5_Fire]
  build[W6_Building_and_repair]
  see[W7_Seeing_the_works]
  doors[W8_Doors_and_hacking]
  spills[W9_Liquids_on_the_floor]
  chem[W10_Chemistry]
  disposal[W11_Disposals]
  damage[W12_Damage_and_explosions]
  finish --> air & gas & power & fire & build
  engine --> gas & power
  fire --> air
  gas --> build
  chem --> spills
  damage --> build
  doors --> power
  see --> gas & power
```

## Slices

| Id | Name | Status | Rows | Links | Player view |
|----|------|--------|------|-------|-------------|
| W1 | **Air and breaches** | shipped | U17, U18, C11, C12, ENG7, ATM2 | [atmospherics](../architecture/systems/atmospherics.md); [atmospherics.md](../design/atmospherics.md) | A hole in the hull vents the room and drags people with it; patch it and the air comes back |
| W2 | **Gas network** | partial — left: a handheld analyzer, new pipes for a cut line, portable pumps and scrubbers | ATM1, ATM3, ATM4, ATM5, ENG10 | [atmospherics](../architecture/systems/atmospherics.md); [pipe-wrenching](../plans/pipe-wrenching.plan.md) | Run pumps, valves, filters and canisters, and re-route the pipes (all but laying new pipe works) |
| W3 | **Power and light** | partial — left: cable by hand, APC repair, generator fuel, a power console, a solar array on the default map | ENG1, ENG2, ENG3, ENG4, ENG5, ENG6, ENG9, ENG13, ENG16, ENG17 | [electricity](../architecture/systems/electricity.md); [engineering-tools](../plans/engineering-tools.plan.md); [power-tg-parity](../plans/power-tg-parity.plan.md) | Start the generators, keep rooms lit, swap power cells and bulbs; a cut cable darkens a department (cable can't be laid yet) |
| W4 | **Supermatter engine** | shipped — on `Firststation`; the default map runs on generators | ENG18, CE2 | [supermatter](../architecture/systems/supermatter.md) | Start a supermatter engine and keep it from blowing up |
| W5 | **Fire** | partial — left: stop, drop and roll | U25, U26, ATM6 | [combat-napalm](../architecture/systems/combat-napalm.md); [atmospherics](../architecture/systems/atmospherics.md) | Plasma burns, people catch fire, firelocks close and extinguishers put it out (rolling on the floor doesn't yet) |
| W6 | **Building and repair** | partial — left: a list of everything you can build | ENG8, C14, AST6, AST10 | [construction](../architecture/systems/construction.md); [assembly](../architecture/systems/assembly.md); [crafting](../architecture/systems/crafting.md) | Build and take apart walls, floors, windows, furniture and machines, and craft from what you find |
| W7 | **Seeing the works** | shipped — a visual pass is open in the plan | ENG15, ENG19 | [meson-vision](../plans/meson-vision.plan.md) | See pipes and cables under the floor, and walls through walls |
| W8 | **Doors and hacking** | shipped | U10, U11, C15, C22 | [id-access](../architecture/systems/id-access.md); [hacking-interface.md](../design/hacking-interface.md) | Open doors with your ID, pry them when the power is out, or open the panel and cut wires |
| W9 | **Liquids on the floor** | partial — left: shards from broken bulbs | JAN2, JAN3, JAN7, JAN8, JAN9, JAN10, JAN11, JAN16 | [liquids](../architecture/systems/liquids.md); [cleaning](../architecture/systems/cleaning.md) | Blood, drinks and water pool on the floor, people slip in them and track them around, and a mop cleans them up |
| W10 | **Chemistry** | partial — left: a heater and a ChemMaster on each map, patches and medipens | CHM1, CHM2, CHM3, CHM4, C20, DOC11 | [chemistry](../architecture/systems/chemistry.md); [2026-12_matter-model.md](../architecture/2026-12_matter-model.md); [chemist-medicines](../plans/chemist-medicines.plan.md) | Join as a Chemist, mix and heat eight medicines, pack them in pills and bottles, and heal people with them (the machines aren't on the maps yet) |
| W11 | **Disposals** | shipped | U42, U43 | [disposal](../architecture/systems/disposal.md) | Flush trash, or yourself, through the pipes |
| W12 | **Damage and explosions**: done when wall damage is readable from across a room and no blast leaves something the crew can't rebuild | partial — bullets, blasts and overpressure break the structure; left: readable damage at range, furniture that ignores blasts, reinforced building | — | [structural-destruction](../architecture/systems/structural-destruction.md); [structural-destruction-explosives](../architecture/systems/structural-destruction-explosives.md) | Bullets, bombs and pressure break walls, windows and furniture |
| W0 | **Break it and bring it back** | pending | — | depends W1–W3, W5, W6 | Finish line: a bomb wrecks a room, and an engineer brings back its hull, pipes, cable, power and air |

## Explicitly deferred

- New deck into space and door rebuilding ([construction.md](../design/construction.md) §14).
- Merging areas on a breach: a hole isn't a department merger.
- Holofan barriers and the atmospheric alert console: proposed rows (ATM7, ATM8) that wait for the owner.
- A disposals view and in-world scanners beside the map editor's Atmos and Power views.

## Maintenance

When work ships, run `update-system-docs`: update the **SS3D** cell of the rows it delivers in the catalog, then the status of the slice that names them here, the header **Current focus**, and [INDEX.md](INDEX.md) if the focus moved. Then run `python3 Tools/generate_roadmap.py`; it fails when a slice and its rows disagree. A new player ability is a catalog row first, and a slice here names it. Bugs are GitHub Issues.
