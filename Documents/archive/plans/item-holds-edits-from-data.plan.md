---
name: Item holds edits from data
overview: The Item holds editor works out each edit from what the hold stores and what the body laid last, not from the bones as they show now, so edits add up, work while paused and land in one step
todos:
  - id: arm-turns-from-data
    content: "A: ViewerHoldPosing records each arm bone's basis and the weight when it lays a hold; SetArmTurn and the bone gizmo compute from them, not the live bone"
    status: completed
  - id: fingers-and-world-from-data
    content: "A: a finger turn starts from the stored rotation; a placed weapon's shift and the WORLD numbers come from the anchor frame and the stored placement or grip; _worldCached goes"
    status: completed
  - id: arm-ik-on-numbers
    content: "B: ViewerArmIk on numbers; MoveItemAndHand and CarryHandInAim start from the arm the stored data lays, so two moves before the body poses add up"
    status: completed
  - id: trigger-hand-follow
    content: "C: the trigger hand on a hand-hung gun follows until it lands (a residual and a frame cap), stepping a paused body, instead of for 0.6 s"
    status: completed
  - id: settle-conditions
    content: "D: the hold stage pauses once the stance has blended and the hold is fully in, not after a fixed 0.8 s or 1.5 s"
    status: completed
  - id: tests-docs
    content: "EditMode tests for the scene-free maths; entities map and the effort's Item holds notes"
    status: completed
isProject: false
---

# Item holds: edits from data

This is step 5 of the Item holds robustness pass ("Item holds: a robustness pass" in [2026-11_procedural-humanoid-animation.md](../../architecture/2026-11_procedural-humanoid-animation.md)). It changes the viewer only. The game's body and the poses asset's format stay as they are, unless the owner takes the aim layer option in question 1. No design doc applies, since this is a dev tool.

## Starting state

An edit runs in the viewer's `Update`, and the body poses in `LateUpdate`: first the animator (order 10), then `ViewerHoldPoser`'s holds (15), then the viewer (100). So an edit sees the last frame's pose. A paused body doesn't pose at all: `ProceduralHumanoidAnimator.Tick` returns for `dt <= 0`, and `WakeBody` steps one frame. Several edits work out what to store from the bones as they show now:

| Edit | Reads | Goes wrong when |
|---|---|---|
| An arm bone turn (gizmo or numbers, `ViewerHoldArm.SetArmTurn`) | the bone's local rotation, back-solved through the stored turn and this frame's weight | the weight is moving (an aim blending in, a point gesture), or a second edit comes before the body poses again: the stored turn drifts |
| A finger turn (`ViewerHoldPoseEditor.TurnBone`) | the bone's world rotation | the hold is less than fully in: the body's own pose gets stored into the hand pose |
| The item with its hand (`MoveItemAndHand`, `CarryHandInAim`, `ViewerHoldArm.Solve`, `ViewerArmIk`) | the wrist and the joints | two moves come before the body poses: the second starts from the old wrist, and the first is lost |
| A placed weapon (`ViewerHoldGrips.ShiftCombat`) | the item's world pose | the same: the placement is rebuilt from where the item was drawn |
| WORLD numbers (`TryGetEditedWorld`) | the edited thing's world pose | carry, throw and point are patched by `_worldCached`; a combat hold reads the scene |
| The trigger hand on a hand-hung gun (`StartTracking`, `FollowGrip`) | the hand, every frame for 0.6 s | the aim layer turns the gun hand by the muzzle where the item was placed the frame before (`AimLayer.PoseGunArm`), so the arm can only be chased over frames; while paused, the follow doesn't run |

`HoldGuide.TurnMemory` and `_worldCached` both patch this same problem.

## The rule

An edit works out what to store from two things: what the hold stores, and what the body laid under it the last time it posed. The second means the arm bone's pose before the hold's turn (its basis) and the weight the turn was laid at. The edit reads the scene only for what it doesn't change:

- the shoulder
- the anchor frame of a placed weapon
- the hand an item hangs from in carry
- the axis a gizmo turned about

`WakeBody` stays, so a paused edit still shows, but no stored value depends on it.

## Phases

**A: arm turns, fingers and the WORLD numbers.** Most of the gain, and no new maths.

- `ViewerHoldPosing.PoseSituation` records two things per hand and arm bone: the basis (`ArmTurns.Basis`, read just before `ApplySituation`) and the weight. `ViewerHoldHand` keeps them.
- `SetArmTurn` stores `SlerpUnclamped(identity, Inverse(basis) * wanted, 1 / weight)` from the recorded basis and weight. It doesn't read the bone.
- `TurnBone` turns the stored local rotation by the gizmo's turn, taken into the parent's frame. It does this for arm bones and fingers alike, instead of reading the bone.
- The placed weapon's shift and the WORLD numbers come from the anchor frame and the stored placement or grip (`HeldItemPlacement`). `_worldCached` goes.
- **Done when** each of these lands where it was typed:
  - two numbers typed in one frame
  - a number typed while the aim blends in
  - an edit right after undo or paste

  EditMode tests check this on the maths, which moves into a scene-free static class.

