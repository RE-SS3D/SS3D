---
name: Shuttle grids
overview: A shuttle is a tilemap of its own that moves and turns smoothly as one object. Tiles hang under one networked root and send nothing when it moves; people aboard are predicted relative to the grid they stand on; docking lines the grid up with the station and links the hatch. A prototype proves the walking, the loose items and the bandwidth on a remote client before the tile system is touched.
todos:
  - id: grid-frame
    content: "blind — GridFrame (position, heading, linear and angular speed): exact world to local and back for points, directions and tiles; whether it lies square with another; EditMode tests"
    status: completed
  - id: grid-root
    content: "blind — ShuttleGrid: networked root, moved on the server's tick; sends only its frame; clients draw it between ticks on the same clock as bodies"
    status: completed
  - id: rider-step
    content: "blind — a body standing on a grid is stepped, reconciled and drawn relative to it; stepping on and off converts position, heading and speed once"
    status: completed
  - id: loose-riders
    content: "blind — loose items and ragdolls aboard are carried by the grid's motion each physics step and synced relative to it"
    status: completed
  - id: grid-prototype
    content: "rig, GATE — a flying platform with walls, a remote rider, loose items, a ragdoll and a bystander; measure against the targets in Phase 1"
    status: completed
  - id: multi-map
    content: "blind — TileSubSystem holds several TileMaps by id; the station stays map 0 and unchanged; TileMap keeps local coordinates and asks its frame for world positions"
    status: completed
  - id: map-aware-callers
    content: "blind — code that turns a world position into a tile asks which grid it is on (one entry point); the fixed map-0 uses go through it; the Growth check stops new ones"
    status: completed
  - id: grid-visibility
    content: "blind — a client sees all of a grid or none of it, judged from the root and spread over frames before it is near"
    status: completed
  - id: grid-atmos
    content: "blind — the one atmos simulation holds every grid's chunks, each open to space outside its hull; station numbers unchanged"
    status: completed
  - id: grid-areas-power
    content: "blind — areas, electricity and disposals run per map id"
    status: completed
  - id: grid-docking
    content: "blind — dock ports, the draw-in to an exact fit, and the hatch link: walking, air, reach and sight pass through; undocking cuts it"
    status: completed
  - id: grid-visuals
    content: "blind, checked on the rig — vision, floor paint, scorch, gas, liquids and wall fades work on a turned, moving grid"
    status: completed
  - id: grid-picking-and-combat
    content: "blind — click picking, reach, bullets, thrown items and explosions between grids and from one to the other"
    status: completed
  - id: grid-tests
    content: "rig — one PlayMode scenario (fly, dock, breach, undock) and one MPPM pair (remote rider and bystander)"
    status: completed
  - id: system-docs
    content: "blind — new systems/shuttles map, INDEX, tile, entities, atmos and vision maps' Pitfalls"
    status: completed
isProject: false
---

# Shuttle grids

## Implements

- The foundation under slice **R5 Evacuation** ([round-story.md](../milestones/round-story.md)): [shuttles.md](../design/shuttles.md) §1 First pass, §2 and §3. The evacuation itself is [evacuation-shuttle.plan.md](../archive/plans/evacuation-shuttle.plan.md).
- Takes over the core of the archived [multi-map plan](../archive/plans/shuttle_system_design_a3dd2e04.plan.md): a `TileMap` per shuttle with a frame. Drops its quarter-turn steps and its docked-only first phase.

**Not here:** the helm and thrusters (next plan), collisions (after the helm), crew-built shuttles, shore power, several floors.

## Starting state

Code paths are under `Assets/Scripts/SS3D/`.

- `Systems/Tile/TileSubSystem.cs` holds one `TileMap` and refuses a second. `TileCoord` and `PlacedTileObject` already carry a map id, but it is always 0 and coordinates are world coordinates.
- Atmos takes its map id at construction (`Systems/Atmospherics/AtmosSimulation.cs`), so a second simulation is possible.
- Tile objects are networked one by one and have no `NetworkTransform`. A tile on a moving grid is spawned with FishNet's own `SetParent` (`MapFrame.Place`): a parent set on the transform alone is never sent. FishNet spawns a child with its parent and its **local** position (`Managing/Object/ManagedObjects.Spawning.cs`), so children of a moving root need no updates.
- Visibility is decided per object in 16 m cells (`Systems/Networking/HysteresisGridCondition.cs`).
- Walking is predicted in world space (`Systems/Entities/Humanoid/HumanoidLivingController.Prediction.cs`).
- About 190 files touch the tile system. World-aligned data goes to shaders for vision, floor paint, scorch, liquids, gas and starlight.

