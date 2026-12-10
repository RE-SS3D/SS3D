> Code paths: Assets/Scripts/SS3D/Systems/Liquids/
> Entry points: FloorLiquidSubSystem, FloorLiquidView
> Status: partial
> Verified: 3f2af3222 — 2026-12-09

# Liquids

## Overview

Liquid lying on the station's floor tiles. The server owns it and every client sees the same pools, including a player who joins later. Today only the gib's blood uses it ([health-gib](health-gib.md)). It holds no reagents ([substances](substances.md)), and nothing reads it back yet.

**Server: litres a tile, run like atmos.** `FloorLiquidTiles` keeps the litres on each wet floor tile. Each tile has a film (`FilmLitres`, 1.2 L) that it keeps. What it holds over the film runs to the tiles beside it that hold less over theirs, faster the bigger the difference. Liquid crosses an edge only where atmos would let air through: no wall, no shut door, and neither tile's `BlockedEdges` bit set. Each edge has its own fixed pace (0.5 to 1.5, hashed from the pair of tiles), so a pool spreads unevenly rather than in a plus. A tile with no floor beside an open edge is space, and what runs into it is lost. Too little to wet a dry tile stays put, so a pool stops growing. Quiet tiles sleep, and a settled floor costs nothing.

`FloorLiquidSubSystem` steps it on the `liquids` clock (0.2 s). Every 5 steps it looks again at the wet tiles' floors and edges (`Recheck`): a door that opens lets a pool run on, a floor torn up loses its liquid. Whenever anything changed it sends every wet tile (`FloorLiquidTileSnapshot`: tile, litres, floor height, where the liquid came in, open sides) in one buffered RPC, which a late joiner also receives. Round end clears it (`ServerClear` from `RoundSubSystemBase`).

**Client: one mound a tile, run together.** `FloorLiquidView` draws each wet tile as a mound round where its liquid came in. The mound is as wide as its litres cover at `Thickness` (1 mm), up to `MostReach`, and drifts toward the tile's middle as the tile fills. Each tile's outline is lobed by a three- and a five-lobed wobble hashed from the tile, so no two pools look alike. Depth is the sum of the mounds `(1 − (d/r)²)²`, so mounds side by side run into one pool. A mound lies only on its own tile and the tiles it is open to, so a pool ends straight along a wall. Shown litres ease toward the server's (`Ease`, 0.35 s), so a pool is seen to spread rather than jump.

