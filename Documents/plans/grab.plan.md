---
name: Grab
overview: "Tighten a drag into a hold and a choke (catalog U34): a second Ctrl + click holds, a third in harm chokes; resist, shove-off, throwing someone and slamming them on a table."
todos:
  - id: stage-rules
    content: "blind: GrabStage and pure GrabRules (next stage, times, pace, what ends or loosens a grip, struggle time), the stage packed into the drag event's detail byte, EditMode GrabRulesTests"
    status: completed
  - id: hold
    content: "blind: BodyGrab beside BodyShove, TightenGrabInteraction (0.5 s, 3 s), DragClickInput and DragRules.ClassifyClick, held hands do nothing, no walking off, paces, a shove on the holder loosens"
    status: completed
  - id: resist
    content: "blind: ResistGrabInteraction on the resist key; one ResistInput that routes C to the hold or the cuffs; stamina cost"
    status: completed
  - id: hold-pose
    content: "rig: hold and choke poses for standing, Downed and limp bodies in the drag grip's layer; struggle sway; owner hand test before the choke"
    status: in_progress
  - id: choke
    content: "blind: ChokeModifier (IHealthEffectModifier), eases to a hold when the holder leaves harm, choke sounds"
    status: completed
  - id: feedback
    content: "blind: narration lines, Held and Choked alerts, cursor hand on a held person, examine line, resist key's Controls hint, gamemode event log"
    status: completed
  - id: throw
    content: "blind: throwing the held person from throw mode (BodyThrow), knocking down whoever they hit, wall damage"
    status: completed
  - id: table-slam
    content: "rig: spike a ragdoll landing on and getting up from a table; then SlamOnTableInteraction, damage and glass breaking"
    status: completed
  - id: remote-check
    content: "rig: a remote client watches a hold, a struggle, a choke and a throw; GrabScenarios (PlayMode) only for what EditMode can't reach"
    status: pending
  - id: docs
    content: "blind: dragging map (Verified, Pitfalls), combat, health and interactions-runtime maps, U34 and U35 rows, B3, roadmap and wishlist, INDEX; archive this plan"
    status: pending
---

# Grab

> Status: in-progress — all six slices are built; the owner's hand test and the check with a second client are left

Implements [main-hud.md](../design/main-hud.md) §7 (the stages and how they end), [combat.md](../design/combat.md) §5 (thrown and slammed people) and [health.md](../design/health.md) §2 (choked). Catalog row U34 in slice B3 of [bodies-and-senses](../milestones/bodies-and-senses.md). Code map: [dragging](../architecture/systems/dragging.md).

/tg/ source, at `44f537bd`: `living_defense.dm` `grabbedby`, `grippedby`; `living.dm` `resist_grab`, `execute_resist`; `carbon/life.dm` `breathe`; `living_item_handling.dm` `throw_item`; `datums/elements/table_smash.dm`.

## What is there today

- **The drag is /tg/'s passive grab.** `BodyDraggable` runs it on the server: tether, turning, break-free, end rules (`DragRules.EvaluateEnd`). Ctrl + click goes through `DragClickInput` and `DragRules.ClassifyClick`, which lets go on any second click.
- **The dragger and hand reach every peer, late joiners included, as an event on the body's timeline** (`BodyTimeline.ServerDrag`, one code and one detail byte). `HandSide` uses one bit of that byte.
- **The grip is posed on every client from that state** (`HumanoidDragHold`; `DragLimbLift` for a ragdoll).
- **Useless hands** are one check, `Hand.CanUseHand`, which already asks `BodyRestraint`.
- **C** is handled inside `BodyRestraint.HandleKey`, for cuffs only.
- **Throw mode** (`CombatInteractionNetwork.Throw.cs`) only throws an item: an empty hand ends the mode.
- **Health** takes per-tick effects through `IHealthEffectModifier`, whose `ApplyTick` can raise the oxygen debt.

## Shape

```
Ctrl + click ─ DragClickInput ─ DragRules.ClassifyClick ─┬─ Release (as now)
                                                         └─ Tighten → TightenGrabInteraction (timed)
                                                                          ↓ server
BodyDraggable ─ owns ─ BodyGrab (stage, server rules) ─ drag event's detail byte ─ every peer
                          ├─ HumanoidDragHold: poses        ├─ Hand.CanUseHand: held hands
                          ├─ ChokeModifier → health tick    └─ alerts, examine, cursor
C ─ ResistInput ─┬─ ResistGrabInteraction (held, not cuffed)
                 └─ BodyRestraint.RequestStruggle (cuffed)
```

