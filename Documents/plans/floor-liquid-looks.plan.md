---
name: Floor liquid looks
overview: Give each floor liquid besides water and vomit a look of its own, so a player knows it from across a room without examining it
todos:
  - id: sheet
    content: "A look sheet: every floor liquid as a small splash, a pool, half dried and dried, from the camera's turn and again turned 90° (the two must look alike): the player test step liquid_looks (LiquidLookAutomation), shot from the screen"
    status: completed
  - id: traits
    content: "FloorLiquidTraits: sheen, fizz, spatter, ring, streaks and cohesion (0 to 1 each), blended by FloorLiquidLook as gloss and lumps are, and carried to the shader in one more half4 and a half2 a vertex; DriesDarker for blood's near-black stain, on the colour alone"
    status: completed
  - id: shader
    content: "StationLiquid.shader, all from world position, depth, run, dryness and time, none from the view: rainbow swirls from a world-space film-thickness noise (sheen), bubbles that pop and go flat as it dries (fizz), droplets past the edge (spatter), a darker rim round a paler middle as it dries (ring), no film break-up (cohesion)"
    status: completed
  - id: tune
    content: "Tune the seven reagents' floor traits and colours (table below), each checked on the sheet against its neighbours"
    status: completed
  - id: perf
    content: "liquid_perf.py run: the liquid stays within its budgets with the new vertex data (every check passed: 1.4 ms at 514 tiles, was 1.0, budget 2; 2026-12-12)"
    status: completed
  - id: docs
    content: "cleaning.md §2 liquids table, liquids.md (traits, shader), the plan archived once the owner has seen it in game"
    status: in_progress
isProject: false
---

# Floor liquid looks

Water and vomit read as what they are (owner, 2026-12-12: "water and vomit are good but the rest needs to be more unique").
The other seven differ only in colour, shine and, for feces, lumps. Oil, cola and feces are all dark brown to black, and
fuel and urine are both see-through yellow. Every liquid is drawn with the one material from the traits on its reagent
(`FloorLiquidTraits` → `FloorLiquidLook` → the vertex → `StationLiquid.shader`). A new look is a new trait the shader
reads, so a mix still blends them by how much of each lies there.

**Nothing new depends on the camera.** The camera looks down on the station and can turn 90° in a snap, and a look
that follows the view jumps with it (owner, 2026-12-12). Every new look is drawn from where it lies in the world, how
deep it is, how it runs, how dry it is and the time: no rim lighting, no rainbow at grazing angles, no highlight that
moves with the eye. The shine lights already give (gloss) stays as it is.

## /tg/ reference

From the sprite sheet of /tg/'s floor liquids (`icons/effects/blood.dmi`, `effects.dmi`, `water.dmi`):

| Liquid | /tg/ |
|---|---|
| Blood | Red spatter with droplets flung past it; dries to near black (#2D0000) |
| Oil | A greyish film (the fuel pool); motor oil is dark grey spatter |
| Welding fuel | The same fuel pool, a faint translucent brown film |
| Space lube | The wet floor overlay, the same as water: nothing marks it as lube |
| Urine, feces | Not in /tg/ |
| Soda | Drinks don't wet floors in /tg/ |

/tg/ marks only blood and vomit; the rest are faint films. These looks are SS3D's own, kept cartoony and restrained.

## What each looks like

| Liquid | Now | Proposed | New traits |
|---|---|---|---|
| Blood | Opaque dark red, satin | Droplets flung a hand past a fresh splash; as it dries, the rim darkens first, then all of it goes near black and matte | spatter, ring |
| Oil | Near black, glossy | Rainbow swirls in it, as oil on a wet floor, drifting slowly the way it runs and the same from any side; thick and slow | sheen (strong) |
| Welding fuel | Amber, see-through | Paler and clearer than now, with faint rainbow swirls only at its thin edge; oil differs by colour, urine by the fringe | sheen (faint, edge only) |
| Space lube | Pale cyan, glossy | One unbroken sheet that never breaks into patches as water does, with long soft streaks of lighter cyan through it as if smeared: it looks slicker than water | cohesion, streaks |
| Urine | Yellow, see-through | Lemon yellow, clearer than fuel, a fine froth at the edge when fresh that goes in seconds; dries to a yellow ring | fizz (edge, short), ring |
| Feces | Dark brown, lumpy | Lighter brown smear with darker lumps standing in it, matte; dries crusty | lumps tuned, gloss down |
| Space Cola | Dark brown, glossy | Small bubbles popping on it for the first half minute, then flat; dries to a sticky ring | fizz, ring |

Fizz and froth fade with the tile's dryness, which every client already has, so they need no new network data: a fresh
spill fizzes, an old one doesn't. Spatter, sheen, streaks and the ring are drawn per pixel from what the vertex carries,
like the lumps; none is a particle or a light. The sheen's colours come from a noise field of film thickness in world
space, run through the rainbow a thin film shows, so they stay put when the camera turns.

## Questions for the owner

Answered (owner, 2026-12-12, "Yes, build them"): all four as recommended.

1. **Oil's rainbow swirls** (real oil on a wet floor, fixed in the world): yes, or keep oil a plain glossy black?
   Recommended: yes, it is the one thing that tells oil from cola and feces at a glance.
2. **Bubbles on cola and fresh urine**: small, popping, gone in half a minute. Within "snappy and restrained", or no
   moving surface detail? Recommended: yes, small and short; without them cola is a dark stain like the others.
3. **Lube's colour**: /tg/'s lube reagent is cyan (#009CA8), which ours follows. Keep it, or go pink so it can't be
   mistaken for water? Recommended: keep cyan, and let the unbroken sheet and its streaks tell it from water.
4. **Blood drying black**: /tg/ dries it to near black. Ours goes darker and dull; go all the way? Recommended: yes,
   with the rim first, so an old stain reads as old.

## Cost

One more half4 and half2 a vertex (12 bytes, 144 vertices a tile mesh) and a few noise lookups a pixel where the trait is
non-zero. The liquid takes 1.0 ms a frame at 514 flooded tiles against a 2 ms budget (2026-12-12); the perf run checks
it after the shader step.