Each floor tile near liquid has its own mesh of 16 × 16 cells. Its floor heights are sampled once with batched raycasts, at most 6 tiles a frame. Only floor counts (`IsFloor`: a placed plenum, or a turf that isn't a wall or door). A ray that meets anything else, such as a vent, a cart or a dropped organ, looks again from under it in another batch, so a pool runs under what stands on the floor. A Burst job rebuilds a tile's mesh only while the liquid on or beside it changes, and a still one costs one draw. `SS3D/Station Liquid` cuts the edge where the depth runs out, wobbles it with noise and draws a hard-cut toon highlight. The highlight reads the view direction pulled most of the way to straight down (`_ViewSteady`, 0.8 on `BloodLiquid.mat`), so it doesn't slide across the pool as the camera turns. A dedicated server with no graphics device draws nothing.

## Start here

- `FloorLiquidSubSystem.cs`: `ServerPour(point, litres)`, `ServerLitresAt`, `ServerClear`; the tick and the sync RPC. On `NetworkSystemsHub.prefab`.
- `FloorLiquidTiles.cs`: the server simulation, `Pour`, `Step`, `Recheck`, `Snapshot`, `Pace`, `Beside`; `FloorLiquidTileSnapshot`
- `FloorLiquidTerrain.cs`: `IFloorLiquidTerrain` (floor, wall or space; is an edge open), read from the tile map's occupancy by `TileFloorLiquidTerrain`
- `FloorLiquidView.cs`: the client side. It takes snapshots, eases litres, samples floors, builds (30 times a second at most, `BuildSeconds`) and draws meshes.
- `FloorLiquidJobs.cs`: `FloorLiquidMeshJob` (mounds to a tile's surface mesh), `FloorLiquidCells` (grid constants), `FloorLiquidBlob`
- `FloorLiquidGround.cs`: ground sampling; `TryFloorUnder` and `Sample` (floor only, `IsFloor`), `IsLoose(collider)` (any rigidbody under an `Item`, a body part's bones included) and `RaycastSolid`, which the gib's drops and splats use to land on anything solid but loose items
- `FloorLiquidCatalog.cs` + `Assets/Resources/FloorLiquidCatalog.asset`: material, film, flow, thickness, depth, reach, easing
- `FloorLiquidRunner.cs`: eases and draws the view once a frame, frees native memory when play ends
- `Assets/Content/Resources/Simple Toon/Shaders/StationLiquid.shader` + `Assets/Content/WorldObjects/World/VFX/Health/BloodLiquid.mat`
- `Editor/Bootstrap/FloorLiquidHubRecipe.cs`: adds the subsystem to the hub

## Extension points

- **Pour liquid:** `SubSystems.Get<FloorLiquidSubSystem>().ServerPour(point, litres)` on the server. The point picks the tile and where in it the pool lies.
- **Another liquid** (a spill, water): today there is one kind, blood. A second kind needs a kind per tile in `FloorLiquidTiles` and the snapshot, and a material per kind in the catalog.
- **Tuning:** `FloorLiquidCatalog.asset`. `FilmLitres` and `Flow` shape the spreading (server), `Thickness`, `PeakDepth`, `MostReach` and `Ease` the look (client).

## Pitfalls

- **Pools drawn through a wall:** a mound may only lie on tiles its tile is open to (`Open` in the snapshot). Corner tiles need both sides between them open.
- **Pools climbing things, or missing the floor under a gib:** a ground ray that took the first thing it hit as the floor laid the pool over a vent or a cart and stood it up as a sheet at the edge. A pour that landed on a chair seat set that height as the floor for its tile and the 8 round it, and the cells inside walls, which sit at that height, stood up as sheets along the walls. Both `TryFloorUnder` and `Sample` count only `IsFloor` and look past the rest, loose items included, so a pool never hangs where an item was.
- **The tile map can be replaced:** read `TileSubSystem.QueryService` each time, not once.
- **`Application` inside `SS3D.Systems` is `SS3D.Application`:** write `UnityEngine.Application.isPlaying`.
- **Lit blood looked like grape juice:** thin blood let 18% of the floor through. The station's fixtures light a floor to about 2.6 times its albedo, so that share outweighed the dark red and turned it mauve. `BloodLiquid.mat` is opaque at every depth. Keep green above blue in a blood colour: the cool white fixtures lift blue, and a red with more blue than green goes purple under them.
- **The floor cache held every gibbed part's collider:** `FloorLiquidGround.IsFloor` cached its answer for every collider a ray hit, bodies and items included, for the whole round. It keeps only tile colliders now, and drops destroyed ones past 8192.

## Tests

- EditMode `FloorLiquidTests` (fake terrain, no map). A closed room keeps its litres, and spreading settles and is uneven. A shut edge keeps liquid to one side, and an edge that opens lets it run. Space takes what runs into it, and a tile that loses its floor loses its liquid. Also covers the snapshot.

## Depends on / Used by

- **Depends on:** [tile](tile.md) (`TileCoord`, occupancy, blocked edges), the networking hub, `SimulationClock`, Unity physics (batched raycasts), Burst, Collections, Mathematics; [rounds-lobby](rounds-lobby.md) (round-end clear)
- **Used by:** [health-gib](health-gib.md) (the three blood pools)

## Related docs

- Design: [health.md](../../design/health.md) §4 (Gibbing)
- Atmos edge rules: [atmospherics](atmospherics.md)
- Rendering: [rendering](rendering.md)
