---
name: Climbing
overview: "Climb onto tables, then crates and tanks (catalog U45): a timed Climb onto verb, walking along the tops, stepping off, and rules that stop height beating walls."
todos:
  - id: owner-release
    content: "blind: owner takes climbing tables out of the catalog's Later list; then add row U45, name it in slice B1, regenerate the roadmap"
    status: completed
  - id: design-docs
    content: "blind: write the rules under Design changes into main-hud, combat, construction and cleaning"
    status: completed
  - id: climb-rules
    content: "blind: pure ClimbRules (who, times, landing spot, step limit, wall caps, hazard exemption) and EditMode ClimbRulesTests"
    status: completed
  - id: height-guards
    content: "blind: step limit in the movement step, shot and throw caps, drop for bodies at rest or unowned, slips, wading and stains skipped off the floor"
    status: completed
  - id: climb-verb
    content: "blind: Climbable, ClimbInteraction, BodyClimb, ClimbRegistry, the recovery hold in the reconcile, shove mid-climb, action lines"
    status: completed
  - id: support-changes
    content: "blind: no dismantling a table or opening a crate under someone; glass breaks under weight; a moved or broken support drops them"
    status: completed
  - id: spikes
    content: "rig: spike a ragdoll lying and getting up on a table, and climb, hold and step-off at 100 ms with a move key held"
    status: completed
  - id: tables-wired
    content: "rig: tier-B recipe adds Climbable to the four tables; prefab audit test"
    status: completed
  - id: climb-look
    content: "rig: ClimbLayer (hands to the edge, hoist, crouched recovery, eased step-off), footsteps on tables, the examine line, visual check, owner hand test"
    status: in_progress
  - id: crates-tanks
    content: "rig: slice 2, Climbable on SupplyCrate, WaterTank and FuelTank with their own times"
    status: pending
  - id: verify
    content: "rig: scenarios:Climb, the regression scenarios, mppm:climb for the remote view, late join and lag; a moving shuttle"
    status: in_progress
  - id: docs
    content: "blind: update-system-docs (entities, furniture, combat, interactions-runtime maps, INDEX, U45, B1), archive this plan"
    status: pending
---

# Climbing

> Status: in-progress. Slice 1 (the four tables) is built; slice 2 (crate and tanks) is not started.

## Implements

- Catalog row **U45**, "Climb onto a table or crate, walk along it, step off", tier `expected`, in slice B1 (Moving) of [bodies-and-senses](../milestones/bodies-and-senses.md). The owner took it off [expected-content.md](../milestones/expected-content.md)'s **Later** list on 2026-12-29.
- [vision.md](../design/vision.md) §2 pillars 5 and 6, within §3: one deck, so height must not become a second level.
- Deviates from no design doc section. The new rules are under **Design changes**.

/tg/ source, at `ef0a461`, under `code/`: `datums/elements/climbable.dm`, `climb_walkable.dm`, `elevation.dm`; `game/objects/structures/tables_racks.dm`; `game/objects/structures/crates_lockers/crates.dm`, `closets.dm`; `modules/reagents/reagent_dispenser.dm`.

## What SS13 lets you climb

| Thing in /tg/ | Climb / stun after | In SS3D | Here |
|---|---|---|---|
| Table (steel, wood, poker) | 2 s / 2 s | yes | slice 1 |
| Glass table | 2 s, then it shatters | yes | slice 1 |
| Crate, closed / open | 2 s / none; 1 s / none | `SupplyCrate` | slice 2 |
| Water and fuel tank (and foam) | 4 s / 4 s | `WaterTank`, `FuelTank` | slice 2 |
| Canister, portable pump | 3 s / 3 s | canisters | no (owner, 2026-12-29) |
| Railing (you vault over it) | 2 s / 2 s | no prefab | later, with art |
| Rack, platform, safe, sandbags, half-cut fence, space heater, piano, altar, transit tube | 2 s / 2 s | no climbable prefab found | later, with art |
| Ladder (1 s), climbing hook | between decks | — | out: one deck |
| Steps | walk straight up | — | later, with art |

SS14 adds boulders, uncut fences and holographic barriers (`Resources/Prototypes`, `type: Climbable`), and clowns who hit their head on tables.

## Starting state