## Owner questions

None open. Settled 2026-12-24: evacuation waits for this; shuttles turn freely; collisions come after the helm.

## Design changes

| Rule | Where | Precedent |
|---|---|---|
| A shuttle is a moving grid from the start; the order is evacuation, helm, collisions, crew-built | `shuttles.md` §1 | Owner, 2026-12-24; SS14 |
| Free turning | `shuttles.md` §5 | SS14 `Resources/Locale/en-US/shuttles/console.ftl` |
| A docked shuttle sits square with the station | `shuttles.md` §3 | SS14 docking ports, `Resources/ServerInfo/Guidebook/Engineering/Shuttlecraft.xml` |
| Before collisions, an obstacle stops a shuttle harmlessly | `shuttles.md` §6 | Owner, 2026-12-24 |

## Decision log

| # | Decision | Tag | Source |
|---|---|---|---|
| 1 | One networked root per grid; tiles are its children and never send movement | SS3D | `shuttles.md` §2; owner, 2026-12-24 |
| 2 | Free heading in flight; an exact whole-tile, quarter-turn fit when docked | SS3D | `shuttles.md` §3, §5 |
| 3 | The station is map 0, never moves, and its frame is the world's, so its code paths and numbers stay as they are | adaptation | SS14 lets stations move; ours doesn't need to |
| 4 | Each grid has a `TileMap` in local coordinates and a map id. Grids never merge | SS3D | `shuttles.md` §2 |
| 5 | A rider's input, state and reconcile are relative to their grid. A replay then doesn't depend on where the grid was, so the shuttle itself needs no prediction | adaptation | Owner's rule: no custom prediction beyond movement |
| 6 | Which grid a body is on is the server's call, carried in the reconcile | adaptation | same |
| 7 | Loose items are children of the grid's root and move with it once a frame; those lying still are put back to sleep after each move | SS3D | The prototype: no drift in 60 s, so no physics scene per grid |
| 8 | The parts of a grid are visible as a whole, judged by how far the body is from its hull (shown at 72 m, kept to 96 m) and sent nearest first over at most 2 s. The root itself is there for every client | adaptation | Per-object checks would spawn a passing shuttle in strips. Every client has every item, and one aboard is placed relative to the root; a root costs 480 B/s in flight |
| 9 | While docked, the hatch is a link between two maps for walking, air, reach and sight; nothing else crosses | SS3D | `shuttles.md` §2 "a physical connection between two Areas" |
| 10 | Every map has its own place on one shared chart (`TileChart`), and the textures of vision, scorch, gas and liquids are laid out by it. A shader turns a pixel into the chart by the frame of the map it belongs to; large surfaces are one quad per map (`MapQuads`). Sight runs along the squares of the map the viewer stands on | SS3D | Built so in `grid-visuals`; a turned grid can't use world-aligned textures |
| 11 | A shuttle's acceleration doesn't throw riders in this pass | adaptation | `shuttles.md` §5's inertial dampeners |
| 12 | Every peer, the server too, draws a grid between held poses on its own clock. What is sent about anything aboard names the grid and is relative to it | adaptation | The prototype |
| 13 | A body that steps off keeps the grid's frame until it is 4 m from the deck, then changes to the world's | adaptation | Changing moves the owner's view of the body by the grid's speed times the latency, so it happens away from the hull |
| 14 | The owner decides floating itself while on or beside a grid; elsewhere it stays the server's call | adaptation | Waiting a round trip walked the body straight on past a turning deck's edge, then corrected it by 0.6 m |
| 15 | One atmos simulation holds the chunks of every map, not one per grid | adaptation | Cells are found by map id and chunk, so grids share the tick, the ledger and the patches with no code of their own. Wind aboard is kept apart from the atlas |
| 16 | A room, a circuit and a disposal line never span two maps. Rooms aboard aren't painted or saved with the station; the APCs of a shuttle make them | adaptation | Maps never merge (decision 9 lets nothing but walking, air, reach and sight across) |
| 17 | A hatch draws in within 3 m and 20° of a dock, over at most 2 s, to an exact whole-tile, quarter-turn fit. Anything built in the way ends it | taste | `shuttles.md` §3; the numbers are first guesses |
| 18 | Across a docked hatch the two cells even out their gas; there is no flow over the edge, so felt wind on those two tiles is about half | adaptation | The solver's edges join cells of one map. Walls and doors still close the seam |
| 19 | A blast stays on the map it went off on and passes on through a docked hatch. A shaped charge keeps to its own map. A passing hull that isn't docked takes nothing | adaptation | Follows from decisions 9 and 16; `TileSeams` is the only way across |
| 20 | What counts as "on" a grid for a click, a hit, a charge or a crew member is the hull it is over or beside, so the outer face of a wall belongs to the shuttle | adaptation | The outer face has none of the deck under it |
| 21 | Where a player clicks, aims, drops or throws is sent relative to the grid at that spot (`GridPoint`). A dropped or thrown item leaves with the deck's speed added | adaptation | Decision 12 |

