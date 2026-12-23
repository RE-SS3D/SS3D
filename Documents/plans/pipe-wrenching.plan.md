---
name: Wrenching pipes loose and down
overview: A wrench takes a pipe out of the floor and puts it back in. Do it on a line under pressure and the gas throws you; do it on one past its rating and the pipe bursts in your hands (design/atmospherics.md §8)
todos:
  - id: pipe-items
    content: "A pipe item for every plain, painted and heat-exchange pipe, built by a recipe from the tile prefabs"
    status: completed
  - id: unwrench
    content: "A wrench takes an exposed pipe out in 2 s and gives its item back; a torn pipe gives a steel rod"
    status: completed
  - id: refit
    content: "A wrench fastens a pipe item lying on a tile in 2 s, with a reason when it can't"
    status: completed
  - id: pressure
    content: "Warning hiss and throw over 2 atm above the room; a line past its rating bursts the pipe instead"
    status: completed
  - id: checks
    content: "EditMode tests, one PlayMode scenario, mppm check, design, map and catalog sync, owner hand test"
    status: in_progress
isProject: false
---

# Wrenching pipes loose and down

Pipes are the one part of the station players can't take apart or put back. A pipe torn by overpressure can be welded, but nothing can be re-routed or sabotaged by hand. This plan adds the wrench, as in /tg/, and makes pressure the danger of using it. It builds part of catalog rows ATM5 and ENG10.

One PR to `develop`, after the bursting-pipes PR ([overpressure](../archive/plans/overpressure.plan.md), PR 2), whose `PipeFaults.Rupture` it calls.

## What a player gets

- Pry up the floor tile, put a wrench on the pipe, and after 2 s it comes loose as an item in its own type and colour. Surface pipes need no prying.
- Lay a pipe on bare plating, or on the floor for a surface pipe, and wrench it. After 2 s it is part of the line and has joined its neighbours.
- Wrench a pipe under pressure and it hisses loudly the moment you start. Stop, and nothing happened. Finish, and the gas throws you, further at higher pressure.
- Wrench a line that is past its rating and the pipe bursts: the whole line empties there.
- The safe way is to shut a valve and drain the line first.

## Decisions

The owner approved 1 to 5 on 2026-12-16. The rest are proposals made while writing this plan.

1. **The cut ends seal themselves.** Only the removed pipe's own gas escapes, as in /tg/ and SS14. Open ends would make every small repair empty the line.
2. **The welder fix for a torn pipe stays.** Wrenching the torn pipe out also works and gives scrap, not a usable pipe.
3. **New pipes wait for the RPD** (rapid pipe dispenser). Until then players can only move pipes that exist, so one lost to a hull breach can't be replaced.
4. **Pumps, valves, filters, meters, ports and manifolds wait too.** They carry settings, power and facings.
5. **Pressure has three steps:** up to 200 kPa above the room, up to the rating, and past it (table below).
6. **Scrap is one steel rod.** We have no scrap item.
7. **The heat-exchange junction waits with the devices:** its facing decides which end is which.
8. **Fitting takes 2 s,** where /tg/'s is instant, to match taking it out and bolting furniture (`construction.md` §2).
9. **A pipe in a wall or under a door can't be wrenched,** nor can one be fitted there.

## References

| | /tg/ | SS14 | SS3D |
|---|---|---|---|
| Take out | Wrench, 2 s (instant when empty) | Wrench | 2 s |
| What you get | Pipe fitting with its colour and layer | The same pipe, loose | Pipe item of its type |
| Fit | Wrench the fitting on its tile, instant | Wrench | 2 s |
| Pressure limit | 2 atm above the room (202.65 kPa) | Same | Same |
| Over it | Warning at the start; thrown `pressure / 250` tiles on finishing | Warning, 2 s longer, no throw | Warning; thrown, up to a cap |
| Gas that escapes | The removed pipe's share | Same | Same, already built |

/tg/: `code/modules/atmospherics/machinery/atmosmachinery.dm` (`wrench_act`, `unsafe_pressure_release`, `on_deconstruction`) and `code/game/machinery/pipe/construction.dm` (`/obj/item/pipe/wrench_act`). SS14: `AtmosUnsafeUnanchorSystem.cs`.

## How it works

**Items.** One stackable item per pipe type: Supply, Mixed, Waste, Surface, seven paints and heat exchange, so twelve. They follow the floor tiles: a list like `ConstructionFloorTiles.Kinds` maps tile to item, a recipe like `FloorTileItemRecipe` builds them from each pipe's straight mesh, and a coverage test fails for a pipe in neither the list nor the list of exceptions. The meshes exist, so no art is needed.

