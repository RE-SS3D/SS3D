> Code paths: Assets/Scripts/SS3D/Systems/Hunger/
> Entry points: HungerController, EdibleItemExtension, EatInteraction
> Status: partial
> Verified: 3fadce73a — 2026-12-27

# Hunger

## Overview

Humans get hungrier by a point a minute and walk slower for it in three steps; food is eaten in bites to fix it ([hunger.md](../../design/hunger.md)). The server keeps the number and steps it on the health tick, so it stops for the dead and in stasis. Peers learn only the stage and whether the body is full. Built: hunger, and 91 foods under `Items/Consumable/Food`: 31 in `General` (fruit, grain, dessert, meat, snacks, vegetables) and 60 in `Meals`. Not built: cooking, thirst, any other penalty.

## Start here

- `Systems/Hunger/HungerState.cs` — every rule and number (scale, pace, stages, speeds, full), pure
- `Systems/Hunger/HungerController.cs` — on `Human.prefab`; an `IHealthEffectModifier`, the synced stage and full flag, the lines to its owner
- `Systems/Hunger/HungerPace.cs` — the synced stage with the one before it and the server tick it sets the pace from; a movement step reads `HungerController.SpeedFactorAt(seenTick)`
- `Systems/Hunger/EdibleItemExtension.cs` — makes an item food: nutrition a bite, bites, the mesh it shows after each bite (`_bittenLooks`, off the synced count), what it leaves in the hand
- `Systems/Hunger/FallsApart.cs` — a burger on a hard knock or a throw: the server spawns its `_parts` where they stood and deletes it
- `Systems/Hunger/EatInteraction.cs` — the Eat verb, a repeating use-key verb like `DrinkInteraction`
- `Systems/Entities/Humanoid/EatingCrumbs.cs` — crumbs from the mouth on every peer, off the gesture's `OnInteractionAnimationPlayed`; they land on a plane at the body's feet, not on colliders; coloured by the food's `_foodColours`, or by `Systems/Hunger/CrumbColours.cs` from its icon when it has none
- `Systems/Health/MouthAudio.cs` — the sounds of a bite, a gulp (`BodyReagents.ServerIngestFrom`, so the water cooler too) and the burp on getting full, sent by the server once each really happened
- `Systems/Entities/Humanoid/HumanoidLivingController.cs` — `HungerSpeedFactor` in `LocomotionPlaybackRate`, and the step's own factor by its seen tick
- `UI/MainHud/AlertStackPresenter.cs` — feeds the HUD's alert stack from health and hunger; the chip's colours are in `AlertIconStack.uss` (`alert-chip--hunger`), `AlertSeverity.Serious` and `Good` being hunger's own
- `Systems/Entities/Editor/HungerPrefabSetup.cs` — puts the controller on the human (**Run All Human Prefab Recipes**)

## Extension points

- **New food:** add `EdibleItemExtension` to the item's prefab in the Editor and set its bites and nutrition (one point is a minute). Crumbs match its icon; set `_foodColours` when that mostly shows a wrapper, as the donk pocket does. No recipe. A model from SS3D-Art goes in `FOOD` (`Food/General`) or `MEALS` (`Food/Meals`) in `Tools/export_item_meshes.py`, which writes one FBX a blend file, at the blend's own folder. Then add the item to `ItemSizeWeightTable`, `AudioContentPrefabRecipes`, the table in hunger.md §3 and `HungerStateTests`.
- **A heap or a bucket of something:** the exporter scatters the popcorn, the fries and the scrambled eggs (`FILLS`, always from the same seed) and joins the pieces, so each is one mesh and one draw call.
- **Another burger:** the art's `Spot…` empties say where each ingredient stands; `BURGER_SPOTS` exports them about the burger's own middle, and `FallsApart._parts` lists each ingredient's prefab and place, bottom first (a bitten burger drops only the first ones).
- **A plate or a bowl** is held on the palm (`ItemHoldStyle` Platter), gripped under its middle; a pizza is gripped under the quarter eaten last.
- **Food that shrinks:** `BITES` in the exporter writes a mesh for after every bite but the last (`<item>Bite<n>`) about the whole one's middle, so it doesn't jump in the hand (`EATEN` does it for meals whose art has a model for each); list them in `_bittenLooks`, one fewer than its bites. Hold it by what is eaten last. Its collider and its icon stay those of the whole food.
- **The egg carton** (`Meat/EggCarton.prefab`) is an ordinary container: `EggCarton.asset` lets in only items with the `Egg` trait, `ContainerItemDisplay` hangs each egg by its `CartonPoint` at the `EggSlot1`–`12` children, and `EggCartonController` swings the `Lid`.
- **New eating, drinking or burping sound:** put it beside the others in `Vocal/Eat&Drink` or `Vocal/Burp`, [register it](audio-content.md) and add its id to its set in `MouthAudio`; if it opens quietly, give it a `LeadIn` too, or it is heard after the gesture starts. `MouthAudioTests` fails until you do.
- **Retune:** the constants in `HungerState`; `SecondsPerPoint` is the pace.
- **Another penalty:** read `HungerController.Stage`. The design wants the owner to agree each one first (hunger.md §9).
- **Testing by hand:** the console's `hunger me 30`; `heal` and the inspector's Heal all bring it back to 0.

