> Code paths: Assets/Scripts/SS3D/Systems/Shuttles/ (tile maps, frames, chart and seams in Systems/Tile/, mapped by [tile](tile.md))
> Entry points: ShuttleGrid, GridDocking, TileMapRegistry, GridRider, GridCargo, GridPoint
> Status: partial
> Verified: 7b78b2dfa — 2026-12-27

# Shuttles

## Overview

A shuttle is a moving grid ([shuttles.md](../../design/shuttles.md) §2): one networked root (`ShuttleGrid`) with a `TileMap` of its own under it. The server sends the root's pose once a tick (16 bytes) and nothing for the tiles, items or furniture aboard, whatever their number. It moves in the plane and turns freely about the vertical; the station is map 0 and never moves. Built: flight on a pose the server sets, riders, cargo, air, rooms, power, disposals, docking, clicks and combat, vision and floor visuals. Not built: a helm, thrusters, collisions, and floor decals or painted areas aboard. A round flies two: the emergency shuttle ([evacuation](evacuation.md)) and the cargo shuttle ([cargo](cargo.md)). Why each piece is shaped this way, and which limits were accepted, is in the [plan's decision log](../../plans/shuttle-grids.plan.md).

**One clock per peer.** `ServerSetFrame` never touches the scene. Every peer, the server too, keeps the poses in a `GridTrack` and draws the grid between them on its own `GridClock`, once a frame at execution order -1000, before anything aboard is drawn. So peers show the hull at different ticks, and **whatever is sent about something aboard names the grid and is relative to it**.

**Two names, one number.** `ShuttleGrid.Id` (ObjectId + 1) is the grid on the wire and its tile map's id; 0 is "no grid" and the station.

**How things ride:**

| What | How |
|---|---|
| Built tile objects | FishNet children of the root from their spawn (`MapFrame.Place`): the spawn carries parent and local pose |
| Bodies and ragdolls | `GridRider` (an `IGridPassenger`): carried each frame, stepped in the world, sent and reconciled relative to the grid through `BodyGridFrame` |
| Loose items | `GridCargo`: children of the root on every peer, from a synced list. `GridCargo` only names an item's deck; `ItemPlacementApplier.SetDeck` parents it while nothing holds it; `GridRest` puts still ones back to sleep after each move |
| Loose furniture | `Draggable.ServerFollowDeck`: hangs under the hull whose floor it stands on, but stays registered on the tile it was built on until bolted down |

**Engines and hyperspace.** `ShuttleDrive` says what the engines do (off, thrust, charging, hyperspace) and which way the nose points; it moves nothing, so whoever flies the grid sets both. From it each client lights the engines (`ShuttleEngineGlow`, on the engine prefabs) and, for a player aboard, shakes the camera and shows hyperspace in the sky (`ShuttleDriveView`, `SpaceSkySubSystem.ShowHyperspace`). A jump is a pose far from the last: above `GridFrame.JumpSpeed` nothing is drawn between the two and nothing aboard gets a speed from it. `HyperspaceJolt` knocks down whoever isn't seated.

**Docking** (`GridDocking`, `DockFit`): within 3 m and 20° of a dock the server draws the grid in to an exact whole-tile, quarter-turn fit, holds the clamps for 2 s, then joins a `TileSeam`. Maps never merge: air and blasts cross at the seam only (`TileSeams`; no air while a door on either side of it is shut), while bodies, reach, rays and sound go through the world as anywhere.

## Start here