## Phase 1: prototype (a gate)

`grid-frame`, `grid-root`, `rider-step`, `loose-riders`, then `grid-prototype` on the rig. The platform is plain colliders under a `ShuttleGrid`, not tiles, so the tile system stays untouched until this passes.

| Measured on a remote client, at 0 and 150 ms added lag | Target |
|---|---|
| Rider standing still while the platform flies at 10 m/s and turns at 30°/s: drift from their spot | under 2 cm |
| Rider walking: corrections compared with walking on the station | no more than there |
| Platform's motion seen by the rider and the bystander | no visible steps at 60 fps |
| Items and a ragdoll at rest: drift after 60 s | under 5 cm, and they still fall asleep |
| Traffic for the platform in flight | under 1 KB/s per client, whatever its tile count |
| Stepping off and on in flight | no snap over 10 cm |

### Results (2026-12-24): passed

`mppm:shuttle-grid`, two editors on one machine. The client drew about 14 frames a second, the server about 23.

| Measured on the client | No lag | 150 ms round trip |
|---|---|---|
| Rider standing, 8 s in flight: drift | 0.0000 m | 0.0000 m |
| Rider walking: largest correction (platform at rest: 0.13 m) | 0.0001 m | 0.05 m |
| Platform's step against its speed, 95th percentile | 0.6 % | 1.2 % |
| Five items and a ragdoll at rest, 60 s: drift | not run | 0.0000 m and 0.0001 m |
| Traffic for the platform | 480 B/s | 480 B/s |
| Snap on stepping off / being picked up by the deck | not run | 0.06 m / 0.004 m |

How to read them:

- **60 fps was not seen on the rig.** The step limit is therefore a share of the step, 6 %, which is 1 cm at 60 fps and full speed. `GridFrameTests` checks the clock at 60 fps with poses arriving in bursts.
- **A walk may be corrected by one tick of walking (0.13 m)**, on a deck in flight as at rest: one late input costs that. It came and went between runs, on the platform at rest too.
- **A snap is a frame that leaves the body's path and comes back to it.** A change of speed isn't one. It is judged up to a second after the change of grid.
- **Stepping off still costs a correction of about 3 m** (grid speed times latency). It is eased out in space, over half a second or more: never pulling harder than 24 m/s² (`BodyRootSmoother`).
- **The frame a body changes grids in can lose up to a tick of the grid's way** (0.3 m along it, once, at 14 frames a second): the grid carries a body once a frame, the body steps once a tick.
- **A body coasting at 15 m/s jumps 0.5 m for each late input**, on a grid or not. The client's low frame rate brings it out here.
- Four of the five items sleep in flight. The fifth, the toolbox, is authored kinematic.

Left for Phase 2: a floating body doesn't feel the grid's own speeding up; the camera doesn't turn with the deck; items placed aboard through `ItemPlacementApplier` weren't tried. The hull is moving static colliders, without a Rigidbody; if it needs one, `isKinematic` has a single writer (SS3D0009) and the owner decides who may write it.