- Tables are solid boxes 0.75 m high, the crate 0.73 m, the fuel tank about 0.65 m. The body's controller steps up 0.3 m, so nobody gets on top.
- Once on top, most of it should already work: `BodyGround.Step` finds a floor 0.835 m down and snaps to it, so a body stands on a table, walks to the next and drops off the edge. `Ragdoll.AlignToHips` puts a lying body's root on whatever is under its hips. Neither has been tried on a table.
- `SeatAnchor`, `BodySeating`, `SeatRegistry` and `SeatLayer` are the pattern to copy: state on the furniture, a server teleport, the pose easing over it.
- `DisposalStuffInteraction` is a 2 s climb with public lines and the Climb icon. `BodyCapabilities.CanClimb` exists and nothing reads it.

## Owner questions

None open. Answered 2026-12-29:

1. Climbing leaves the Later list, as U45 in slice B1.
2. The 2 s stuck after climbing a table stays.
3. No gas canisters.
4. No key: Climb onto is an action in the right-click menu.

## Design changes

Written into the design docs named here on 2026-12-29.

| Rule | Goes into | Precedent |
|---|---|---|
| Climb onto: the menu verb, times, who can, what stops it | [main-hud.md](../design/main-hud.md) §7 | `climbable.dm` |
| A shove on someone mid-climb always knocks them down, about 2 s | main-hud.md §7, [combat.md](../design/combat.md) §5 | `climbable.dm` `attack_hand`: any click on the object, 4 s. Moved to the shove key, at §5's length |
| A table gives no shot or throw over a wall that the floor doesn't | combat.md §3 | 3D only: /tg/ has no height |
| Nobody stands higher than 0.9 m by stepping up | combat.md §4 | 3D only |
| A glass table breaks under anyone who stands on it | combat.md §5 | `tables_racks.dm` `table_shatter` |
| No dismantling a table with someone on it | [construction.md](../design/construction.md) §9b | extends its clutter guard; /tg/ has none |
| Feet up on something don't slip, wade or get dirty | [cleaning.md](../design/cleaning.md) §3 | table `turf_traits` |

## Decision log

