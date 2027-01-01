> Goal: On a shift where nothing goes wrong, everyone has work that someone else needs, gets paid for it and has somewhere to spend it
> Status: in-progress
> Depends on: —
> Current focus: L4 cargo — a Cargo Technician who can join, and something to sell
> Roadmap: Crew life — Hold a job other people rely on, get paid, eat, drink, trade and keep the place running
> Pillars: 1 — [vision.md](../design/vision.md) §2

# Crew life

## Playable definition

**Done when** a dozen players spend a 20-minute shift without an antagonist, and:

1. Every job on the roster of the first jobs ([catalog](expected-content-station.md#first-jobs)) can be picked and has something to do in the first five minutes.
2. Cargo earns part of what it spends.
3. Someone changes jobs or gains access at the ID console, because another player agreed to it.
4. The medbay finds a patient who didn't call for help.
5. The kitchen or bar feeds people, and they had a reason to come.

Slices here are parts of station life, not jobs. How far each job is, is in the [roadmap's Jobs table](../../ROADMAP.md#jobs), and the detail is in the [station catalog](expected-content-station.md).

## Dependency tree

```mermaid
flowchart TD
  finish[L0_A_quiet_shift]
  join[L1_Joining_with_a_job]
  access[L2_Access_and_command]
  med[L3_Medbay]
  cargo[L4_Cargo]
  clean[L5_Cleaning_and_upkeep]
  food[L6_Food_and_drink]
  pay[L7_Pay_and_vending]
  maint[L8_Maintenance_tunnels]
  pets[L9_Animals_and_bots]
  heads[L10_Heads_of_staff]
  ride[L11_Riding_the_janicart]
  chem[working-station_W10_Chemistry]
  liquid[working-station_W9_Liquids]
  finish --> join & access & med & cargo & clean & food
  cargo --> pay
  food --> chem
  clean --> liquid
  heads --> access
  ride --> clean
  med --> chem
```

## Slices

| Id | Name | Status | Rows | Links | Player view |
|----|------|--------|------|-------|-------------|
| L1 | **Joining with a job** | shipped — Captain, Security, Engineer, Doctor and Assistant | CAP1, CAP7, SEC1, SEC7, C3, C13, C21, ENG11, DOC9, AST1, AST2, AST3, AST4 | [gamemodes-roles-traits](../architecture/systems/gamemodes-roles-traits.md); [lobby.md](../design/lobby.md) | Pick a job and start the shift with its uniform, ID, headset and tools |
| L2 | **Access and command** | partial — the ID console works but no map has one; left: job changes, new cards, an acting captain | CAP8, CAP13, AST8, HOP1, HOP2, HOP3 | [id-access](../architecture/systems/id-access.md); [id-access.md](../design/id-access.md) | Ask for access or a new job, and get it on your ID (not placed on a map yet) |
| L3 | **Medbay** | partial — left: finding the injured, a medical vendor, surgery, body bags, a rolling bed | DOC7, DOC8, DOC10, DOC14, CMO2, PAR1, PAR2, PAR3 | [health](../architecture/systems/health.md); [surgery.md](../design/surgery.md) | A medbay that knows who is hurt, fetches them and operates (treating the patients who reach it works) |
| L4 | **Cargo** | partial — ordering, delivery and paperwork work; left: the Cargo Technician, exports, an appraisal tool, a bay on the default map | CGO1, CGO2, CGO3, CGO4, CGO5, CGO6, CGO8, CGO9, CGO10, CGO11, AST7, QM2, QM3 | [cargo](../architecture/systems/cargo.md); [cargo.md](../design/cargo.md) | Order supplies, get them delivered and stamped, and sell goods to pay for more (no selling yet) |
| L5 | **Cleaning and upkeep** | partial — left: the custodial locker and the JaniDrobe on a map | JAN1, JAN4, JAN5, JAN6, JAN17 | [cleaning](../architecture/systems/cleaning.md); [cleaning.md](../design/cleaning.md) | Join as the Janitor: mop, bag the trash, push the cart and replace the lights |
| L6 | **Food and drink** | partial — a Bartender pours and mixes drinks that make you drunk; a Botanist grows and breeds crops; hunger and eating work, with 31 foods that mappers place, five of them also sold by the Getmore vendor (on no map yet); left: a bar on each map, hydroponics beyond Firststation, cooking, and the Cook | BAR1, BAR2, BAR3, BAR4, BAR5, CHF1, CHF2, CHF3, CHF4, BOT1, BOT2, BOT3, BOT4, BOT5, U51 | [botany](../architecture/systems/botany.md); [chemistry](../architecture/systems/chemistry.md); [liquids](../architecture/systems/liquids.md) | Grow it, cook it, pour it, and get drunk (growing, the drinks and getting drunk work) |
| L7 | **Pay and vending** | shipped | AST13, AST14 | [economy](../architecture/systems/economy.md) | Get a paycheck on your ID and spend it at vending machines |
| L8 | **Maintenance tunnels** | partial — posters are in; left: loot | AST5, AST12 | [design/crafting.md](../design/crafting.md) | Scavenge the tunnels for odd gear (only posters so far) |
| L9 | **Animals and bots** | partial — carp, rats, Ian and a Cleanbot are in | U40, U41, JAN19 | [npcs](../architecture/systems/npcs.md); [bots](../architecture/systems/bots.md) | Pet Ian, chase rats, fight space carp and let a Cleanbot do the mopping |
| L10 | **Heads of staff** | partial — headsets and channels only; none of the roles can be picked | HOS1, HOS2, HOP4, HOP5, CE1, CMO1, QM1 | [gamemodes-roles-traits](../architecture/systems/gamemodes-roles-traits.md) | Lead a department (not yet) |
| L11 | **Riding the janicart** | partial — left: the cart, its key and its upgrades on a map | JAN24 | [cleaning.md](../design/cleaning.md) §4a; [janicart plan](../plans/janicart.plan.md) | Drive the janitor's cart round the station, cleaning as you go |
| L0 | **A quiet shift** | pending | — | depends L1–L6 | Finish line: a shift with no antagonist in which nobody runs out of things to do |

## Explicitly deferred

- Science (RD and SCI rows): it has no design yet.
- AI and cyborgs as jobs, virology, and the jobs of the full ensemble.
- Mail, department orders, bounties, salvage and the cargo shuttle.
- PDAs ([pda.md](../design/pda.md)).

## Maintenance

When work ships, run `update-system-docs`: update the **SS3D** cell of the rows it delivers in the catalog, then the status of the slice that names them here, the header **Current focus**, and [INDEX.md](INDEX.md) if the focus moved. Then run `python3 Tools/generate_roadmap.py`; it fails when a slice and its rows disagree. A new player ability is a catalog row first, and a slice here names it. Bugs are GitHub Issues.
