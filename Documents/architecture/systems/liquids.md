> Code paths: Assets/Scripts/SS3D/Systems/Liquids/
> Entry points: FloorLiquidSubSystem, FloorLiquidView, LiquidDrops
> Status: partial
> Verified: cf0add59d — 2026-12-11

# Liquids

## Overview

Liquid lying on the station's floor tiles. The server owns it and every client sees the same pools, including a player who joins later. Any reagent that is liquid at room temperature can lie there ([substances](substances.md)). It comes from a gib's blood ([health-gib](health-gib.md)), open wounds ([health](health.md)), a mug, can or bucket poured out or knocked over, a body throwing up, peeing or pooping ([cleaning](cleaning.md)), the map editor's Liquids tab, and the admin command `spill`. Feet carry it off and slip on it ([cleaning](cleaning.md)), and a mop takes it away.

**A tile holds a mix.** `FloorLiquidMix` is up to 4 kinds and the litres of each. A kind is a byte: the reagent's place in the registry plus one (`FloorLiquidKinds`). A fifth kind counts as the main one, so no litres are lost. What each kind does is on its reagent (`FloorLiquidTraits`): its colours deep and thin, shine, lumps, glow, how thick it lies, how fast it runs, how slippery it is, whether it dries up, stains or stays, how long that takes, and whether examine names it. A reagent nobody has tuned pools in its own colour and behaves like water.

**Server: run like atmos.** `FloorLiquidTiles` keeps the mix on each wet floor tile. Each tile has a film that it keeps: `FilmLitres` (1.2 L) times how thick its mix lies. What it holds over the film runs to the tiles beside it that hold less over theirs, faster the bigger the difference. Liquid crosses an edge only where atmos would let air through: no wall, no shut door, and neither tile's `BlockedEdges` bit set. Each edge has its own fixed pace (0.5 to 1.5, hashed from the pair of tiles), so a pool spreads unevenly rather than in a plus. A tile with no floor beside an open edge is space, and what runs into it is lost. What runs on is the tile's own mix, so water carries the blood in it along. Too little to wet a dry tile stays put, so a pool stops growing. Quiet tiles sleep; a settled floor costs only the look at its wind below.

**Wind drives it.** Each step reads the wind over every wet tile (`IFloorLiquidTerrain.WindAt`, the same `AtmosWind` field that pushes bodies). Over `WindFrom` (0.4 m/s) the liquid runs downwind at `WindPull` times the root of the rest: 0.3 m/s in a mid-room tug, 1.3 m/s at a hole. A tile gives a share of everything it holds, film included, across its downwind edges (`Blow`), plus a fixed least (`LeastBlown`), so the last of a pool leaves instead of shrinking ever more slowly. What stays slides toward that edge: `Entry` is the liquid's middle, and what arrives is averaged into it. Against a wall or shut door it piles up. Over space it is gone. So a breach draws a pool out into a stream toward the hole. A pool the wind barely reaches stays. 200 settled wet tiles cost about 0.26 ms a step in the editor.

**Left lying, it dries** (`Age`, once a second). Water dries up and is gone. Blood, vomit, urine, feces and soda stain: they dry where they lie (`Dryness`, 0 to 1), get darker and duller, and what has dried neither runs nor blows. Wetting a dried stain loosens it in proportion. Oil, welding fuel and lube stay wet.

`FloorLiquidSubSystem` steps it on the `liquids` clock (0.2 s). Every 5 steps it looks again at the wet tiles' floors and edges (`Recheck`): a door that opens lets a pool run on, a floor torn up loses its liquid. It sends only the tiles that changed enough to show since they were last sent (`TakeChanges`, `FloorLiquidTileSnapshot.IsNews`). One with no litres has dried. A player who joins is sent every wet tile (`OnSpawnServer`). Round end clears it (`ServerClear` from `RoundSubSystemBase`).

**Marks: too little to pool.** A footprint or a drip is a `FloorMark`: a shape, a place, a turn, a size, a strength and a mix. `FloorMarks` keeps them on the server in 4096 slots, 24 to a tile, and a new one takes the oldest's place. They don't run. Water's dry up; the others dry and stay. `ServerMark` lays one. `ServerDrip` drips a reagent: a mark on a dry floor, but on a pool, or where 5 drips lie on the tile already, it pours, so blood dripping on one spot becomes a pool. Changes go out once a frame, and a player who joins gets them all. `FloorMarkView` draws every mark in one mesh of 4096 quads, and `SS3D/Station Floor Mark` cuts the outlines, breaks a weak print up and dries it by its age.

