> Code paths: Assets/Scripts/SS3D/Systems/Entities/Dragging/, Assets/Scripts/SS3D/Systems/Entities/Humanoid/BodyDraggable.cs, Assets/Scripts/SS3D/Systems/Furniture/Draggable.cs
> Entry points: DragInteraction, BodyDraggable, Draggable, DragRegistry
> Status: partial
> Verified: c5e48c62d — 2026-11-30

# Dragging

## Overview

Pulling a body or a piece of furniture on a rope (MVP1 M15, catalog U7). **Anyone** can be dragged: standing, SSD, Downed, Critical, dead or knocked down. Furniture with `Draggable` can be dragged too: the unbolted girder, the Syndicate bomb, the supply crate and the three lockers. Dragging takes an empty selected hand, which stays reserved until you let go. The dragger walks (no sprint), and the rope trails the target behind whatever way the dragger faces.

- **Server runs every drag.** Each tick it checks the end rules (`DragRules.EvaluateEnd`, in a fixed order): release, despawn, dragger down, snag (more than 2.5 m apart for 1 s), the target breaking free, either party floating. Then it works out the tether point (`DragRules.TetherPoint`).
- **Bodies move on their physics authority** (`BodyPhysicsAuthority`): the owner while alive, the server for corpses and unowned bodies (SSD, combat dummies). The server sends the tether point to the owner by TargetRpc and re-sends it if the body drifts more than 1.5 m off; it never teleports. A standing or Downed body steps its `CharacterController` toward the tether (walls and doors stop it). A ragdoll (Critical, dead, knocked down) gets every free bone's planar velocity steered toward the rope's, with angular damping so it slides instead of rolling.
- **Breaking free:** a standing player's move input sends `BodyDraggable.CmdBreakFree`, and the server ends the drag when `DragRules.MayBreakFree` holds (standing, and health agrees). SSD bodies get no input, so they stay dragged (`networking.md` §2). A dragged Downed body holds still and can't crawl or break free.
- **Furniture moves on the server** with a swept box cast (Default + Walls layers) that stops 2 cm short of what it hits. Bodies and items don't stop it. A dragged object or corpse in a doorway holds the airlock open (`AirLockOpener`).
- **Who drags what** is replicated through each target's dragger `SyncVar`, fed into `DragRegistry` on every peer. One drag per dragger.

**Mechanics only.** There is no drag animation: the dragger has no pulling pose, and a dragged standing body slides with no walk cycle. That is follow-up work, listed under MVP1 Explicitly deferred; clip candidates are in [humanoid-animation-pass](../2026-11_humanoid-animation-pass.md#notes-for-the-drag-pass).

**Rules not yet in a design doc.** `health.md` §4 covers dragging Downed bodies only. The wider rules (anyone can be dragged, the end rules, the empty-hand reserve) are proposals R9 and R13 in the [archived plan](../../archive/plans/drag-and-zero-g.plan.md#proposed-design-rules), waiting for the owner to promote them into `health.md` §4 (plan owner question 5).

## Start here

- `Assets/Scripts/SS3D/Systems/Entities/Dragging/DragRules.cs`: pure rules (rope, break, end order, break-free, start cone, movers, sweep). EditMode `DragRulesTests`
- `Assets/Scripts/SS3D/Systems/Entities/Dragging/DragInteraction.cs`: the Drag/Drop radial entry; keeps the target that offered it
- `Assets/Scripts/SS3D/Systems/Entities/Dragging/IDragTarget.cs`, `DragRegistry.cs`, `DragHands.cs`: the contract, who-drags-what on every peer, the reserved hand as inventory and HUD see it
- `Assets/Scripts/SS3D/Systems/Entities/Humanoid/BodyDraggable.cs`: body drag (server tick, tether routing, controller stepping, bone pull, break-free)
- `Assets/Scripts/SS3D/Systems/Entities/Humanoid/BodyPhysicsAuthority.cs`: which peer simulates a body; shared with `Ragdoll`
- `Assets/Scripts/SS3D/Systems/Furniture/Draggable.cs`: furniture drag (empty hand, 20° cone around the pivot, swept move, the same end rules without break-free)
- `HumanoidLivingController`: `IsDragging` (reads `DragRegistry`), the walk cap, `CmdReleaseDrag` (Drop on the dragging hand, or a click on its HUD badge), and the dragged body's input (Downed holds still; standing asks to break free)
- `HumanoidBodyStateMachine.SetBeingDragged`: server-set `IsBeingDragged` snapshot bit (bit 31, the last free one)
- Prefab wiring: `BodyDraggablePrefabSetup` (Human, on both Human recipe Run All entry points) and `LockerDragPrefabSetup` (three lockers, on the Inventory content recipes)
- Console: `drag <dragger> <target>`, and `drag <dragger>` with no target to let go (`DragCommand`; range and cone off, other checks kept)

## Extension points

- **A new draggable object:** add `Draggable` through its domain's prefab recipe (see `LockerDragPrefabSetup`), not by hand. A tile object keeps its tile registration while dragged, so a saved map puts it back where it was placed.
- **A new end rule:** add a field to `DragEndInputs` and a branch in `DragRules.EvaluateEnd` at its place in the order, with a test in `DragRulesTests`. Fill it in both `BodyDraggable.ServerTick` and `Draggable.EvaluateEnd`.
- **Drag animations:** read `IsBeingDragged` from the body snapshot and `HumanoidLivingController.IsDragging` on every peer; both are already replicated.

## Pitfalls

- **The radial menu NRE'd on a locker's Drag petal:** the menu names every petal from one event aimed at the object's first target (a locker's `Locker`, which isn't an `IGameObjectProvider`). `DragInteraction` takes its target in the constructor and never digs it out of the event. Hit 2026-11-20 (owner hand test).
- **Dragged furniture went through walls:** with auto sync transforms off, colliders' live bounds lag the Update-rate move, so the sweep started inside the wall and ignored it. The sweep box is captured relative to the transform when the drag starts. Hit 2026-11-20 (`scenarios:Drag`).
- **Dragged ragdolls rolled over and over:** floor friction turned the pull into spin. Bones get angular damping 8 only while the rope pulls them. Hit 2026-11-20 (owner hand test).
- **The server's controller toggle on an unowned body:** `BodyDraggable.StepController` turns the `CharacterController` on just for the move when nobody owns the body. It must restore the previous state, not force it off, or a standing SSD body loses its controller.
- **A host gets every SyncVar change twice** (as server and as client), so `DragRegistry.OnDraggerChanged` is idempotent, and a late clear from an old target must not drop a newer drag.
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
