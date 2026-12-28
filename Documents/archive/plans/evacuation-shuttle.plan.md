---
name: Evacuation shuttle
overview: The crew can call the shuttle at a communications console, watch it fly in, board, and end the round by reaching CentCom. The shuttle is a moving grid from the shuttle-grids plan, flown by an autopilot on a set route. A new evacuation subsystem owns the call, the countdowns, the automatic call and the escape roster.
todos:
  - id: evac-rules
    content: "blind — pure EvacStateMachine (Idle, Called, Docked, InTransit, Arrived, Returning; deadlines, recall lock, early refusal, automatic call shortening a running one, clock pause) and EvacAutoCallRule (living share of spawned crew, floor of 5). Durations in one constants type"
    status: completed
  - id: evac-roster
    content: "blind — pure EscapeRoster: lock at departure by account, fates at arrival (Escaped, LostAboard, LeftBehind, Died). Later read by the escape objective"
    status: completed
  - id: evac-subsystem
    content: "blind — EvacuationSubSystem (networked, own type; RoundSubSystem is over the size cap): runs the machine, syncs phase, deadline, recall lock and dock name, announces, closes late join and respawn at departure, requests the round end at arrival, resets on any other end"
    status: completed
  - id: round-end-trigger
    content: "blind — RoundEndTrigger.Evacuation, escape fate per RoundOutcomePlayer, FateKind rows in the summary, default reason text; NukeOpsRules resolves the evacuation rows"
    status: completed
  - id: timer-hold
    content: "blind — the round timer waits from a call until the arrival or recall; warnings are skipped meanwhile; a recall past the limit ends the round"
    status: completed
  - id: evac-flight
    content: "blind, needs shuttle-grids grid-docking — EvacShuttleRoute: builds the shuttle grid out of sight, times the approach so it docks when the countdown ends, clears the dock, undocks, flies off to the transit stretch, and turns back on a recall"
    status: completed
  - id: hatch-shut
    content: "blind — AirLockOpener.ServerForceShut: closes and bolts whatever the power state, moving whoever stands in the doorway inside; a destroyed door does nothing"
    status: completed
  - id: dock-marker
    content: "blind — evac dock marker (position, direction) as a map marker kind, with map editor palette entry and outline, MapValidator warnings, and support in Tools/maps"
    status: completed
  - id: comms-console
    content: "blind — CommsConsoleController and its UI Toolkit page: status, countdown, call and recall behind Command, arm then confirm; catalog and registry entries"
    status: completed
  - id: hud-countdown
    content: "blind — alert-stack chip for the arrival and departure countdowns and the transit, shown to everyone in the round"
    status: completed
  - id: settings-and-admin
    content: "blind — automatic-evacuation setting (off or a percentage) in Server Settings; `evac call|recall|dock|launch|status` for Administrators"
    status: completed
  - id: shuttle-layout
    content: "blind — evac shuttle tile group (at most 150 cells, one hatch, seats, APC, lights, one emergency locker, no pipes or multi-cell objects) and dock markers and consoles on Classic MiniStation and Firststation, by script"
    status: completed
  - id: editmode-tests
    content: "blind — EditMode tests for the rules, roster, nuke outcomes, timer hold, map validation and shipped layout"
    status: completed
  - id: prefab-wiring
    content: "rig — tier-B recipes: comms console prefab, NetworkSystemsHub entry, dock marker visual; rebuild the machine UI catalogs"
    status: completed
  - id: playmode-scenario
    content: "rig — one PlayMode evacuation scenario on a small fixture map"
    status: completed
  - id: visual-check
    content: "rig — screenshots of the console page, the chip, the summary rows and the docked shuttle on both maps"
    status: completed
  - id: system-docs
    content: "blind — new systems map for shuttles and evacuation, INDEX, touched maps' Pitfalls, U36 and CAP6 cells, R5 status, both generators"
    status: completed
isProject: false
---

# Evacuation shuttle

## Implements

- Slice **R5 Evacuation** ([round-story.md](../../milestones/round-story.md)); rows **CAP6** and **U36** ([expected-content-station.md](../../milestones/expected-content-station.md), [expected-content.md](../../milestones/expected-content.md)).
- [round-end.md](../../design/round-end.md) §2, §3, §5; [shuttles.md](../../design/shuttles.md) §1 First pass, §9; [antagonist-content.md](../../design/antagonist-content.md) §6; [round-config.md](../../design/round-config.md) §2; [admin-tools.md](../../design/admin-tools.md) §6; [creative-mode.md](../../design/creative-mode.md) §2; [comms.md](../../design/comms.md) §8.
- Stands on [shuttle-grids.plan.md](../../plans/shuttle-grids.plan.md), which makes a shuttle a moving grid (owner, 2026-12-24). The todos marked as needing it wait for it; everything else can be built alongside.

