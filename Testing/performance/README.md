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
