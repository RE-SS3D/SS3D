> Code paths: Assets/Scripts/SS3D/Systems/Cleaning/, Assets/Scripts/SS3D/Systems/Entities/Humanoid/SlipLaunch.cs
> Entry points: Slippery, SlipLaunch.ServerSlip, BananaPrefabSetup
> Status: stub
> Verified: 82e2ec1b0 — 2026-12-07

# Cleaning and slipping

## Overview

Slippery items and the slip they cause ([cleaning.md](../../design/cleaning.md) §3). Only the banana peel exists: mess, mopping, wet floors, galoshes and the janitorial cart are not built.

`Slippery` sits on an item. On the server it checks every standing body in `BodySoftContact.Bodies` each frame. A body whose feet come within reach of the item while it lies loose (no `Item.Container`) has **stepped on** it. If the body's server step velocity is at least a slow walk, `SlipLaunch.ServerSlip` floors it, and the item squishes on every peer, plays /tg/'s `Slip` (a careful step plays a soft `Splat`), skids away and narrates `action.slipped_on`. The skid is frictionless with linear damping (so it goes about `speed / damping` metres on any floor), ignores the slipper's own colliders so the falling body can't catch it, and stops dead when the item's friction comes back below `StopSpeed`. While it skids it slips nobody (`Slippery.Slips`'s `skidding`): bodies don't collide with items, so the skid would otherwise run under people who never walked onto it. A body it passes under still squishes it. A body has to step off before it can slip on the same item again. `SlipLaunch` picks a random `SlipStyle` (strength with a rare huge roll, a veer of the feet, a sideways roll, the flip's speed, 2.1–2.9 s down), calls the ragdoll's own `ServerKnockdown` (which applies `KnockdownPush`'s carried movement first), then throws the bones (legs forward and up, head back, a backward spin on the hips, random flailing above the hips). That works because the server runs the ragdoll physics and floors the body synchronously. Clients see the result through the body timeline's pose. `SquishVisual` squashes the item's `Visual` child on clients. The networked root and its collider never change.

## Start here

- `Systems/Cleaning/Slippery.cs` — stepping on, the slip decision, the squish RPC, the skid, sound and action line
- `Systems/Cleaning/SquishVisual.cs` — the client squash-and-stretch on a visual child, with the bottom held on the floor
- `Systems/Entities/Humanoid/SlipLaunch.cs` — `CanSlip`, `ServerSlip`, `PickStyle`, the feet-first launch numbers and their random ranges
- `Systems/Inventory/Containers/Editor/BananaPrefabSetup.cs` — builds `Banana` and `BananaPeel` from `Tools/export_item_meshes.py` output, on **SS3D → Inventory → Run Content Prefab Recipes**

(Paths under `Assets/Scripts/SS3D/`.)

## Extension points

- **Another slippery item** (soap, lube): add `Slippery` and `SquishVisual` the way `BananaPrefabSetup.WireSlippery` does, with the mesh on a `Visual` child. Tune `_reach` and `_minSlipSpeed` per prefab.
- **A wet floor** (JAN8) will need its own trigger (a tile state, not an item), but it should reuse `SlipLaunch.ServerSlip`. Its walk-is-safe rule belongs in the caller, not in `SlipLaunch`.
- **The next step-on effect** (a wet floor, shards that cut) should share one server step-on registry with `Slippery`, rather than copy its per-item poll of `BodySoftContact.Bodies`.

## Pitfalls

- **Don't add slip state to `Ragdoll`.** It's over the 900-line class-size cap, and a partial file still counts toward it. That's why the launch lives in `SlipLaunch` and runs after `ServerKnockdown`.
- **A teleported body never slips.** The rule reads `HumanoidLivingController.StepVelocity`, which only real movement steps set. Tests have to drive input (`SlipScenarios` presses W on a virtual keyboard), not teleport.
- **Randomness lives on the server.** `SlipLaunch` and the peel's kick use `UnityEngine.Random` on the server only; clients get the outcome through the body timeline and the peel's transform. Only `SquishVisual`'s jitter is rolled per client, which is fine for a cosmetic. Tests of the launch shape pass a `SlipStyle` (`SlipStyle.Plain`) instead of rolling one.
- **Friction can't tune a skid.** The project runs PhysX patch friction without the improved mode, so a box's effective friction comes out well above its material's value. The skid uses zero friction and damping instead.
- **Bodies don't collide with items** (Characters ignores the Items layer), so the slip uses a distance check, not a trigger collider. Ragdoll bones (BodyParts) do hit items, which is why a slipping body can knock the peel around.

## Tests

- EditMode: `SlipTests` (reach, who slips, a skidding peel slips nobody, launch directions, style ranges, veer and strength, squash curve).
- PlayMode: `SlipScenarios.MovingOntoABananaPeel_SlipsTheBody_AndAStoredPeelDoesNot` (real walking input on a live host; a peel stored in a bag but lying on the floor in the path slips nobody; legs thrown above 0.8 m, the peel skids out faster than 2.5 m/s, gets back up). It checks the skid's speed, not its distance: the test room's walls are about a metre away. The stored peel can't be a held one: a held peel hangs at the hand, out of `IsOver`'s vertical reach, so it wouldn't test the `Item.Container` guard.

## Depends on / Used by

- **Depends on:** [entities](entities.md) (`Ragdoll`, `BodySoftContact`, body timeline), [inventory](inventory.md) (`Item`, `ImportedItemPrefab`), [action-messages](action-messages.md), [audio](audio.md)
- **Used by:** nothing yet

## Related docs

- Design: [cleaning.md](../../design/cleaning.md) §3; knockdown: [combat.md](../../design/combat.md) §5
- Catalog: [expected-content-station.md](../../milestones/expected-content-station.md) (Clown, JAN8, JAN14)
