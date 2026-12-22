> Parent map: [liquids.md](liquids.md)
> Status: partial
> Verified: 0fa3840a1 — 2026-12-21

# Liquids without gravity

## Overview

While the station has no gravity (`StationGravity.IsOn` false, [gravity](gravity.md)), floor liquid hovers over where it
lies, wobbling in place, and drops back when gravity returns ([plan](../../plans/zero-g-liquid.plan.md)). **It is a
look, not a simulation** (owner, 2026-12-21: "we dont need a lot of physics we can fake them with shader deforming").
On the server the liquid is on its tile as always: the same litres, ledger, drying, mopping, reactions and wire.

**The server holds it still.** `FloorLiquidSubSystem` sets `FloorLiquidTiles.Weightless`: nothing spreads, the surge is
skipped, wet tiles stay awake so they spread the moment gravity returns, and drains stop (`FloorDrain.ServerTiles` is
empty: this build's choice). Wind still drives it, and it still dries. A spill lands on the floor under it through `FloorLiquidMoves` as
with gravity, and is drawn hovering there.

**The client eases one number.** `FloorLiquidFloat`, held by `FloorLiquidRunner`, reads `StationGravity.IsOn` each frame
and eases `_LiquidFloat.x` from 0 (lying) to 1 (hovering): a spring that overshoots a little going up, a fall of about
half a second coming down. Nothing is sent for it.

**The shader does the rest**, on the pools' own meshes (`StationLiquid.shader`, `Liquid_Float`):

- **It is shaped by the thin mounds, never by the depth.** A tile holding over its film has a level on top of its mound, and
  that level's bank rises within a cell of the mesh. Cut, raised or lit by that bank, a big pool had square sides and small
  steps (owner: "Fix the edges", 2026-12-21). So `Liquid_Mound` gives the outline, and the vertices' `TEXCOORD6` carries the
  level without its bank (y, `Cell.Pooled`) and the mounds' lean without it (z, w). The level only makes the pool fatter
  (`_FloatFill`), a little higher, and uneven in broad lumps only: small ones would crease finer than the mesh's 9 cm cells.
  A flood hovers about half as thick as it was deep.
- **A full tile's thickness runs on below nothing past its rim** (`Liquid_FloatThickness`), where no pixel is drawn, so top
  and underside cross at the rim. Stopped at nothing, the rim gaped in teeth along the cells. A film does stop at nothing:
  its strands are finer than the cells, and turned inside out into shards.
- **Its edge is smoothed little, and only inward** (`coverage` in `LiquidFrag`): its sides can stand edge-on to the view, and
  smoothing over the depth's change there drew hairlines outside the outline.
- `Liquid_FloatDepth` breaks the pool up: warped, creeping noise swells and thins its depth, so a film stretches, necks,
  tears into holes and pinches off, and a deep pool stands uneven. The first version kept one even, rounded blob, and the
  owner saw "floating nuggets not liquids with droplets, specks" (2026-12-21).
- `Liquid_FloatThickness` swells that depth, fat in the middle and closed at the rim, `_FloatThickest` at most however
  deep it lay. It is then shaded as that deep, so a film gets deep liquid's murk, ripples, caustics and glints: its deep
  colour where it is fat, its thin one where it is drawn out. A film's gaps and a splat's spatter fade out.
- `Liquid_FloatWobble` rolls the surface; the pixels' normals follow it and the lumps. Each stretch bobs at its own
  height and beat. Hard-cut gleams lie on the slopes that face up and one way in the world.
- **What the floor holds stays down** (`FloorLiquidLook.Held`, the vertices' `TEXCOORD6` x): ice, and a stain 65 to 85%
  dry. A tile has one dryness, so fresh liquid on an old stain floats once there is enough of it.
- The same meshes are drawn three times while hovering: a shadow left on the floor, the underside, then the top
  (`_FloatLayer` 2, 1, 0). The extra two are copies of the liquid's material, drawn earlier in the queue.

**Drops and specks hang round it.** `FloorLiquidDroplets` gives each wet tile up to 22, more the more it holds and none on
what the floor holds, seeded by the tile so they're the same every time. They're laid out in one mesh of quads about 7 times a
second, 1600 at most. `StationLiquidDroplets.shader` shades each as a bead in its pool's colours and does all the moving
from the same `_LiquidFloat.x`: they leave the pool one after another, bob, squash and stretch, and fall back with it.
They hold no liquid.

**A new spill's splash floats.** `LiquidDrops.Glide` sends each drop to over the floor where it would have landed, at the
height the pools hover at, just fast enough that the air stops it there. The server pours at that same landing, so drops and
pool meet. They hang 1 to 2.4 seconds as the same beads (`_Particles` on the droplet shader, one colour each) and shrink
away. `LiquidDrops.Weigh`, called each frame by `FloorLiquidFloat`, switches their gravity, drag and wander, so drops in the
air hang when gravity goes and fall when it comes back. With gravity on they keep the splash's plain material.

With gravity on, `_LiquidFloat.x` is 0, and neither the extra layers nor the drops are drawn.

## Start here

- `FloorLiquidFloat.cs`: the easing, the shadow and underside layers, `Hover` (how high the liquid stands now)
- `Assets/Content/Resources/Simple Toon/Shaders/StationLiquid.shader`: `Liquid_Float*`, and `floating` in `LiquidFrag`
- `FloorLiquidDroplets.cs` + `StationLiquidDroplets.shader` + `LiquidDroplets.mat` (`FloorLiquidCatalog.DropletMaterial`)
- `LiquidDrops.cs`: `Glide` and `Weigh`, the splash without gravity
- `FloorLiquidMeshes.Draw`: draws the tiles' meshes as another layer, with taller bounds
- `FloorLiquidStepJob.cs`, `Weightless`: the floor holding still

## Extension points

- **Tuning the look:** the `_Float…` properties under "Hovering without gravity" on `FloorLiquid.mat` (height, bob, puff,
  thickest, fill, wobble, sway, edge, ragged, gleam, shadow, rim light), and `LiquidDroplets.mat` for the drops. The layers copy
  their material every frame, so it tunes live. How many drops, and how big: the constants in `FloorLiquidDroplets`.
- **Something drawn on the liquid:** add `FloorLiquidFloat.Hover` to its height, as `FloorLiquidFire` does for flames.

## Pitfalls

- **The mesh is a top surface only.** The underside is the same mesh drawn lower, not a closed volume. The two meet
  because both close to nothing at the edge depth; a look that keeps thickness at the rim would open a slit there.
- **Depth in the shader is two things while hovering.** `input.liquid.x` is the litres' depth until `swollen` replaces it,
  after the coverage is worked out. Put anything about the outline before that line.
- **`FloorLiquidTiles` and the `FloorLiquidSubSystem` partials are at the 900-line class cap.**
- **A particle's drag is a deceleration** (m/s²), not a share of its speed. `LiquidDrops.Glide` works out each drop's speed
  from that, so change the two together.
- **A particle's colour reaches the shader in linear**, though `LiquidDrops.ColourOf` gives it plain numbers.
  `StationLiquidDroplets.shader` turns it back before it uses it; without that, dark liquids come out grey.
- **Streams still arc down.** A tap's, a leak's and a body's stream (`LiquidStream`) is drawn under gravity either way.
- **The mesh's cells are 9 cm.** Fine shapes belong in the pixels' normals or in the drops; a fat, small pool shows the cells
  as facets on its sides, which is why it thins toward its rim.
- **Footprints and drips stay on the floor.** They are `FloorMarks`, a separate draw.
- **The underside is drawn lean, or it costs more than the rest.** It runs the liquid's fragment a second time. Whole,
  it was 3 of the 3.3 ms of GPU a frame that 514 hovering tiles added (2026-12-22, development build, RTX 5070 Ti laptop,
  2560×1600; the shadow was 0.3, the drops nothing). So the underside (`underside` in `LiquidFrag`) leaves out its
  ripples, the wobble's tilt, highlights, crests, and the floor bent through it with its caustics; and a fully lifted
  pool (`hovering`: a lift over 0.999, as a settled one is a hair under 1) leaves out a film's gaps and foam. Lying
  liquid takes none of those branches. Now 514 hovering tiles take 7.2 ms of GPU against 5.7 lying, and add 2.6 ms to
  the frame over a dry floor (budget 4 ms; 3.9 before, 2.1 lying). Look detail added to the fragment runs for the
  underside too unless it sits behind `!underside`. The scripts cost less than lying (0.39 against 0.57 ms), as nothing
  spreads; `FloorLiquidFloat.Draw` (shadow, underside and drops) is 0.3 ms of CPU.

## Tests

None yet. `Testing/performance/liquid_perf.py run --gravity off` measures it in a build, and every run switches gravity over
a flooded floor (`liquid_flip`): see [the perf runbook](../../../Testing/performance/README.md), Floor liquids.

## Depends on / Used by

Depends on [gravity](gravity.md) (`StationGravity`). Used by everything that puts liquid on the floor.

## Related docs

- [Plan](../../plans/zero-g-liquid.plan.md): the owner's picks, what was tried first, what's left
- [gravity.md](../../design/gravity.md) §2: the station without gravity
