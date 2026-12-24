---
name: Evacuation shuttle
overview: The crew can call the shuttle at a communications console, get to the dock, and end the round by reaching CentCom. The shuttle is built from a shipped tile group at a parking spot far off the station and moved to the dock and away again in one server tick, objects, people and air together. A new evacuation subsystem owns the call, the countdowns, the automatic call and the escape roster.
todos:
  - id: evac-rules
    content: "blind — pure EvacStateMachine (Idle, Called, Docked, InTransit, Arrived, Returning; deadlines, recall lock, early refusal, automatic call shortening a running one, clock pause) and EvacAutoCallRule (living share of spawned crew, floor of 5). Durations in one constants type"
    status: pending
  - id: evac-roster
    content: "blind — pure EscapeRoster: lock at departure by account, fates at arrival (Escaped, LostAboard, LeftBehind, Died). Later read by the escape objective"
    status: pending
  - id: evac-subsystem
    content: "blind — EvacuationSubSystem (networked, own type; RoundSubSystem is over the size cap): runs the machine, syncs phase, deadline, recall lock and dock name, announces, closes late join and respawn at departure, requests the round end at arrival, resets on any other end"
    status: pending
  - id: round-end-trigger
    content: "blind — RoundEndTrigger.Evacuation, escape fate per RoundOutcomePlayer, FateKind rows in the summary, default reason text; NukeOpsRules resolves the evacuation rows"
    status: pending
  - id: timer-hold
    content: "blind, BLOCKED on Q1 — the round timer can't end the round between a call and its arrival or recall; warnings are skipped meanwhile"
    status: pending
  - id: block-move
    content: "blind — TileBlockMove: moves every placed object of a set of cells by an offset in one call, with per-cell state, bodies, ghosts and loose items; PlacedTileObject's moved-to SyncVar carries whether the transform moves too"
    status: pending
  - id: cell-registries
    content: "blind — what caches a cell follows a move: wall panels, airlock proximity, wall-mount standoff, selection picking; electricity, atmos and wall seams refreshed at both ends"
    status: pending
  - id: shuttle-vessel
    content: "blind — ShuttleVessel: builds the shuttle at the parking spot over several frames, docks it (clears the footprint first), sends it off, and answers which cells are aboard"
    status: pending
  - id: hatch-shut
    content: "blind — AirLockOpener.ServerForceShut: closes and bolts whatever the power state, moving whoever stands in the doorway inside; a destroyed door does nothing"
    status: pending
  - id: dock-marker
    content: "blind — evac dock marker (position, direction) as a map marker kind, with map editor palette entry and outline, MapValidator warnings, and support in Tools/maps"
    status: pending
  - id: shuttle-exclusions
    content: "blind — shuttle cells stay out of map saves and autosaves, station landing tiles and random spawns; map edits, undo and redo are refused while it is docked"
    status: pending
  - id: comms-console
    content: "blind — CommsConsoleController and its UI Toolkit page: status, countdown, call and recall behind Command, arm then confirm; catalog and registry entries"
    status: pending
  - id: hud-countdown
    content: "blind — alert-stack chip for the arrival and departure countdowns and the transit, shown to everyone in the round"
    status: pending
  - id: settings-and-admin
    content: "blind — automatic-evacuation setting (off or a percentage) in Server Settings; `evac call|recall|dock|launch|status` for Administrators"
    status: pending
  - id: shuttle-layout
    content: "blind — evac shuttle tile group (at most 150 cells, one hatch, seats, APC, lights, one emergency locker, no pipes or multi-cell objects) and dock markers and consoles on Classic MiniStation and Firststation, by script"
    status: pending
  - id: editmode-tests
    content: "blind — EditMode tests for the rules, roster, nuke outcomes, block move bookkeeping, save mask, map validation and shipped layout"
    status: pending
  - id: move-spike
    content: "rig, FIRST — prove the block move on a remote client and measure it; the go/no-go for the approach (see Phase 2)"
    status: pending
  - id: prefab-wiring
    content: "rig — tier-B recipes: comms console prefab, NetworkSystemsHub entry, dock marker visual; rebuild the machine UI catalogs"
    status: pending
  - id: playmode-scenario
    content: "rig — one PlayMode evacuation scenario on a small fixture map"
    status: pending
  - id: mppm-ride
    content: "rig — one MPPM pair, mppm:evac-ride"
    status: pending
  - id: visual-check
    content: "rig — screenshots of the console page, the chip, the summary rows and the docked shuttle on both maps"
    status: pending
  - id: system-docs
    content: "blind — new systems map for shuttles and evacuation, INDEX, touched maps' Pitfalls, U36 and CAP6 cells, R5 status, both generators"
    status: pending