**Mopping.** `ServerMop(point, yaw, wetWith)` takes a tile's liquid (`FloorLiquidTiles.Take`) and its marks (`FloorMarks.Wipe`), and lays one `Film` mark over the whole tile, of what the mop was wet with. A film is a mark like any other, so water's dries up and blood's stays. `ServerTryFilm` finds it until it is 75% dry, for slipping. A deeper pool beside the tile runs back in. Clients are told which tile was mopped: the view drops its pool at once rather than easing it away, and `Mopped` lets the gib's client-side splats go too ([health-gib](health-gib.md)).

**Client: one mound a tile, run together.** `FloorLiquidView` draws each wet tile as a mound round where its liquid came in. The mound is as wide as its litres cover at `Thickness` (1 mm) times its mix's, up to `MostReach`, and drifts toward the tile's middle as the tile fills. Each tile's outline is lobed by a three- and a five-lobed wobble hashed from the tile, so no two pools look alike. Depth is the sum of the mounds `(1 − (d/r)²)²`, so mounds side by side run into one pool. A mound lies only on its own tile and the tiles it is open to, so a pool ends straight along a wall. Shown litres ease toward the server's (`Ease`, 0.35 s), so a pool is seen to spread rather than jump, and so do where a mound lies and how fast it runs. In wind a mound isn't pulled to the tile's middle and is drawn out along its run (`WindStretch`), no further than the tiles beside it. Each vertex carries the run, and `SS3D/Station Liquid` thins the depth in streaks that lie along it and move with it.

**A mix looks like paint mixed.** `FloorLiquidLook.Of` blends a tile's kinds into one look. Each kind is ink, stronger the more of the floor it hides on its own, and inks add up in the light they take out: blood in blue water is dark red. The look travels in the vertices, weighted by how deep each mound lies there. So one material draws every liquid, and oil runs into water without a seam. Lumps are bits, for vomit and feces: the shader scatters uneven round chunks on two jittered grids (`Liquid_Bits`), more and bigger the lumpier the mix, each a little lighter or darker than the next, cut hard and domed so the light catches its top.