`GrabStage` is `Drag`, `Hold` or `Choke`. It exists only while there is a dragger, so ending the drag ends everything, and all of today's end rules (dragger down, snagged, floating, despawned) apply unchanged.

**No new networked component and no prefab change.** The stage rides in the drag event's detail byte: bit 0 the hand, bits 1–2 the stage. Tightening sends the same dragger again with a new stage. `BodyGrab` is a plain class that `BodyDraggable` owns, as `BodyShove` is, and the verbs are interactions, so they need no RPC of their own. The body snapshot has no free bit for it.

## Rules (`GrabRules`, first numbers for the hand test)

| Rule | Value | /tg/ |
|---|---|---|
| Hold takes | 0.5 s | instant |
| Choke takes | 3 s, holder standing still | 3 s to the neck, 3 s more to strangle |
| Holder's pace | hold 0.6, choke 0.3 of a walk | slowdowns 3 and 9 |
| Resist a hold | 3 s | 60% every 2 s, about 3.3 s |
| Resist a choke | 10 s | 20% every 2 s, about 10 s |
| Exhausted | twice as long | failed tries cost 7–13 stamina |
| Choke's oxygen debt | 0.024 per 1 s tick, so Critical (0.75) from healthy in about 31 s | passes out at 50 oxygen loss, 3 a breath |
| Throw | 3 m, 4 m from a choke; 2 s down | thrown harder from a neck grab |
| Table slam | 3 s down, 10 brute; from a choke 30 to the head | same, to the aimed limb |

**What a Ctrl + click does while you drag a person** (`ClassifyClick` gains the target, stage and intent):

| Clicked | Stage | Help | Harm |
|---|---|---|---|
| Anything else | any | let go | let go |
| Them | Drag | hold | hold |
| Them | Hold | nothing | choke |
| Them | Choke | nothing | nothing |

"Them" means the selection under the cursor belongs to the body you drag. Furniture and items keep today's rule.

**Loosening:** the holder leaves harm: choke → hold. The holder is shoved: any → drag. The resister finishes: the whole grip ends. The holder is knocked down, cuffed or Downed: ends, by today's rule. A hold being tightened when it loosens cancels the tightening.

## Slices

Each leaves the game playable. 1–3 are one PR, or two if the poses run long; 4, then 5, then 6 follow.

1. **Hold and resist** (`stage-rules`, `hold`, `resist`). `TightenGrabInteraction` is a `DelayedInteraction` offered by the dragged body to its own dragger. It works whichever hand is selected (`IHandsFreeInteraction`) and in both intents (`IAnyIntentInteraction`); the server checks the harm gate from `InteractionController.CurrentIntent` when it starts and again when it completes. `BodyDraggable.MayBreakFree`'s caller and `OwnerHoldsStill` treat a held body as they do a cuffed one.
2. **Poses** (`hold-pose`). In `HumanoidDragHold`'s layer, from the replicated stage: the held body stands before the holder and to the side away from the holding arm, facing the same way, the arm across their chest (built; straight ahead, the short arm passed through them); the choke raises that forearm to the neck. Upright they stand 0.4 m apart, so the two capsules must stop colliding while held; on the floor the rope keeps its 0.65 m. A limp body is led by the chest instead of a wrist (`DragLimbLift` takes the bone). **Owner hand test here**, before anything else is built on it.
3. **Feedback** (`feedback`), in the same PR as the hold: a stage nobody can see would be the hidden state §7 rules out. Public lines for starting to tighten, holding, choking, struggling and breaking free. Two `AlertHazard` entries. Search the icon index before adding icons.
4. **Choke** (`choke`). `ChokeModifier` registers with `HumanHealthController.RegisterModifier` when the choke lands and unregisters when it ends. It adds enough debt to cancel that tick's breathing as well as the 0.024. Nothing for an invincible body or one in stasis.
5. **Throw** (`throw`). `BodyThrow`, called from the throw click when the active hand is empty, the body holds someone and the intent is harm. The server checks the stage and clamps the aim point as it does for items, ends the drag, then `Ragdoll.ServerKnockdownAtLeast` and `ServerApplyBlast`. A sweep along the flight finds the first person or wall.
6. **Table slam** (`table-slam`). A table is a tile object with `TileObjectSo.surfaceHeight`. **Spike first:** does a ragdoll settle on a table, and where does it stand up? If it can't get up cleanly, it slides off onto the holder's side, and lying on tables waits for table climbing.

## Constraints

