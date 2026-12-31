# Milestones

What the game is growing towards, and **what to focus on next**. Conventions: [Documents/SKILL.md](../SKILL.md) (Milestones section). What is designed and built, system by system, is in [architecture/INDEX.md](../architecture/INDEX.md); structural risk is in [TECH_DEBT.md](../architecture/TECH_DEBT.md).

## North star

A 3D Space Station 13. Every gate names the [vision](../design/vision.md) pillars it advances; the enabler gate serves the others.

## How the gates are cut

A gate is **something a round offers its players**, not a job and not an event. Four gameplay gates cover the pillars, and work on them runs side by side: none waits for another, though single slices do. Jobs cut across all four, so they have no gates. How far each job is, is in the [roadmap's Jobs table](../../ROADMAP.md#jobs).

Regular public playtests try out whatever the latest release holds. They are how we find out what to fix, not something a gate aims for ([playing-together.md](playing-together.md)).

## Current focus

- **[A working station](working-station.md)** is where most recent work went: gas, liquids, chemistry, fire, the engine, tools. The gap that hurts a round most is W3: a broken APC can't be repaired.
- **[The story of a round](round-story.md)** is the largest hole. There is no hidden antagonist, nobody can be cuffed, and only a nuke, the operatives' death or the clock ends a round. R3 and R4 (traitor and arrest) come first and need each other, then R5 (evacuation).
- **[Crew life](crew-life.md)**: L4 (a Cargo Technician who can join, and exports) and L5 (the Janitor) finish the first jobs.
- **[Bodies and senses](bodies-and-senses.md)**: polish what's there (B4 magazines and a flash, B9 fog-of-war cost, B10 animation).
- **[The station AI](station-ai.md)**, beside the rest: A1 (it talks), A2 (it works the doors) and A5 (it sees through cameras) are built and need their first run in Unity. It doesn't displace the traitor.
- **[Playing together](playing-together.md)**: T4, smooth sessions for everyone.

When two candidates are equal, prefer the pillar recent work hasn't touched ([vision.md](../design/vision.md) §4). Today that is pillar 3, hidden antagonists.

## Gates

| Gate | Status | Pillars | Depends on | Doc |
|------|--------|---------|------------|-----|
| A working station | in-progress | 2, 5 | — | [working-station.md](working-station.md) |
| Bodies and senses | in-progress | 6, 5 | — | [bodies-and-senses.md](bodies-and-senses.md) |
| Crew life | in-progress | 1 | — | [crew-life.md](crew-life.md) |
| The story of a round | in-progress | 3, 4 | — | [round-story.md](round-story.md) |
| The station AI | planned | 1, 2, 3 | — | [station-ai.md](station-ai.md) |
| Playing together | in-progress | enabler for the four above | — | [playing-together.md](playing-together.md) |

### Beyond these

No docs or slices yet: science and research, cyborgs, virology, the full antagonist roster, shuttles that fly, and the full ensemble of jobs on a large map with 30 or more players.

## How to use

1. Open this hub for the current focus, then the gate doc for its dependency tree and slices.
2. Follow a slice's links into design, architecture efforts or plans for the HOW. It isn't restated here.
3. Picking work without an owner brief: `python3 Tools/generate_roadmap.py --open` lists the open catalog rows by gate and slice, then those no slice names. Take a `must` row from a slice in focus.
4. The catalogs say what players expect to be able to do, with /tg/station as the default gameplay spec, and hold the conflicts the owner still has to decide: [expected-content.md](expected-content.md) (every round, and Nuke Ops) and [expected-content-station.md](expected-content-station.md) (the jobs).
5. Art: what the game still needs modelled, in order, is the generated [art wishlist](../art-wishlist.md).
6. When work ships, run `update-system-docs`, so that rows, slices and this hub's focus stay accurate.