isProject: false
---

# Evacuation shuttle

## Implements

- Slice **R5 Evacuation** ([round-story.md](../milestones/round-story.md)); rows **CAP6** and **U36** ([expected-content-station.md](../milestones/expected-content-station.md), [expected-content.md](../milestones/expected-content.md)).
- [round-end.md](../design/round-end.md) §2, §3, §5; [shuttles.md](../design/shuttles.md) §1 First pass, §9; [antagonist-content.md](../design/antagonist-content.md) §6; [round-config.md](../design/round-config.md) §2; [admin-tools.md](../design/admin-tools.md) §6; [creative-mode.md](../design/creative-mode.md) §2; [comms.md](../design/comms.md) §8.
- **Deviates from `round-config.md` §2 ("the hard time limit") and `round-end.md` §2**, because a called shuttle would otherwise be cut off mid-flight by the timer. Blocking, see Q1.
- `shuttles.md` §2 keeps a flying shuttle's tiles out of the station's area lookup. §1 leaves §2–§6 to later passes, so this shuttle does use the station's tilemap and lookup, with its own fixed area id.
- Replaces the unstarted [multi-map shuttle plan](../archive/plans/shuttle_system_design_a3dd2e04.plan.md). The owner's thinner first pass (2026-12-23) needs one shuttle on the station's own map, so its frame-aware tilemap and map registry aren't built here. They stay the likely route to shuttles that really fly.

**Not in this pass:** visible flight, a generator or shore power, hijacking, a brig aboard, several or purchasable shuttles, alert levels, the Captain's own announcements (R6), an acting captain (CAP13), the escape objective (R3; the roster answers for it), the shuttle art set, and /tg/'s call when every console is destroyed.

## Starting state

- Rounds end through one entry, `Systems/Rounds/RoundEnd.cs` `RequestRoundEnd`, by gamemode, timer or admin. `Outcome/RoundOutcome.cs` already notes "Evacuation joins when shuttles exist". No console, call, dock or shuttle exists.
- `Systems/Tile/TileRelocation.cs` moves one placed one-cell object to another tile without respawning it. Tile groups (`Systems/Tile/MapEditor/TileGroups/`) stamp authored layouts but keep only authored setup, so they can build a shuttle and can't move a used one.
- Command access is carried by the Captain alone; no head-of-department role exists yet.

Code paths below are under `Assets/Scripts/SS3D/`.

## Owner questions