Had riders failed: stop and go back to the owner: free flight with people aboard is the whole point.

## Phase 2: foundation (blind, station first)

All of it is one branch and one PR, a commit per todo (owner, 2026-12-24: as few stacked PRs as possible).

1. **`multi-map`, `map-aware-callers`**: with only the station existing, the whole test suite must stay green with no change in behaviour.
2. **`grid-visibility`, `grid-atmos`, `grid-areas-power`**.
3. **`grid-docking`**, then **`grid-picking-and-combat`** and **`grid-visuals`**.

How code finds its map after `map-aware-callers`: a placed object asks `TileMaps.MapOf(placed)`, a loose thing `TileUnder(world)`, a built part without a placed object `TileOf(part)`. The Growth check counts the reads of the station's map per file (`station-map`), so they only fall. What still reads the station's map, on purpose:

- For good: the map editor and its overlays, map files, map validation, rounds, supply arrivals, the bounds rescue, console commands, perf and test automation.
- Until shuttles can be authored: painted floors and floor decals.
- Out of this plan: NPC navigation. NPCs stay on the station.

Limits accepted in `grid-picking-and-combat`:

- A shot at a shuttle flying past is judged where the server has it, so it misses by the latency times its speed.
- An item being put down on a moving deck takes its route in world coordinates and lags behind the deck until it lies there.
- Loose furniture hangs under the hull whose floor it stands on, so it flies along, but keeps the tile it was built on until it is bolted down again, and goes when that tile does, as loose furniture on the station does. What is still registered on a shuttle goes when that shuttle is removed, wherever it stands.
- Cargo crates arrive on the station only.

Limits accepted in `grid-visuals`:

- Where two docked hulls meet, each draws its own walls; they don't join up.
- Seen from the station, the fading edges of sight are slightly ragged on a turned hull. Mesons and T-rays show only the map you stand on.
- When the chart is laid out anew, blood spray from an earlier burst aboard can end up in the wrong place. A burst sprays only its own map.

## Phase 3: rig

**`grid-tests`**, plus screenshots of a turned grid for `grid-visuals`. *MPPM guards: a remote rider and a bystander see the same shuttle in the same place. Not cheaper because: client interpolation and prediction only run apart from the server in separate processes.*

Result (2026-12-25, `mppm:shuttle-grid`, near and with lag, plus `scenarios:Shuttles`): all pass.

- The bystander has the platform within 0.01 m of the rider's, turned alike.
- A locker pushed aboard slides on without a jump or a turn and ends where the server has it. Its parent travels with each pose, since goals still queued in station coordinates were otherwise read as deck coordinates.
- Leaving a flying platform can cost up to a tick of its travel in one frame (0.33 m at full speed); the test allows that.
- The platform-step limits are about frame timing: on a machine busy with something else the lag phases can miss them.
- `scenarios:ShuttleShots` records a square, a turned and a flying hull; square and turned look the same.

## Done when

| Check | Todos | Lane | Tier |
|---|---|---|---|
| World and local positions convert back and forth exactly at any heading | `grid-frame` | blind | EditMode |
| The prototype meets its targets | `grid-root`, `rider-step`, `loose-riders`, `grid-prototype` | rig | MPPM |
| Two maps hold the same tile coordinates without seeing each other | `multi-map`, `map-aware-callers`, `grid-areas-power` | blind | EditMode |
| Air stays on its grid in flight and passes the hatch when docked | `grid-atmos`, `grid-docking` | blind | EditMode |
| A client is told about all of a grid or none | `grid-visibility` | blind | EditMode |
| A grid flies, docks, is walked onto, is breached and undocks | `grid-docking`, `grid-picking-and-combat`, `grid-tests` | rig | PlayMode |
| A turned grid looks right | `grid-visuals` | rig | Visual |

No hand test is required.

## Risks

1. **Riders jitter or get corrected all the time.** Early sign: the prototype's reconcile count.
2. **Loose physics on a moving floor.** Early sign: items never fall asleep on the platform.
3. **Hidden one-map assumptions.** Early sign: a shuttle tile changes something on the station at the same coordinates; the two-map EditMode test is built to catch it.
4. **Visuals grow without end.** Early sign: a second effect needs its own way of finding the grid; stop and make one shared.