- `Systems/Shuttles/ShuttleGrid.cs` — the root: poses out, the shown frame, passengers, dock and undock, `ServerDespawn`
- `Systems/Shuttles/GridFrame.cs` / `GridTrack.cs` / `GridClock.cs` — pure: world ↔ local, held poses, the render clock
- `Systems/Shuttles/GridDocking.cs` / `DockFit.cs` — pure: drawing in, the clamps, what stands in the way
- `Systems/Shuttles/GridPoint.cs` — a clicked, aimed or thrown-at place, relative to the grid at that spot
- `Systems/Shuttles/ShuttleDrive.cs` / `ShuttleEngineGlow.cs` — the engines; `Systems/ScreenEffects/ShuttleDriveView.cs` — what a rider sees and feels; `Systems/Entities/Humanoid/HyperspaceJolt.cs` — the fall
- `Systems/Shuttles/GridHull.cs` — which local spots have floor, and the distance to the hull
- `Systems/Entities/Humanoid/GridRider.cs` / `BodyGridFrame.cs` — bodies ([body-network](body-network.md))
- `Systems/Inventory/Items/GridCargo.cs` — loose items
- `Systems/Tile/TileMapRegistry.cs`, `MapFrame.cs`, `TileMaps.cs`, `MapPoint.cs`, `TileSeams.cs`, `TileChart.cs` — maps, their places, and what draws them ([tile](tile.md))
- `Systems/Networking/NearGrids.cs` — a client gets all of a hull (within 72 m, kept to 96 m, of where it is or where it is about to jump to) or none; the root is there for everyone
- `Systems/Shuttles/Editor/ShuttlePlatformRecipe.cs` — the bare test platform (`ShuttlePlatform` prefab)

## Extension points

- **Moving one:** call `ServerSetFrame(position, yaw)` once a server tick. Speeds are worked out from the poses. It is ignored while docking or docked (`ServerDockPhase`).
- **Something new that rides:** if it is a `NetworkObject` that stays put aboard, spawn it under the root. Otherwise implement `IGridPassenger`: `Carry` moves what is kept in world terms, `Rest` runs after the physics sync, `Leave` when the grid goes.
- **A place in an RPC:** send a `GridPoint`, not a `Vector3`. SS3D0002 treats it as a client position, so it still needs the range check.
- **State per tile:** key it by `TileCoord` in a `CellMap<T>` (SS3D0017), and drop it in `ITileMutationObserver.OnMapRemoved` (through `TileMapRegistry.AddObserver`, which also covers maps added later). Nothing is said of a removed map's tiles one by one, and its id is used again.
- **An interaction that lands later:** one that runs at its clip's contact frame or after a delay keeps its hit in a `GroundedHit` (`Interactions/`), point and normal, and moves the event there first, or it lands where the deck was.
- **Something flat drawn on floors:** `MapQuads<T>`, in the map's own coordinates. For a texture of tiles use `TileChart` and `TileChart.hlsl`.

## Pitfalls

