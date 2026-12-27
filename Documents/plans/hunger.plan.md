---
name: Hunger and eating
overview: Humans get hungry over a shift, walk slower for it, and eat food in bites to fix it. A server-side HungerController on the health tick, an EdibleItemExtension and Eat verb on food, a speed factor in the movement step, and the HUD's unused hunger alert.
todos:
  - id: hunger-rules
    content: "blind — Systems/Hunger/HungerState.cs, pure: constants, the stage for a value, the speed factor for a stage, Tick, Eat and the full lock. HungerStateTests with it (Tests below)"
    status: completed
  - id: hunger-controller
    content: "blind — Systems/Hunger/HungerController.cs, a NetworkActor and IHealthEffectModifier: server value, SyncVars for the stage and the full flag, Changed event, stage lines to the owner. ServerTryEat, ServerSet"
    status: completed
  - id: speed-factor
    content: "blind — HumanoidLivingController.HungerSpeedFactor, multiplied into WorldSpeedPerGaitFor and LocomotionPlaybackRate; 1 while Downed"
    status: completed
  - id: edible-and-eat
    content: "blind — Systems/Hunger/EdibleItemExtension.cs (an IInteractionTarget on the food) and EatInteraction.cs (INarratedInteraction, IHoldRepeatInteraction). Examine line for bitten food"
    status: completed
  - id: action-lines
    content: "blind — keys and English templates in ActionMessageKeys: the bite, too full, and the five stage lines of hunger.md §5; Examine table entries"
    status: completed
  - id: hud-alert
    content: "blind — first move MainHudSubSystem's alert refresh, funnel and cue into an AlertStackPresenter class (class size), then add HungerController.Changed as a source and Hunger to AlertStackMapping"
    status: completed
  - id: admin
    content: "blind — HealCommand and the admin inspector's full heal set hunger to 0; a `hunger` console command reads and sets it, for hand tests"
    status: completed
  - id: human-recipe
    content: "rig — HungerPrefabSetup.Wire (tier B, as BodyReagentsPrefabSetup) registered on HumanPrefabRecipes; run Run All Human Prefab Recipes and check that Human.prefab's diff is only the new component"
    status: completed
  - id: food-prefabs
    content: "rig — add EdibleItemExtension to DonkPocket (2 × 5) and Banana (2 × 3, leaves BananaPeel) in the Editor, not by a recipe"
    status: completed
  - id: eat-sound
    content: "rig — SS3D-Art's own eating, drinking and burping recordings instead of /tg/'s eatfood.ogg, played by Systems/Health/MouthAudio.cs"
    status: completed
  - id: tests
    content: "rig — HungerScenarios (PlayMode, done) and a remote-client check (Verification below, done 2026-12-25)"
    status: pending
  - id: docs
    content: "blind — new system map systems/hunger.md, INDEX rows, entities and main HUD maps, catalog CHF2 to partial or done, slice L6 detail, regenerate roadmap and wishlist"
    status: completed
  - id: hand-test
    content: "rig — owner: the three speeds feel like a nudge, a hardsuit plus very hungry is bearable, eating feels like drinking"
    status: pending
---

# Hunger and eating

Implements [hunger.md](../design/hunger.md) §2–§5. Catalog row CHF2 in slice L6 of [crew-life](../milestones/crew-life.md).

## Shape

```
HungerState (pure) ← HungerController (Human root) → HumanoidLivingController: speed, feet
                          ↑ ServerTryEat          → AlertStackPresenter: HUD alert
EatInteraction ← EdibleItemExtension (food prefab)
```

`Systems/Hunger` may use Health, Inventory, Interactions and ActionMessages. **It never uses `SS3D.Systems.Entities`**: Entities reads the speed factor, and a `using` back would add a folder cycle (`SystemsFolderCycleTests`, ratchet at 50). Ownership comes from `IsOwner`, not from the entity.

## Rules (`HungerState`)

| Constant | Value |
|---|---|
| `Full` / `Neutral` / `Max` | -10 / 0 / 30 |
| `SlightlyFrom` / `ModeratelyFrom` / `VeryFrom` | 10 / 20 / 30 |
| Speed factors | 0.95 / 0.90 / 0.80 |
| `SecondsPerPoint` | 60 |

- State is a struct: `int Value`, `float Seconds` toward the next point, `bool IsFull`.
- **Tick(seconds):** add to `Seconds`; each full 60 adds a point, capped at 30. `IsFull` clears when `Value` reaches 0.
- **Eat(nutrition):** refused while `IsFull`. Otherwise `Value = max(-10, Value - nutrition)`, and `IsFull` is set on reaching -10. `Seconds` is left alone, so eating never delays the next point.
- `SecondsPerPoint` is one constant on purpose: round lengths are going to change, and this is the number to retune.

## Controller

- **The clock is the health tick.** `ApplyTick` runs once a second (`HealthConstants.TickIntervalSeconds`) and already stops for the dead and for a body in stasis (`HumanHealthController.HandleHealthTick`), which covers the pauses of §2 that exist today. It changes no pool.
- **What syncs:** the stage (a byte enum) and `IsFull`, for the green alert, both of which change a handful of times a round. The number stays on the server; nobody is shown it.
- **`Changed` is raised by hand on the server as well as from `OnChange`**: `HumanHealthController.PublishSnapshot` notes that FishNet may not invoke `OnChange` on a host. Guard against raising it twice.
- **No `RequireComponent`** on the health controller, for the reason `BodyRadiation` gives (`OfflineHumanoid` strips preview bodies).
- Stage lines go to the owner only, when the stage gets worse and when eating brings it back to not hungry. Eating from very to moderately hungry says nothing.

