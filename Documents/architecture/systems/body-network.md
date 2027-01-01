> Code paths: Assets/Scripts/SS3D/Systems/Entities/Humanoid/ (Body*, Ragdoll*, HumanoidLivingController.Prediction.cs, ReachLead.cs)
> Entry points: BodyTimeline, HumanoidLivingController (prediction), BodyMover, Ragdoll.IsRagdollPhysicsAuthority, BodyNetworkCounters
> Status: shipped
> Verified: 2d62835e1 — 2026-12-31

# Body network

Child map of [entities](entities.md): how a humanoid body's state crosses the network. Built by the
[body network state](../../archive/architecture/2026-12_body-network-state.md) effort (archived; Phase and slice
numbers in code comments, such as "Phase 4, P4.2", refer to it). Design: `Documents/design/networking.md` §2, §10;
`Documents/design/combat.md` §3–§5.

## Overview

The server produces every body's state. The owner predicts only its own walking; every other peer, the owner's view
of its own ragdoll included, shows the body at one render tick a fixed delay behind the newest data.

- **Walking (server-authoritative, predicted).** The owner sends inputs (`BodyMoveReplicate`); the server and the owner
  both step them once per tick through `BodyMoveStep`; the server's `BodyMoveReconcile` corrects the owner. Floating,
  coast, wind, blast shoves, throw recoil and a body dragged on its controller are all
  in the server's step. The owner predicts the wind too: its step reads the wind target from its own atmos atlas
  (`AtmosAtlasWind`), so walking through a door into a draught isn't undone a round trip later (playtest 2026-12-14).
  Each input carries `SeenTick`, the latest server tick the owner had heard. The server pushes a remote owner with the
  wind the owner read: the atlas as it had broadcast it by that tick (`AtmosSentWind`, at most 16 ticks back), sampled at
  the body's position now with the atlas's own blend and wire rounding (`BodyWindSeen`; its own held sample where no
  patch covers the tile), and the owner replays each tick with the wind target it first read; an opening airlock's leaves stay shut for the step until they had cleared at that tick
  (`BodyStepHolds`, `DoorwayHold`). The owner runs ahead of the server by its queued inputs but sees the world where
  the server was, so this is what keeps the two on the same side of a door and a draught (`mppm:wind-door`).
  `BodyRootSmoother` draws the owner's root eased between steps.
  When the body changes grids it draws that frame on from the last one, since the step leaves the grid before the frame's carry, and
  fades what that frame and the reconcile's jump put it off by (never pulling harder than 24 m/s²).
  A drunk's drift (`Drunkenness.Stray`, chemistry.md §8a) is turned into the owner's input before it is sent, from the
  replicated `HealthSnapshot.Drunk`; the server steps the input as sent and doesn't re-apply it, so a modified client can walk straight.
  `BodyMoveFlags.FacesAim` strafes at the combat speeds (an aimed gun, a throw), `FacesSwing` at the everyday ones (a swing).
  How the body turns is part of the input (`BodyFacing`, resolved by `HumanoidController.ResolveFacing`): `Keep`, `Movement`,
  `Aim` (a combat stance), `Throw`, `Held`, and `Look`, a standing body easing round after the cursor it looks at
  ([inventory](inventory.md) Looking).
- **Ragdolls (server-simulated).** `Ragdoll.IsRagdollPhysicsAuthority()` is the server for every body, living or dead.
  Every client's bones stay kinematic and show `RagdollPoseSnapshot`s at the render tick. The get-up's root and
  zero-G coast reach the owner in the next reconcile.
  Every peer swaps the prefab's `CharacterJoint`s for soft `ConfigurableJoint`s at Awake (`RagdollMuscles`), but only the
  server's joints act: the posture drive, the brace, the rest (kinematic bones once still) and every push and wake are
  server-side, and nothing about them is on the wire. Clients see their result in the pose stream.
