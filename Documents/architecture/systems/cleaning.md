> Code paths: Assets/Scripts/SS3D/Systems/Cleaning/, Assets/Scripts/SS3D/Systems/Entities/Humanoid/SlipLaunch.cs
> Entry points: BodySoles, WetFloor, Slippery, SlipLaunch.ServerSlip, BananaPrefabSetup
> Status: partial
> Verified: 527b0e9ab — 2026-12-11

# Cleaning and slipping

## Overview

What feet do on a dirty floor ([cleaning.md](../../design/cleaning.md) §2, §3): they carry liquid off and print it, get dirty, and slip. The liquid itself is [liquids](liquids.md). The banana peel slips too. Mopping, galoshes and the janitorial cart are not built.

**Soles.** `BodySoles`, on every human, listens on the server to the procedural gait's `FootLanded`. A foot that lands in a pool (`ServerTryUnderfoot`, not one dried past 0.6) fills its `Sole`; one that lands on a dry floor leaves a print (`ServerMark`) and the sole keeps 87% of what it had, so a step in a pool gives some 15 prints. A `Sole` holds two mixes: what still prints, and the dirt that stays. Kinds that dry up leave no dirt and rinse it. What is on the soles belongs to the footwear, not the body: the pair of `Sole`s hangs off the item's `ClothSoot` in a `ConditionalWeakTable` (Inventory can't use Liquids), and the body has a pair of its own for bare feet. A sealed suit counts as the footwear.

**Dirt on shoes.** The dirt is synced as one packed colour and level per foot: `ClothSoot.Soles` on shoes, a SyncVar on `BodySoles` for bare feet. `SoleDirtView` sends each worn shoe or foot renderer where its soles are, after the skeleton has posed, and `StationSoles.hlsl` colours what lies within a few centimetres of them. `ClothSoot` draws the same on shoes lying about. A renderer with no dirt costs one shader branch.

**Wet floors.** `BodySoles` also looks at the liquid under a body that moves faster than a shuffle. `WetFloor` holds the rule: water and its like slip above 1.2 times the walk speed, lube and ice from 0.6 m/s. The slippery part must be 0.04 L and 30% of the mix, and a stain dried past half slips nobody. A slip goes through `SlipLaunch` like a peel's, and the body can't slip on that tile again before it has left it.

`Slippery` sits on an item. On the server it checks every standing body in `BodySoftContact.Bodies` each frame. A body whose feet come within reach of the item while it lies loose (no `Item.Container`) has **stepped on** it. If the body's server step velocity is at least a slow walk, `SlipLaunch.ServerSlip` floors it, and the item squishes on every peer, plays /tg/'s `Slip` (a careful step plays a soft `Splat`), skids away and narrates `action.slipped_on`. The skid is frictionless with linear damping (so it goes about `speed / damping` metres on any floor), ignores the slipper's own colliders so the falling body can't catch it, and stops dead when the item's friction comes back below `StopSpeed`. While it skids it slips nobody (`Slippery.Slips`'s `skidding`): bodies don't collide with items, so the skid would otherwise run under people who never walked onto it. A body it passes under still squishes it. A body has to step off before it can slip on the same item again. `SlipLaunch` picks a random `SlipStyle` (strength with a rare huge roll, a veer of the feet, a sideways roll, the flip's speed, 2.1–2.9 s down), calls the ragdoll's own `ServerKnockdown` (which applies `KnockdownPush`'s carried movement first), then throws the bones (legs forward and up, head back, a backward spin on the hips, random flailing above the hips). That works because the server runs the ragdoll physics and floors the body synchronously. Clients see the result through the body timeline's pose. `SquishVisual` squashes the item's `Visual` child on clients. The networked root and its collider never change.

## Start here

- `Systems/Cleaning/BodySoles.cs` — the gait's footfalls, prints, the wet floor slip; on `Human.prefab` through `FootstepContentSetup.WireHuman`
- `Systems/Cleaning/Sole.cs`, `SolePair.cs` — what one sole holds: `TreadIn`, `TryPrint`, `PackDirt`
- `Systems/Cleaning/WetFloor.cs` — which mixes slip, and who
- `Systems/Cleaning/SoleDirtView.cs` + `Simple Toon/Shaders/StationSoles.hlsl` — the dirt on shoes and bare feet
- `Systems/Cleaning/Slippery.cs` — stepping on, the slip decision, the squish RPC, the skid, sound and action line
- `Systems/Cleaning/SquishVisual.cs` — the client squash-and-stretch on a visual child, with the bottom held on the floor
- `Systems/Entities/Humanoid/SlipLaunch.cs` — `CanSlip`, `ServerSlip`, `PickStyle`, the feet-first launch numbers and their random ranges
- `Systems/Inventory/Containers/Editor/BananaPrefabSetup.cs` — builds `Banana` and `BananaPeel` from `Tools/export_item_meshes.py` output, on **SS3D → Inventory → Run Content Prefab Recipes**

