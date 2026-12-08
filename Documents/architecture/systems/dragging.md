> Code paths: Assets/Scripts/SS3D/Systems/Entities/Dragging/, Assets/Scripts/SS3D/Systems/Entities/Humanoid/BodyDraggable.cs, Assets/Scripts/SS3D/Systems/Furniture/Draggable.cs
> Entry points: DragInteraction, BodyDraggable, Draggable, DragRegistry
> Status: partial
> Verified: b0d94d4d8 — 2026-12-03

# Dragging

## Overview

Pulling a body or a piece of furniture on a rope (MVP1 M15, catalog U7). **Anyone** can be dragged: standing, SSD, Downed, Critical, dead or knocked down. Furniture with `Draggable` can be dragged too: the unbolted girder, the Syndicate bomb, the supply crate and the three lockers. Dragging takes an empty selected hand, which stays reserved until you let go. The dragger walks (no sprint), turns to face where it goes (aim in a combat stance), and the target trails behind.

- **Server runs every drag.** Each tick it checks the end rules (`DragRules.EvaluateEnd`, in a fixed order): release, despawn, dragger down, snag (more than 2.5 m apart for 1 s), the target breaking free, either party floating. It sends no positions.
- **The server moves every dragged body** (`Ragdoll.IsRagdollPhysicsAuthority`, body network state Phase 5): a standing or Downed body an owner steps in its movement step (`BodyDraggable.TryServerPull`), any other body and every ragdoll here. It works out the tether point (`DragRules.TetherPoint`) every time it moves the body, from where it sees the dragger; it never teleports it. Clients see a ragdoll through the pose stream. A standing or Downed body steps its `CharacterController` toward the tether (walls and doors stop it). A ragdoll (Critical, dead, knocked down) is led by its held wrist or ankle (`DragLimbLift`: a damped pull on that limb's two bones takes it to the grip, and the hips' and spine's planar velocity takes the body toward the dragger, never away or around, and only beyond the rope's rest distance; the limbs get a smaller share, a larger one while it turns). The pull eases on over a second, and the trunk gets angular damping so it slides instead of rolling.
- **Breaking free:** a standing player's move input sends `BodyDraggable.CmdBreakFree`, and the server ends the drag when `DragRules.MayBreakFree` holds (standing, and health agrees). SSD bodies get no input, so they stay dragged (`networking.md` §2). A dragged Downed body holds still and can't crawl or break free.
- **Furniture moves on the server** with a swept box cast (Default + Walls layers) that stops 2 cm short of what it hits. Bodies and items don't stop it. Furniture or a body in a doorway, dragged or not, holds the airlock open while its safeties are on (`AirlockDoorway`).
- **Who drags what** reaches every peer's `DragRegistry`: for furniture through the `Draggable`'s dragger `SyncVar`, for a body as a drag event on its timeline (`BodyTimeline.ServerDrag` → `BodyDraggable.ApplyDragEvent`, the current drag with a late joiner's spawn). A body drag whose dragger a peer hasn't spawned yet shows once it has. One drag per dragger.

**The grip.** A dragged body is held by hand (`HumanoidDragHold`, every client, from the replicated drag). The dragger turns that shoulder back, leans into the pull and reaches the dragging hand to the held limb (`DragRules.GripPoint`, `ChooseLimb`). Standing and Downed bodies pose the arm on the dragger's side up to the grip, changing arms as the dragger walks round; a Downed body's other limbs and head trail loose (`LooseLimbs`); a ragdoll's wrist or ankle, whichever is nearer, is lifted by physics. **Furniture has no drag pose**: pulling clips are listed in [humanoid-animation-pass](../2026-11_humanoid-animation-pass.md#notes-for-the-drag-pass).

**Turning after the pull.** The server turns a body once the dragger comes too far round (`DragRules.PullTurnSpeed`): a standing body keeps them within `PullTurnAngle` of its front (not while its player aims in a combat stance), a Downed one within `DownedPullAngle` of its head, a ragdoll within `LimpPullAngle` of its held end. A dragged lying body neither crawls nor rolls over, and its lying loop holds still (`ProceduralBodyState.Dragged`).

**Rules not yet in a design doc.** `health.md` §4 covers dragging Downed bodies only. The wider rules (anyone can be dragged, the end rules, the empty-hand reserve) are proposals R9 and R13 in the [archived plan](../../archive/plans/drag-and-zero-g.plan.md#proposed-design-rules), waiting for the owner to promote them into `health.md` §4 (plan owner question 5).

## Start here

- `Assets/Scripts/SS3D/Systems/Entities/Dragging/DragRules.cs`: pure rules (rope, break, end order, break-free, start cone, movers, sweep). EditMode `DragRulesTests`
- `Assets/Scripts/SS3D/Systems/Entities/Dragging/DragInteraction.cs`: the Drag/Drop radial entry; keeps the target that offered it
- `Assets/Scripts/SS3D/Systems/Entities/Dragging/IDragTarget.cs`, `DragRegistry.cs`, `DragHands.cs`: the contract, who-drags-what on every peer, the reserved hand as inventory and HUD see it
- `Assets/Scripts/SS3D/Systems/Entities/Humanoid/BodyDraggable.cs`: body drag (server tick, tether routing, controller stepping, bone pull, break-free)
- `Assets/Scripts/SS3D/Systems/Entities/Humanoid/Body/HumanoidDragHold.cs`: the grip's pose on both bodies, over the animation (order 22)
- `Assets/Scripts/SS3D/Systems/Entities/Humanoid/DragLimbLift.cs`, `HumanoidLimbs.cs`: the ragdoll's held limb, run by `BodyDraggable` on the server
- `Assets/Scripts/SS3D/Systems/Furniture/Draggable.cs`: furniture drag (empty hand, 20° cone around the pivot, swept move, the same end rules without break-free)
- `HumanoidLivingController`: `IsDragging` (reads `DragRegistry`), the walk cap, `CmdReleaseDrag` (Drop on the dragging hand, or a click on its HUD badge), and the dragged body's input (Downed holds still; standing asks to break free)
- `HumanoidBodyStateMachine.SetBeingDragged`: server-set `IsBeingDragged` snapshot bit (bit 31, the last free one)
- Prefab wiring: `BodyDraggablePrefabSetup` (Human, on both Human recipe Run All entry points) and `LockerDragPrefabSetup` (three lockers, on the Inventory content recipes)
- Console: `drag <dragger> <target>`, and `drag <dragger>` with no target to let go (`DragCommand`; range and cone off, other checks kept)

## Extension points

- **A new draggable object:** add `Draggable` through its domain's prefab recipe (see `LockerDragPrefabSetup`), not by hand. A tile object keeps its tile registration while dragged, so a saved map puts it back where it was placed.
- **A new end rule:** add a field to `DragEndInputs` and a branch in `DragRules.EvaluateEnd` at its place in the order, with a test in `DragRulesTests`. Fill it in both `BodyDraggable.ServerTick` and `Draggable.EvaluateEnd`.
- **Furniture drag animation:** read `IsBeingDragged` from the body snapshot and `HumanoidLivingController.IsDragging` on every peer; both are already replicated.

## Pitfalls

- **The radial menu NRE'd on a locker's Drag petal:** the menu names every petal from one event aimed at the object's first target (a locker's `Locker`, which isn't an `IGameObjectProvider`). `DragInteraction` takes its target in the constructor and never digs it out of the event. Hit 2026-11-20 (owner hand test).
- **Dragged furniture went through walls:** with auto sync transforms off, colliders' live bounds lag the Update-rate move, so the sweep started inside the wall and ignored it. The sweep box is captured relative to the transform when the drag starts. Hit 2026-11-20 (`scenarios:Drag`).
- **A held ragdoll slipped out of the dragger's reach:** pulled by its hips on the rope, floor friction left it about 0.3 m behind, and a head pointing away put both wrists beyond the arm. Lead it by the held limb, at the dragger's speed, and let an ankle be held. Hit 2026-11-30.
- **A dragged Downed body looked stiff:** it is not a ragdoll but a looping lying pose, so only the held arm moved. Hold the loop and trail the other limbs procedurally (owner choice over ragdolling it, so it can still aim). Hit 2026-11-30.
- **A dragged Downed body flickered:** the procedural floor layer read being pulled and turned as crawling, so its limbs cycled under the grip. Anything that moves a lying body for it must mark it dragged. Hit 2026-11-30.
- **A dead body drifted into the next room:** feeding the dragger's velocity to the ragdoll pushed it sideways and away when walked round. A held limb's rope may only pull toward the dragger. Hit 2026-11-30.
- **A dragged player's body moved in bursts:** the server sent the tether to its owner 20 times a second, and the controller raced to each point (up to 2.5 m/s against a 1.5 m/s walk) and waited. Never route the tether; the authority computes it every frame. Hit 2026-12-01 (owner build test).
- **A dragged corpse juddered as a whole:** physics steps at 50 Hz beside a dragger and camera that move every frame, and the pull measured the dragger per step. Draw the bones between steps (`RagdollSmoothing`, run by `BodyDraggable` whenever the server simulates a ragdoll, dragged or not; rigidbody interpolation fights `Ragdoll` moving the root) and follow the dragger's speed per frame. Hit 2026-11-30. Draw them before each network tick (`TimeManager.OnPreTick`), or what is sent alternates between drawn and simulated poses, and before the frame's updates (`TimeManager.OnUpdate`, not LateUpdate), or `Ragdoll` moves the root after a stale pose and it jerks (2026-12-01).
- **The held wrist or ankle still buzzed:** the body's slide speed corrected the limb's distance from the grip hard (8 per second), and the limb's spring is damped against that speed, so the two chased each other every few steps. Keep `DragLimbLift.FollowGain` low; the body trails about 0.2 m further. Hit 2026-12-01 (owner build test).
- **A held ragdoll buzzed, flickered and froze in odd poses:** a spring and damper in newtons on the 1 kg forearm overshot every physics step and jammed the joints. Pull in acceleration terms, critically damped, on both bones of the limb. Hit 2026-11-30.
- **A dead body stayed spread-eagled for seconds:** every bone driven at the rope's speed from the grab locked its pose. Drive the trunk, give the limbs a share, ease the pull on. The Human's tight joint limits keep a corpse firm regardless. Hit 2026-11-30.
- **Dragged ragdolls rolled over and over:** floor friction turned the pull into spin. The trunk gets angular damping 8 only while the rope pulls it. Hit 2026-11-20 (owner hand test).
- **The server's controller toggle on an unowned body:** `BodyDraggable.StepController` turns the `CharacterController` on just for the move when nobody owns the body. It must restore the previous state, not force it off, or a standing SSD body loses its controller.
- **A host gets every furniture dragger SyncVar change twice** (as server and as client), so `DragRegistry.OnDraggerChanged` is idempotent, and a late clear from an old target must not drop a newer drag.
- **The drag contract lives in `Systems/Entities/Dragging`, not Furniture:** Furniture already depends on Entities, so the other way round is a G4 folder cycle (`SystemsFolderCycleTests`).
- **Applying `BodyDraggablePrefabSetup`:** run it on its own through `execute_code`. Run All re-serialises other prefabs and can open a modal.
- **Known issue, accepted for Playtest 1:** a modified client that ignores the tether drifts off and snags, ending the drag. Dragger-side lag on a living ragdoll (the owner round trip) is left as is; server authority over a dragged ragdoll is the fallback.

## Tests

- EditMode `DragRulesTests` (rules, registry, hand reserve, authority), `LockerDragPrefabTests`, `HumanPrefabIntegrityTests` (BodyDraggable on the root), `BodyAnimationSnapshotTests` (the dragged bit).
- `Testing/ui/validate.sh --steps scenarios:Drag` (`DragScenarios`): a standing SSD body trails and breaks free; a Downed body trails, holds still, can't break free, reserves the hand; a corpse slides whole; a locker stops at a wall and snags; a corpse holds an airlock open.
- `mppm:drag`: a remote client's Downed body is dragged through an airlock (dragger is a server-side combat dummy, `DragAutomation`). Built-server smoke line: `drag 1 nightly` in `smoke-set.txt`.

## Depends on / Used by

- **Depends on:** [entities](entities.md) (body presentation, `Ragdoll`, the body snapshot), [interactions-framework](interactions-framework.md), [inventory](inventory.md) (hands), [tile](tile.md) (plenum for the floating end rule), [health](health.md) (presentation intent)
- **Used by:** [furniture](furniture.md) (`Draggable`, airlocks held open), [inventory](inventory.md) (`AttachedContainer` refuses items in the dragging hand), Main HUD (reserved badge), [ingame-console](ingame-console.md)

## Related docs

- Plan (archived): [drag-and-zero-g](../../archive/plans/drag-and-zero-g.plan.md), with the decision log code comments cite as "Decision N"
- Milestone: [mvp1-nuke-ops.md](../../milestones/mvp1-nuke-ops.md) M15
- Design: `Documents/design/health.md` §4, `Documents/design/networking.md` §2
- [INDEX.md](../INDEX.md)
