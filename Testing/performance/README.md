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

## Delamination

`delam_perf.py` measures a supermatter delamination in a built player: the engine running hot, the blast's frame, the
demolition of the wreckage after it, and the station once that is over. It runs the player `procedural_perf.py build`
makes (`delam_perf.py build` is the same step), as a host playing an Extended round on `Firstation-supermatter`, the
committed engine map: Firststation with its engine, about 8,000 spawned objects. A real station's load is the point:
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
