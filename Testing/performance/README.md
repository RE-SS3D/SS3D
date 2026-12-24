# Performance runs in a player build

## Procedural humanoid animation

`procedural_perf.py` measures what the procedural body costs in a built player and checks that crowds can come and go
without errors or leftovers. Run it from the repository root (Python 3.10 or newer, no extra packages):

```
python Testing/performance/procedural_perf.py build
python Testing/performance/procedural_perf.py run
```

- `build` copies the project to `../<repository folder>-perfbuild` (about 6 GB with the import cache) and builds a
  development player there, so the Editor can stay open on this checkout. It uses the Unity version in
  `ProjectSettings/ProjectVersion.txt` from Unity Hub, or `UNITY_EDITOR_PATH`.
- `run` plays the host (a window, at the game's display settings) and then a headless server, about 25 minutes in all, and writes
  `Logs/perf/procedural/<time>/` with `report.md`, the JSON and the player logs. It exits non-zero when a check fails.
  Leave the window visible and close other heavy programs: they show up in the frame times.
- `report <folder>` rewrites the report from a folder's JSON.
- `build --release` and `run --release` give a release player's frame times only: profiler markers and the allocation
  counter are compiled out of it.

`run --counts 60 --repeats 1 --churn 0 --roles host` is a two-minute spot check.

One run can differ from the next by 20% on the same build and machine. To judge a change, build the old and the new
player into separate folders and run them in turn, at least twice each (`run --exe <player>`), and compare the means.

### What it measures

The test script's `perf_bodies` and `perf_churn` opcodes (`ProceduralPerfAutomation`) run on the server:

- **Crowds** of 20, 40, 60 and 100 humanoids round the host's body (on a bare floor for the server). Of every 20
  test bodies 8 walk empty-handed, 4 walk holding an item, 5 walk aiming a rifle, 2 stand and 1 lies dead. Walkers
  circle at 1.4 m/s on a 0.8 m radius, turning all the time. Each count is measured with the procedural body on and off
  (the Animator alone), twice in swapped order, 3 s to settle and 10 s sampled.
- **Churn:** 30 crowds of 40 spawn, walk, change stance and items, drag a body, drop three more and are removed.
  Every other crowd is drawn by the procedural body (and swaps to the Animator and back), the rest by the Animator
  alone. Memory, GameObjects and bodies are recorded after each.

The procedural scripts' time comes from the `ProceduralProfiling` markers, summed over all bodies each frame.

### Checks

| Check | Limit |
|---|---|
| All procedural scripts at 60 bodies, host | 3 ms a frame (the procedural review's targets, [procedural animation](../../Documents/architecture/2026-11_procedural-humanoid-animation.md) **Cost**) |
| All procedural scripts at 60 bodies, server | 2 ms a 30 Hz tick (same) |
| Allocations at 60 bodies, server | the procedural body adds none to a frame |
| Errors while measuring | no more with the procedural body on than off |
| Errors while churning | none |
| Managed memory over the churn, after the first 4 cycles | at most 0.25 MB a cycle |
| GameObjects and procedural animators left behind | none gained |

### What it does not cover

- The host is a client and the server in one process: a joining client does less work.
- The server run is the player started headless with `-serveronly`, not a dedicated server build, with no station and no
  connected client, so nothing is sent over the network.
- Test bodies have no input: movement intent, throws, interactions, hits and swings are not exercised.
- Allocations are counted for the whole game. Only the server, whose frames are capped, gives a clean difference: on the
  host a longer frame runs more physics steps, and what allocates in those grows with it.

## Gibbing

`gib_perf.py` measures what a gib costs in a built player: the hitch of one gib, the remains lying about afterwards,
what many gibs leave behind once cleared, and explode against the hull. It runs the player `procedural_perf.py build`
makes (`gib_perf.py build` is the same step), as a host playing a round on the station:

```
python Testing/performance/gib_perf.py build
python Testing/performance/gib_perf.py run
```

- `run` takes about 6 minutes and writes `Logs/perf/gib/<time>/` with `report.md`, `host.json` and the player's log. It
  exits non-zero when a check fails. Leave the window visible, as for the procedural run.
- `report <folder>` rewrites the report from a folder's JSON. `--release` gives frame times only.
- `run --spikes 2 --steady 0 4 --warmup 3 --seconds 3 --churn 6 --churn-bodies 4 --explodes 1` is a two-minute spot check.

### What it measures

The test script's `gib_spike`, `gib_steady`, `gib_churn` and `gib_explode` opcodes (`GibPerfAutomation`) run on the
host, round its own body. Bodies are combat dummies, which all wear the same, so runs compare.

- **One gib:** a body with 6 people standing within 2.6 m of it is gibbed, 6 times at the same spot, each time cleared
  away first. The frames for 1.5 s before and 3 s after are measured, and the first 40 after are kept one by one. A
  development player then gibs one more and writes a Profiler capture of it, `gib.raw`, beside the JSON.
- **Remains lying about:** 6 people stand round the host while bodies are gibbed 3 m or more out, until 0, 4, 8 and 16
  have been. At each, the remains settle for 6 s and 8 s of frames are measured. A heap takes 2 to 25 s to go to sleep,
  differently each run, so judge a change on several runs ("Active Dynamic Bodies" in the JSON's breakdown says how
  many bodies were still awake). After each measurement a development player also records
  every Profiler marker for 4 s (the report lists what the most gibs add) and writes a 1.5 s Profiler capture,
  `steady_<gibs>.raw`, beside the JSON: load it in the Editor's Profiler window to see each script's own cost.
  The player's cursor is held in the middle of its view while measuring, because finding what is under it costs up to
  2 ms. Runs before `2026-12-10_113139` left it wherever the desktop's was, so their totals don't compare.
- **Gib and clear:** 12 times, 8 bodies are gibbed and then cleared as a round's end clears them (items, remains,
  splats, pools). Memory, GameObjects, meshes, gut ropes, remains and wet tiles are counted after each. The in-game
  console's log list is emptied before each count: it keeps every line it is sent, so it grows with any logging.
- **Explode:** 2 bodies against the hull, at least 3 tiles from the host and apart, are exploded. It breaks the hull,
  so it goes last. A development player then explodes one more and writes a Profiler capture of it, `explode.raw`.

The gib's own time comes from its markers (`GibProfiling`): `SS3D.Gib.ServerGib`, `SS3D.Gib.Burst` (with
`SS3D.Gib.Spatter` inside it), `SS3D.Gib.Splats`, `SS3D.Gib.Chunks` (chunks and falling blood), `SS3D.Gib.Ropes` and
`SS3D.Soot.Draw` (every body's soot and blood capsules), with the floor liquid's `SS3D.Liquid.Frame` and
`SS3D.Liquid.Step` and the blast's `SS3D.Blast.*`.

### Checks

| Check | Limit |
|---|---|
| Server gib and client burst of one warm gib (the first warms caches and pools and isn't judged) | 8 ms in all |
| A warm gib's worst frame, over the mean frame before it | 50 ms |
| The spray reached the bystanders | at least one bloodied each time |
| Splats, chunks, ropes, soot and liquid a frame, at 16 gibs | 1 ms |
| What 16 gibs' remains add to the mean frame | 2 ms |
| GameObjects, meshes, gut ropes, remains, wet tiles and liquid meshes after the last cycle | none gained over cycle 1 (liquid meshes swing between 76 and 89, so this can fail by a few: look at the table for growth) |
| Managed memory over the churn, after the first 3 cycles | at most 0.25 MB a cycle |
| Errors | none, in any part |

These limits are first budgets, not targets from a design: a gib is rare, so its frame may cost more than a steady
frame, but it must not stall visibly, and its remains must cost little while they lie about.

### What it does not cover

- Only the host. A joining client does the same look without the server's work. A headless server has no station here,
  so its pools and blasts would have nowhere to go.
- The explode's decompression goes on after its window: later measurements would see the wind, hence last.
- GPU time is not separated: a frame's time includes it while the GPU is the slower side.

## Floor liquids

`liquid_perf.py` measures what the floor liquids cost in a built player: more and more of the floor flooded, one big spill
spreading, people walking through deep water, every kind of liquid mixed on the same tiles, and flooding and clearing over
and over. It runs the player
`procedural_perf.py build` makes (`liquid_perf.py build` is the same step), as a host playing a round on the station:

```
python Testing/performance/liquid_perf.py build
python Testing/performance/liquid_perf.py run
```

- `run` takes about 8 minutes and writes `Logs/perf/liquid/<time>/` with `report.md`, `host.json` and the player's log.
  It exits non-zero when a check fails. Leave the window visible, as for the procedural run.
- `report <folder>` rewrites the report from a folder's JSON. `--release` gives frame times only.
- `run --steady 0 100 --floods 1 --wade 0 10 --mix 1 9 --flips 2 --churn 6 --churn-tiles 50` is a three-minute spot check.
- `run --gravity off` runs it all with gravity off, so every pool hovers ([liquids-zero-g](../../Documents/architecture/systems/liquids-zero-g.md)).
  To see what hovering costs, compare its report with a run with gravity on, as two builds are compared below.
- `looks [reagent ...]` shoots the look sheet instead (`liquid_looks`, `LiquidLookAutomation`), in about 25 s a liquid:
  each one poured on the nearest open floor to the host as a 0.4 L splash and a 2.5 L pool, the pool aged half and fully
  dry, and every moment shot from above at the camera's turn and turned 90°. `Logs/perf/liquid/looks_<time>/looks.png`
  has a row a liquid, and `looks_<reagent>.png` each row on its own. It measures nothing: check a look change on it by
  eye, the two turns alike. `looks --deep <litres>` shoots a deep flood instead (`liquid_deep`): water poured over the
  3 × 3 tiles round the spot, shot far while it runs out and near once it stands, then stirred by a wade across it and shot near and close.
  `looks --gravity off` shoots either with gravity off, so every pool hovers: shoot it before and after a change to the hovering look.

### What it measures

The test script's `liquid_steady`, `liquid_flood`, `liquid_wade`, `liquid_mix` and `liquid_churn` opcodes (`LiquidPerfAutomation`) run
on the host, round its own body. Rooms are shut, so a flood stays in the rooms it was poured in.

- **The floor flooded:** the nearest 0, 100, 300 and 800 floor tiles round the host are flooded with 30 L each (one in
  four blood, the rest water: where they meet they mix), left 8 s to spread, then 6 s of frames are measured. A
  development player then records every Profiler marker for 4 s (the report lists what the most tiles add) and writes a
  1.5 s Profiler capture, `steady_<tiles>.raw`, beside the JSON.
- **One big spill:** 600 L of water on one tile 2.5 m or more from the host, 3 times, each from a dry floor. The 1.5 s
  before and the 6 s after, while it spreads, are measured. A development player then spills once more and writes a
  capture of it, `flood.raw`.
- **Wading:** the floor within 4.5 m of the host is flooded with 40 L a tile, and 0, 10 and 20 combat dummies walk round
  0.8 m circles in it at 1.4 m/s, stirring it. The report says how many stood in the water. A development player writes
  `wade_<bodies>.raw` at the end.
- **Many liquids mixing:** the nearest 300 floor tiles each take 30 L split over 1, 3, 6 and then all 9 floor liquids
  (water, blood, oil, welding fuel, lube, vomit, urine, feces, space cola), poured in one frame. Each tile starts at its
  own place in that list, so the tiles beside hold other mixes and mix again as they run together. The pour is timed, the
  6 s from it are measured while the liquids spread, and 6 s more after 8 s, settled. A development player writes
  `mix_9.raw` at the end. `--mix`, `--mix-tiles` and `--mix-litres` change it; `--mix` with nothing after it skips it.
- **Gravity switching:** the nearest 800 floor tiles are flooded with 30 L each and left 8 s, then gravity is switched 4
  times, from on in a normal run and from off in a `--gravity off` one. The 1.5 s before each switch and the 4 s after it,
  while the liquid lifts or drops, are measured, and GameObjects, meshes and materials are counted after each. A development
  player then switches once more and writes `flip.raw`. `--flips`, `--flip-tiles` and `--flip-seconds` change it.
- **Flood and clear:** 10 times, 200 tiles are flooded and cleared 3 s later. Memory, GameObjects, meshes, wet tiles and
  liquid meshes are counted after each.

A cleared floor dries up on screen over a few seconds. Every clear waits until it has (up to 15 s), so each measurement
starts dry: runs before `2026-12-11_2027` waited 1 s, so their spills' frames before and the churn's wet tiles counted
the last flood drying.

The liquid's own time comes from its markers: `SS3D.Liquid.Frame`, the client's frame (the view, stirring and drawing,
with `FloorLiquidView.Ease`, `FloorLiquidView.Sample`, `FloorLiquidView.BuildMeshes`, `FloorLiquidView.Draw` and
`FloorLiquidFloat.Draw` (Hover: a weightless pool's shadow, underside and drops) inside it; a mesh build is scheduled one frame and finished the next, and `BuildMeshes` counts both), and `SS3D.Liquid.Step`,
the server's step, 5 times a second. Each table also gives the wet tiles sent to each client a second (`FloorLiquidSubSystem.SentTiles`),
about 32 bytes each.

### Checks

| Check | Limit |
|---|---|
| The liquid's scripts a frame (Frame and Step), at the most tiles flooded | 2 ms |
| What the most tiles flooded add to the mean frame | 4 ms |
| A spreading spill's worst frame, over the mean frame before it | 50 ms |
| The liquid's scripts a frame while a spill spreads | 3 ms |
| The liquid's scripts a frame with the most people wading | 1.5 ms |
| Pouring the most kinds on every mixed tile, in one frame | 50 ms |
| The liquid's scripts a frame with the most kinds on every tile, settled / while they spread | 2 ms / 3 ms |
| What the most kinds add to the liquid's scripts over one kind, settled | 0.5 ms |
| Bodies standing in the water, with the most people wading | at least three in four |
| Gravity switching over the flooded floor, each way: the worst frame after over the mean frame before | 50 ms |
| The liquid's scripts a frame while it lifts or drops | 3 ms |
| GameObjects, meshes and materials after the last switch each way | none gained over the first |
| Wet tiles after the last clear | none |
| GameObjects, meshes and liquid meshes after the last cycle | none gained over cycle 1 |
| Managed memory over the churn, after the first 3 cycles | at most 0.25 MB a cycle |
| Errors | none, in any part |

These limits are first budgets, not targets from a design: a flood of hundreds of tiles is rare, but a few pools and
people wading through them are not.

### What it does not cover

- Only the host. A joining client does the client's half (Frame) without the server's step, and receives the tiles sent.
- Network cost is counted in tiles sent, not measured on the wire, and no remote client is connected.
- Liquid running into space: the station's rooms are shut, so no pool here spills over an edge.
- The dummies have no input: the script moves them and their procedural bodies step, so they track prints and stir, but
  they never run, slip or fall.
- GPU time is not separated: a frame's time includes it while the GPU is the slower side.

## Matter budget

`matter_perf.py` measures the server's side of the [matter model](../../Documents/architecture/2026-12_matter-model.md)
(Decisions 18 and 58): what the atmos and floor liquid ticks cost and allocate in a normal round, with 5,000 floor tiles
flooded in a room laid in space beside the station, and with that room's wall breached. It runs the player `procedural_perf.py build` makes, as a host playing a round:

```
python Testing/performance/matter_perf.py build
python Testing/performance/matter_perf.py run --gamescope
```

- `run` takes about 4 minutes and writes `Logs/perf/matter/<time>/` with `report.md`, `host.json`, the player's log and,
  in a development player, a 1.5 s Profiler capture after each sample (`matter_<sample>.raw`).
- `--gamescope` (Linux) runs the player in a headless gamescope, with no window on the desktop: the budget is the server's
  ticks, which the GPU doesn't change. Without it, leave the window visible.
- The development-only `MatterAudit` is off, as in a release server: its census of a 5,000-tile flood takes about 33 ms.
  `--audit` keeps it on; runs before phase 6's `gate` had it on.
- `--room` sets the room's side (71: 5,041 floor tiles); `--room 0` floods the station round the host instead, for
  Decision 58's station number. `--tiles`, `--litres`, `--warmup` and `--seconds` change the flood and the samples. `--release` gives tick times only.
- `report <folder>` rewrites the report from a folder's JSON.

### What it measures

The test script's `matter_output`, `matter_sample`, `matter_room`, `matter_flood` and `matter_breach` opcodes
(`MatterPerfAutomation`, `MatterPerfRoom`) run on the host.

- **normal:** 20 s of the round as it loads.
- **room:** `matter_room` lays a walled square of `TileWhite` floor on plenum, 6 tiles east of the station's last built
  tile, walls first and floor after in one frame, so every cell starts sealed with station air. It waits (at most 30 s)
  until atmos has no more active cells than before, give or take 2 % of the room. Not sampled.
- **flood:** the nearest 5,000 floor tiles round the room's centre take 30 L of water each, spread for 8 s, then 20 s are
  sampled. With `--room 0`, the nearest round the host (within 60 tiles): Firststation, the default `--station`, has
  1,558.
- **breach:** the middle of the room's far wall (the hull wall nearest the host, with `--room 0`) is cleared to space, as
  destruction does, and 20 s are sampled while the air and the flood run out.

Each sample gives the `atmos` and `liquids` `SimulationClock` channels' milliseconds a tick (p50, p95, max; from
`SimulationChannel.FireMs`, which every build has), the most active atmos cells and wet tiles, and the bytes a frame a tick
fired in allocated over a frame with no tick (the `GC Allocated In Frame` counter: development players only). The capture
names what allocates: look under the `SS3D.Clock.*` markers.

### Checks

The report lists each sample over Decision 58: the floor liquid's step at most 1 ms p95 a tick in the normal sample, 1.0 ms
with the room's flood and breach, 0.5 ms with a station flood (`--room 0`), and no bytes allocated a tick.
The matter model's phases 4–6 only hold a run to no worse than the last recorded one; its phase 7 makes the budgets
checks (Decision 59). The exchange and the reactions join the step in phases 5 and 6, within the other 1 ms of Decision
18's 2. Keep each recorded run's `report.md` numbers in the effort doc, so a later run has something to compare with.

### What it does not cover

- Only the host, which is also a client: its frames carry the client's drawing, but the ticks measured are the server's.
- Frames, and with them a tick's allocations, are shared by both channels when they fire together; the capture splits them.
- One flood of water: mixes, fire and phase changes are not in it yet.
- The room is bare floor: no doors, machines or pipes, and nobody stands in it.

## Delamination

`delam_perf.py` measures a supermatter delamination in a built player: the engine running hot, the blast's frame, the
demolition of the wreckage after it, and the station once that is over. It runs the player `procedural_perf.py build`
makes (`delam_perf.py build` is the same step), as a host playing an Extended round on Firststation, which has the
supermatter engine: about 8,000 spawned objects. A real station's load is the point:
the costs it found (FishNet despawns, underfloor reveals, cable and pipe rebuilds) grow with the station, and a test room
doesn't show them.

```
python Testing/performance/delam_perf.py build
python Testing/performance/delam_perf.py run
```

- `run` takes about 3 minutes and writes `Logs/perf/delam/<time>/` with `report.md`, `host.json` and the player's log.
  It exits non-zero when a check fails. Leave the window visible, as for the procedural run.
- `run --capture` also writes a Profiler capture of the blast, `delam.raw`, from 2 s before it until the demolition
  is over (development player). Recording slows those frames, so judge times from a run without it.
- `report <folder>` rewrites the report from a folder's JSON. `--release` gives frame times only.

There is only one crystal and its blast breaks the engine, so a run has one delamination; compare runs, not repeats.

In the Editor, `Testing/ui/validate.sh --steps mppm:delam-perf` runs the same opcodes with a second player watching
and writes `Logs/perf/delam/mppm.json`; `delam_perf.py report Logs/perf/delam --json mppm.json` reads it. Editor frames
are slower and noisier than a player's: compare them only with other Editor runs.

### What it measures

The test script's `delam_run` opcode (`DelamPerfAutomation`) runs on the host. The host's body is stood on open floor
24 tiles from the crystal (`--distance`), outside the blast's reach of about 20, facing it.

- **Quiet:** the engine as the map left it, 6 s of frames.
- **Hot:** the crystal's energy held at 6000 MeV (`--hot`), so it arcs every step, 6 s of frames.
- **The blast:** the crystal is held past the explosion point until its 15 s countdown runs out, and every frame is
  kept from 3 s before the blast until the demolition queue (`TileRemovalSchedule`) has been empty for 1 s. The blast
  frame is the one the crystal raised `Delaminated` in. The blast's yield is what the map's engine gas gives
  (`SupermatterDelamination.BlastYield`): about 270 on the map's N₂ engine, under the 600 of a plasma one.
- **After:** 6 s of frames once that is over, with the breach's wind still blowing.

The markers are `SS3D.Supermatter.Arcs`, `SS3D.Blast.Spread`, `SS3D.Blast.Crew`, `SS3D.Blast.Floors`,
`SS3D.Blast.Demolition`, `SS3D.Atmos.Sim` (the crystal ticks inside it, so it holds the blast too) and
`SS3D.Electricity.Tick`.

### Checks

| Check | Limit |
|---|---|
| The crystal delaminated | in the run |
| The blast frame | 150 ms |
| The worst frame while the demolition drains, over the mean frame before the blast | 50 ms |
| The demolition queue drained | within 3 s of the blast |
| Arcs a frame, running hot | 1 ms |
| Errors | none |

These are first budgets, set over the Editor's first runs (blast frame 119 ms, worst demolition frame 31 ms over),
not targets from a design.

### What it does not cover

- Only the host. `mppm:delam-perf` has a client watching, in the Editor; a player client's frames aren't measured.
- A plasma engine's 600-yield blast: the map runs N₂. Hold a plasma mix in the chamber to measure it.
- GPU time is not separated: a frame's time includes it while the GPU is the slower side.

## Busy round

`busy_round.py` looks for stutters: single frames an average over a quiet station hides. A dedicated server and a drawing
client play a scripted round on Firststation, with eight more clients in it (`--extra`), and every frame of both is recorded.
From the repository root:

```
python Testing/performance/busy_round.py build --release
python Testing/performance/busy_round.py run --release
python Testing/performance/busy_round.py report <results folder> <an earlier one to compare with>
```

- `build` makes the player in `../<repository folder>-perfbuild`, as above. Don't build while a run is going.
- `run` takes five to ten minutes and writes `Logs/perf/busy/<time>/`: `report.md`, the players' logs, and for the client
  and the server `*.frames.tsv` (every frame, with the player-loop phases of those over 20 ms) and `*.marks.tsv`.
- `--parts walk,bombs` runs only those parts, for a quick look: `walk`, `ui`, `build`, `bodies`, `fight`, `crowd`, `bombs`,
  `fire` and `again` (a second round, with the bomb where the first one was).
- `--capture bomb/1` adds a Profiler capture of that mark, `bomb-1.raw` (development player: leave out `--release`). It slows
  the frames it records. Keep to short marks: a whole `round-start/1` is 8 GB, more than the Editor can load.
- `--offscreen` draws into a headless gamescope (Linux), so the desktop stays usable and vsync doesn't hide anything.

### What it does

One thing at a time, each under its own mark: joining, round start, embarking, standing, two walks across the station by key
presses, lockers and bags opened and shut, a machine's panel, the menu and the map editor, walls built and taken down, a person
appearing, a gib, creatures, a spill, shooting, the other clients walking about and then in a gunfight around the watched one,
a bomb, a plasma fire, and round end. `round-start` is the station appearing, `round-begins` the bodies and the HUD. Most come
twice (`/1` and `/2`): slow only the first time is loading or setup, slow both times is what the thing costs.

### Reading it

- The worst frame of a mark says more than its average. Over 33 ms shows as a stutter; over 100 ms the game logs a hitch.
- A late client frame with its time in the network tick (`tick`) is work the server sent in one go: look at the server's
  frame just before it.
- One run's worst frame can be chance. Compare two runs of each build before believing a difference.

### What it does not cover

Real network delay (every client is on the same computer), more than about ten people, and what people do with their hands:
crafting, medicine, cooking. The bombs go off where the watched client stands, so their cost depends on the walk before them:
compare bombs by the position in the report's answers.