- **Class size.** `HumanoidLivingController` (898), `HumanoidBodyStateMachine` (896) and `BodyTimeline` (893) are a few lines from the 900 cap; `CombatInteractionNetwork` (1476), `InteractionController` (1563), `Ragdoll` (1222) and `HumanHealthController` (1189) are over it and may not grow. Put new code in new classes. A hook in one of these replaces lines or pays for itself by moving some out. `BodyDraggable` (732) has room for the hook, not for the feature.
- **Pace is predicted.** The holder's speed factor joins `WorldSpeedPerGaitFor`, which the owner predicts. The stage reaches the owner after the server has it, so a change costs one small correction, as starting a drag does now.
- **Server decides.** Clients ask to tighten, resist and throw. The server checks distance, stage, intent and stamina, and bounds the aim point.
- **Folder cycles.** `Systems/Entities` must not gain a `using` that adds a cycle (`SystemsFolderCycleTests`). `ChokeModifier` lives in `Systems/Health`.
- `FishNet` attributes do nothing: guard with `RefuseOnClient`.

## Verification

| What | How |
|---|---|
| Stage table, times, loosening, byte packing (old events decode as Drag) | EditMode `GrabRulesTests`; `DragRulesTests` for the click table |
| Choke reaches Critical in about 31 s, on internals and in clean air; stops when released | EditMode, on `HealthSimulation` |
| C goes to the hold or to the cuffs | EditMode |
| A held body can't walk off or use its hands; a drag still can | PlayMode, added to `DragScenarios` |
| Another client sees the hold, struggle, choke and throw, and a late joiner sees the stage | a second client by hand; extend `mppm:drag` only if this turns up a bug it would have caught |
| Dragging crates, items and bodies feels as before | owner hand test |

Run `Testing/ui/validate.sh --steps compile,editmode,scenarios:Drag`, and `visual` for the poses.

## Decisions

| # | Decision | Why |
|---|---|---|
| 1 | Drag, hold, choke on one repeated Ctrl + click; only the choke needs harm | Owner, 2026-12-29; /tg/'s pacifist rule draws the same line |
| 2 | Three stages, not /tg/'s four | Owner, 2026-12-29: the neck grab and the strangle are one step |
| 3 | Throwing and slamming need harm | They injure; /tg/'s table slam needs combat mode too |
| 4 | Resisting takes a set time, no roll | No hidden rolls ([combat.md](../design/combat.md) §1); times come close to /tg/'s average |
| 5 | Moving doesn't start a struggle, C does | A held player leaning on a key would spend their stamina without meaning to |
| 6 | A held person keeps what they hold but can't use it | /tg/ `INCAPABLE_GRAB` |
| 7 | One hand | /tg/; leaves the other for cuffs or a gun |

## Risks

- **Two bodies at arm's length or less** is new: capsules, turning in doorways and the holder's camera. The hand test after slice 2 is the gate.
- **A medic's habit:** a second Ctrl + click on the patient used to let go and now holds. Letting go is a click elsewhere or Drop; the Controls hint says so.
- **A hold may be too strong** against someone alone. The knobs are the 0.5 s and the 3 s.

## Not in this plan

Laying someone gently on a table or bed, climbing tables, pushing someone into a locker, the fireman's carry, and martial arts. Stop, drop and roll also belongs on C, and `ResistInput` leaves room for it (U25).

## Implementation notes

- **Poses** (`hold-pose`) are built for the drag, the hold and the choke, and wait for the owner's hand test. The owner chose not to hold the choke back for it (2026-12-29).
- **Stamina:** resting recovers 0.8 a second, exactly what a struggle costs, so struggling was free. `StaminaController.ServerStrain` pauses recovery, as a sprint does.
- **Feedback:** no gamemode event log line: that log covers throws, nukes and bombs, not hands.
- **Held chip:** seen on screen in a filmed round. It sets its icon when shown, as the interaction icons load after the HUD is built.
- **Choke:** the modifier stops the breath (`StopsBreath`) instead of adding enough debt to cancel it, so tanks and plasma stop too. A struggle against the hold goes on as it tightens, and takes the choke's time.
- **Throw:** they fly from where they are held to the spot aimed at, and pass through the thrower on the way out. Magnetic boots keep their wearer from flying. The wall's brute is a hit like any other, so armour takes it: a security jumpsuit absorbs all five. An invincible body can be thrown, but neither the choke nor the wall hurts it.
- **Table slam:** the spike's answer: a ragdoll settles on a table and gets up standing on top of it, so nothing slides off. Out of a choke the head takes it, as the click is on the table and aims at no zone. A machine on the table refuses the slam.
- **Not checked yet:** a remote client and a late joiner (`remote-check`).