| # | Decision | Tag | Source |
|---|---|---|---|
| 1 | Slice 1 is the four tables, slice 2 the crate and two tanks; table frames no | tg | `tables_racks.dm` `make_climbable`; `crates.dm` `init_mousedrop_behavior`; `reagent_dispenser.dm` |
| 2 | No canisters, though /tg/ allows them (3 s / 3 s) | taste | owner, 2026-12-29: odd to climb a gas canister; `portable_atmospherics.dm` |
| 3 | Opt-in component per prefab; the top is flat and at most 0.9 m | adaptation | /tg/ is opt-in per type; the height limit is 3D |
| 4 | Climb onto in the radial, low priority, in either intent | adaptation | `climbable.dm` `mousedrop_receive`; Ctrl + click is a pull (main-hud.md §7) |
| 5 | No key: the right-click menu only | taste | owner, 2026-12-29 |
| 6 | Times as in the table above | tg | `climbable.dm`, `crates.dm`, `reagent_dispenser.dm` |
| 7 | Keep the 2 s stuck after a table | taste | owner, 2026-12-29 |
| 8 | Cuffed takes twice as long; full hands, a limp or exhaustion change nothing | tg | `climbable.dm` `TRAIT_HANDS_BLOCKED` |
| 9 | Refused when Downed, knocked down, seated, dragging, held or carrying a machine | adaptation | same gate as `DisposalStuffInteraction` |
| 10 | Refused while floating; magboots that grip allow it | SS3D | [gravity.md](../design/gravity.md) §2 |
| 11 | No stamina cost | tg | `climbable.dm`; [stamina.md](../design/stamina.md) §7 leaves it open |
| 12 | Moving, damage, a knockdown or the object moving, opening or breaking cancels it; one climber at a time | adaptation | `DelayedInteraction` defaults; /tg/ `do_after`, which allows several climbers |
| 13 | A shove mid-climb floors the climber; after they land, a shove is ordinary | adaptation | `climbable.dm` `attack_hand` |
| 14 | Public lines at start, finish and knocked off; an examine line | tg | `climbable.dm` |
| 15 | Walk, run and fight freely along tops, tanks included | adaptation | `climb_walkable.dm` leaves tanks out; an invisible barrier on a 10 cm step would be a hidden rule |
| 16 | Step off anywhere, no cost; the drop is eased over 0.2 s | tg | `elevation.dm` `ELEVATE_TIME` |
| 17 | Off the floor, stepping up never takes the feet above 0.9 m | adaptation | bin 0.99 m, SMES 1.18 m, console, locker 1.72 m would otherwise be stairs to a 2 m wall |
| 18 | Shots start no higher than from the floor (1.5 m), and one at someone on a table is stopped by a wall-high thing it would clear (`ShotOverWalls`); throws leave no higher than from the floor (1.6 m) | adaptation | on a table the eye is at 2.25 m and the release at 2.35 m; a line from 1.5 m to a head at 2.3 m still clears a 2 m wall close to the target |
| 19 | Fog of war, cover, reach and the camera's height don't change | SS3D | [fov.md](../design/fov.md); `CameraFollow`. The shoulder is about 1.88 m up on a table, within the 2 m vertical reach |
| 20 | Loose items stay; a machine on the table refuses the climb; another person doesn't | tg | the dense machine blocks `do_climb`; sharing follows `BodySoftContact` |
| 21 | Glass breaks under any body's weight, climbed or walked onto, not a floating one | tg | `tables_racks.dm` `check_break` |
| 22 | It leaves its normal wreckage, not a standing frame; at most 5 s down and small brute | adaptation | /tg/ leaves a frame, not solid there but a 0.64 m box here, and 10 s; combat.md §5's longest knockdown is 5 s |
| 23 | An open crate can be climbed, in half the time | tg | `crates.dm` `after_open` |
| 24 | A crate can't be opened with someone on top | tg | `closets.dm` `can_open` |
| 25 | A table can't be dismantled with someone on top | SS3D | construction.md §9b, extended |
| 26 | A support that breaks or slides away drops them, unhurt | tg | `climb_walkable.dm` `on_climbable_moved` |
| 27 | A body knocked down on a table lies and gets up there; if the spike fails it slides to the nearest free floor | low-confidence | settled by `spikes` |
| 28 | Off the floor: no slips, wading or stains; fire, gas and shock still go by tile; footsteps follow the table | tg | table `turf_traits`, `footstep_override` |
| 29 | Laying someone on a table is not here; the slam stays in [grab](grab.plan.md) | SS3D | grab.plan.md, Not in this plan |

## Phases

### Blind

1. **`owner-release`** (done), **`design-docs`.** Branch from `develop`, not from `feature/grab`.
2. **`climb-rules`** (done). Pure `ClimbRules`. The landing spot is the point of the top nearest the body, inset by the capsule's 0.25 m, where a standing capsule fits; else the next inset point; else refused with a reason.
3. **`height-guards`.** Useful before anyone can climb.
   - **Step limit:** `min(0.3, max(0, 0.9 - feet height))` as the controller's step offset once the feet are more than a step above the deck. It reads only the root's height, so the owner and the server agree.
   - **Shots and throws:** the server lowers a shot's origin with `StationBounds.BelowWallTops`; a throw releases at most 1.6 m above the deck.
   - **Drop:** a body that doesn't walk gets no gravity today, so it would hang where a table broke. Add the drop to `Move`'s own rest branch and to `UnownedStep`, not to `RestStep`, which floating bodies also use. Skip floating, seated, stowed and ragdolled bodies.
   - **Hazards:** `BodySoles.SlipOnWetFloor` and `FloorLiquidWading` go by tile; both need the feet's height.
4. **`climb-verb`.**
   - `Climbable` (on the furniture) holds the climber and the phase as SyncVars, as `SeatAnchor` does. SS3D0006 keeps SyncVars out of body code.
   - `ClimbInteraction` is a `DelayedInteraction` with `IHandsFreeInteraction` and `IAnyIntentInteraction`: a hand refuses to start anything when cuffed or exhausted. That also skips the check that cancels on a knockdown, so `CanContinue` must recheck the body's state.
   - `BodyClimb` (server) checks reach, line, state and clearance at the start and again at the end, then `BodyMover.ServerTeleport`.
   - The recovery hold travels in `BodyMoveReconcile` with the teleport, so an owner holding a move key isn't walked forward and pulled back. **Protocol-Bump: yes.**
5. **`support-changes`.** On breakable tops the server's `Climbable` looks each tick for a body resting there. The same query answers "is someone on it". Glass goes through the existing table destruction, and the grab's slam should call the same break.