| # | Question | Recommendation the build follows | Todos |
|---|---|---|---|
| Q1 | **BLOCKING.** May a called shuttle outlast the round timer? | **Yes, once.** From the call until arrival or recall the timer can't end the round, and its warnings are skipped. A recall after time has run out ends the round on the spot. That adds at most about 9 minutes. If no: the timer fires as today, and the console refuses a call that couldn't arrive in time and says so | `timer-hold` |
| Q2 | How long is each stretch? | Arrival 5 min, boarding 3, transit 1; no calls in the first 10 min of a round. /tg/ uses 10, 3, 2 and 20, for rounds longer than our 30 min. Earliest evacuation: minute 19 | `evac-rules` |
| Q3 | When does the automatic call fire by default? | When 20% or less of the crew is alive, and only if at least 5 crew spawned. It takes 2 min instead of 5. 20% is /tg/'s example value; /tg/ ships with it off | `evac-rules`, `settings-and-admin` |
| Q4 | Is evacuating with the disk meant to be a strong answer to operatives? | Yes, as in /tg/. The disk aboard on arrival is a crew win, whoever carries it. The limits are the announcement, one known dock, 3 min of boarding and the pinpointers | `round-end-trigger` |
| Q5 | Only the Captain has Command today. Is that enough? | Yes for now: anyone holding the Captain's ID can call, and the automatic call and the timer cover a round without one. The acting captain (CAP13) stays its own row | `comms-console` |
| Q6 | What does the first shuttle look like? | Small, about 7 × 14, with 12 seats, built from station walls and floors. The shuttle walls, seats and engines in SS3D-Art come as a later art pass | `shuttle-layout` |
| Q7 | Shuttle gravity (low confidence: /tg/'s shuttles have their own, ours is station-wide) | It follows the station's. A playtest where gravity fails during an evacuation would settle it | `shuttle-vessel` |

## Design changes

| Rule | Where | Precedent |
|---|---|---|
| Calls refused early in the round and on a map with no dock | `round-end.md` §3 | /tg/ `code/controllers/subsystem/shuttle.dm` `SHUTTLE_REFUEL_DELAY`; the no-dock half is ours |
| Automatic call is faster, speeds up a running call, ignores the early refusal; who counts as crew; none for a handful of crew | `round-end.md` §3 | /tg/ `shuttle.dm` `CheckAutoEvac`; the count and floor are adaptations |
| A recalled shuttle takes as long to fly back; no new call meanwhile | `round-end.md` §3 | /tg/ `shuttle.dm` |
| The dock is cleared on arrival, people unharmed | `round-end.md` §3 | Departs from /tg/ `code/modules/shuttle/mobile_port/shuttle_move_callbacks.dm`, which gibs them; reason in the doc |
| Departure waits for nothing; hatch and closets count as aboard; late join and respawn close | `round-end.md` §3 | /tg/ lets a hostile environment hold the shuttle, but the nuclear device doesn't register one (`code/modules/shuttle/mobile_port/variants/emergency/emergency.dm`) |
| Four fates after an evacuation | `round-end.md` §5 | /tg/ `code/game/gamemodes/objective.dm` `considered_escaped` |
| Two evacuation rows in the Nuke Ops outcomes; the shuttle counts as the station for the disk | `antagonist-content.md` §6 | /tg/ `code/modules/antagonists/nukeop/datums/operative_team.dm` `is_disk_rescued`; `code/datums/components/stationloving.dm` |
| Same shuttle throughout; full APC and no generator; air but no vents; station gravity; hatch bolts on departure | `shuttles.md` §1, §12 | /tg/ `code/game/area/areas/shuttles.dm` `requires_power = FALSE` |
| Admin evacuation controls | `admin-tools.md` §6 | SS14 `Resources/Locale/en-US/shuttles/emergency.ftl` |
| Evac dock marker | `creative-mode.md` §2 | /tg/ stationary docking ports |
| Automatic evacuation is on by default | `round-config.md` §2 | Departs from /tg/'s default; reason in the doc |

## Decision log

| # | Decision | Tag | Source |
|---|---|---|---|
| 1 | The shuttle appears docked, leaves, and the round ends at CentCom | SS3D | `shuttles.md` §1 (owner, 2026-12-23) |
| 2 | One shuttle on the station's own map. It is built at a parking spot far off when called, over several frames, and docking and departure are the same one-tick move | adaptation | /tg/ `shuttle_move_callbacks.dm` moves turfs with their contents; building at the dock would freeze a frame or show a half-built hull |
| 3 | Existing networked objects move; nothing is captured and respawned, so damage, doors, charge and contents survive | adaptation | same; `Data/Persistence/IPersistentSetup.cs` forbids damage and stored resources in captured setup |
| 4 | Copied per cell: area id, floor paint and decals, gas and temperature, scorch, wreckage, liquids and marks. Reset: blood and bullet-hole decals, gas in pipes players built aboard | adaptation | per-cell stores listed under Phase 1 |
| 5 | Clients follow one signal, the object's moved-to SyncVar, extended with "the transform moved too". Objects with a NetworkTransform are moved by it instead | adaptation | `Systems/Tile/PlacedObjects/PlacedTileObject.cs` |
| 6 | The move offset is a whole number of 16 m grid cells on one axis, and parking spot and dock lie on the same side of zero | adaptation | `Systems/Networking/HysteresisGridCondition.cs`; the grid's integer division truncates at zero |
| 7 | Bolted objects belong by registered cell, loose ones by where they stand, carried ones by their carrier | adaptation | `Systems/Tile/TileRelocation.cs` |
| 8 | Aboard = the outermost holder stands over a shuttle floor or door cell. The hatch counts; ghosts never; corpses are aboard but not escaped | SS3D | `round-end.md` §3 |
| 9 | Seated people stay seated; a drag across the hatch breaks; locker contents follow the locker | adaptation | /tg/ `shuttle_move_callbacks.dm` moves contents with the turf |
| 10 | Whoever stands in the footprint is pushed out unharmed; builds there are removed; arrival never waits | adaptation | /tg/ `shuttle_move_callbacks.dm` gibs; the shuttle isn't seen coming here |
| 11 | Departure never waits; the hatch shuts and bolts in any power state | SS3D | `round-end.md` §3 "the doors close" |
| 12 | Durations 5 / 3 / 1 min and a 10 min early refusal | taste | Q2; /tg/ `shuttle.dm` |
| 13 | The timer can't end the round between call and arrival or recall | taste | Q1, blocking |
| 14 | Command on the presented ID; arm, then confirm; no reason asked | SS3D | `round-end.md` §3; `id-access.md` §6 |
| 15 | Recall for the whole arrival countdown | SS3D | `round-end.md` §3 (/tg/ refuses late recalls) |
| 16 | Automatic call at ≤ 20% living crew, at least 5 spawned, 40% of the normal duration | taste | Q3; /tg/ `shuttle.dm` `CheckAutoEvac` |
| 17 | No automatic call when every console is destroyed | adaptation | /tg/ `shuttle.dm` `autoEvac` has one; `round-end.md` §3 names two ways out and the timer still ends the round |
| 18 | Station announcements when called, recalled, docked (naming the dock's room) and departed; the caller isn't named | SS3D | `round-end.md` §3; `comms.md` §8 (unsigned) |
| 19 | The countdown chip shows for everyone in the round, ghosts and operatives too | SS3D | `round-end.md` §3 "alert-stack entry" |
| 20 | Disk aboard on arrival = crew win; otherwise minor operative win | tg | `code/modules/antagonists/nukeop/datums/operative_team.dm` |
| 21 | An armed device doesn't hold the shuttle; the first trigger decides, also aboard | tg | `code/modules/shuttle/mobile_port/variants/emergency/emergency.dm` |
| 22 | All operatives dead in transit ends the round at once. "Or restrained" follows when cuffs exist (R4) | SS3D | `antagonist-content.md` §6 |
| 23 | Extended has no winner: "The evacuation shuttle reached CentCom." | SS3D | `round-end.md` §1, §5 |
| 24 | No rule returning a disk thrown out in transit: it can't change the winner. The general one stays with U32 (R2) | SS3D | `antagonist-content.md` §6 |
| 25 | Late join and respawn close at departure; ghosts over the shuttle move with it | adaptation | /tg/ `code/modules/mob/dead/new_player/latejoin_menu.dm` only shows the status; a newcomer here would arrive with a minute to live |
| 26 | Evacuation pauses with the round clock when an admin pauses the simulation | adaptation | `Systems/Rounds/RoundSubSystem.cs` `ClockHeld` |
| 27 | Map edits, undo and redo are refused while docked; saves skip shuttle cells; the shuttle never marks a map edited | adaptation | `Systems/Tile/MapEditor/Commands/MapEditorCommandService.cs` |
| 28 | Dock = a map marker with a direction. No dock: calls refused, no automatic call, a map warning. Dev maps get none | adaptation | /tg/ stationary docking ports |
| 29 | Own APC with a full cell, no generator; ordinary air, no vents | tg | `code/game/area/areas/shuttles.dm` |
| 30 | Gravity follows the station's | low-confidence | Q7 |
| 31 | One evacuation page on the console, which R6 extends | SS3D | `round-end.md` §3 |
| 32 | Admin `evac` command for Administrators | SS14 | `Resources/Locale/en-US/shuttles/emergency.ftl` |
| 33 | About 7 × 14 with 12 seats, in station tiles | taste | Q6; /tg/ `_maps/shuttles/emergency/emergency_mini.dmm` |
| 34 | The disk evacuation is meant to be strong | taste | Q4 |
| 35 | Captain-only in practice | taste | Q5; `expected-content-station.md` decision 5 |

## Phase 1: blind (code, data, docs, EditMode)

**Do `block-move` first and stop there for the spike** (Phase 2, step 1). If the rig isn't free, continue with the todos that don't depend on it: `evac-rules`, `evac-roster`, `round-end-trigger`, `comms-console`, `hud-countdown`, `settings-and-admin`, `dock-marker`.

1. **`block-move`, `cell-registries`** (`Systems/Tile/`). One server call, in this order:
   1. Collect objects, bodies, ghosts, loose items and cell state.
   2. Take every object off its cells (`RemoveClientPlacedObject` has no cascade; `ClearTileObject` does and must not be used).
   3. Shift transforms; move bodies with `BodyMover.ServerTeleport`; shift items and loose furniture and call `NetworkTransform.Teleport()`.
   4. Register everything on the new cells and reparent it to its chunk.
   5. Restore cell state, then refresh areas, atmos, electricity (`UpdateAllCircuitsTopology`) and wall seams at both ends.

   Cell state lives in `TileChunk` (area ids, decals, paint), `AtmosSimulation` (gas; new cells are seeded with station air, so it must be overwritten), `AtmosSubSystem.Scorch`, `TileSubSystem.Wreckage` and `Liquids/FloorMarks`. These cache a cell and must re-register: `Construction/WallPanels.cs`, `Furniture/AirLockProximityService.cs`, `Construction/WallMountStandoff.cs` and the selection pick index.
   On a client whose own body arrives before its floor, hold the body still until the floor registers, for at most a second.
2. **`shuttle-vessel`, `hatch-shut`, `shuttle-exclusions`, `dock-marker`.** The parking spot is computed from the dock, 200–400 tiles away on one axis (decision 6). After a recall the shuttle stays parked for the next call; a round reset clears it like any tile. The exclusions cover the parking spot as well as the dock, and the spot must be empty. `MapEditorCommandService.Record` logs setup edits that already happened, so refusing Execute, Undo and Redo doesn't stop them: don't record setup edits on shuttle objects.
3. **`evac-rules`, `evac-roster`, `evac-subsystem`, `round-end-trigger`.** Pure rules first. `timer-hold` waits for Q1. New enum members are appended.
4. **`comms-console`, `hud-countdown`, `settings-and-admin`.** Follow `UI/MachineInterface/CargoConsoleController.cs`, `BittenChip.cs` and `RoundCommand.cs`. `evac launch` works while the simulation is paused, or a mapper who pauses with the shuttle docked could never edit again; the refusal toast says so.
5. **`shuttle-layout`.** Classic MiniStation docks at the airlock at (−12, 13), opening north. Firststation docks at the south airlocks at (−2, −22) and (2, −22); the hatch meets one of them. The console goes in each bridge.
6. **`editmode-tests`, `system-docs`.** The PR carries `Protocol-Bump: yes` and `Version-Bump: minor`.

## Phase 2: rig (one visit)

1. **`move-spike`.** Host plus one remote client, a throwaway 100–150 cell block. Go if all hold: the remote client's floors, walls and doors stand where the server's do; a rider never falls and keeps their surroundings; `NetworkTransform.Teleport()` (used nowhere in our code yet) carries items without a glide; no passenger or item is seen between the two places; the move stays under 100 ms on the server. **If it fails:** keep two copies, one at the dock and one far off, move only people and items, and copy wall damage. That breaks "the same shuttle throughout" (`shuttles.md` §1), so it goes back to the owner first.
2. **`prefab-wiring`**, by tier-B recipes (`CargoConsoleSetup`, `ConstructionHubRecipe` as templates). No scene edits.
3. **`playmode-scenario`**, one boot, with waits skipped by `evac dock` and `evac launch`: call, dock over a person and a built wall, breach the hull, board, seat one, leave one behind, depart, arrive, read the outcome. *Guards: the move keeps damage, air and people together and the round ends on it. Not cheaper because: it needs live atmos, physics and spawned bodies.*
4. **`mppm-ride`**: a remote rider and a client that joins during the transit. *Guards: both see the moved block where the server has it. Not cheaper because: client registration against observer range and SyncVar timing only exists between processes.*
5. **`visual-check`.**

## Done when

| Check | Todos | Lane | Tier |
|---|---|---|---|
| Call, recall, early refusal, automatic call and pause follow the rules | `evac-rules`, `settings-and-admin` | blind | EditMode |
| Nobody without Command can call or recall | `comms-console` | blind | EditMode |
| The disk decides a Nuke Ops evacuation, and every player gets the right fate | `round-end-trigger`, `evac-roster` | blind | EditMode |
| A called shuttle isn't cut off by the timer (or as Q1 decides) | `timer-hold` | blind | EditMode |
| A save made while the shuttle exists has no shuttle in it | `shuttle-exclusions` | blind | EditMode |
| Both station maps have a clear dock and a console, and the shipped shuttle fits | `shuttle-layout`, `dock-marker` | blind | EditMode |
| The shuttle docks, keeps a breach through the trip, leaves someone behind, and its arrival ends the round | `evac-subsystem`, `block-move`, `cell-registries`, `shuttle-vessel`, `hatch-shut`, `prefab-wiring`, `playmode-scenario` | rig | PlayMode |
| A remote rider and a mid-transit joiner see the same shuttle | `move-spike`, `mppm-ride` | rig | MPPM |
| Console page, countdown chip, summary rows and docked shuttle look right | `hud-countdown`, `visual-check` | rig | Visual |

No hand test is required.

## Risks

1. **Clients disagree with the server about where the block is.** Early sign: `move-spike` shows walls left at the dock on the remote client.
2. **Cell state left behind.** Early sign: a breached shuttle has full air after departure in `playmode-scenario`.
3. **The move or the build freezes a frame.** Early sign: the spike's timings; shrink the shuttle before splitting the move, which must stay one tick.
4. **The shuttle leaks into the station's own rules** (saves, area flood, disk landing tiles). Early sign: the save-mask test, or a station room renamed after docking.
5. **Rounds get shorter because the crew calls at minute 10.** Early sign: calls close to the refusal limit in server logs; raise it (Q2).