- **Shocks.** `Ragdoll.ServerShock(knockdown, stiff, jitter, stutter)` floors the body, makes it stutter
  (`LocalSpeechEmitter.ServerStutterFor`) and tells every peer when the shock began. Cables, doors and machines
  (`Electrocution`), the stun baton and the taser (a profile with `ShocksOnStun`) all use it; the last two with
  `StunBatonRules`' 0.8 s stiff, 8 s jitter and 8 s of stutter. A cyborg has no `Ragdoll`, so `Electrocution` gives it
  only the stutter. While the body is down the server convulses it
  (`ShockSpasm`: a clench through `RagdollMuscles.SetShockClench`, limb locks and random kicks, all scaled by its `Scale`)
  and clients see that in the pose stream. The arcs (`ShockArcsView`) and the shake once it stands (`ShockJitterView`) are
  drawn by each peer itself.
- **The timeline.** `BodyTimeline` is the one component that replicates a body's state: tick-stamped events (presentation,
  one-shots with hit direction, drag, packed animation state, injury weights) and continuous streams (motion, pose).

**Contracts** (numbered as in the archived effort; code cites them by number):

1. **One timeline per body.** No `SyncVar`, `NetworkTransform` or `NetworkAnimator` on a body component outside
   `BodyTimeline`: [SS3D0006](analyzer-gate.md#ss3d0006) and `BodyChannelPrefabTests` enforce it.
2. **Everything replicated carries its tick.** Observers apply each value and event at the tick stamped on it, at one
   render clock (`BodyRenderClock`); arrival order and hand-tuned delays don't matter.
3. **Continuous state goes unreliably every tick while it changes; discrete changes go reliably, tick-stamped.**
5. **Presentation stays local.** Gait, IK, `ProceduralHumanoidAnimator` and `RagdollPoseBlend` run on each peer from the
   timeline and are never replicated. `RagdollSmoothing` is the exception: it runs on the server only, for every ragdoll
   it simulates (`BodyDraggable.FixedUpdate`), and the pose stream sends the bones it draws.
8. **Predict walking, not ragdolls.**
13. **Consistency for everyone beats immediacy for the owner.** The owner sees its own collapse, shoves (22) and Downed
   fall (23) about a round trip late.
14. **No budgets from guesses.** Budgets come from the `BodyNet` counters in playtests (16: one line a minute).
20. **The owner predicts only its own body.** FishNet state forwarding is off.
21. **Bodies don't block each other in the step.** Soft contact (`BodySoftContact`) separates overlapping bodies, and pushes them harder off living creatures ([npcs](npcs.md)).
24. **Reach leads a moving client** (`ReachLead`, `IInteractionReachLead`), capped at 0.5 m.
   Airlocks lead it the same way, further (`AirlockApproachLead` in [furniture](furniture.md)), capped at 2 m.
25. **A body whose input stops comes to rest after 0.25 s** (`ServerMoveInputs.RepeatSeconds`).
27. **The owner holds its own presentation event to its render tick.** 28: the get-up's drift comes with the reconcile.
29. **Nothing overtakes a held event on the owner.** Its other events apply on arrival unless one is held; then they wait behind it.

## Start here

- `Humanoid/BodyTimeline.cs` (+ `.Events`, `.Motion`, `.Pose`) — the streams and the render clock; `BodySpawnCopy` gives a late joiner the state with its spawn.
- `Humanoid/HumanoidLivingController.Prediction.cs`, `BodyMoveStep.cs`, `BodyMoveNet.cs` (wire types), `BodyMoveServer.cs` (server intake) — predicted walking.
- `Humanoid/BodyPushStep.cs` — float, coast, wind and shove inside the step.
- `Humanoid/BodyCarriers.cs` — what carries a standing body along (`IBodyCarrier`, a conveyor belt). Added to the push in the owner's step at the tick it has seen, so prediction and server agree, and in `UnownedStep`. A body getting up, whose walk is off, goes along too (`TakeRising`, not in replays, holding it off glass panes with `PaneStep.Hold`). Its owner sees a get-up or a seat phase change late, so the first reconcile once it stands or finishes sitting is ahead by what the belt ran meanwhile and is faded in (`BodyRootSmoother.Absorb`); one getting in or out of a seat waits, as its seat does.
- `Humanoid/BodyWindSeen.cs` — the wind a remote owner's step follows as the owner felt it: on the server, the broadcast atlas at the input's `SeenTick` sampled where the body is (`AtmosSentWind`), else its held target at that tick; the owner's recorded target in a replay.
- `Humanoid/BodyStepHolds.cs` — world objects held solid for a remote owner's step as it saw them at `SeenTick` (`IBodyStepHold`; airlocks register theirs).
- `Humanoid/PaneStep.cs` — the last thing in a step, on both sides: it puts a body back that went through a glass pane, which a crate pushing it can press it through.
- `Humanoid/BodyMover.cs` — `ServerTeleport`, the one way the server moves a standing body; `SlipUnder` moves the root under bones that stay put (the get-up).
- `Humanoid/UnownedStep.cs` — the server's step for a body nobody owns (disconnected, a dummy): a stow, the wind, a shove, a belt, a drag's pull and gravity (not in a seat or afloat), once a tick, eased between ticks.
- `Humanoid/CharacterControllerOwnership.cs` — the one writer of `CharacterController.enabled`: on for the owner while it walks, else only for the length of a move (`using … On(controller)`).
- `Humanoid/StowedStep.cs` with `Body/StowRegistry.cs` — a body held inside something (`IBodyStow`: a disposal unit and its pipes, or in the open a stasis bed, [health](health.md)). The stow is a reason the step reads: it puts the root where the holder says, on the owner and on the server (an unowned body too), walks nowhere, and the walking controller stays off. Whether it is shut under a cover is the holder's say (`IBodyStow.UnderCover`): its hands are no use (`Hand.CanUseHand`) and nothing reaches it (`IOutOfReach` on `BodyDraggable`).
- `Humanoid/Body/BodyPhysics.cs` — on each peer, the one writer of the bones' `isKinematic` and the body's `Collider.enabled`, from reasons: not simulated here, resting, stowed, severed, gibbed. Added on first use, not in the prefab. `Body/BodyLight.cs` does the same for a lamp a body wears or holds, and `Body/BodyAnimator.cs` for the Animator being on and its layer weights.
- `Humanoid/BodyMotion.cs` — the motion sample and `OwnerTickOffset` (maps an owner's ticks to the server's, bounded by `MaxLeadTicks`).
- `Humanoid/RagdollPoseSnapshot.cs`, `RagdollPoseBuffer.cs`, `RagdollPoseRig.cs`, `RagdollSmoothing.cs` — the pose stream.
- `Humanoid/BodyNetworkCounters.cs` — the server's `BodyNet` line.
- `Humanoid/BodyInputCounters.cs` — the server's per-player `BodyInput` line: stand-ins for missing inputs and the input queue depth.

## Extension points

- **New body state:** a timeline event (discrete) or a field in the motion sample (continuous), stamped with its tick. Never a SyncVar.
  What a hand or the head aims at is the exception: `Hands` keeps `_dropAimState` and `_headLookState` as server-written SyncVars.
  Each is a spot for a local overlay to turn toward, which the step never reads and no other value has to line up with, and a late
  joiner gets the current one. Anything that moves or turns the root (the look's own body turn included) goes through the step.
  Which hand holds what is inventory state, not body state: `Hands` (outside `Systems/Entities/Humanoid/`, so SS3D0006 doesn't
  cover it) also keeps the selected hand and the two flags a gun's hold reads, `_twoHandGrip` and `_dualWield`. Each is
  server-written and read only through rules that re-check the hands ([combat](combat.md)), so a stale flag holds nothing.
- **A new `BodyFacing`:** add its case to `BodyMoveStep.Turn` and raise the bound in `BodyMoveReplicate.Sanitize`, or the server drops it
  to `Keep`. A turn rate it carries is reset by the step, not by the owner (see the pitfall below).
- **Moving a standing body from server code:** `BodyMover.ServerTeleport`, or a push into the step (`HumanoidLivingController.ServerShove`, `ServerAddCoastImpulse`). Never write the root. `ServerTeleport`'s `hold` keeps the body standing there that many seconds whatever its owner presses (`BodyMoveState.Hold`, reconciled): a climb uses it, as keys pressed before the teleport are still on their way.
- **How far up a body steps** depends on how high it stands (`ClimbStep.LimitStepUp`, `ClimbRules.StepOffset`): 0.3 m from the floor, and off it never past 0.9 m, or a table would be a staircase to the wall tops. Every code path that moves a `CharacterController` over ground must call it first; `BodyGround.Step` and `BodyMover.Slide` do. It reads only the root's height, so the owner and the server agree.
- **A standing body that doesn't walk** (stuck after a climb, stunned) gets gravity from `ClimbStep.Fall`, and only off the floor: before it, a body hung in the air where its table had been. One that nobody owns has its own (`UnownedStep.Fall`).
- **Holding a body inside something:** implement `IBodyStow` and register it with `StowRegistry`; its `Position` is where the step puts the body, and `Turned` which way it faces. Move `Position` a little each frame and the feet step along. Never write a stowed body's root or walking controller from outside the step.
- **Something new that holds a body's bones still or takes its colliders off:** a new reason in `BodyPhysics`. Never write either component, or remember a value to put back. The Animator likewise: a new `Suppression` or `FullBody` reason in `BodyAnimator`.
- **Wire changes** need `Protocol-Bump: yes` ([game versioning](../2026-10_game-versioning.md)).
- **Line caps:** `HumanoidLivingController` and `BodyTimeline` sit near the 900-line class-size cap (partials summed; the check counts `Split('\n')`, so `wc -l` + 1 per file). New helpers go in their own files (`BodyMoveServer.cs`, `BodyPushStep.cs`).

## Pitfalls

- **A body aboard a [shuttle](shuttles.md) is sent relative to it.** Anything new in the input, state, reconcile or timeline samples that is a position, direction or velocity must go through `BodyGridFrame`, and state kept in world terms must move in `GridRider`'s carry, or it drifts at the shuttle's speed.
- **The owner lives a quarter second ahead of the world it sees, even with no lag:** it predicts its body ahead of the
  server by its queued inputs (up to `ServerInputQueueCap` ticks at 30 Hz) plus the round trip, but doors and the atmos
  atlas reach it where the server was. Anything the step collides with or is pushed by that changes in that window
  disagrees: an airlock opening while the owner ran at it let the server's copy through first, and the replay threw the
  owner 1.1 m forward (1.9 m at 75 ms each way); a draught reaching it threw it 0.5–1 m (`mppm:wind-door`, 2026-12-14).
  A world object a body's step meets must be judged as it was at the input's `SeenTick`, on the owner, in its replays and
  on the server alike: `DoorwayHold` for doors, `BodyWindSeen` for wind, `HungerPace` for hunger's slowdown, `BodyCarriers` for conveyor belts. The server takes no claim older than `BodyMoveReplicate.MaxTicksBack` (16 ticks) or later than its own tick for belts, wind and hunger; doors cap from above only, since an older tick only holds a door shut longer and keeps laggy players in step with their own client. A replay that reads the world as it is now
  undoes that, so the owner records what it felt per tick. The server's own 5 Hz sample, held from where the body stood up
  to a quarter second before, differed from the owner's atlas read by up to 1.2 m/s in a doorway's draught, which pushed
  the two copies apart until one clipped the frame; the server now reads the broadcast atlas instead (`AtmosSentWind`). The server's `wind off` switch and its 5 Hz hold aren't on the
  client, so those still arrive as corrections. A knockdown still puts a running owner's body where the server's fell, but
  the owner's root stays put once a reconcile says down (`ReconcileMove`), and its collapse eases from where it stood onto
  the server's pose over `CollapseEaseSeconds` (0.25 s, `BodyTimeline.Pose`), so the 0.9–1.5 m isn't a one-frame jump.
- **The packed animation state has no free bit:** `BodyAnimationSnapshot` packs 32 and uses them all. The one-handed gun aim
  reuses bit 28 (`OffHandBusy`) without the pistol bit (`OneHandedAim`), a pair that never occurred before ([entities](entities.md)).
  A new flag needs another combination that can't happen, or a wider field and `Protocol-Bump: yes`.
- **The owner's root between ticks is the drawn pose:** read it on the tick (`TimeManager.OnTick`), or with `WaitForEndOfFrame` for what was drawn. In `Update` a ticked frame shows the stepped pose.
- **Step state the owner resets by itself corrects the owner:** the server steps from its own copy and only hears the input. A look cut
  off by a walk used to keep its turn speed on the server, so the next look started at that speed there and from rest on the owner.
  Reset it inside `BodyMoveStep`, from the input. A new `BodyMoveState` field also needs a line in `BodyMoveReconcile.FromMove` and
  `RestoreMove` (`BodyStepDeterminismTests` fails without one).
- **The host draws remote bodies behind their step:** server code reading `transform.position` in `Update` sees the drawn root. Use `HumanoidLivingController.ServerRoot` for the stepped one. The ragdoll drag's `FixedUpdate` pull is the exception: it reads the dragger's drawn root, to match the drawn hand it holds by (`BodyDraggable.Tether`).
- **FishNet 4 reconciles after `OnPreTick`, before `OnTick`:** without `BodyRootSmoother.Restart` on a new `BodyMoveReconcile.Teleports` count, the owner eases a tick across a teleport.
- **Don't stamp the server's step from the replicate's tick via the packet offset:** the owner's `Tick` and `LocalTick` offsets drift 7–8 ticks apart and the root goes off its aim. The step keeps `MotionTick`, held to at most 30 ticks behind (`ServerStepMotion.MaxLagTicks`).
- **The step's stamp must never go back:** a quicker packet shrinks the owner's offset, by 18 ticks on a client that had just joined.
  Steps stamped before one already sent lose to it in every buffer, so the server and the watchers drew a body put into a locker where
  it had stood for up to a second, and the locker's door, which goes by the drawn body, missed it. `ServerStepMotion.NextStamp`, which
  gives every sample the server sends its tick, holds such a stamp at the last one, where the newer sample replaces the older. Don't reject those steps instead: that drops real samples after a gap.
- **The server's input queue for a client body only shrinks by dropping:** FishNet's server never steps two of an owner's inputs in one tick (`DropExcessiveReplicates`, which stops a client from speeding by sending more), and its default cap is 15. Any burst (a client hitch, a load) left the queue near 15, so that body ran ~0.4 s behind its owner for the rest of the session and reach checks refused the owner's clicks (1–3 m eye gaps on refusals in the 2026-12-06 playtest; `mppm:client-stall` measured 11–15 queued at rest). `NetworkSessionSubSystem.ServerInputQueueCap` (5) caps it: a burst costs the inputs past it, which the reconcile corrects. Don't turn on FishNet's client tick dropping against this: while a client freezes the server stands in with its last input, so a client that skips those ticks lands behind the server's copy and is snapped forward after every hitch (`mppm:server-walking` honest saw 66 cm, 2026-12-08). Sending the missed inputs and letting the cap drop the extras keeps the two together. `BodyInput` lines and the refusal line's `inputs queued` show the queue in playtest logs.
- **A death destroys the living controller without `OnStopNetwork`:** its tick handlers stay on the `TimeManager`, throw, and stall every later handler. FishNet still calls `OnOwnershipClient`/`OnStopNetwork` on the destroyed component, which must check `this == null`.
- **FishNet 4 drops RPCs sent from `OnSpawnServer`** (they arrive before the spawn): the timeline's spawn state goes in `WritePayload`/`ReadPayload` (`BodySpawnCopy`).
- **The pose stream decides whether it receives after the frame's events apply** (`PoseUpdate`): deciding before showed a collapse's pose a frame late, frozen on the last animated frame.
- **Direct transform writes on a server ragdoll:** `RagdollSmoothing` stops drawing when a bone is neither where it drew it nor at its rigidbody pose, so physics takes a scenario's or rescue's write. Comparing with the drawn pose alone tripped on physics' own write after each step. A moving grid is the exception: `BeforeCarry` and `AfterCarry` take the drawing along ([shuttles](shuttles.md)).
- **Lying ragdolls never sleep:** `Ragdoll.AlignToHips` writes the root and the hips each frame, which moves every bone and keeps each ragdoll's island awake. 16 lying bodies cost the editor host 18.5 ms/s more physics time than 16 standing ones (16.2 → 34.6 ms/s; about 6 ms/s of it is `RagdollSmoothing`'s writes), and body update time went 1.9 → 12.6 ms/s. See [TECH_DEBT §2](../TECH_DEBT.md#2-hot-path-gc--performance-debt-tracked-partially-paid-down).

## Tests

- `mppm:ragdoll-observer` (owner, watcher and host view every fall; reconnect), `mppm:body-timeline` (channel skew ≤ 50 ms; still flaky on aim: the walker aims by its own root, so when the server's copy gets a few centimetres off it, as in a run recorded 2026-12-23, that reads as aim skew; a stalled clone fails it too, so read the longest frame in the report), `mppm:server-walking` (agreement, cheat held, sprint drain, reach lead, range lag report), `mppm:airlock-approach` (a running client meets an airlock already open; [furniture](furniture.md)), `mppm:wind-door` and `mppm:wind-door-lag` (the host doesn't ready or embark, since its body blew into the doorway and each side pushed off it where it saw it; a client running at an airlock that opens, calm, from vacuum into a draught, and through a pried firelock: no reconcile over 25 cm, no drawn frame step over 25 cm, and a runner braced into the draught gets in on its feet, with no lag and at 75 ms each way), `mppm:running-fall` (a running owner's fall-back when the server holds it down, at 75 ms each way; 2 m guard), `mppm:client-stall` (a 500 ms client freeze mid-run never queues more than the cap), `mppm:late-join-poses`, `mppm:float`, `mppm:drag`. `mppm:blast` fails "a weak blast floored the body" since Phase 2 (unbisected).
- EditMode: `BodyChannelPrefabTests`, `BodyEventQueueTests`, `BodyMotionBufferTests`, `BodyMoveNetTests`, `BodyInputCountersTests`, `BodyPushStepTests`, `BodyRenderClockTests`, `BodyStepDeterminismTests`, `DoorwayHoldTests`, `BodySpawnCopyTests`, `RagdollPoseSyncTests`, `PredictedExertionTests`.

## Open checks

The effort was archived with two of its Phase 5 "Done when" checks open (owner, 2026-12-05):

- A ragdoll on a dedicated server. Host and MPPM runs always start a client, so they can't catch server-only gaps: the
  walking step read health and EVA gear as null there until `fd4bc7d3b`.
- A playtest's `BodyNet` counters with the server's physics time while ragdolls are on it (Contract 14).
- How far a running owner falls back when knocked down: `mppm:running-fall` measured 1.2–1.7 m at 75 ms each way and
  ~3.8 m/s (2026-12-05), about 0.3–0.4 s of lead over the server's copy. The owner chose to ease it over about 0.2 s
  (2026-12-14, `CollapseEaseSeconds`); a hand check of how the slide reads is open.

## Depends on / Used by

- Depends on: [networking-session](networking-session.md) (FishNet 4, tick, protocol), [analyzer-gate](analyzer-gate.md) (SS3D0006).
- Used by: [entities](entities.md), [dragging](dragging.md), [atmospherics](atmospherics.md) (wind), [combat](combat.md) (knockdown, reach), [stamina](stamina.md) (`PredictedExertion`).

## Related docs

- [body network state effort](../../archive/architecture/2026-12_body-network-state.md) — the audits, slices and every decision's reasoning.
- [TECH_DEBT §1.40](../TECH_DEBT.md#140-state-with-no-single-owner) — the root writers left.