## Speed

`HungerSpeedFactor` sits beside `GearSpeedFactor` in `HumanoidLivingController`. It is **not** folded into `HealthSnapshot.MovementSpeedMultiplier`: `LocomotionPlaybackRate` doesn't read that, so the feet would slide, and the snapshot would grow for every body. It returns 1 while the snapshot says Downed.

The owner predicts its own walk from the synced stage, as it does with gear, so a stage change can cost one small correction three times a round. That needs no prediction of its own.

## Food and the Eat verb

- `EdibleItemExtension`: nutrition a bite, bites, and an optional leftover item reference. Bites left is a SyncVar, for examine.
- `EatInteraction` follows `DrinkInteraction`: held item only, `RepeatSeconds` 1.25, `InteractionIcons.Eat`, and `InteractionClip.Drink`, which is the same hand-to-mouth gesture. A clip of its own can come later.
- `Start` runs on the server and re-checks everything: held in the acting hand, bites left, not full, body able to act. A client sends no nutrition or bite count.
- When full, the verb is still offered and answers with the refusal line, as a full stomach does for drinking.
- **The last bite:** delete the item, then put the leftover in the same hand with `ItemSubSystem.SpawnItemInContainer`. The hand must be empty first.
- Nutrition doesn't go through `BodyReagents` or the matter ledger. The stomach there holds liquids by volume, and solid food as a reagent is a decision for the cooking work.

## HUD

The alert refreshes only when the health snapshot changes, so a healthy, hungry player would never see it: it needs `HungerController.Changed` as its own source. `MainHudSubSystem` is over 900 lines and may not grow, so the presenter comes out first, in a commit of its own that changes no behaviour.

The alert cue plays when the alert appears, not when it turns critical. That is the existing rule for every alert.

## Risks

- **Half-eaten food and saves.** A map save stores no bite count, so bitten food loads whole. Accepted; no schema bump.
- **Drunk and starving stack** with every other slowdown. The floor today is about 0.8 × 0.8 (hardsuit) × 0.85 (shock) = 0.54. If playtests find it miserable, soften the very hungry step first.
- **Little food exists.** Until the kitchen is built, food is what cargo sells (donk pockets), what a Getmore vendor sells (`VendorGetmore`, five snacks; on no map yet) and what mappers place (31 foods, [hunger.md](../design/hunger.md) §3). In a 60 minute round each player wants roughly 30 to 60 nutrition, so maps need three to six snacks a head or a Getmore. That is a mapping task to raise when this ships.
- **Prefab merges.** `Human.prefab` is shared by many branches: rerun the recipe after a merge instead of resolving it by hand.

## Verification

- **EditMode, `HungerStateTests`:** each threshold from both sides; 30 minutes from neutral to very hungry and no further; eating stops at -10; full refuses until exactly 0; stopping at -9 isn't full; eating keeps the seconds already counted; a speed for each stage.
- **PlayMode, `HungerScenarios`:** set hunger to 30, walk and measure 0.8 of the normal pace; eat a donk pocket in two bites and see it gone and the stage changed; eat a banana and hold its peel; a full body is refused and keeps its food; a dead body and one on a stasis bed don't get hungrier.
- **Remote client**, by hand (testing philosophy rule 4: no new MPPM pair): the client goes hungry, sees its alert, walks slower without rubber-banding, and eats; the host sees its feet match its pace.
- **Commands:** `Testing/ui/validate.sh --steps compile,editmode,scenarios:Hunger`, with `Hunger` added to `TestCategories` for `HungerScenarios`. Then `python -I -B Tools/ci/class_size.py --base upstream/develop` and the same for `growth_check.py`.

## Shipping

One PR on `feature/hunger`, design doc included. Its last commit carries `Version-Bump: minor` and `Protocol-Bump: yes`, since a new networked component on the human breaks older clients.

## Out of scope

Everything in hunger.md §9. Cooking (CHF3), slicing (CHF4) and growing (BOT1–BOT4) are the rest of slice L6, and each only needs to put `EdibleItemExtension` on what it makes.

## Implementation notes

- **Crumbs, coloured alerts and sounds** were added while building, at the owner's request (2026-12-24): [hunger.md](../design/hunger.md) §3–§5 states them, the [map](../architecture/systems/hunger.md) says where they live.
- **The alert has a colour for each stage** and a green one while full, so `AlertSeverity` gained `Serious` and `Good`, and `IsFull` syncs beside the stage.
- **Sounds come from the server**, unlike the crumbs, which each peer starts from the gesture: only the server knows that a gulp went down rather than being refused.
- **The remote-client check** (2026-12-25, two built players, 75 ms each way) found a walking owner pulled back up to 18 cm when its stage changed; `HungerPace` fixed it (2 cm at worst). Alerts, pace, feet, eating, fullness and a rejoin were right on both sides.
- **Left:** the owner's word on how the three speeds feel.