## Pitfalls

- **Never use `SS3D.Systems.Entities` here:** Entities reads the speed factor, so it would add a folder cycle (`SystemsFolderCycleTests`).
- **A stage that slowed the step at once pulled a walking owner back** up to 18 cm at 75 ms each way: the owner has already walked a quarter second at the old pace. The change is announced 0.2 s ahead and both sides step by the stage at the input's `SeenTick` ([body-network](body-network.md) Pitfalls). Never read `SpeedFactor` in a movement step.
- **An alert that only follows the health snapshot never shows on a healthy body:** the snapshot doesn't change with hunger, so the HUD listens to `HungerController.Changed` too. `Changed` is raised by the server's own write, as FishNet may not call `OnChange` there.
- **A line about the last bite can't name the food:** the narration is read after the item is deleted, so it has a line of its own.
- **Crumbs take their colours as the gesture starts:** after the last bite the item is gone before its crumbs fall. In batchmode items have no icon, so tests see `CrumbColours.Plain`.
- **The picture is graded, the HUD isn't:** an unlit crumb drawn in its icon's own colour comes out washed out, so `CrumbColours.BeforeGrading` undoes the gameplay profile's contrast and tint first. Retune it with the profile. A test camera shows this only with `renderPostProcessing` on.
- **A recording's quiet opening sounds like lag:** `Drink` is near silent for its first 0.3 s, so it was heard late though it played as the gesture started. `MouthAudio.LeadIn` skips it.
- **Bites taken aren't saved:** bitten food loads whole from a map save. Nor are an egg carton's eggs: it fills itself, so it loads with all twelve.
- **A hand through a bucket shows once it empties:** grip its outside wall, not its middle.
- **The bucket jumps in the hand on the last bite** when its grips differ from the full one's: the leftover is a prefab of its own. Set the same grips on `Popcorn` and `PopcornBucket`, `SpaceFries` and `SpaceFriesBucket`, and the boneloaves and `BoneloafBone`. The raw and cooked boneloaf share one bone item, as the drumsticks do; each steak has its own. The steaks also have a left-hand grip of their own (`AttachmentPointAlt`), so change both hands. Holds are set in the procedural viewer ([entities](entities.md), Authoring).

## Tests

- EditMode `HungerStateTests`: stages, pace, the tick a new stage slows from, full, and that the shipped prefabs carry the components and their nutrition; the egg carton's cups, filter and contents.
- PlayMode `EggCartonScenarios` (`scenarios:Hunger`): a carton spawns with an egg in each cup, takes only eggs, and its lid opens.
- PlayMode `FallingApartScenarios` (`scenarios:Hunger`): a thrown burger and a dropped one become their ingredients near where they landed, one set down stays whole, a bitten one drops its share.
- PlayMode `HungerScenarios` (`scenarios:Hunger`): hunger from the health tick, gait and HUD, bites, the peel, a full body refused, and what is heard.

## Depends on / Used by

- **Depends on:** [health](health.md) (the tick, Downed), [inventory](inventory.md) (hands, item spawning), [action-messages](action-messages.md), [examine](examine.md)
- **Used by:** [entities](entities.md) (speed), the main HUD ([inventory](inventory.md)), [admin-inspector](admin-inspector.md) and [ingame-console](ingame-console.md) (heal, `hunger`)

## Related docs

- Design: [hunger.md](../../design/hunger.md); plan: [hunger.plan.md](../../plans/hunger.plan.md)
- [INDEX.md](../INDEX.md)