**Taking out.** A `PipeWrench` component beside `PipeRepair` on the pipe prefabs offers the step, modelled on `CanisterPortFastener`. The pipe is only clickable once uncovered, which the floor cover already handles. On finishing it removes the tile object and gives the item through `ConstructionApply.GiveReturns`. The registry then rebuilds the line and puts the removed pipe's share of gas in the tile through the ledger.

**Fitting.** The wrench acts on a pipe item lying on the ground and fits it to the tile it lies on. It needs plating, no pipe or device already on that layer, no wall or door, and no floor tile over an underfloor pipe. Otherwise it refuses with the reason. Placing goes through `TryPlaceTile`, so connections and the line update as they do in the map editor. No ghost in this version.

**Pressure.** Line pressure minus room pressure decides. It is read at the start for the warning and again at the end for the result, because the line can change in between.

| Above the room | At the start | On finishing |
|---|---|---|
| Up to 202.65 kPa | – | Comes loose |
| Above that | Loud hiss and a message to the player | Comes loose; the player is knocked down and thrown away from the pipe |
| Line over 9,000 kPa | The same, on top of the creaking | `PipeFaults.Rupture`: the pipe stays in as an open end, the floor tile rule applies, the player is thrown |

The throw is `Ragdoll.ServerApplyBlast`. Its speed grows with pressure and is capped, because /tg/'s rule gives 18 tiles at a pump's 4,500 kPa. Aim for about 1 m at 250 kPa and 6 m at the cap, set by measuring.

A torn pipe is an open end, so its line is near room pressure or still pouring. The same table applies while it pours, except that it can't burst twice.

## Risks

- **Thrown twice.** The removed pipe's gas lands in one tile: 4,500 kPa in a 0.5 m³ pipe adds about 900 kPa to it, and the wind from that may already knock people down. Measure the wind alone first, then add only what is missing.
- **Pipes side by side always join.** A refitted pipe connects to every neighbour on its layer, so an unlucky one can link two lines of the same layer. The map editor has the same rule; /tg/ avoids it with fixed pipe directions. Watch for it in the hand test.
- **Easy sabotage.** Anyone with a wrench can cut a room's air. That matches /tg/, and the hiss, the missing floor tile and the gap give it away.
- **Duplicated pipes or gas.** Two players finishing on the same pipe must yield one item. The step re-checks the pipe when it ends.
- **`DefaultPrefabObjects.asset`** changes with twelve new network prefabs, and the working tree already holds someone else's edits to it. Sort those out before building the items.

## Verification

- **EditMode:** every pipe has an item and back; taking one out of a line conserves gas and leaves two sealed lines; fitting it rejoins them; each refusal; the three pressure steps, including a pressure that changes mid-step; a torn pipe gives a rod.
- **PlayMode, one scenario:** pry the tile, wrench a pipe out of a pressurised line and get thrown, lay it back, wrench it down, and the line is whole.
- **Networked:** a remote client takes out and refits a pipe, sees the line change shape and is thrown on its own screen. Check the first run before the hand test, since the thrown player is the one who predicts.
- **Owner hand test:** the warning leaves time to stop, the throw feels earned, and refitting is easy to aim.

## Built

On `feature/pipe-wrenching`, 2026-12-19. EditMode: `PipeWrenchRulesTests`, `PipeItemsTests`, `PipeWrenchPressureTests`. PlayMode: `PipeWrenchScenarios`, a pipe out of a 1,500 kPa line under the floor and back in; the throw measured 2.8 m there, on the curve the plan aims for, so the speeds stand until the hand test. The scenario pries the floor tile through `ConstructionService`, not the crowbar's interaction, which construction's own tests cover. Not yet: the mppm check and the owner's hand test. The burst on finishing is held by the rules test only; `PipeFaults.Rupture` itself is covered by `AtmosDeviceScenarios`.

## Docs

- `design/atmospherics.md` §8: taking out and fitting, the pressure rule, both ways to fix a torn pipe. `design/construction.md` §2: the wrench row.
- `architecture/systems/atmospherics.md`.
- Catalog: ATM5 and ENG10 become partial, then regenerate the roadmap and wishlist.

## Out of scope

The RPD, devices and the junction (next plan), cutting pipes with other tools, disposal pipes, painting pipes by hand, and cables (ENG5).
