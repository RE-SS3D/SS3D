> Goal: A 3D body that feels good to move, fight and get hurt in, and senses that keep SS13's secrets: you know only what you can see and hear
> Status: in-progress
> Depends on: —
> Current focus: B4 fighting — spare magazines and a flash; B9 sight — the cost of the fog of war on a large map
> Roadmap: Bodies and senses — Move, fight, carry and get hurt as a physical body, and know only what you can see and hear
> Pillars: 6, 5 — [vision.md](../design/vision.md) §2

# Bodies and senses

## Playable definition

**Done when** two crew members and a wounded third can play this out on an official map, each on their own client, with nothing that looks or answers wrong:

1. A sprint reaches 90% speed in about 0.36 s and stops in about 0.25 s, and the body leans into both.
2. In a firefight, about half an M4 magazine downs an unarmored body. It goes down in stages: hurt, Downed and crawling, critical, dead.
3. The third player drags the body out, and it follows like a weight.
4. A doctor scans, treats and defibrillates it back to its feet.
5. Someone behind a wall or a closed door sees none of it, and hears it muffled.

## Dependency tree

```mermaid
flowchart TD
  finish[B0_A_fight_and_a_rescue]
  move[B1_Moving]
  hands[B2_Hands_and_storage]
  drag[B3_Dragging_and_shoving]
  fight[B4_Fighting]
  wounds[B5_Wounds_and_dying]
  strip[B6_Searching_someone]
  talk[B7_Talking_and_signs]
  suits[B8_Suits_and_vacuum]
  sight[B9_Fog_of_war]
  feel[B10_Animation]
  finish --> move & drag & fight & wounds & sight & feel
  drag --> move
  fight --> hands & wounds
  strip --> hands
  suits --> move
  talk --> sight
  feel --> move
```

## Slices

| Id | Name | Status | Rows | Links | Player view |
|----|------|--------|------|-------|-------------|
| B1 | **Moving** | partial — left: beds you can lie on, climbing onto crates | U1, U21, U22, U23, U31, U45 | [player-control](../architecture/systems/player-control.md); [entities](../architecture/systems/entities.md); [sitting](../plans/sitting.plan.md); [climbing](../plans/climbing.plan.md) | Walk, run, crawl, sit, climb onto tables, and push off and drift in zero-g |
| B2 | **Hands and storage** | shipped | U2, U3, U4, U12, U19, U20, U29, U30, U48, U49, U50, U52 | [inventory](../architecture/systems/inventory.md); [interactions-framework](../architecture/systems/interactions-framework.md) | Pick up, use, throw, wear and stow things in bags, lockers and crates |
| B3 | **Dragging and shoving** | partial — left: the grab's, the fire roll's and the lockers' check with a second client, and the rest of what a shove does | U7, U33, U34, U35, U47, DOC5, CGO7, AST9 | [dragging](../architecture/systems/dragging.md); [main-hud.md](../design/main-hud.md) §7; [grab](../plans/grab.plan.md) | Pull bodies, crates and furniture, and shove people into walls (breaking free is by walking off) |
| B4 | **Fighting** | partial — left: spare magazines, a flash, a disabler, an armory; the owner's hand test of the stun baton | U6, N2, C5, C6, C8, C9, C10, SEC2, SEC8, SEC9, SEC11 | [combat](../architecture/systems/combat.md); [combat.md](../design/combat.md) | Shoot, swing and stun, with armor and limbs that matter (no spare magazines yet) |
| B5 | **Wounds and dying** | shipped | U24, C16, C17, C18, C19, DOC1, DOC2, DOC3, DOC4, DOC6 | [health](../architecture/systems/health.md); [health.md](../design/health.md) | Bleed, break bones, go into shock and die, unless someone treats you in time |
| B6 | **Searching someone** | shipped | U8, U9, SEC5 | [inventory](../architecture/systems/inventory.md) | Take things off a body, or put them on it |
| B7 | **Talking and signs** | partial — left: the emotes' check with a second client | U5, U13, U14, U15, U38, U39, U53, SEC12 | [chat-audio-screens](../architecture/systems/chat-audio-screens.md); [examine](../architecture/systems/examine.md); [emotes](../plans/emotes.plan.md) | Whisper, shout, talk on the radio, wave, salute or cough, point at things, and read who someone is from their ID |
| B8 | **Suits and vacuum** | partial — left: a jetpack, and suits for the crew placed on the maps | U16, N16, N17, ENG12, PAR4 | [atmospherics](../architecture/systems/atmospherics.md); [armor.md](../design/armor.md) | Seal a suit, breathe from a tank and walk the hull in magboots |
| B9 | **Fog of war**: done when stepping a tile on a MetaStation-sized map costs under 0.5 ms (`Vision.Rooms`) | partial — it hides what you can't see; a tile step on a large map last measured 1–2 ms | — | [fov](../architecture/systems/fov.md); [fov.md](../design/fov.md) | You see only what your character sees; the rest is black |
| B10 | **Animation and hit feedback**: done when aiming holds up close and at the floor, and a hit, a stagger and a knockdown read at a glance | partial — procedural poses, holding and dragging are in; left: those two, crawl and groan clips, drag gaits for heavy things | — | [entities-procedural-poses](../architecture/systems/entities-procedural-poses.md); [2026-11_procedural-humanoid-animation.md](../architecture/2026-11_procedural-humanoid-animation.md) | Bodies hold, aim, drag and fall believably (rough up close) |
| B0 | **A fight and a rescue** | pending | — | depends B1, B3–B5, B9, B10 | Finish line: a firefight, a drag to safety and a save, all of it readable and all of it hidden from those who can't see it |

## Explicitly deferred

- Client prediction beyond movement.
- Frag grenades and energy weapons beyond the disabler ([combat.md](../design/combat.md) §11).
- Painkillers and stimulants as medicine: chemistry, [working-station.md](working-station.md) W10.
- Cloning is dropped, following /tg/.

## Maintenance

When work ships, run `update-system-docs`: update the **SS3D** cell of the rows it delivers in the catalog, then the status of the slice that names them here, the header **Current focus**, and [INDEX.md](INDEX.md) if the focus moved. Then run `python3 Tools/generate_roadmap.py`; it fails when a slice and its rows disagree. A new player ability is a catalog row first, and a slice here names it. Bugs are GitHub Issues.