**Not in this pass:** a helm, collisions, a generator or shore power, hijacking, a brig aboard, several or purchasable shuttles, alert levels, the Captain's own announcements (R6), an acting captain (CAP13), the escape objective (R3; the roster answers for it), the shuttle art set, and /tg/'s call when every console is destroyed.

## Starting state

- Rounds end through one entry, `Systems/Rounds/RoundEnd.cs` `RequestRoundEnd`, by gamemode, timer or admin. `Outcome/RoundOutcome.cs` already notes "Evacuation joins when shuttles exist". No console, call, dock or shuttle exists.
- Command access is carried by the Captain alone; no head-of-department role exists yet.

Code paths below are under `Assets/Scripts/SS3D/`.

## Owner questions

None open. The owner agreed to all seven recommendations on 2026-12-24: the timer waits for a called shuttle; 5, 3 and 1 minutes with no calls in the first 10; the automatic call at 20% with at least 5 crew, on by default; disk aboard is a crew win; Captain-only calling for now; a small shuttle in station tiles; gravity follows the station's.

## Design changes

| Rule | Where | Precedent |
|---|---|---|
| Calls refused early in the round and on a map with no dock | `round-end.md` §3 | /tg/ `code/controllers/subsystem/shuttle.dm` `SHUTTLE_REFUEL_DELAY`; the no-dock half is ours |
| Automatic call is faster, speeds up a running call, ignores the early refusal; who counts as crew; none for a handful of crew | `round-end.md` §3 | /tg/ `shuttle.dm` `CheckAutoEvac`; the count and floor are adaptations |
| A recalled shuttle takes as long to fly back; no new call meanwhile | `round-end.md` §3 | /tg/ `shuttle.dm` |
| The dock is cleared on arrival, people unharmed | `round-end.md` §3 | Departs from /tg/ `code/modules/shuttle/mobile_port/shuttle_move_callbacks.dm`, which gibs them; reason in the doc |
| The round timer waits for a called shuttle | `round-end.md` §2, `round-config.md` §2 | Owner, 2026-12-24 |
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
| 1 | The shuttle is seen flying in, docks, leaves, and the round ends at CentCom | SS3D | `shuttles.md` §1 (owner, 2026-12-24) |
| 2 | It is a grid of its own, built out of sight over several frames when called, and it docks at the moment the countdown ends | SS3D | `shuttles.md` §1, §9; [shuttle-grids.plan.md](../../plans/shuttle-grids.plan.md) |
| 8 | Aboard = the outermost holder stands over a shuttle floor or door cell. The hatch counts; ghosts never; corpses are aboard but not escaped | SS3D | `round-end.md` §3 |
| 10 | Whoever is in the shuttle's space at the dock is pushed out unharmed; builds there are removed; arrival never waits | adaptation | /tg/ `shuttle_move_callbacks.dm` gibs; nothing is harmed here before collisions exist |
| 11 | Departure never waits; the hatch shuts and bolts in any power state | SS3D | `round-end.md` §3 "the doors close" |
| 12 | Durations 5 / 3 / 1 min and a 10 min early refusal | SS3D | owner, 2026-12-24; /tg/ `shuttle.dm` |
| 13 | The timer can't end the round between call and arrival or recall | SS3D | owner, 2026-12-24 |
| 14 | Command on the presented ID; arm, then confirm; no reason asked | SS3D | `round-end.md` §3; `id-access.md` §6 |
| 15 | Recall for the whole arrival countdown | SS3D | `round-end.md` §3 (/tg/ refuses late recalls) |
| 16 | Automatic call at ≤ 20% living crew, at least 5 spawned, 40% of the normal duration | SS3D | owner, 2026-12-24; /tg/ `shuttle.dm` `CheckAutoEvac` |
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
| 28 | Dock = a map marker with a direction. No dock: calls refused, no automatic call, a map warning. Dev maps get none | adaptation | /tg/ stationary docking ports |
| 29 | Own APC with a full cell, no generator; ordinary air, no vents | tg | `code/game/area/areas/shuttles.dm` |
| 30 | Gravity follows the station's | SS3D | owner, 2026-12-24 |
| 31 | One evacuation page on the console, which R6 extends | SS3D | `round-end.md` §3 |
| 32 | Admin `evac` command for Administrators | SS14 | `Resources/Locale/en-US/shuttles/emergency.ftl` |
| 33 | About 7 × 14 with 12 seats, in station tiles | SS3D | owner, 2026-12-24; /tg/ `_maps/shuttles/emergency/emergency_mini.dmm` |
| 34 | The disk evacuation is meant to be strong | SS3D | owner, 2026-12-24 |
| 35 | Captain-only in practice | SS3D | owner, 2026-12-24; `expected-content-station.md` decision 5 |

