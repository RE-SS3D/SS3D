> Goal: Every round tells a story: hidden or open enemies, a crisis that builds, an ending the crew can bring about, and a summary of what really happened
> Status: in-progress
> Depends on: —
> Current focus: R3 traitor and R4 arrest, which need each other; then R5 evacuation
> Roadmap: The story of a round — Traitors and operatives, arrests, disasters, and an evacuation that ends it
> Pillars: 3, 4 — [vision.md](../design/vision.md) §2

# The story of a round

## Playable definition

**Done when** a public playtest gets through these rounds without an admin stepping in:

1. **Nuke Ops**: a squad breaches for the disk, and the round ends by detonation, by its death or on time. This works.
2. **Traitor**: one of the crew has secret objectives and an uplink, and Security can stun, cuff and jail them for it.
3. Something goes wrong on its own in a quiet stretch, and the crew has to deal with it.
4. The Captain calls the shuttle, people board it, and the round ends when it reaches CentCom.
5. The summary says who the antagonists were and what they managed.

Hidden antagonists (pillar 3) are the largest hole in the game: apart from the nuclear squad, nobody aboard is ever an enemy.

## Dependency tree

```mermaid
flowchart TD
  finish[R0_A_full_round]
  ops[R1_Nuclear_Operatives]
  opsmore[R2_Operatives_depth]
  traitor[R3_Traitor]
  arrest[R4_Arrest_and_brig]
  evac[R5_Evacuation]
  alert[R6_Alerts]
  events[R7_Station_events]
  ghosts[R8_Ghosts]
  summary[R9_Round_end]
  cable[working-station_W3_Power]
  finish --> ops & traitor & arrest & evac & events & summary
  opsmore --> ops
  traitor --> arrest
  evac --> alert
  events --> cable
  summary --> ghosts
```

- **Traitor** builds on the operatives' uplink. It needs a draw that hides who was picked, objectives and an uplink a crew member can carry: a disguised handheld one ([antagonist-content.md](../design/antagonist-content.md) §2–§4, [objectives.md](../design/objectives.md)).
- **Evacuation** starts thin: a call, a countdown, a shuttle that flies in and docks, people board, it leaves, and the round ends when it reaches CentCom ([round-end.md](../design/round-end.md) §3, [shuttles.md](../design/shuttles.md)). It flies itself, on the moving grids of [shuttle-grids.plan](../plans/shuttle-grids.plan.md); nobody steers it.

## Slices

| Id | Name | Status | Rows | Links | Player view |
|----|------|--------|------|-------|-------------|
| R1 | **Nuclear Operatives** | shipped | N1, N3, N4, N5, N8, N9, N11, N12, N18, C1, C2, CAP2, CAP3 | [gamemodes-roles-traits](../architecture/systems/gamemodes-roles-traits.md); [antagonist-content.md](../design/antagonist-content.md) §6 | Breach the station, take the disk and arm the nuke, or stop those who try |
| R2 | **Operatives in depth** | partial — left: more uplink stock, a disk that always comes back, squad roles, declaring war, their own shuttle | N6, N7, N13, N14, N15, U32 | [antagonist-content.md](../design/antagonist-content.md) §6 | Squad roles, a fuller uplink and a declaration of war (a first uplink stock works) |
| R3 | **Traitor** | pending | CAP10 | [antagonist-content.md](../design/antagonist-content.md) §2–§4; [objectives.md](../design/objectives.md) | Someone in the crew has secret orders and an uplink |
| R4 | **Arrest and the brig** | partial — stunning, cuffing, searching and dragging work; left: sentences, records, a brig on the default map | C7, SEC3, SEC4, SEC6, SEC10, CAP9, WRD1, WRD2, WRD3, WRD4, HOS3 | [main-hud.md](../design/main-hud.md) §7; [inventory](../architecture/systems/inventory.md) | Cuff a suspect, search them and lock them up (no cells yet) |
| R5 | **Evacuation** | shipped | CAP6, U36 | [evacuation](../architecture/systems/evacuation.md); [shuttles](../architecture/systems/shuttles.md); [round-end.md](../design/round-end.md) §3; [shuttles.md](../design/shuttles.md) | Call the shuttle, get to it in time, and the round ends when it reaches CentCom |
| R6 | **Alerts and announcements** | partial — arming the nuke is announced; left: announcements from the communications console, and alert levels | U27, C4, CAP5, CAP11 | [chat-audio-screens](../architecture/systems/chat-audio-screens.md) | The whole station hears when something is wrong, and the Captain can address the crew (only the nuke does so far) |
| R7 | **Station events** | partial — eight events work, paced by a director; left: a playtested round, and orders from Central Command (postponed) | ENG14 | [director](../architecture/systems/director.md); [event-director.md](../design/event-director.md); [effort](../architecture/2026-12_event-director.md) | Leaks, power failures, carp and orders from Central Command break up a quiet shift, paced to how the round is going (everything but the orders works) |
| R8 | **Ghosts** | shipped | U28, U37 | [observer.md](../design/observer.md); [abilities](../architecture/systems/abilities.md) | Watch the rest of the round after you die, and jump to any player |
| R9 | **Round end**: done when the summary also names how people died and rounds can differ in length by mode | partial — rounds end, show a summary and restart by themselves; left: those two, and an objectives panel | — | [rounds-lobby](../architecture/systems/rounds-lobby.md); [round-end.md](../design/round-end.md) | A summary of who won and who was who, then the next round starts by itself |
| R0 | **A full round** | pending | — | depends R1, R3–R7, R9 | Finish line: a public round with a hidden traitor, an arrest, a disaster and an evacuation |

## Explicitly deferred

- Revolution, a malfunctioning AI and the rest of the antagonist roster.
- Shuttles that players fly, and a shuttle as the operatives' gate.
- Cloning (dropped) and respawning.
- Persistence of station damage across rounds.

## Maintenance

When work ships, run `update-system-docs`: update the **SS3D** cell of the rows it delivers in the catalog, then the status of the slice that names them here, the header **Current focus**, and [INDEX.md](INDEX.md) if the focus moved. Then run `python3 Tools/generate_roadmap.py`; it fails when a slice and its rows disagree. A new player ability is a catalog row first, and a slice here names it. Bugs are GitHub Issues.