### Rig, one visit

6. **`spikes` first.** If lying on a table fails, take decision 27's fallback before building on it.
7. **`tables-wired`**, **`climb-look`**, then the owner's hand test of slice 1.
8. **`crates-tanks`**, **`verify`**, **`docs`** (blind, last).

**As built (slice 1), where it differs from the above:**

- No `BodyClimb` class: `Climbable` runs the server's sequence, and `ClimbSpace` answers what the room allows.
- The climber steps to the edge as the climb begins, and is held there 0.25 s (`BodyMoveState.Hold`), because the keys pressed before the teleport are still on their way and walking cancels the climb.
- The glass break is a component of its own, `ShattersUnderfoot`, beside `Climbable`.
- **Not built yet:** the examine line that says a table can be climbed (decision 14), and footsteps that sound like the table (28): `FootstepAudio` still reads the tile's floor.
- **Checked so far (2026-12-29):** `ClimbScenarios`, the EditMode rules and audit, and the drag, throw, ragdoll, slip and zero-gravity scenarios. **Since (2026-12-30), `mppm:climb`:** a second client sees a climb and a shove as they happen and, after rejoining, someone standing on a table; climbing at a 150 ms round trip, the key held toward the table gets up and walks on, the key held away stops the climb, neither with a correction to see. **Left for `verify` and `climb-look`:** a moving shuttle, a dedicated server, and the owner's hand test.

**Class size:** `HumanoidLivingController` and `HumanoidBodyStateMachine` are a few lines from the 900 cap, and `Ragdoll`, `CombatInteractionNetwork` and `InteractionController` are over it. New code goes in new classes, and hooks there replace lines.

## Done when

With two clients, one player climbs a table, walks to the next and steps off, and is floored by a shove mid-climb. The other sees all of it, a late joiner sees a body standing on a table, and a table lets nobody shoot or throw over a wall they couldn't from the floor.

| Check | Todo | Lane | Tier |
|---|---|---|---|
| Who may climb, times, cuffed, exhausted, knocked down mid-climb | `climb-rules`, `climb-verb` | blind | EditMode |
| Step limit, shot and throw caps, hazard exemption | `height-guards` | blind | EditMode |
| Every climbable's top is flat and at most 0.9 m | `tables-wired`, `crates-tanks` | rig | EditMode audit |
| Climb, cross to a second table, step off | `climb-verb`, `tables-wired` | rig | `scenarios:Climb` |
| From a table, a disposal bin can't be stepped onto | `height-guards` | rig | `scenarios:Climb` |
| Shove mid-climb, glass break, table destroyed, crate dragged away, item on the floor in reach | `support-changes`, `crates-tanks` | rig | `scenarios:Climb` |
| Climbing on a moving shuttle | `verify` | rig | `scenarios:Climb` |
| Drag, seats, get-up and gravity still pass | `verify` | rig | their scenarios |
| A remote client sees the climb; a late joiner sees the body up there; a lagged climb with a key held | `verify` | rig | `mppm:climb` |
| The hoist and step-off look right, feet at table edges | `climb-look` | rig | `visual`, owner hand test |

## Risks

- **Getting up on a table** might have put the body through the edge. Settled 2026-12-29: knocked down over two tables, a body lies on them and gets up on top (`ClimbScenarios.KnockedDownOnATable_TheyGetUpOnItOrBesideIt`). The grab's table slam can rely on it.
- **The capsule's round foot** may ride up an edge higher than the step limit allows. The disposal bin scenario shows it.
- **The step-off** is a one-tick 0.75 m drop, eased only in the drawing. At a 150 ms round trip `mppm:climb` finds no correction there.
- **The wall caps** make a shot leave slightly below the drawn muzzle. The hand test shows whether it reads wrong.
- **Clutter:** climbing among loose items may knock them about. The hand test shows it.

## Not in this plan

Railings, racks, platforms and steps (no art yet), laying someone on a table, flipping tables, the crate as a soapbox, and shoving someone from the floor up onto a table.

**Found on the way, a separate issue:** a long throw from the floor can already clear a 2 m wall. By `ThrowRules`' numbers a 10 m throw rises to about 2.66 m, and the ceiling only starts at 2.5 m. Worked out from the code, not tried in game.