## Phase 1: blind (code, data, docs, EditMode)

Everything but `evac-flight`, `hatch-shut` and `shuttle-layout` can start before shuttle-grids is done.

1. **`evac-rules`, `evac-roster`, `evac-subsystem`, `round-end-trigger`, `timer-hold`.** Pure rules first. New enum members are appended. `RoundSubSystem`, `EntitySubSystem` and `MainHudSubSystem` are over the size cap: new types only.
2. **`comms-console`, `hud-countdown`, `settings-and-admin`, `dock-marker`.** Follow `UI/MachineInterface/CargoConsoleController.cs`, `BittenChip.cs` and `RoundCommand.cs`.
3. **`evac-flight`, `hatch-shut`.** The route is a straight run in to the dock and the same run out. A recall turns the shuttle back along it.
4. **`shuttle-layout`.** Classic MiniStation docks at the airlock at (−12, 13), opening north. Firststation docks at the south airlocks at (−2, −22) and (2, −22); the hatch meets one of them. The console goes in each bridge.
5. **`editmode-tests`, `system-docs`.** The PR carries `Protocol-Bump: yes` and `Version-Bump: minor`.

## Phase 2: rig (one visit)

1. **`prefab-wiring`**, by tier-B recipes (`CargoConsoleSetup`, `ConstructionHubRecipe` as templates). No scene edits.
2. **`playmode-scenario`**, one boot, with waits skipped by `evac dock` and `evac launch`: call, dock over a person and a built wall, breach the hull, board, seat one, leave one behind, depart, arrive, read the outcome. *Guards: the round ends on the right people and the right disk. Not cheaper because: it needs a flying grid, live atmos and spawned bodies.*
3. **`visual-check`.**

What a remote player sees of a moving shuttle is proven once, in shuttle-grids, and not again here.

## Done when

| Check | Todos | Lane | Tier |
|---|---|---|---|
| Call, recall, early refusal, automatic call and pause follow the rules | `evac-rules`, `settings-and-admin` | blind | EditMode |
| Nobody without Command can call or recall | `comms-console` | blind | EditMode |
| The disk decides a Nuke Ops evacuation, and every player gets the right fate | `round-end-trigger`, `evac-roster` | blind | EditMode |
| A called shuttle isn't cut off by the timer | `timer-hold` | blind | EditMode |
| Both station maps have a clear dock and a console, and the shipped shuttle fits | `shuttle-layout`, `dock-marker` | blind | EditMode |
| The shuttle docks, keeps a breach through the trip, leaves someone behind, and its arrival ends the round | `evac-subsystem`, `evac-flight`, `hatch-shut`, `prefab-wiring`, `playmode-scenario` | rig | PlayMode |
| Console page, countdown chip, summary rows and docked shuttle look right | `hud-countdown`, `visual-check` | rig | Visual |

No hand test is required.

## Risks

1. **The grid work slips and evacuation waits on it.** Early sign: shuttle-grids' prototype misses its targets. The rules, console and summary still land on their own.
2. **The approach and the countdown drift apart.** Early sign: the shuttle docks before or after zero in `playmode-scenario`.
3. **Rounds get shorter because the crew calls at minute 10.** Early sign: calls close to the refusal limit in server logs; raise it.

## Implementation notes

- The hatch is `EvacHatch`, not a new method on `AirLockOpener`: only the shuttle shuts a door on somebody.
- Firststation docks at (2, −22) only. The way to it led through a room that needed access, so Arrivals needs none now.
- MiniStation has no bridge: its console stands in Security.
- The first minutes' refusal doesn't bind an administrator's call ([admin-tools.md](../../design/admin-tools.md) §6).
- The scenario runs in the test room, not on a fixture map, and proves "left behind" with a second body.
- No decals or painted areas aboard: clients are sent the station's only.
- `systems/evacuation.md` is a map of its own, beside `systems/shuttles.md`.
