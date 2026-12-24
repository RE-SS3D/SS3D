---
name: Shuttle grids
overview: A shuttle is a tilemap of its own that moves and turns smoothly as one object. Tiles hang under one networked root and send nothing when it moves; people aboard are predicted relative to the grid they stand on; docking lines the grid up with the station and links the hatch. A prototype proves the walking, the loose items and the bandwidth on a remote client before the tile system is touched.
todos:
  - id: grid-frame
    content: "blind — GridFrame (position, heading, linear and angular speed): exact world to local and back for points, directions and tiles; whether it lies square with another; EditMode tests"
    status: pending
  - id: grid-root
    content: "blind — ShuttleGrid: networked root with a kinematic body, moved on the server's tick; sends only its frame; clients draw it between ticks on the same clock as bodies"
    status: pending
  - id: rider-step
    content: "blind — a body standing on a grid is stepped, reconciled and drawn relative to it; stepping on and off converts position, heading and speed once"
    status: pending
  - id: loose-riders
    content: "blind — loose items and ragdolls aboard are carried by the grid's motion each physics step and synced relative to it"
    status: pending
  - id: grid-prototype
    content: "rig, GATE — a flying platform with walls, a remote rider, loose items, a ragdoll and a bystander; measure against the targets in Phase 1"
    status: pending
  - id: multi-map
    content: "blind — TileSubSystem holds several TileMaps by id; the station stays map 0 and unchanged; TileMap keeps local coordinates and asks its frame for world positions"
    status: pending
  - id: map-aware-callers
    content: "blind — code that turns a world position into a tile asks which grid it is on (one entry point); the fixed map-0 uses go through it; an analyzer rule or ratchet stops new ones"
    status: pending
  - id: grid-visibility
    content: "blind — a client sees all of a grid or none of it, judged from the root and spread over frames before it is near"
    status: pending
  - id: grid-atmos
    content: "blind — one atmos simulation per grid, open to space outside its hull; station numbers unchanged"
    status: pending
  - id: grid-areas-power
    content: "blind — areas, electricity, structural damage and wall seams run per map id"
    status: pending
  - id: grid-docking
    content: "blind — dock ports, the draw-in to an exact fit, and the hatch link: walking, air, reach and sight pass through; undocking cuts it"
    status: pending
  - id: grid-visuals
    content: "blind, checked on the rig — vision, floor paint, scorch, gas, liquids and wall fades work on a turned, moving grid"
    status: pending
  - id: grid-picking-and-combat
    content: "blind — click picking, reach, bullets, thrown items and explosions between grids and from one to the other"
    status: pending
  - id: grid-tests
    content: "rig — one PlayMode scenario (fly, dock, breach, undock) and one MPPM pair (remote rider and bystander)"
    status: pending
  - id: system-docs
    content: "blind — new systems/shuttles map, INDEX, tile, entities, atmos and vision maps' Pitfalls"
    status: pending
isProject: false
---

# Shuttle grids

## Implements

- The foundation under slice **R5 Evacuation** ([round-story.md](../milestones/round-story.md)): [shuttles.md](../design/shuttles.md) §1 First pass, §2 and §3. The evacuation itself is [evacuation-shuttle.plan.md](evacuation-shuttle.plan.md).
- Takes over the core of the archived [multi-map plan](../archive/plans/shuttle_system_design_a3dd2e04.plan.md): a `TileMap` per shuttle with a frame. Drops its quarter-turn steps and its docked-only first phase.

**Not here:** the helm and thrusters (next plan), collisions (after the helm), crew-built shuttles, shore power, several floors.

## Starting state

Code paths are under `Assets/Scripts/SS3D/`.

- `Systems/Tile/TileSubSystem.cs` holds one `TileMap` and refuses a second. `TileCoord` and `PlacedTileObject` already carry a map id, but it is always 0 and coordinates are world coordinates.
- Atmos takes its map id at construction (`Systems/Atmospherics/AtmosSimulation.cs`), so a second simulation is possible.
- Tile objects are networked one by one and have no `NetworkTransform`. FishNet spawns a child with its parent and its **local** position (`Managing/Object/ManagedObjects.Spawning.cs`), so children of a moving root need no updates.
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
| 7 | Loose items are carried by the grid's motion before each physics step. If that jitters or drifts: a physics scene at rest per grid | low-confidence | The prototype settles it |
| 8 | A grid is visible as a whole, judged from its root | adaptation | Per-object checks would spawn a passing shuttle in strips |
| 9 | While docked, the hatch is a link between two maps for walking, air, reach and sight; nothing else crosses | SS3D | `shuttles.md` §2 "a physical connection between two Areas" |
| 10 | Shaders read a small list of grids (world to local, and where its data lies) and take the one the pixel belongs to | low-confidence | Settled in `grid-visuals`; a turned grid can't use the world-aligned textures |
| 11 | A shuttle's acceleration doesn't throw riders in this pass | adaptation | `shuttles.md` §5's inertial dampeners |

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

If items fail, try decision 7's second way. If riders fail, stop and go back to the owner: free flight with people aboard is the whole point.

## Phase 2: foundation (blind, station first)

1. **`multi-map`, `map-aware-callers`** as their own PRs, with only the station existing: the whole test suite must stay green with no change in behaviour.
2. **`grid-visibility`, `grid-atmos`, `grid-areas-power`**, each its own PR.
3. **`grid-docking`**, then **`grid-picking-and-combat`** and **`grid-visuals`**.

## Phase 3: rig

**`grid-tests`**, plus screenshots of a turned grid for `grid-visuals`. *MPPM guards: a remote rider and a bystander see the same shuttle in the same place. Not cheaper because: client interpolation and prediction only run apart from the server in separate processes.*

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