**B: the arm on numbers.**

- `ViewerArmIk` gets a version that works on numbers: the shoulder's world pose, read from the scene because no edit moves it, and the forearm's and hand's local offsets. The Transform version calls it.
- `MoveItemAndHand` (carry) starts from the arm that its stored carry pose lays. `CarryHandInAim` starts from the recorded bases and the stored turns. Two moves before the body poses add up.
- **Done when** a forward-then-inverse (FK then IK) round-trip test passes, and two moves in one frame move the item by their sum.

**C: the trigger hand on a hand-hung gun.**

- The viewer can't solve this from data on its own. The aim layer places the gun hand with a solve that reads the muzzle where the item was drawn the frame before.
- In this pass, the follow keeps going until either of these happens:
  - the hand sits on the pinned grip, within `TrackMetres` and `TrackDegrees`, for two frames in a row
  - 30 frames pass

  It steps a paused body each frame (`ViewerClock.StepFrame`). `TrackSeconds` goes.
- With the owner's yes (question 1), the aim layer takes the muzzle from the grip and the hand it just solved, not from the placed item. The follow then lands in a frame or two, and in a round a gun no longer aims a frame behind its hand.

**D: pause on a condition.**

- `ViewerHoldStage` pauses once the stance has blended and the hold is fully in, with no throw, point gesture or swing playing. Today it pauses on timers: 0.8 s (`PauseSettleSeconds`), or the swing's windup plus 1.5 s.
- The undo join window (`JoinSeconds`) stays, because it's about the person editing, not the body.

## Decisions (mine, for the owner to overturn)

- **Order:** the phases go A, B, C, D, each a step the owner can look at before the next. A alone fixes most of the stale reads.
- **Weight rules:** the refusal under 5% weight (`MinWeight`) and the 1/weight scaling stay. A turn stored at full strength should show at full strength once the hold is fully in.
- **Where the bases live:** they're recorded in the viewer, not added to `HoldGuide`, so A, B and D don't change the game's code.
- **Class size:** every class stays under the 900-line cap. `ViewerHoldArm` (281 lines) and `ViewerHoldGrips` (597) have room. The maths goes into a new static class, `ViewerHoldMath`.

## Questions for the owner

1. May the aim layer change (phase C)? It's game code. The gun hand's muzzle turn would read the grip instead of the item placed the frame before. That also fixes a one-frame lag in rounds, but it touches how every aimed gun is posed.
2. Should the editor keep refusing to turn an arm bone while its hold is less than 5% in (with the "wait for it" message)?
3. Should the robustness pass (`db14f0ab2`) get a Play mode check first? A builds on it, and none of it has run in Play yet.

## Out of scope

- The throw and point gestures' own keys. They're game motion, edited only through the hold's turns.
- The twin capture's settle times (`ViewerStanceCapture`).

## Implementation notes (2026-12-07)

- **A:** as planned, with two changes. `ViewerHoldHand.RecordLaid` keeps each arm bone's pose before the turn by undoing the stored turn from the bone the hold laid, not by reading `ArmTurns.Basis`. A record is good for the frame it was laid and the next. `SetArmTurn` became `ViewerHoldArm.TurnArmBone` and `WriteArmTurn`. The maths is in `ViewerHoldMath`.
- **B:** `ViewerArmChain` (in `ViewerHoldMath.cs`) is the arm as numbers. `ViewerArmIk.Solve` takes one, and its Transform version reads one. A carry hold's arm is its own pose over the preset (absolute rotations), laid on a chain directly. `CarryHandInAim` became `CarryWeaponInAim` and `ReachTo`.
- **C:** the aim layer was not changed: the owner said yes to question 1, but it wasn't needed. The frame of lag came from the viewer, whose `Update` places the held item before the edits run, so `TouchCombat` now places it again before waking the body. The follow stays and ends on a condition: 3 frames on the grip (`SettledFrames`) or 30 frames (`FollowFrames`). The Play check (question 3) found that undoing a trigger-hand edit left the arm turned: the follow ran on after the drag's undo step was pushed, and `Restore` started it again. The follow's turns now amend the edit's step (`ViewerHoldHistory.Amend`, `ViewerHoldSetup.AmendLast`), and an undo stops it.
- **D:** as planned: at least 0.25 s, then the stance blended and the arms let go (`BodySettled`), at most 3 s more.
- **Question 2:** the owner was unsure, so the 5% refusal stays. It only matters while a hold blends in or out: without it, a tiny drag would store a huge turn (scaled by 1/weight) that jumps once the hold is fully in.
- **Shipped and checked:** the effort's "Item holds: a robustness pass" has the Play check's numbers and what wasn't checked.
