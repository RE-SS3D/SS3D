---
name: Zero-G liquid
overview: "With gravity off, floor liquid hovers over its tile, stretching and wobbling among loose drops, faked by the floor liquid's own shader. The first build, physical globules, was tried and deleted"
todos:
  - id: still
    content: "Gravity off: FloorLiquidStepJob.Weightless keeps wet tiles from spreading and awake, the subsystem skips the surge, and drains stop"
    status: completed
  - id: hover
    content: "The hovering look: FloorLiquidFloat eases one number, StationLiquid.shader lifts, stretches and wobbles the pools' own meshes, with a shadow and an underside; ice and dried stains stay down"
    status: completed
  - id: drops
    content: "FloorLiquidDroplets hangs drops and specks round each pool, moved by StationLiquidDroplets.shader"
    status: completed
  - id: globules
    content: "Physical globules (raymarched metaballs with a server step, their own ledger site and RPCs) and the zgliquid look prototype: built, then dropped for hovering and deleted, 2026-12-21"
    status: cancelled
  - id: design
    content: "What it does, in design/gravity.md §2"
    status: completed
  - id: splash
    content: "A new spill's splash (LiquidDrops) glides to where its pool hovers, hangs there as beads and is gone; it falls if gravity comes back"
    status: completed
  - id: edges
    content: "Big pools' square, stepped sides: the hovering shape comes from the mounds and the level without its bank, and the rim closes"
    status: completed
  - id: tests
    content: "Tests: weightless tiles hold still and spread again, drains stop (both written, 2026-12-23); FloorLiquidLook.Held and LiquidDrops.Glide ending over the floor (not written)"
    status: pending
  - id: checks
    content: "What is still unchecked: the list under 'Still to check'"
    status: pending
isProject: false
---

# Zero-G liquid

With the gravity generator off, a spill has nowhere to fall. /tg/ has nothing to copy: its puddles never check gravity
and land on the floor either way. SS3D's liquid lives only on floor tiles, so this is new, and it's cartoony like the
float bob ([gravity.md](../design/gravity.md) §2).

## Hovering (2026-12-21)

The owner tried the globules (below) and wasn't sure of them: "can we try something that fits the existing liquid rendering
system? we can have some faked stasis liquid that just floats a bit instead of being super interactable, using more of the
existing deep liquid shader stuff. we dont need a lot of physics we can fake them with shader deforming".

So weightless liquid stays floor liquid. A pool holds still on its tile, and the shader lifts it about half a metre,
stretches it into lumps, necks and holes, wobbles it and leaves a shadow on the floor. Drops and specks hang round it. Water
turns glassy with ripples and glints, blood stays solid. When gravity returns it all drops back into the same puddle in
about half a second. Ice and dried stains stay down.

The first version was one even, rounded blob a pool, and read as solid: "this works but the liquids are too uniform, they
look like floating nuggets not liquids with droplets, specks" (owner, 2026-12-21). The stretching, the uneven thickness, the
gleams and the drops answer that. How it's built: [liquids-zero-g](../architecture/systems/liquids-zero-g.md).

A new spill's splash floats too (owner: "Float the splash", 2026-12-21). Its drops fly out, slow down over the spot the pool
hovers at, hang a second or two as glossy beads and shrink away; if gravity comes back first, they fall. With gravity on the
splash is as it was.

Drains stop while gravity is off, as nothing runs down one. That is this build's choice, not the owner's.

Checked in classic-ministation with water (2 L and 8 L), blood, vomit, oil and a dried stain, up close and from about the
game camera's height, through gravity going and coming back: 0 matter-audit errors, 0 exceptions. With 6 L spilled in
view, an Editor frame took 18.4 to 18.5 ms with gravity and 17.5 to 20.5 ms without: no clear difference, and not a build.

Big pools had square, stepped sides (owner: "Fix the edges", 2026-12-21). They're rounded now, and the owner has seen it:
"this looks good". Checked with 0.6, 2.5, 3.5, 6 and 26 L of blood, oil and water, from above and the side, against a wall,
and through gravity coming back: 0 audit errors, 0 exceptions.

## Still to check

- **Two tests** (todo `tests`): `FloorLiquidLook.Held`, and `LiquidDrops.Glide` ending over the floor.
- **Frame cost on a slower GPU.** Measured in a development build on 2026-12-22 (`liquid_perf.py`, RTX 5070 Ti laptop
  at 2560×1600): no errors, leaks or hitches, and the scripts cost less than lying liquid. The GPU pays, mostly for the
  underside, which was then drawn leaner with no change to the look sheets (`looks --gravity off`): 514 hovering tiles
  now add 2.6 ms to the frame over a dry floor (budget 4 ms; 3.9 before, 2.1 lying). Not yet run on a weaker GPU or a
  release build, and the underside's rim not yet seen from low at the side.
- **Raised flames on hovering fuel.** The code raises them (`FloorLiquidFire`), but nobody has seen it in play.
- **A second player.** Every look so far was in the Editor's Quickplay, never on another client.
- **A film's thin necks up close.** For a moment, as a small pool stretches, they can look angular: they're finer than the
  mesh's cells.
- **Taps and leaks** still pour in an arc with gravity off. Not done, and not asked for.

## What was tried first: globules (2026-12-20, deleted 2026-12-21)

A weightless spill became physical globules: drawn as raymarched metaballs, stepped on the server, moved by the wind,
merging, splitting, shoved by bodies, rising to rest under the ceiling, and landing as floor liquid when gravity returned.
Each was a ledger site of its own, and changes went out by RPC. It worked and passed the matter audit. The owner chose the
hovering look over it ("Keep it, delete globules", 2026-12-21).

Against the globules, hovering liquid doesn't drift, rise, or get pushed by bodies, and a spill appears over the floor
under it, not where it left the mug. In return there is no network traffic, no ledger site, no server step, and one look for
liquid with gravity and without.