(Paths under `Assets/Scripts/SS3D/`.)

## Extension points

- **Galoshes:** the check belongs beside `WetFloor.Slips` in `BodySoles.SlipOnWetFloor`, for `FloorLiquidSlip.Water` only.
- **How long a trail is, how dirty shoes get:** the constants at the top of `Sole`. Print sizes are on `BodySoles` in `Human.prefab`.
- **A slippery liquid:** set **Slip** on its reagent ([liquids](liquids.md)). No code.
- **Another slippery item** (soap): add `Slippery` and `SquishVisual` the way `BananaPrefabSetup.WireSlippery` does, with the mesh on a `Visual` child. Tune `_reach` and `_minSlipSpeed` per prefab.
- **The next step-on effect** (shards that cut) should share one server step-on registry with `Slippery`, rather than copy its per-item poll of `BodySoftContact.Bodies`.

## Pitfalls

- **Nothing may `using SS3D.Systems.Cleaning`.** The folder uses Inventory, Liquids, Health, Entities and Audio and is used by none of them, so a use the other way makes a new mutual pair, which `SystemsFolderCycleTests` refuses. What another folder needs goes in that folder, as `ClothSoot.Soles` does.
- **`SoleDirtView` measures the soles in `Awake`,** while the bones still stand as the prefab has them. Built later, it would take a posed foot for a flat one.
- **Don't add slip state to `Ragdoll`.** It's over the 900-line class-size cap, and a partial file still counts toward it. That's why the launch lives in `SlipLaunch` and runs after `ServerKnockdown`.
- **A teleported body never slips.** The rule reads `HumanoidLivingController.StepVelocity`, which only real movement steps set. Tests have to drive input (`SlipScenarios` presses W on a virtual keyboard), not teleport.
- **Randomness lives on the server.** `SlipLaunch` and the peel's kick use `UnityEngine.Random` on the server only; clients get the outcome through the body timeline and the peel's transform. Only `SquishVisual`'s jitter is rolled per client, which is fine for a cosmetic. Tests of the launch shape pass a `SlipStyle` (`SlipStyle.Plain`) instead of rolling one.
- **Friction can't tune a skid.** The project runs PhysX patch friction without the improved mode, so a box's effective friction comes out well above its material's value. The skid uses zero friction and damping instead.
- **Bodies don't collide with items** (Characters ignores the Items layer), so the slip uses a distance check, not a trigger collider. Ragdoll bones (BodyParts) do hit items, which is why a slipping body can knock the peel around.

## Tests

- EditMode: `WetSolesTests` (prints fade and stop, dirt stays, water rinses, who slips on what). Nothing checks prints or dirty shoes on a remote client.
- EditMode: `SlipTests` (reach, who slips, a skidding peel slips nobody, launch directions, style ranges, veer and strength, squash curve).
- PlayMode: `SlipScenarios.MovingOntoABananaPeel_SlipsTheBody_AndAStoredPeelDoesNot` (real walking input on a live host; a peel stored in a bag but lying on the floor in the path slips nobody; legs thrown above 0.8 m, the peel skids out faster than 2.5 m/s, gets back up). It checks the skid's speed, not its distance: the test room's walls are about a metre away. The stored peel can't be a held one: a held peel hangs at the hand, out of `IsOver`'s vertical reach, so it wouldn't test the `Item.Container` guard.

## Depends on / Used by

- **Depends on:** [liquids](liquids.md) (pools underfoot, prints), [entities](entities.md) (`Ragdoll`, `BodySoftContact`, body timeline, the gait's `FootLanded`), [inventory](inventory.md) (`Item`, `ClothesDisplayer`, `ClothSoot`, `ImportedItemPrefab`), [health](health.md) (`EvaGearController`, a sealed suit), [action-messages](action-messages.md), [audio](audio.md)
- **Used by:** nothing yet

## Related docs

- Design: [cleaning.md](../../design/cleaning.md) §3; knockdown: [combat.md](../../design/combat.md) §5
- Catalog: [expected-content-station.md](../../milestones/expected-content-station.md) (Clown, JAN8, JAN14)
