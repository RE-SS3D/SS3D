> Goal: A station AI that the crew talks to, relies on, argues with and can cut off
> Status: in-progress
> Depends on: —
> Current focus: A1, A2, A3 and A5 — a round with several people
> Roadmap: The station AI — A voice that hears the radio, works the doors and answers to its laws
> Pillars: 1, 2, 3 — [vision.md](../design/vision.md) §2

# The station AI

## Playable definition

**Done when** a crew on an official map can play this out, with nobody told what to say:

1. A doctor asks the AI on Medical to open Medical Storage, and it opens and says so.
2. An assistant with no reason asks for the same door and is turned down, in character.
3. A room catches fire, and the AI warns the people near it unasked.
4. Someone cuts a door's AI wire, and the AI says it can't work that door.
5. Someone at a door says "AI, open this door", and it opens the right one. With the camera cut, it has to ask which.
6. Someone cuts the AI's power. It slows, then goes silent, and the station manages without it.

## Dependency tree

```mermaid
flowchart TD
  finish[A0_A_round_with_the_AI]
  talk[A1_It_talks]
  act[A2_It_works_the_doors]
  core[A3_Its_core]
  cast[A4_Characters_and_admin_window]
  see[A5_It_sees_through_cameras]
  finish --> act & see & core & cast
  see --> act
  act --> talk
  core --> act
  cast --> talk
```

## Slices

| Id | Name | Status | Rows | Links | Player view |
|----|------|--------|------|-------|-------------|
| A1 | **It talks**: done when a question on Medical gets an answer in character on Medical, and a lost connection is announced | partial — built and played alone on Firststation against the real service; left: a round with several people | — | [effort](../architecture/2026-12_station-ai.md) Phase 1; [station-ai](../architecture/systems/station-ai.md) | Say "AI" on the radio and it answers you |
| A2 | **It works the doors**: done when it opens, bolts and refuses by its laws, and a cut AI wire takes a door from it | partial — built and played alone on Firststation against the real service; left: a round with several people | — | [effort](../architecture/2026-12_station-ai.md) Phase 2; [ai-cyborgs](../design/ai-cyborgs.md) §3 | Ask it for a door, talk it into one, or cut it off from one; it warns you of danger |
| A5 | **It sees through cameras**: done when it knows which door you stand by, and a cut camera takes that away | partial — built and played alone on Firststation against the real service; left: a round with several people | — | [effort](../architecture/2026-12_station-ai.md) Phase 2b; [ai-cyborgs](../design/ai-cyborgs.md) §3, §5 | Say "open this door" and it knows which; cut a camera to do something unseen |
| A3 | **Its core**: done when cutting its power silences it | partial — built and played on Firststation; left: classic-ministation's room, turrets | — | [effort](../architecture/2026-12_station-ai.md) Phase 3; [ai-cyborgs](../design/ai-cyborgs.md) §2, §5 | Find its room, talk to it there, protect it or pull its plug |
| A4 | **Characters and the admin's window**: done when each round draws one of several characters, and an admin can see its reasons | pending | — | [effort](../architecture/2026-12_station-ai.md) Phase 4; [ai-cyborgs](../design/ai-cyborgs.md) §10 | A different AI from round to round |
| A0 | **A round with the AI** | pending | — | depends A2, A3, A4, A5 | Finish line: most players say it made the round better, and people still talk to it in the third |

## Explicitly deferred

- Screens where players watch the cameras, law modules a player can swap, cyborgs and a player as the AI ([ai-cyborgs.md](../design/ai-cyborgs.md), Later pass).
- An event director run by a model.

## Maintenance

When work ships, run `update-system-docs`: update the slice, the header **Current focus** and, if the focus moved, [INDEX.md](INDEX.md). Then run `python3 Tools/generate_roadmap.py`.