Each floor tile near liquid has its own mesh of 16 × 16 cells. Its floor heights are sampled once with batched raycasts, at most 6 tiles a frame. Only floor counts (`IsFloor`: a placed plenum, or a turf that isn't a wall or door). A ray that meets anything else, such as a vent, a cart or a dropped organ, looks again from under it in another batch, so a pool runs under what stands on the floor. A Burst job rebuilds a tile's mesh only while the liquid on or beside it changes, and a still one costs one draw. `SS3D/Station Liquid` cuts the edge where the depth runs out, wobbles it with noise and draws a hard-cut toon highlight. The highlight reads the view direction pulled most of the way to straight down (`_ViewSteady`, 0.8 on `FloorLiquid.mat`), so it doesn't slide across the pool as the camera turns. A dedicated server with no graphics device draws nothing.

**Liquid in the air.** `LiquidDrops` shows a spill happen: one shared particle emitter on each client, made in code like the gib's `BloodDrops`, with `FloorLiquidCatalog.DropMaterial`. `Splash(from, velocity, spread, colour, litres)` throws up to 160 drops at once, and `Throw` one at a time for a stream. Each drop's life is how long it falls before it meets something solid, so it dies where it lands, or the seconds given: a drop aimed into a container would fall through it, as the trace passes loose items, so a caller that knows the flight time passes it. `Land(from, velocity)` is that same trace on the server, through loose items, and says where to pour. `ColourOf` is the drops' colour for a mix: halfway between its deep and thin colours, lightened, as the drops aren't lit. The caller sends one RPC with the start, speed, colour and litres, and pours the liquid itself.

**Floating balls.** The map editor floats liquid over the floor until the round runs ([map-editor-creative-hooks](map-editor-creative-hooks.md), Liquids). The server keeps a mix per tile (`FloatingLiquids`) and sends what changed once a frame. They fall when the editor's pause on the `liquids` clock lifts, on a single step, or when someone closes the editor in a round that isn't paused. Clients see them drop, and the server pours them 2 steps (0.4 s) later, as they land. A ball is kept after that, as part of the map: `Spilled` counts how much of it lies on the floor already, so only what was added since falls the next time. Clearing the map (`ServerMapCleared`) takes the balls; a round's end (`ServerClear`) only dries the floors, as the autosave comes after it. The balls of a map that loads with nobody in the editor spill on the first step, unseen (`ServerLoadBalls`, `SpillLoadedBalls`). `FloatingLiquidView` draws a sphere per ball in its mix's look (one that has spilled is faint, and shown only on the Liquids tab), with twice the radius its litres really have, so a litre can be seen from the editor's camera. `SS3D/Station Liquid Ball` gives it its own shine and a soft shadow straight below: the editor's flat light has neither, and without the shadow nothing shows which tile a ball hangs over.

## Start here

- `FloorLiquidSubSystem.cs`: `ServerPour(point, reagentId, litres)` or `(point, container.Entries)`, `ServerLitresAt`, `ServerClear`; the tick and the sync RPCs. On `NetworkSystemsHub.prefab`.
- `FloorLiquidTiles.cs`: the server simulation, `Pour`, `Step` (`FeelWind`, then flow and `Blow`), `Age`, `Recheck`, `TakeChanges`, `Snapshot`
- `FloorLiquidSubSystem.Marks.cs`: `ServerTryUnderfoot` (the pool a foot lands in, as far as it is drawn to reach), `ServerMark`, `ServerDrip`, and the marks' RPCs; `FloorLiquidSubSystem.Mopping.cs`: `ServerMop`, `ServerTryFilm`, `Mopped`, and the map editor's Delete (`ServerWipeFloor`, a mop that leaves no film, sending the tiles at once as the editor's pause holds the steps; `ServerRestoreFloor`; `HasFloorLiquidAt`); `FloorMarks.cs` the store, `FloorMark.cs` one on the wire, `FloorMarkView.cs` the client
- `FloorLiquidMound.cs`: where a tile's pool lies and how far it reaches, the same for the server's feet and the client's mesh
- `FloorLiquidMix.cs`, `FloorLiquidKinds.cs`: what lies on a tile, and which reagent each byte is
- `FloorLiquidTileSnapshot.cs`: one tile on the wire, and how much must change before it is sent again
- `Substances/FloorLiquidTraits.cs`: what a reagent does on a floor; tuned on `Reagent_*.asset` under **Floor**
- `FloorLiquidLook.cs`: a mix's colours, shine, lumps and glow
- `Interactions/PourOutInteraction.cs` + `PourOutExtension.cs`: **Pour out**, on containers open enough for it (mug, soda can, bucket). It empties the whole container where you clicked. It sits under Drop, so a plain click still drops the item.
- `Interactions/ScoopInteraction.cs`: **Scoop up**, from the same extension. It takes as much as the container has room for of what's still wet on the tile clicked (`ServerScoop` → `FloorLiquidTiles.Scoop`, in the share it's mixed, the dried part left), and needs 0.02 L there (`WetLitresAt`: the server's tiles, or on a client the view's last sync). It ranks 6, just above Drop, so a click on a puddle scoops it.
- `FloorLiquidExaminer.cs`: the line examine adds to a wet floor tile, or to one with footprints, drips or a mop's film
- `SpillCommand.cs`: `spill <liquid> [litres]`, to see a liquid in play
- `FloorLiquidTerrain.cs`: `IFloorLiquidTerrain` (floor, wall or space; is an edge open; the wind), read from the tile map's occupancy and the atmos simulation by `TileFloorLiquidTerrain`
- `FloorLiquidView.cs`: the client side. It takes snapshots, eases litres, samples floors, builds (30 times a second at most, `BuildSeconds`) and draws meshes. `WetLitresUnder` gives what is drawn under a foot of one reagent and not dried, for the squish of a step in blood (`GibAudio`); `TryGetAt` gives a tile's mix.
- `FloorLiquidJobs.cs`: `FloorLiquidMeshJob` (mounds to a tile's surface mesh), `FloorLiquidCells` (grid constants), `FloorLiquidBlob`
- `FloorLiquidGround.cs`: ground sampling; `TryFloorUnder` and `Sample` (floor only, `IsFloor`), `IsLoose(collider)` (any rigidbody under an `Item`, a body part's bones included) and `RaycastSolid`, which the gib's drops and splats use to land on anything solid but loose items
- `FloorLiquidCatalog.cs` + `Assets/Resources/FloorLiquidCatalog.asset`: materials (pools, balls, marks, drops), film, flow, thickness, depth, reach, easing
- `LiquidDrops.cs`: liquid flying through the air (`Splash`, `Throw`), and where it comes down (`Land`)
- `FloorLiquidSubSystem.Balls.cs`: the map editor's floating balls (`IMapEditorLiquids`), when they fall, what the map file keeps of them, and their RPCs; `FloatingLiquids.cs` is the server's state
- `FloatingLiquidView.cs`, `FloatingLiquidBall.cs`: the balls on a client; look on `LiquidBall.mat` (`StationLiquidBall.shader`)
- `FloorLiquidRunner.cs`: eases and draws the view once a frame, frees native memory when play ends
- `Assets/Content/Resources/Simple Toon/Shaders/StationLiquid.shader` + `Assets/Content/WorldObjects/World/VFX/Liquids/FloorLiquid.mat`, the one material for every liquid
- `Editor/Bootstrap/FloorLiquidHubRecipe.cs`: adds the subsystem to the hub

## Extension points

- **Pour liquid:** `SubSystems.Get<FloorLiquidSubSystem>().ServerPour(point, reagentId, litres)` on the server. The point picks the tile and where in it the pool lies. It returns false where there is no floor, or the reagent is a gas.
- **Another liquid:** add a reagent ([substances](substances.md)) and set **Floor** on its asset. No code, no material. `spill` finds it by id.
- **A container to pour from:** add `PourOutExtension` beside its `SubstanceContainer` (`SubstancesContentPrefabSetup`, `poursOut`).
- **Show a spill:** on the server, find the landing with `LiquidDrops.Land`, pour there, and send your own observers RPC that calls `LiquidDrops.Splash` with `LiquidDrops.ColourOf` the mix (`Spillable`, `BodyWaste` in [cleaning](cleaning.md)). Don't add it to `FloorLiquidSubSystem`: its partials together are 881 lines of the 900 cap. The next feature there splits a class out first.
- **A drop or a print:** `ServerDrip(point, reagentId, litres)` and `ServerMark(point, yaw, shape, metres, strength, mix)`, on the server. Another outline needs a `FloorMarkShape` and its case in `StationFloorMark.shader`.
- **Slipperiness** (`FloorLiquidTraits.Slip`: none, water, lube, ice) is set on the reagent; [cleaning](cleaning.md) says who slips. A reagent nobody has tuned slips like water.
- **Tuning all liquids:** `FloorLiquidCatalog.asset`. Its numbers are for a liquid of thickness and flow 1, which is blood. `FilmLitres` and `Flow` shape the spreading and `WindFrom` and `WindPull` the wind's pull (server); `Thickness`, `PeakDepth`, `MostReach`, `Ease` and `WindStretch` the look (client). The streaks and lumps are on `FloorLiquid.mat` (`_Streak…`, `_Lump…`).

## Pitfalls

- **A tile in steady wind looks still:** as much runs in as out, so its litres don't change and it would sleep, and stop passing liquid on. `Step` keeps every tile in `_blown` awake.
- **Streaks must not have a frame of their own:** noise stretched in the run's own axes swings across the floor when the run turns a little, as world positions are tens of metres from the origin. The shader smears plain noise along the run instead, and resets it every 0.9 s so it doesn't shear apart.
- **A mopped pool shrank for a second and a half after the stroke:** the view eases every change in litres, so a tile emptied on the server looked unmopped. `FloorLiquidView.Wipe` drops it in 0.06 s; anything else that empties a tile at once needs the same.
- **Pools drawn through a wall:** a mound may only lie on tiles its tile is open to (`Open` in the snapshot). Corner tiles need both sides between them open.
- **Pools climbing things, or missing the floor under a gib:** a ground ray that took the first thing it hit as the floor laid the pool over a vent or a cart and stood it up as a sheet at the edge. A pour that landed on a chair seat set that height as the floor for its tile and the 8 round it, and the cells inside walls, which sit at that height, stood up as sheets along the walls. Both `TryFloorUnder` and `Sample` count only `IsFloor` and look past the rest, loose items included, so a pool never hangs where an item was.
- **The tile map can be replaced:** read `TileSubSystem.QueryService` each time, not once.
- **`Application` inside `SS3D.Systems` is `SS3D.Application`:** write `UnityEngine.Application.isPlaying`.
- **Lit blood looked like grape juice:** thin blood let 18% of the floor through. The station's fixtures light a floor to about 2.6 times its albedo, so that share outweighed the dark red and turned it mauve. Blood's deep and thin colours are opaque for that reason. Keep green above blue in a blood colour: the cool white fixtures lift blue, and a red with more blue than green goes purple under them.
- **The floor cache held every gibbed part's collider:** `FloorLiquidGround.IsFloor` cached its answer for every collider a ray hit, bodies and items included, for the whole round. It keeps only tile colliders now, and drops destroyed ones past 8192.

- **One map only on the client:** the server's tiles are `TileCoord`s, but the snapshot and `FloorLiquidView` key them by grid position alone ([TECH_DEBT](../TECH_DEBT.md) §1.39). A second map needs its id in the snapshot.
- **Averaging two liquids' colours looked wrong:** blood is very dark in linear colour, so even a third of it in blue water averaged to violet. `FloorLiquidLook` multiplies the light each lets through instead. A new blend must go through it.
- **No `RunLocally` on the sync RPC:** the host would then apply a change before the whole state it is still waiting for, and the older state would win. The host receives both over the transport, in order.
- **Drops are unlit.** `BloodParticle.mat` is URP's unlit particle shader, so a liquid's own deep colour came out as a dark clump in a dim room. `ColourOf` lightens it; a new caller should use it rather than the look's colours.
- **A test that sets a trait and sets it back in one frame sees nothing:** the client blends the look when the RPC arrives, a frame later.

## Tests

- EditMode `FloorLiquidTests` (fake terrain, no map). A closed room keeps its litres, and spreading settles and is uneven. A shut edge keeps liquid to one side, and an edge that opens lets it run. Space takes what runs into it, and a tile that loses its floor loses its liquid. Water carries blood along, a thin liquid covers more floor than a thick one, water dries up, and blood dries where it lies. A mopped tile is bare until the pool beside it runs back. A scoop takes what fits in the share it's mixed, and leaves what has dried. Only changed tiles are sent, and a client that only gets those stays close to the server. Also covers the snapshot, and the wind: a pool driven out to space film and all, piled up against a wall with no litres lost, left alone by a breeze, and the wind's start and end sent on.
- EditMode `FloorMarksTests`: the marks' slots and shares, drying, a mopped tile and its film, a floor torn up, and what is sent.
- EditMode `BodyMessTests`: `LiquidDrops.Land` on a floor and over nothing, and the new liquids' traits ([cleaning](cleaning.md)).
- EditMode `MapEditorLiquidTests`: the floating balls and the editor's commands on them. Nothing checks a ball on a remote client.
- `mppm:gib`: a remote client draws a gib's floor blood, live and after reconnecting, then sees a breach's wind drive it away (`GibAutomation`). Nothing checks a mix on a remote client.

## Depends on / Used by

- **Depends on:** [substances](substances.md) (reagents and their floor traits), [examine](examine.md) (the floor line), [tile](tile.md) (`TileCoord`, occupancy, blocked edges), [atmospherics](atmospherics.md) (`AtmosWind`), the networking hub, `SimulationClock`, Unity physics (batched raycasts), Burst, Collections, Mathematics; [rounds-lobby](rounds-lobby.md) (round-end clear)
- **Used by:** [health-gib](health-gib.md) (the three blood pools, poured by `GibPools` as the blood comes down), mugs and soda cans (Pour out), [cleaning](cleaning.md) (soles, prints, slipping, mopping, spills, body waste), [health](health.md) (wounds drip, `WoundVfx`), [map-editor-creative-hooks](map-editor-creative-hooks.md) (the Liquids tab), [ingame-console](ingame-console.md) (`spill`)

## Related docs

- Design: [cleaning.md](../../design/cleaning.md) §2 (what each liquid does), [health.md](../../design/health.md) §4 (Gibbing)
- Atmos edge rules: [atmospherics](atmospherics.md)
- Rendering: [rendering](rendering.md)