- **A parent set on the transform alone is never sent.** FishNet sends a parent with the spawn only. Use `MapFrame.Place` before spawning; `Take` and `HangUnder` are for a parent each peer works out itself from synced state.
- **The server's scene lags its own pose by a tick.** `ServerSetFrame`'s pose isn't where the hull is drawn, and casts meet the hull where it is drawn. Read `Shown` for anything in the scene.
- **Riding is judged by floor, clicks by hull.** `ShuttleGrid.At` and `TryGetUnder` need plating underfoot; the outer face of a wall and a hole in the deck have none. For a hit, a charge or a click use `TryGetHull` / `MapPoint.Near`.
- **Something carried in world terms glides off the deck.** A lerp, a cached start position or a velocity in the world is wrong a frame later. Keep it local, or in a `GroundedPoint`.
- **Whatever measures a speed from world positions reads the grid's as its own.** A passenger ran on the spot (2026-12-27): the procedural body worked out its gait from where the root was. `ProceduralHumanoidAnimator.Carry` hears `GridRider.Carried` and moves all it keeps in world terms; a new layer that keeps a world position or heading joins it there (`CarriedBodyTests`).
- **Every move wakes the bodies aboard.** Without `GridRest` nothing aboard sleeps in flight.
- **A carry writes the pose a body is drawn in into physics.** `ShuttleGrid` moves transforms and syncs them. Ragdoll bones are drawn between physics steps, so each carry pulled their joints apart and a limp body trembled and crept for up to 12 s (2026-12-25). Put anything drawn away from its physics pose back on `GridRider.Carrying`, and go on from `Carried`.
- **A pose packet names only the axes that changed, and it may be lost.** A piece that came aboard in a lost one kept its world Z and heading on the deck, 7.6 m off, for good. `NetworkTransform.TryWriteServerChanged` (`SS3D patch`) sends the whole pose from a change of parent until the piece settles, and settles every networked object with all that changed, not its last packet again (`NetworkTransformPoseTests`).
- **Loose furniture dies with the tile it is registered on**, not the one it stands on: clearing the plenum it was built on destroys it, also when it has flown off since.
- **A host that loses sight of a hull must not lose its parts.** FishNet unparents what a client is told to despawn, which on a host is the server's own object: from the second trip of the cargo shuttle on, only the crates came (2027-01-01). The `SS3D patch` in `ManagedObjects.Despawn` keeps the parent while the server still has the object.
- **Despawn the map before the root:** use `ServerDespawn`. The tiles hang under the root.
- **The chart is per peer** and is laid out anew as maps grow. Never send chart coordinates, and rewrite what you wrote when `TileChart.Version` moves.
- **An item's pose and the list that says it is aboard arrive in any order.** The pose is against the deck from the first tick, the list goes out up to 0.1 s later, and an item at rest is never sent again. `GridCargo.ServerFollow` sends the pose once more after 0.5 s; without that a beaker lay 80 m off its deck on a client.
- **A client at a low frame rate fails `mppm:shuttle-grid` on snap and step** (a 333 ms frame was seen). Rerun before looking for a cause.
- **A tile without its map id is the station's.** A `Vector2Int` from `WorldOrigin`, or a world point rounded to a tile, hits the station's tile of the same coordinates once a shuttle has one too. Foam, the extinguisher and the Atmos view all did (2026-12-25). Use `TileMaps.TileUnder` and `TileCoord`; a view keyed by bare tiles must leave out other maps.
- **Never parent an item to a grid yourself.** The deck's list and the item's holder arrive in either order; two owners of the parent pulled an item out of the hand.

- **Building on a grid's map in bulk tells no observer.** Air, rooms and power hear nothing of tiles laid that way, and unlike at a map load they are already running. `EvacShuttleBuilder` places tile by tile, some a frame.
- **Automatic doors are looked up per map, in the map's own coordinates** (`AirLockDoorMap`), so those aboard hold while the hull flies. An index of world positions only knows where a door was spawned.

## Tests

- EditMode: `GridFrameTests` (frames, track, clock at 60 fps with poses in bursts), `GridDockingTests`, `MultipleTileMapsTests` (two maps at the same coordinates), `TileChartTests`, `GridDamageTests`, `Atmospherics/AtmosGridTests`, `Area/AreaGridTests`.
- PlayMode: `Scenarios/ShuttleScenarios.cs`: a tiled shuttle docks, is walked through, undocks and is blown open; a limp body comes to rest in flight, and one thrown off keeps the speed; foam, a spray, casings, a connector port and the item sweep keep to the deck; a janicart is driven aboard ([vehicles](vehicles.md)).
- MPPM: `mppm:shuttle-grid` (`Systems/Testing/ShuttleGrid*.cs`): a remote rider, cargo, a body, hauled lockers and a bystander, with and without 150 ms of lag. The targets are in the plan. Run it after changing the clock, riders, cargo or furniture parenting.

## Depends on / Used by

- Depends on: [tile](tile.md), [networking-session](networking-session.md) (observer conditions).
- Used by: [evacuation](evacuation.md), [cargo](cargo.md), [entities](entities.md) and [body-network](body-network.md), [inventory](inventory.md), [dragging](dragging.md), [interactions-runtime](interactions-runtime.md), [combat](combat.md). Tile and Atmospherics must not use Shuttles; they know a grid only as a map id and a `MapFrame`.

## Related docs

- [shuttle-grids plan](../../plans/shuttle-grids.plan.md)
