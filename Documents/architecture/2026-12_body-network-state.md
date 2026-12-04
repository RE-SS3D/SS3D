> Implements: Documents/design/networking.md §2 (no control input reaches a character from anyone else), §10 (server authority over outcomes); Documents/design/combat.md §3 (what you can't see, you can't hit), §4 (not a twitch shooter), §5 (knockdown is always legible: everyone around sees the body fall)
> Touches systems: entities, networking-session, combat, interactions-runtime, atmospherics, inventory, and every networked system in Phase 3
> Status: in-progress

**Progress:** Planned on 2026-12-02 from the ragdoll observer bugs fixed in `henkhooft/SS3D#1587` and on `fix/aim-snap-and-ragdoll-sync`. The owner settled the open questions the same day (Decisions 11–15); none remain. Phase 1 is on `feature/epic-einstein-1g9muz` (`RagdollPoseSync`, `BodyNetworkCounters`, the hips check in `mppm:ragdoll-observer`). It was validated in the editor on 2026-12-02: the Human prefab recipe has run, and `compile`, `editmode` and `mppm:ragdoll-observer` pass. The hips error was 0.6 cm on the server and 0.0 cm on the watching client. One ragdolled body sent at most about 2.2 kB/s of pose. The owner hand-tested it the same day and it looked right. Playtest `BodyNet` numbers come later. The review of `RE-SS3D/SS3D#1599` (2026-12-03) found a reconnected owner's next knockdown frozen standing for everyone else: its new client numbered collapses from the start again, and every other peer ignored the number it had closed last. Every peer now forgets the closed collapse when the body changes hands (`RagdollPoseSync.OnOwnershipServer`/`OnOwnershipClient`), and `mppm:ragdoll-observer` reconnects the victim and collapses it again (it failed on both viewers without the fix). Decisions 16–18 came from the same review, as did a dedicated server taking a ragdoll's physics back when its owner leaves mid-fall (`Ragdoll.OnOwnershipServer`; not run on a dedicated server yet). The hips check compares each viewer with the data it received, not with the server's own pose: the server relays the owner's snapshots unchanged, so the watcher's data is the server's, but nothing measures the two peers against each other at one tick.

Phase 4 is a go (2026-12-04, Decisions 19–21): its audit, slices P4.0–P4.7 and open questions are under [Phase 4](#phase-4--server-authoritative-walking), on `feature/server-walking`. P4.0 is done (2026-12-04): `mppm:server-walking` and the EditMode step tests are green, and the cheat is seen to be taken. P4.1 is done (2026-12-04): the owner steps its movement once per tick through `BodyMoveStep`, and `BodyRootSmoother` draws the root eased between steps. P4.2 is done (2026-12-04), and the owner walked it the same day and found it works well: the owner and the server both step the walk with prediction v2, the server's root is the one watchers see, and a root cheat is held back. P4.3 is done (2026-12-04): the server's step drains the sprint, and the owner predicts it through the reconcile. P4.4 is done (2026-12-04): floating, wind, blast shoves and throw recoil are in the server's step, and the reconcile carries them. P4.5 is done (2026-12-04): the server's step alone moves an owned body that is dragged on its controller or plays the Downed fall, the owner reports no root but its get-up's, and the 1.5 m trust hole is closed. P4.6 is done (2026-12-04): the server moves a standing body one way, `BodyMover.ServerTeleport`, and the owner snaps to it from the reconcile. P4.7 is next. Phase 2 started on 2026-12-02 on `feature/body-timeline`, stacked on Phase 1. The audit and the slice plan are under [Phase 2](#phase-2--one-timeline-per-body). Phase 2 is done (S6, 2026-12-03). No runtime code under `Systems/Entities/Humanoid/` declares a SyncVar or names a `NetworkTransform` or `NetworkAnimator`, so SS3D0006 lands on top of Phase 2 with no suppressions and allows none (`feature/body-channel-guard`, which replaces `feature/analyzer-body-channels`). `BodyChannelPrefabTests` allows 0 of each. The last item on the delete list, the trigger sequence, is gone: each one-shot is its own event, so `HumanoidBodyStateMachine.ApplyOneShot` plays it once through `AnimationOrchestrator.PlayOneShot`, and `ApplySnapshot` no longer fires triggers. A one-shot that arrives while the body is ragdolled no longer plays when it stands up. `TriggerCode` lost its sequence byte, and `mppm:body-timeline` counts applied one-shots instead (`OneShotsApplied`). Validation on 2026-12-03: `compile`, `editmode`, `mppm:oneshots`, `mppm:late-join-poses` and `mppm:body-timeline` pass (aim +0 ms, one-shot −14 and −19 ms, presentation −30 and −40 ms). `mppm:ragdoll-observer` failed its judder check in about half its runs both with and without this change while the machine was under load (load average 9–13), and passed 3/3 on the parent commit earlier under lighter load: the check is sensitive to load across the three MPPM editors. S5 is done: `Human.prefab` has no `NetworkAnimator` (`BodyTimelinePrefabSetup` removes it; `BodyChannelPrefabTests` allows 0), so a body sends nothing of its motion outside `BodyTimeline`. Every peer but the one moving the body derives `Turn` from the yaw of the root it draws, with the owner's mapping (`HumanoidController.TurnFor`); no Animator state reads `Turn` today, so this keeps parity only. `Ragdoll` no longer toggles the component. `mppm:late-join-poses` (`LateJoinPoseAutomation`) is the late-join check the audit asked for: the host kneels, then lies Downed, while a client is away, and the rejoined client must show each loop state in its Animator from the spawn copy of the events alone. Seated is not in it: `CmdTrySit` needs a `SeatAnchor`, and no prefab or scene has one, so no body can sit today. S4 is done: the root's position and rotation are in the motion sample, and the root `NetworkTransform` is gone (`BodyTimelinePrefabSetup` now removes every one on `Human.prefab`; `BodyChannelPrefabTests` allows 0). Every peer but the producer writes the root at the render tick, except while the pose stream places it in a ragdoll; a root that moved over 1 m between two samples jumps there (`BodyMotionSample.TeleportMetres`). The host runs a render clock for owner-moved bodies too, as the owner agreed on 2026-12-03, one tick behind the newest (`BodyRenderClock.ServerDelayTicks`): the delay the root's `NetworkTransform` gave it, and one tick less than a watcher's, so an event the server stamps reaches a watcher before its clock does. There the body is drawn from the render tick's sample (`HumanoidBodyStateMachine.ShowMotion`) while gameplay reads the newest aim. Server events carry the tick the server holds the body at (`BodyTimeline.ServerBodyTick`); an owner's one-shot carries the tick the owner sent it at, from the packet's tick mapped like the motion (`OwnerActionTick`), and the host holds it until its own clock gets there. Two owner samples the restamp puts on one tick no longer lose the later one: a single change followed by standing still (the walker's aim 0) waited for the next keyframe. `mppm:body-timeline` asserts aim, one-shot and presentation on the host and the watcher. Over five runs: aim 0 ms on both, one-shot −9 to −34 ms, presentation −40 to +38 ms; gait, measured at one threshold crossing, ranges −30 to +100 ms and is reported only. One run in eight showed the aim +25 ms (host) and +37 ms (watcher) ahead on average; not reproduced since, and its frame logs were lost. Motion bytes are in the `BodyNet` lines (`motionBytesPerSec`). S3 is done: the aim, the gait velocity and the movement input are one motion stream (`BodyTimeline.Motion.cs`, `BodyMotionSample`, `BodyMotionBuffer`). The producer (the owner, or the server for a body no one owns) sends a sample each tick it changed, with the held-back one before it, plus one a second. The server takes an owner's at once for gameplay, puts it on its own ticks (`OwnerTickOffset`, shared with the pose now) and relays it unreliably; a watcher shows it at the render tick, and the clock is held to it while it flows. `_showIntentAt` and `InterpolationSeconds` are gone, and `HumanoidBodyStateMachine` has no SyncVars left (SS3D0006 suppressions: 4, the root `NetworkTransform` and `NetworkAnimator` aside). Until S4 the watcher showed the aim ahead of the root (+76 ms mean): the aim was on the clock while the root still interpolated in its own `NetworkTransform`. S2c is done: the packed body state (sent when the server's packed value changes), the injury weights (one event, a byte each) and the procedural flag are events, and a late joiner's spawn copy carries every event kind's current state (`BodyTimeline.EventsOnSpawn`, one `TargetEvent`). `HumanoidBodyStateMachine` keeps five SyncVars, aim, velocity and intent, which S3 moves; `Ragdoll` and `BodyDraggable` have none, so SS3D0006's suppressions fall from 20 to 9 (the ratchet on `feature/analyzer-body-channels` follows when the branches meet). S2b is done: its second half sends a drag's start (dragger and hand) and end as events (`BodyTimeline.ServerDrag`, applied by `BodyDraggable.ApplyDragEvent`), with the current drag in a late joiner's spawn copy. While a ragdoll's pose keeps arriving it leads the clock again, as in Phase 1: the server tick heard is held to the newest snapshot, and leads only once the pose has gone quiet for 10 ticks (`PoseQuietTicks`). Driven by the server tick alone, one owner frame hitch made a watcher's fall judder (MPPM runs three editors on one machine). The first half: the presentation and its knockdown push are one event (`BodyTimeline.ServerPresentation`, applied by `Ragdoll.ApplyPresentationEvent`), and a late joiner gets the current presentation with the body's spawn. The server tick now drives a pure client's clock throughout: during a collapse the pose alone would stall it (a ragdoll at rest sends one pose a second), and the recovery event would never come due. So the server restamps an owner's pose onto its own ticks when it relays it, at the smallest offset of the last 16 packets (`OwnerPoseRelay`): the owner's ticks run a few behind, and its pose was late for the clock. The watcher shows the presentation about 50 ms behind the root, as before (one tick of the clock's delay over the `NetworkTransform`'s); S4 aligns them. `mppm:blast` fails ("a weak blast floored the body") on the S2a commit too, whose changes don't touch the shove path; it is not from this phase. S2a is done: a one-shot and its hit direction are one reliable event (`BodyTimeline.ServerOneShot`), stamped with the server's tick and held on a pure client until its render tick reaches it (`BodyEventQueue`); a late joiner no longer replays the last one-shot. While the body stands, the clock follows the server tick the client last heard (`ServerTickStream`), until the root joins it in S4. A watching client shows the one-shot within 50 ms of the root (−46, −26, +1 ms over three runs), so its scenario asserts `oneshot`. The host doesn't yet: it applies an owner's one-shot on arrival while the root waits in the `NetworkTransform`'s buffer (up to +55 ms), as it did before, and S4 puts that root on the host's clock. S1 is done too: `RagdollPoseSync` became `BodyTimeline` (same script GUID, so `Human.prefab` is unchanged), the one replicating component every later stream joins, with `BodyRenderClock` as the body's one render clock (`BodyRenderClockTests`). To make `mppm:body-timeline` repeatable, the server picks open floor along the walker's movement keys and places the walker there (`Ragdoll.ServerPlaceStanding`); the walker's camera is held still for the walk. S0 is done: the guard rule SS3D0006 is on `feature/analyzer-body-channels`, stacked on the analyzer gate (it can't land before the gate does), with 20 suppressions there and 18 once Phase 1 merges. `BodyChannelPrefabTests` covers the prefab side, and `mppm:body-timeline` measures today's skew. Its baseline on 2026-12-02: aim ran up to 154 ms ahead of the root on a watching client (100 ms on the server, mean +53 ms). The one-shot was +29 ms on the client, gait −42 ms and presentation −48 ms. The client's root also moved in uneven steps, 0.6 to 1.9 m/s at a steady 1.5.

# Body network state: one timeline per body, then FishNet 4, then server authority

A humanoid body reaches the other peers through more than twenty separate channels, each with its own clock. Each feature added the channel it needed, and every one was reasonable on its own. Together they mean nothing owns "this body's state at tick N", and the bugs of the last week are all cases where two channels disagreed about it. The same gap blocks the two things the project wants next: server-authoritative movement and client-side prediction, both of which work in per-tick input and state.

This effort fixes it in five phases, in an order where each phase ships and pays off alone:

1. Send the ragdoll pose as one snapshot.
2. Put all of a body's replicated state on one tick-stamped timeline.
3. Port to FishNet 4, changing no behaviour.
4. Make walking server-authoritative, with client-side prediction.
5. Simulate ragdolls on the server.

Phases 1 and 2 do not depend on the FishNet version. They also make Phases 3 to 5 smaller: fewer body SyncVars to port, and a single place where "who produces the state" changes.

## Starting state (2026-12-02, `b7a294e7`)

**FishNet** is vendored at `Assets/FishNet/` as **3.10.7**, so it is pinned and never updates on its own. Upstream is on the 4.7 line. FishNet 3's prediction v1 is marked obsolete upstream, and its prediction v2 ships only as an experimental demo (`Assets/FishNet/Demos/Prediction V2 (Experimental)/`). Four files carry `SS3D patch` edits that an upgrade must re-apply ([networking-session](systems/networking-session.md) Start here and Pitfalls):

- `Runtime/Connection/NetworkConnection.cs` (late-join tick timeout)
- `Runtime/Transporting/Transports/Tugboat/Core/ServerSocket.cs`, `.../Tugboat/Core/UnconnectedRequestLimiter.cs`, `.../Tugboat/LiteNetLib/NetManager.cs` (pre-join status query and its rate limit)

Outside FishNet, 331 files reference it, with about 170 `[SyncVar]`, 16 `[SyncObject]`, 87 `[ServerRpc]`, 40 `[ObserversRpc]` and 84 `[TargetRpc]`.

**A Human's body reaches other peers through these channels** (`Human.prefab`; tick rate 30):

| Channel | Carries | Authority | Timing |
|---|---|---|---|
| Root `NetworkTransform` | Where the body is and which way it faces | Owner (`_clientAuthoritative: 1`) | Every tick, its own interpolation, extrapolation 2 |
| 13 bone `NetworkTransform`s (`hips` … `lower_leg_r`) | Ragdoll pose, only while ragdolled (`Ragdoll.ToggleSyncRagdoll`) | Owner, or the server for corpses and mindless bodies | Every tick, each with its own interpolation |
| `NetworkAnimator` | Animator state | Owner | Its own schedule |
| `HumanoidBodyStateMachine` SyncVars (12) | Packed body snapshot, aim yaw and pitch, locomotion velocity, three injury weights, hit direction, one-shot trigger, procedural flag, movement intent | Server, mostly set from owner RPCs (`CmdSetAim`, `CmdSetLocomotionVelocity`, `CmdSetMovementIntent`, `CmdFireTrigger`) | Reliable, FishNet 3's default `SendRate` of 0.1 s (every third tick) |
| `Ragdoll` SyncVars | `_presentation` (Locomotion, Collapsed, Dead, Downed), `_knockdownPush` | Server | Reliable, 0.1 s |
| `BodyDraggable` SyncVars | Dragger and hand | Server | Reliable, 0.1 s |

The bugs this has already produced, all silent:

- **Bone send interval:** bones sent every 10 ticks drifted against the root (`henkhooft/SS3D#1587`; [entities](systems/entities.md) Pitfalls).
- **Root turning under a ragdoll:** the owner turned the root and undid it on the hips; observers interpolate the two apart, and the body swung up to 60° a frame (`fix/aim-snap-and-ragdoll-sync`). `AlignToHips` still does the same with position, every frame, at a smaller lever.
- **One-shot replay:** a stale trigger replayed on clients until it carried a sequence number (`henkhooft/SS3D#1594`).
- **Order by declaration:** `_hitDirection` works only because it is declared above the trigger it rides with, so FishNet happens to apply it first ([procedural animation](2026-11_procedural-humanoid-animation.md) Phase 5).
- **Hand-tuned delay:** `HumanoidBodyStateMachine._showIntentAt` holds a replicated intent back by a guessed `InterpolationSeconds = 1/30` so it lines up with the interpolated transform.

And the authority gaps it leaves:

- The server's copy of a player's body is whatever the owner last sent, so the server checks interactions against a lagging copy with no defined lag (`henkhooft/SS3D#192`; [tech-debt paydown](2026-11_tech-debt-paydown.md) Decision 1).
- Wind, zero-G drift and the Downed fall run on the owner, because living movement does ([entities](systems/entities.md) Pitfalls, [atmos edge flow](2026-11_atmos-edge-flow.md)).
- `HumanoidPredictedMovement` was an earlier attempt at prediction; it was disabled, then deleted in tech-debt P3.2 ([TECH_DEBT §1.30](TECH_DEBT.md)), which noted that a prediction effort would need its own doc. This is that doc.

## Decisions

Decisions 1–10 were proposed by the agent and stand until the owner overrides one; 11 onwards are the owner's.

1. **One timeline per body.** After Phase 2, one component replicates a body's state, and nothing else on the body sends continuous state. A rule in the Roslyn analyzer gate fails CI on any new `SyncVar`, `NetworkTransform` or `NetworkAnimator` on a body component outside it, with an allowlist that only shrinks (tech-debt Decision 8).
2. **Everything replicated carries the tick it belongs to.** Observers show the body at one render tick, a fixed interpolation delay behind the newest data, and apply every value and event at the tick stamped on it. Arrival order, declaration order and hand-tuned delays stop mattering.
3. **Continuous state and events travel differently on the same timeline.** Pose, position, aim and velocity go unreliably every tick while they change, quantized. Discrete changes (presentation, one-shots, hit direction, drag) go reliably, stamped with their tick. The tick is the shared part, not the packet.
4. **The producer is one seam.** The owner produces the body's state today. Phases 4 and 5 move that to the server. Consumers on other peers do not change when the producer does.
5. **Presentation stays local.** Gait, IK, `ProceduralHumanoidAnimator`, `RagdollPoseBlend` and `RagdollSmoothing` run on every peer from the timeline and are never replicated. This is already true; the effort keeps it true.
6. **Consolidate before porting.** Phases 1 and 2 build on FishNet 3 with APIs that barely change in 4 (unreliable RPCs or broadcasts, the tick), so the port has less to convert.
7. **The port changes no behaviour.** Phase 3 is one PR plus re-applying the four `SS3D patch` edits, with a `Protocol-Bump: yes` trailer ([game versioning](2026-10_game-versioning.md)). No feature or fix rides along.
8. **Predict walking, not ragdolls.** Rolling back and replaying about 14 jointed rigidbodies every correction is expensive and jitters. Ragdolls are simulated in one place and interpolated everywhere else.
9. **Tick rate stays 30.** Phase 4 measures before anything changes it.
10. **Each refactor starts with a test that can see the bug class.** `mppm:ragdoll-observer` is the model: a second client measures what it shows against what the server has ([testing philosophy](2026-11_testing-philosophy.md) rules 1–4).

Settled with the owner on 2026-12-02:

11. **Not tied to Playtest 1.** The phases run in order as soon as they are picked up, without waiting for or rushing ahead of the playtest.
12. **The FishNet 4 port is its own PR, and it bans the 3.x patterns.** The same PR adds a rule to the Roslyn analyzer gate that fails CI on FishNet 3 usage in SS3D code and flags it in the editor, so an agent working from 3.x examples cannot bring it back. See [Phase 3](#phase-3--fishnet-4-port).
13. **Consistency for everyone beats immediacy for the owner.** This is not a twitch shooter (combat §4). The owner seeing its own collapse a round trip late is fine, and so is an interpolation delay on everything others see. Bugs and lag already show with the server on the same host at zero latency, so they come from inconsistency, not from the network.
14. **No budgets from guesses.** No bandwidth or CPU ceiling is set from reading code; nobody knows the bottlenecks yet. The effort adds counters that playtests read (Phase 1), and real playtest load sets any budget.
15. **The Phase 4 spike decides Phases 4 and 5.** A no-go keeps Phases 1–3 shipped and closes the effort without 4 and 5.

Settled with the owner on 2026-12-03, from Phase 1's review:

16. **The counters log one line a minute.** One `BodyNet` line for all bodies together (bytes per second per channel, update time, the busiest body's share, the server's traffic and physics time), always on. Per body every 10 s was about 100k lines a day on the 24/7 server; playtest numbers still sum from the minute lines.
17. **A swing on a highlighted body needs a real hit on its colliders.** `henkhooft/SS3D#1596` dropped the closest-point fallback that aimed swings at the sky; clicking just beside a lying body's limb now aims at the floor beside it although the body shows highlighted. The trade stays; revisit if playtesters miss lying bodies.
18. **The server guards an owner's pose until Phase 5.** `PoseRelayGuard` relays at most two poses a tick on average (a burst of 8) and drops one stamped more than a second ahead of the server's tick, so a modified client can't flood watchers or hold their clock on its fall. Phase 5 removes owner poses.

Settled with the owner on 2026-12-04, after the Phase 4 spike and two feel tests:

19. **Phase 4 is a go (Decision 15).** Walking with prediction felt "quite good" at 150 ms, and with soft contact running into others was "working quite fine". Phase 5 follows after Phase 4.
20. **The owner predicts only its own body.** FishNet's state forwarding is off: no client gets other bodies' inputs or replays them. Observers see every other body through the Phase 2 timeline, now produced by the server. Forwarding cost about 4.2 kB/s per body per observer, and replaying 30 bodies took the client 4.4 ms a tick.
21. **Bodies don't block each other in the predicted step.** Capsules of two bodies ignore each other, and overlapping bodies drift apart, at up to a speed above the run speed, scaled by the overlap. Hard contact corrected the owner against its late copy of the other body and popped it through. Bumping, swapping places and shoving come later as server rules, following /tg/.
22. **Shoves arrive late (open question 1, settled 2026-12-04).** Wind, blasts and throw recoil move a body only in the server's step (P4.4). The owner sees each shove when the server's correction brings it, about a round trip late, as Decision 13 accepts for ragdolls. The client doesn't predict them: it would need the server's gas state.
23. **The Downed fall plays on the server only (open question 2, settled 2026-12-04).** Its root motion moves the body in the server's step (P4.5); the owner sees where it lands when the reconcile brings it, about a round trip late. No scripted slide both peers predict.

**Depends on the Roslyn analyzer gate** (tech-debt P9.1's analyzer, being built in a separate effort to land first). This effort assumes it runs in CI before any of its phases merge, and adds rules to it rather than writing source-scanning tests.

## Phase overview

| Phase | Goal | Size | Depends on | FishNet |
|---|---|---|---|---|
| [1](#phase-1--ragdoll-pose-snapshot) | One message per tick for the ragdoll pose | S–M | — | 3 or 4 |
| [2](#phase-2--one-timeline-per-body) | All body state on one tick-stamped timeline | L | 1 | 3 or 4 |
| [3](#phase-3--fishnet-4-port) | Port to FishNet 4, no behaviour change | L | 2 (to port less) | 3 → 4 |
| [4](#phase-4--server-authoritative-walking) | Server-authoritative walking with client prediction | L | 2, 3, go/no-go spike | 4 |
| [5](#phase-5--ragdolls-on-the-server) | Ragdolls simulated on the server | M | 1, 4 | 4 |

## Phase 1 — Ragdoll pose snapshot

Replace the 13 bone `NetworkTransform`s with one component that sends the ragdoll pose as a single message per tick.

- **Message:** tick, hips position relative to the root, every bone's rotation relative to its parent (packed), and the root pose. Sent unreliably every tick while ragdolled, by whoever `Ragdoll.IsRagdollPhysicsAuthority` names; nothing while the body stands.
- **Receive:** a short buffer of snapshots, interpolated as a whole at one render tick. Bones can no longer be from a different tick than the root, so `AlignToHips` moving the root under the body becomes harmless.
- **Edges:** the first and last snapshot of a collapse line up with presentation changes (`Ragdoll.ApplyPresentation`, `BonesReset`), and the get-up blend starts from the last snapshot shown, not the newest one received. Late joiners get the current pose on spawn.
- **Delete:** the 13 bone `NetworkTransform`s (through a tier-B recipe on `HumanPrefabRecipes`, never a hand edit of `Human.prefab`), `Ragdoll.ToggleSyncRagdoll`, and the Pitfalls entries the component makes impossible.
- **Counters (Decisions 14 and 16):** the server logs, once a minute, bytes sent per second by channel and the time body updates and physics take, with the busiest body's share, in a form a playtest's logs can be summed from. These are what later budgets come from; Phases 2, 4 and 5 report them before and after.
- **Done when:** `mppm:ragdoll-observer` passes, plus a new check that the hips seen by a watching client stay within a few centimetres of the server's at the same tick through a fall, a roll and a drag. The counters run in a playtest build.

## Phase 2 — One timeline per body

Fold every channel in the starting-state table into one body-state component, on the same principle as Phase 1.

- **Continuous state, every tick while it changes:** root position and facing, aim yaw and pitch, locomotion velocity, movement intent, injury weights. This takes over from the root `NetworkTransform` and seven `HumanoidBodyStateMachine` SyncVars.
- **Events, reliable and tick-stamped:** presentation (`Ragdoll._presentation`, `_knockdownPush`), one-shots with their hit direction as one event, body state (sit, stand, combat mode), drag start and end, the procedural flag.
- **Ragdoll pose:** the Phase 1 snapshot joins the same timeline.
- **NetworkAnimator:** removed if every Animator parameter it carries can be derived from the timeline on each peer. Phase 2 audits which ones it carries first.
- **Delete:** `_showIntentAt` and `InterpolationSeconds`, the trigger sequence workaround, the declaration-order dependency, and the owner RPCs that only exist to set a SyncVar for others.
- **Guard:** the Decision 1 analyzer rule lands at the start of the phase, with today's channels allowlisted, and the allowlist reaches zero by the end.
- **Done when:** a watching client shows aim, gait, one-shots and presentation at the same tick as the root, measured by an `mppm` scenario; the guard's allowlist is empty; `Protocol-Bump: yes`.

### Phase 2 audit (2026-12-02, `1fa8771d`)

**Channels in the starting-state table, and where each goes:**

| Channel | Produced by | Goes to |
|---|---|---|
| Root `NetworkTransform` (position, rotation, and scale, though only the armature scales) | Owner | Continuous (S4) |
| `RagdollPoseSync` (Phase 1; `BodyTimeline` since S1) | Physics authority | The shared render clock (S1) |
| `_packedSnapshot` (body state, locomotion, arm hold, combat mode, limp side, seated, crawling, floating, dragging, mirror, pistol hold, off-hand busy, kneel, work, being dragged) | Server | Events (S2c) |
| `_aimYaw`, `_aimPitch` (`CmdSetAim`, `CmdSetAimYaw`) | Owner, through the server | Continuous (S3) |
| `_movementVelX`, `_movementVelZ` (`CmdSetLocomotionVelocity`) | Owner, through the server | Continuous (S3) |
| `_movementIntent` (`CmdSetMovementIntent`), shown after `_showIntentAt` | Owner, through the server | Continuous (S3); the delay goes |
| `_injuredArmLeft`, `_injuredArmRight`, `_injuredLeg` | Server (health) | Events (S2c): the server produces them and they change rarely, so the every-tick message carries only what the owner produces (owner-approved deviation) |
| `_trigger` (`TriggerCode`) and `_hitDirection` | Server, from `CmdFireTrigger` and server hits | One event (S2a) |
| `_proceduralBody` | Server | Event (S2c) |
| `Ragdoll._presentation`, `_knockdownPush` | Server | Event (S2b) |
| `BodyDraggable._draggerObject`, `_draggerHand` | Server | Event (S2b) |

These are out of scope for the guard: they are not the body's motion. Stamina (`_currentStamina` and `_exertionPenalty`, which feed `LocoRate`), the EVA gear flags (which feed `GearSpeedFactor`), `Hands` (`_selectedHand`, `_dropAimState`), the health snapshot, appearance, mind, items and containers. The pushes to the physics authority (wind, blasts, `TargetMoveBodyTo`) belong to Phase 5.

**What the `NetworkAnimator` carries:** `IgnoredParameters` is empty, so all 39 parameters go from owner to observers (`_clientAuthoritative`, `_sendToOwner: 0`). So do the 6 layers' weights and the animator speed. Layer states are sent only through its own `Play`/`CrossFade`, and no body code calls those, so in practice its only state is a late joiner's force-all seed. Every parameter is already written on every peer from replicated data, by `AnimationOrchestrator`, `Ragdoll`, `Ragdoll.Downed` and `RagdollPoseBlend`. The exceptions:

- **`Turn`:** the owner's turn rate. Remotes ease it toward 0 while the NetworkAnimator keeps pushing the owner's value. It will be derived from the root's yaw rate on the timeline (S5).
- **`LocoRate`:** derived locally from replicated stamina and EVA state.
- **Dead parameters:** `AttackDownward`, `AttackKick`, `Jump`, `TurnLeft90` and `TurnRight90` are never set.

Removing the NetworkAnimator therefore needs the derived `Turn`, plus a late-join check that seated, Downed lying and a kneel loop come back without its seed. Both landed in S5: `Turn` from the drawn root's yaw, and `mppm:late-join-poses`.

**Slices:**

| Slice | Change |
|---|---|
| S0 | `mppm:body-timeline`, the SS3D0006 rule (on `feature/analyzer-body-channels`) and `BodyChannelPrefabTests` |
| S1 | Lift `RagdollPoseBuffer`'s render clock into a per-body timeline; no wire change |
| S2a | A one-shot and its hit direction as one tick-stamped event |
| S2b | Presentation with its push, and drag start and end, as events |
| S2c | Packed body state, the procedural flag and the injury weights as events |
| S3 | Aim, velocity and intent every tick, from the owner through the server |
| S4 | The root on the continuous message; the root `NetworkTransform` goes |
| S5 | The `NetworkAnimator` goes |
| S6 | Allowlist and prefab counts at zero; docs |

Server-produced events are stamped with the body tick the server holds, so a watcher applies them at the root state the server saw. `mppm:body-timeline` measures exactly that.

**Owner ticks are bounded (review of #1605, 2026-12-03).** The owner sends its own ticks (motion samples, pose snapshots, the packet tick its one-shots are stamped with), so `OwnerTickOffset` holds every one it maps to between 0 and `PoseRelayGuard.MaxLeadTicks` past the server's tick: a forged far-future one-shot would otherwise sit at the head of every watcher's event queue and hold the body's knockdown, death and drag behind it. A body changing owner applies the events it still holds at once, so one held from before can't land after a newer one.

**Open for the owner (from the #1605 review):**

- The motion stream has no flood guard: `CmdMotion` relays every sample it accepts, where the pose has `PoseRelayGuard` (Decision 18). On develop the same values went out as SyncVars, at most every 0.1 s.
- Decision 3 says continuous state is quantized; the motion sample is raw floats (a `Vector3`, a 4-byte rotation, four floats and the intent, under 40 bytes). Quantizing it is a later wire change.

## Phase 3 — FishNet 4 port

Upgrade the vendored FishNet to the current 4.x release, in one behaviour-neutral PR (Decision 12).

- **Mechanical work:** `[SyncVar]` fields become `SyncVar<T>` fields read through `.Value`; `SyncObject` attributes go away; custom sync types take the renamed members (FishNet's [upgrading API](https://fish-networking.gitbook.io/docs/guides/upgrading-api) page). Most of it can be scripted.
- **Patches:** re-apply the four `SS3D patch` edits, or drop one where 4.x fixes the bug upstream. Each kept patch stays marked.
- **Ban the 3.x patterns:** a gate checks SS3D source (not `Assets/FishNet/`) against one list of banned patterns, and each failure names the 4.x replacement. The list is a rule in the Roslyn analyzer gate, so it also flags the code in the editor while it is written. The list starts with the `[SyncVar]` and `[SyncObject]` attributes, prediction v1 (`PredictedObject`, v1 replicate and reconcile signatures) and reading a `SyncVar<T>` field without `.Value`. The port adds every other 3.x API it had to replace. A compile error already catches some of these; the rule still names them, because an agent reading a compile error tends to reach for a shim, not the 4.x way.
- **Docs:** the [networking-session](systems/networking-session.md) map says the project is on 4.x, points at the banned list, and its Pitfalls lose the entries 4.x fixed.
- **Done when:** compile, EditMode, the analyzer gate (with the ban rule), every `mppm` scenario and one `sandbox` run pass, and a playtest build behaves the same as the last 3.x build. `Protocol-Bump: yes`.

### Phase 3 port (2026-12-03, `feature/fishnet-4`)

FishNet 3.10.7 → **4.7.4**, stacked on the SS3D0006 guard. FishNet ships no code converter: 4.0–4.3 had a "v3 to v4 helpers" define that only made codegen reject v3-style SyncVar use, removed in 4.6.10; its check (comparing a `SyncVar<T>` to null) is still in 4.7.4's codegen and caught one site on the first compile.

- **SyncVars, scripted:** a Roslyn pass over the Library rsp compilations converted 153 `[SyncVar]` fields and 16 `[SyncObject]` collections and put `.Value` on every reference by symbol, not by text. Hooks are subscribed in `OnAwake` (every hooked class but four derives from `NetworkActor`) or `Awake`. The 11 `[SerializeField]` SyncVars are `[AllowMutableSyncType]`; their prefab values moved under `_value` (SMES capacity and rates, locker lock settings, round timers, `HumanHead`'s mind). Four `ref` uses of a battery's stored energy go through a local. Unset `SyncTypeSettings` fall back to the server's SyncType rate (0.1 s), as FishNet 3's attribute default did.
- **Obsolete 3.x members, scripted:** 524 uses renamed to the member each `[Obsolete]` message names (`IsServer` → `IsServerInitialized`, `ReadString` → `ReadStringAllocated`, `ReadByte`/`WriteByte` → `…UInt8Unpacked`, …). The obsolete members forward to those names, so behaviour is unchanged. Default packing is unchanged (ints packed, floats unpacked); quaternions stay 32-bit packed (`WriteQuaternion32`).
- **By hand:** broadcast handlers take a trailing `Channel`; observer conditions return `GetConditionType()` and lose `Clone()` (FishNet 4 instantiates a copy per object, as the clones did); `LastPacketTick.LastRemoteTick`; `NetworkBehaviours` is a list; pooled writers aren't `IDisposable`; every asmdef that references `FishNet.Runtime` also references `GameKit.Dependencies`.
- **Patches:** the four marked patches (late-join tick, status query) are re-applied; 4.7.4 still rejects remote tick 0. The `SyncBase` client-write warning that names the writer was an unmarked patch and now carries the marker. A new patch makes `BidirectionalNetworkTraffic`'s byte totals public: FishNet 4 keeps them internal and reports traffic per tick, and `BodyNetworkCounters` and `AtmosAutomation` read them. Statistics are enabled in every build type (Boot.unity `StatisticsManager`), as FishNet 3's were; 4.x records per packet id and warns it may allocate in release, which the owner should weigh.
- **Behaviour lists are runtime now:** FishNet 3 serialized each NetworkObject's `_networkBehaviours` and SS3D kept eight recipe copies of a rebuild for it (TECH_DEBT §1.32); FishNet 4 builds the list in `SetInitializedValues` from the hierarchy, stopping at nested NetworkObjects, which list their own. The copies, their 30 call sites and nine `ManagedObjects.InitializePrefab(nob, -1)` calls (in 4.x that only logs an error) are gone; five EditMode tests that read the serialized list now check the behaviour's nearest NetworkObject. `Human.prefab`'s root no longer lists body-part behaviours as it did on 3.x; each body part's nested NetworkObject does.
- **Scene objects need FishNet 4's reserialize:** 3.x saved a scene object's id as `<SceneId>k__BackingField`, 4.x as `SceneId`, and 4.x won't set up a scene object whose `WasActiveDuringEdit_Set1` is unset ("expected to be initialized but was not"). `Game.unity`'s five NetworkObjects got the key renamed by text, so their ids are unchanged, then FishNet's own `ReserializeEditorSetValues`. Prefabs got it on import, except `WaterTank`, `JumpsuitSecurity` and `UnmarkedAirlockTesting`, which were resaved. Resaving `PlayerCanvas.prefab` would drop its `MapEditorCanvas` and missing `HumanoidInventoryAlt` instances, so it's left alone; its NetworkObject lives in `MapEditorCanvas.prefab`, which has the flag.
- **Transport timeout:** Tugboat 4.x no longer serializes a timeout (Boot.unity had 15 s) and starts both sockets at 1800 s, so `NetworkSessionSubSystem.StartNetworkSession` sets 15 s on both.
- **Develop merged in (2026-12-04, engineering PR 1 and the host start order):** the 61 airlock and vendor prefabs took develop's version and FishNet 4's reserialize; develop's new SyncVars (`MachineWiring`, `MaintenancePanel`, the airlock weld) and obsolete calls were ported. The host now starting its client after its server lost the race to the station load on FishNet 4 every time, so the host retries its own client ([networking-session](systems/networking-session.md) Pitfalls).
- **Scripting define:** FishNet's define tool rewrote `FISHNET_V3` to `FISHNET_V4` for Standalone only; Server was set to match. No SS3D code reads either.
- **Codegen makes SyncType fields public:** reflection by `BindingFlags.NonPublic` alone misses them. Tests that poked a SyncVar field now go through `SS3D.Tests.PrivateFields`, which sets `.Value`.
- **A late joiner's body copy rides the spawn payload:** an RPC sent from `OnSpawnServer` goes out ahead of that connection's spawn message on FishNet 4, and the client drops an RPC for an object it hasn't spawned, so the body events, motion and pose a joiner used to get as `TargetRpc`s never arrived (`mppm:late-join-poses` saw a Downed host standing). `BodyTimeline` writes them into `WritePayload` (`BodySpawnCopy`) and applies them in `OnStartClient`. No other SS3D component overrides `OnSpawnServer`; an RPC sent after `Spawn()` in the same tick is fine (the client starts cached spawns before it reads the next RPC).
- **Hidden `Awake` (review round 3):** `EngineDrivenHorizontalConnector` declared its own `Awake`, which hid `NetworkActor.Awake`, so the wall, door, pipe and cable hooks subscribed in `OnAwake` never ran and remote clients kept stale meshes. `AtmosPortControllerBase` subscribed its hooks inside `#if UNITY_EDITOR`, so no player build ran them. Both now subscribe in `OnAwake`; `AudioSubSystem` and `HumanoidController` no longer declare Unity messages either, and `NetworkActorLifecycleAuditTests` keeps it that way.
- **Client start order:** a pure client starts the station's tile objects before `TileSubSystem.Start`, so `TileSubSystem.Loader` resolves on first use; `Mind.SyncPlayer` sees a `Player` the client hasn't spawned as null.
- **Ban rule:** SS3D0007 ([analyzer gate](systems/analyzer-gate.md#ss3d0007)), no suppressions.
- **Assets:** FishNet reserialized every NetworkObject prefab (new fields, renamed ones, new prefab ids). The NetworkTransform LOD flag reads off in 4.x; it was off in 3.x too, since no ObserverManager enabled network LOD.
- **Validated (2026-12-04, local):** compile, EditMode (one local-only failure, the stale pre-analyzer player build), and 16 of 17 `mppm` scenarios. `mppm:blast` ("a weak blast floored the body") already failed on 3.x, from Phase 2 S2a, unbisected. `mppm:body-timeline` missed once in six by one sample (one-shot 53 ms early against a 50 ms limit, load average 9); the 3.x port's steady 130 ms one-shot lead went with the client start-order fixes. The `sandbox` pilot stops at "Treatment restores hand control", exactly as it did on 3.x on 2026-11-14: pre-existing, not the port. Against the last 3.x build: the full smoke set on a headless dedicated server passed 9/9 on this branch and 9/9 on the v0.21.0 Linux release builds, with matching durations and server traffic.

## Phase 4 — Server-authoritative walking

The owner sends input per tick; the server and the owner both simulate it with FishNet 4's prediction v2; the server's result wins.

- **Go/no-go spike first (Decision 15):** one predicted `CharacterController` body on the current map, measuring how it feels at 100–150 ms round trip and how often it corrects, and the server cost per predicted body from the Phase 1 counters, scaled by the player counts playtests actually saw. The owner decides after reading the numbers.
- **Spike results (2026-12-04, `spike/phase4-prediction`, for the owner's go/no-go):** a capsule `CharacterController` (`PredictedWalkerSpike`) on FishNet 4.7.4 prediction v2, stepped with SS3D's `MovementInertia` and the human's walk and run speeds at the 30 Hz tick. `mppm:prediction-spike` puts a separate client process on a bare floor far from the station, with FishNet's latency simulator on both sides, and walks a fixed 16 s path (walk, run, turn, stop, reverse, run into a wall). A correction is how far the owner's present position jumps across one reconcile and replay.

  | Window | Owner corrections ≥1 cm | Worst | Owner reconcile+replay a tick |
  |---|---|---|---|
  | 0, 100, 150 ms round trip | 0 of ~410 | 0.0 cm | 0.09–0.11 ms |
  | 150 ms, 2 % packet loss each way | 0 of 402 | 0.0 cm | 0.10 ms |
  | 150 ms, standing and sweeping bot in the path (contact at 0.61 m) | 0 of 480 | 0.0 cm | 0.21 ms |
  | 150 ms, server alone shoves the walker 0.5 m once | 1 | 49.5 cm (the whole shove, one tick) | 0.11 ms |
  | 150 ms, client steps 1.5× as fast as allowed | 312 of 411 (76 %) | 6.7 cm (mean 3.5) | 0.11 ms |
  | 150 ms with 9 / 29 server-driven bots | 0 | 0.0 cm | 0.59 / 2.0 ms |

  - **Corrections:** an honest client is never corrected, even at 150 ms with loss: inputs travel redundantly and the step is deterministic. A desync is corrected in the one tick it reaches the owner, and a speed cheat is pulled back every tick, so the server's result wins (the "corrected" half of Done-when). Feel isn't measured: the owner should drive it at 150 ms.
  - **Server cost:** 6–7 µs a walker a tick once warm (20 µs for a lone one): 30 walkers cost 0.19 ms a tick, about 6 ms a second of one core. Measured in the editor host, so a dedicated server should be no slower.
  - **Traffic, the real cost:** with FishNet's default state forwarding, every client gets every walker's inputs and reconciles, about **4.2 kB/s per walker per observing client** (30 walkers: 126 kB/s to one client), the same at 0 and 150 ms. Forwarding also makes each client replay every walker: 2.0 ms a tick on the owner with 29 others, so ~60 ms a second of client CPU.
  - **Scaled to assumed counts** (no playtest player counts are recorded; these assume everyone sees everyone): 8 players ≈ 0.27 MB/s server out, 16 ≈ 1.1 MB/s, 32 ≈ 4.3 MB/s; server CPU stays under 0.25 ms a tick.
  - **Recommendation:** go, with **state forwarding off**. The owner predicts only its own body (its traffic stays ~3.6 kB/s), and observers keep the Phase 2 timeline, as this section already plans. That removes both the N² traffic and the client replay cost. Not covered by the spike: the real Human (animator, procedural rig, `HumanoidSpaceSupport`), floating, crawling and wind, jitter, or a real network.
  - **Noise:** the first window's server traffic (38 kB/s) includes round-start traffic; the later solo windows read 3.6 kB/s.
- **Feel test (owner's hands-on check before go/no-go):** with the editor open on `spike/phase4-prediction`, run `artifacts/unity-mcp/venv/bin/python Testing/ui/prediction_feel.py` from the repo root. The main editor hosts and Player2 is the client to play (`prediction-feel-host` / `prediction-feel-client`). Once Player2 embarks, a predicted walker spawns beside its body on the station, with one bot standing ahead and one pacing beside it. Player2's camera follows the walker and the field of view is off. WASD walks the walker relative to the camera and Caps Lock toggles run; the body itself stays put. `[` and `]` step the simulated round trip through 0/50/100/150/250/400 ms (starts at 150), `K` has the server shove the walker so you can see a correction, and `J` zeroes the counters. A panel shows the latency, measured RTT, reconciles and corrections (red for half a second after each ≥1 cm one). Stop Play in the main editor to end it. `PredictionFeelDriver` holds the keyboard, camera and panel.
- **Owner feel test and soft contact (2026-12-04):** the owner found walking "quite good". Running into another walker bumped, though, and sometimes popped the owner out behind it. The first contact window never really touched (closest 0.61 m against 0.6 m of capsules), so it missed this. Cause: the owner collides with its own late copy of the other body while the server collides with the real one, and `CharacterController` depenetration pops through. The owner picked **soft contact**: walkers ignore each other's capsules in the predicted step (`Physics.IgnoreCollision`), and `PredictedWalkerSpike.Separate` pushes overlapping walkers apart at up to 4.5 m/s, scaled by the overlap. Bump, swap and shove become server rules later, as in /tg/. The contact bot now stands on the path. The walker prefab now runs as the recommendation would: **state forwarding off**, and a server-authoritative `NetworkTransform` that skips the owner shows other walkers to observers, standing in for the Phase 2 timeline. With forwarding off and no transform, the client saw the bots frozen at spawn.

  | Window (forwarding off, soft contact) | Owner corrections ≥1 cm | Worst | Server out |
  |---|---|---|---|
  | 150 ms, standing and pacing bot on the path (closest 0.26 m) | 6 of 412 (1.5 %) | 3.3 cm | 3.3 kB/s |
  | 0 ms, same | 11 of 412 (2.7 %) | 3.3 cm | 3.3 kB/s |
  | 150 ms, 9 / 29 bots | 0 | 0.0 cm | 7.8 / 18.5 kB/s |
  | Nudge, cheat, loss | unchanged | | 2.7 kB/s |

  Per observed walker about 0.57 kB/s instead of 4.2 kB/s with forwarding, and the client's reconcile+replay with 30 walkers drops from 4.4 ms to 0.28 ms. A contact correction is a few centimetres that the graphic smoothing absorbs, not a snap. Second feel test (2026-12-04): the owner found running into the bots "working quite fine".
- **Input:** movement intent, sprint, aim, combat mode, jump or push-off. Everything else the owner sends today as a position or velocity goes away.
- **Replicated state:** position, velocity, floating and support state, the Downed crawl.
- **Moves into the simulated step:** wind and zero-G drift (`Ragdoll.Wind`, `HumanoidSpaceSupport`), the Downed fall's root motion, sprint drain. [Atmos edge flow](2026-11_atmos-edge-flow.md) already notes wind must move.
- **Pays off:** the server's copy of the body is exact at a known tick, so tech-debt Decision 1's lag margin becomes a rewind to that tick (combat §3), and `henkhooft/SS3D#192` closes. The remote `CharacterController` workarounds ([entities](systems/entities.md), [furniture](systems/furniture.md) Pitfalls) go away, because the server moves every body itself.
- **Observers:** get the Phase 2 timeline, now produced by the server.
- **Audit (2026-12-04).** Paths are under `Systems/Entities/Humanoid/` unless named otherwise.
  - **The step today.** It runs every frame on the owner (`HumanoidController.HandleUpdate`, Coimbra `UpdateEvent`), not every tick. `HumanoidLivingController.ProcessCharacterMovement` reads input relative to the camera (`InputToWorld`) and eases it (`MovementInertia.Step`/`StepTurning`, `Time.deltaTime`). It then scales it by the health multiplier, the gait, sprint exertion and gear, and calls `CharacterController.Move`. Gravity is `Move(Physics.gravity)`, 9.81 m a frame used as a snap to the floor.
  - **What the step reads.**
    - Owner-local input: the camera basis, the mouse-ray aim, the run toggle, and facing holds on `Time.time` windows (`HoldFacing`, `FaceThrow`).
    - Server SyncVars: health `MovementSpeedMultiplier` (Downed crawl 0.25), stamina `ExertionPenalty`, magboots and combat mode.
    - Peer-dependent state: `HumanoidSpaceSupport.GetSupportAt` answers `Unsupported` only on the server, and a client gets `Unknown`.
  - **Other things that move the root.** Each runs on the owner from a server RPC or locally, almost all on frame time:
    - wind (`Ragdoll.Wind`, `RpcWind`) and the blast shove (`Ragdoll.Blast`, `RpcBlast`);
    - zero-G throw recoil (`TargetThrowRecoil` → `AddCoastImpulse`) and the zero-G coast and push-off (`TryProcessSpaceFloat`, `ZeroGravityRules.TractionStep`);
    - being dragged (`BodyDraggable.StepController`, tethered to the dragger's interpolated transform; `TurnAfterPull` writes rotation);
    - the Downed fall's root motion (`Ragdoll.Downed.OnAnimatorMove`);
    - the get-up's `AlignToHips`, `TurnToHips`, `StandUpClearance.ClearRoot` and recovery drift.
  - **Server writes to the root.**
    - `Ragdoll.MoveBodyTo`/`PlaceStanding` send the move to the owner too.
    - `SnapToSeat` and `CmdTryStand` (`HumanoidBodyStateMachine`) write the server copy only. The owner's next motion sample overwrites them: a latent bug, unreachable while no prefab has a `SeatAnchor`.
    - Also unowned bodies' wind and drag moves, and the ghost's `ServerTeleport`.
  - **Trust holes Phase 4 closes.**
    - `CmdMotion` checks only that the root is finite; there is no speed or distance check.
    - Sprint drain is reported by the owner (`StaminaController.CmdDepleteStaminaScaled`).
    - Ranged spread reads `CharacterController.velocity` (`CombatInteractionNetwork.GetHorizontalMoveSpeed`), and that controller is off on the server for an owned body, so a remote shooter's movement penalty is 0.
  - **Collision.** Characters collide with Characters and with BodyParts (`ProjectSettings/DynamicsManager.asset`). A walking controller is therefore blocked by other bodies' bone colliders too, including lying and ragdolled ones. No gameplay code relies on bodies blocking each other.
  - **Room under the class-size ratchet.** `BodyTimeline` (899 of 900) and `AnimationOrchestrator` (900) can't grow. `HumanoidBodyStateMachine` has 22 lines left and `CombatInteractionNetwork` 10. `HumanoidLivingController` (523) and `HumanoidController` (734) have room. New code goes in new classes.
- **Slices.** Each slice ships green, in order; the slices before P4.3 change no behaviour.
  - **P4.0 Tests that see it (Decision 10).**
    - `mppm:server-walking`: a client at 150 ms walks, runs, turns and stops on the station. The test counts the owner's corrections, like `PredictionSpikeStats`, and asserts the server's root and the owner's agree at one tick.
    - A cheat window sends a root the server wouldn't reach. It must fail today, because the server accepts it.
    - EditMode: the same inputs from the same state give the same step, at a fixed tick delta.
    - **Done (2026-12-04).** `mppm:server-walking` has a client at 75 ms each way (FishNet's latency simulator on both peers) ask the server for open floor along its W key (`WalkLineFinder`, pulled out of `BodyTimelineAutomation`). It then walks with key presses: walk, run, stop, walk back (a reversal turns it round), stop. The owner writes its root each frame and every reconcile's correction to the shared result folder. The host records its copy and checks the two with `ServerWalkingCheck` (`check_server_walk`).
      - Clocks differ between the peers, so "agree" is checked by route, not by tick: each walk's worst distance from the other's route, at most 5 cm. Both must also rest at the same spot (1 cm), and the owner's worst correction must stay under 5 cm. A per-tick comparison is left for P4.2, where reconciles do it.
      - The cheat moves the owner's root 1.5 m in one frame. The server's copy must not move further in 0.2 s than a run reaches (`HonestReach`: run speed × 0.2 s × 1.25 + 5 cm = 1.05 m).
      - The host script expects `hole` today, so the step fails if the server stops taking the cheat. P4.2 switches it to `held`, which also wants the owner pulled back by at least 1 m.
      - Three runs (load 4–5): honest 0.80–0.84 m in 0.2 s, route gap 0.1 cm, rest gap 0.00 cm, 0 reconciles; cheat 1.82–1.86 m, taken.
      - `BodyStepDeterminismTests` steps `MovementInertia` and the facing turn at 1/30 s. It checks that the same inputs give bit-identical states, and that a replay from a state saved mid-walk lands exactly where the unbroken walk did. Until P4.1 that mostly guards against hidden state in `MovementInertia`; P4.1 points it at `BodyMoveStep`. `ServerWalkingCheckTests` covers the measures.
  - **P4.1 One movement step per tick, still on the owner.**
    - Pull the living step into a pure `BodyMoveStep` with an input struct and a state struct, run once per tick on `TickDelta`, on the owner as today. Input: a world intent, run, a facing hold and the aim yaw. State: position, `TargetMovement`, inertia rate, coast velocity, vertical speed, moved share, support.
    - Turn the camera basis and the mouse ray into the world intent and the aim yaw on the input side. Run becomes an input bit. `Time.time` windows become tick counts.
    - Scale gravity by the tick, and keep it snapping to the floor.
    - The drawn body interpolates between steps, as the spike's graphic did.
    - `MovementFeelTests` move to the step.
    - **Done (2026-12-04).** The owner picked easing the root itself over a detached mover or splitting `Human.prefab` into a stepped root and a graphic child.
      - `BodyMoveStep` (`Plan`, `Turn`, `Settle`, and `StepOpen` for tests) eases the movement, turns the body and returns the step; `HumanoidLivingController.WalkStep` moves the controller by it. `BodyMoveInput` is the world intent, whether the movement turns with the heading, and a `BodyFacing` (keep, movement, aim, throw, held) with its yaw. `BodyMoveState` is the position, rotation, movement, inertia, throw turn rate, coast velocity and moved share. Gravity is still a snap to the floor (`Move(Physics.gravity)`), so there is no vertical speed; support is queried each step, not carried.
      - The step runs on `TimeManager.OnTick` at `TickDelta` (`HumanoidController.StepDeltaTime`). The owner still samples its combat aim each frame (`SampleCombatAim`: `SubmitAim` and the look-at IK); the step turns toward the latest. `HoldFacing` and `FaceThrow` windows count ticks. Sprint drain integrates over `StepDeltaTime`, since the gait is now published once a tick.
      - `BodyRootSmoother` draws the root between the last two steps each frame (PreLateUpdate, before `CameraFollow`), so the owner sees itself up to one tick late. Each tick it puts the root back on the stepped pose first, with `Physics.SyncTransforms`. A 2026-12-04 probe showed why: with auto sync off a `CharacterController` ignores a transform write and moves from where it last saw the root, so a step after a drawn frame started from the wrong place. A position another mover writes between ticks (drag, wind, the Downed fall, get-up, a teleport) stops the easing until the next step; a facing written alone is kept.
      - The owner's `Turn` is now the yaw change over a tick, not a frame. No Animator state reads it.
      - Tests: `BodyStepDeterminismTests` drives `BodyMoveStep` (every facing, a replay from 7 saved ticks, the moved share), `MovementFeelTests`' walker steps through it, and `BodyRootSmootherTests` covers the easing, the restore, another mover's push and a held facing.
      - `mppm:body-timeline` now sets the walker's aim and fires its one-shot on the tick after the step. Set from the drawn root in a frame, the aim ran 42 ms behind the stepped root it was sent with. Three runs: aim +0 ms, one-shot −38, −13 and −7 ms.
      - Validation (load 4–11): `compile`, `editmode` (6982), `mppm:server-walking` (honest 0.83 m in 0.2 s, route gap 0.3 cm, rest gap 0.01 cm, no reconciles; cheat still taken), `mppm:body-timeline`, `mppm:drag`, `mppm:float`, `mppm:downed`, `mppm:breach`, `mppm:oneshots`, `mppm:late-join-poses` and `mppm:ragdoll-observer` pass. The owner walked it on 2026-12-04 and found it works well.
  - **P4.2 Predicted walking.** This is the trade.
    - `HumanoidLivingController` (or a new `BodyMovement` beside it) replicates `BodyMoveStep` input and reconciles its state with prediction v2, with state forwarding off (Decision 20).
    - `Human.prefab`'s `NetworkObject` gets prediction and a graphical object. It's set through a `HumanPrefabRecipes` recipe, never by hand.
    - The server's step produces the root for the timeline. `CmdMotion` stops carrying the root, keeping aim and intent until they become inputs.
    - Soft contact (Decision 21): the walking controller excludes Characters and BodyParts. `Separate` pushes it off other bodies' roots, so lying bodies are walked over, as in /tg/.
    - SyncVars the step reads arrive at different ticks on the two peers, so each change costs one small correction. That is accepted, and the check counts it.
    - The ranged spread reads the server step's velocity.
    - `Protocol-Bump: yes`.
    - **Done (2026-12-04).** The owner walked it on 2026-12-04 and found it works well.
      - `HumanoidLivingController.Prediction.cs` replicates `BodyMoveReplicate`: the world intent, flags (walks, run, faces aim, has root, no gravity, halt), the facing and its yaw, and the owner's tick. It reconciles `BodyMoveReconcile`, the `BodyMoveState` fields. Owner and server run the same `WalkStep`. On `OnPreTick` the root goes back on the stepped pose (`BodyRootSmoother.BeginStep`) before FishNet replays; `OnTick` steps; `OnPostTick` creates the reconcile. The server's `CharacterController` is on only during its step.
      - `BodyPredictionPrefabSetup` (in Run All Human Prefab Recipes) turns on prediction on `Human.prefab`'s root `NetworkObject`, type Other, with state forwarding off and no graphical object: `BodyRootSmoother` draws the root. `BodyChannelPrefabTests` checks it.
      - Until P4.4 and P4.5, drags, wind, blasts, floating, the Downed fall and the get-up still move the owner's root. The owner reports how far the root moved since its last step (`RootOffset`, an offset, not a place). The server takes it through `OuterRootPermit`: up to 2 cm always, and up to 1.5 m a tick only while it knows such a mover works (floating, dragged, not in Locomotion, ragdolled, controller off, a wind or blast RPC sent) and for 1.5 s after. An offset it refuses drops out of the owner's replays, so the owner converges. This leaves a trust hole P4.4 and P4.5 close: a modified client can move up to 1.5 m a tick while floating or dragged. The server's own moves (`MoveBodyTo`, `PlaceStanding`) call `TakeServerMove`, so the owner doesn't report them.
      - The input carries the owner's tick, mapped onto the server's like the motion (`OwnerTickOffset`). The server stamps its stepped root on that tick, with the aim the owner sent for it (`ServerStepMotion`). The root in `CmdMotion` is ignored; P4.7 deletes it. The host draws a remote body at its render tick (`BodyRootSmoother.DrawAt`). Its ground check reads the stepped root (`ServerRoot`): read from the drawn root, a body just placed over space was back on the floor for a frame, and Floating flipped off and on.
      - A late input is stood in for by the last, without its root (`ServerMoveInputs`). The server sanitises every input (`BodyMoveReplicate.Sanitize`).
      - Soft contact (Decision 21): the walking controller's `excludeLayers` is Characters and BodyParts, and `BodySoftContact.PushOn` pushes a walker off every standing body it overlaps, at up to 4.5 m/s. Lying bodies don't push.
      - The ranged spread reads the server step's velocity (`StepVelocity`).
      - An owner that can't see the tiles under it yet floats when the server says it does (`ServerSaysFloating`). A body the server placed over space could get its Floating before the reconcile moved it. The owner then cleared Floating on the old floor and held its walk at the new spot for good, since the server's state never changed again.
      - Tests: `BodyMoveNetTests` (the permit, soft contact, late input, sanitising) and the prediction check in `BodyChannelPrefabTests`. `mppm:server-walking` expects `held`. Honest: 162 reconciles, none moved the owner 1 cm. Cheat: the server held it back, and the owner was pulled back 146 cm. `mppm:float` now has the host place the client's body (`float_client`), since a client's own teleport is a cheat, and blows the wind 2 s later: an unsuited body suffocates in vacuum after about 6 s, which floored it.
      - Validation (2026-12-04): `compile`, `editmode` (6993, one ignored), `mppm:server-walking`, `mppm:drag`, `mppm:float` (3/3), `mppm:downed`, `mppm:breach`, `mppm:oneshots`, `mppm:late-join-poses` and `mppm:ragdoll-observer` pass. `mppm:body-timeline` passed 3/3 (aim mean 0–3 ms, worst 0–42 ms). It failed once right after the EditMode run, with aim worst +55 and +74 ms against the 50 ms bound (mean +8 ms).
  - **P4.3 Sprint drain on the server.** The server's step drains stamina from the run bit. `CmdDepleteStaminaScaled` goes. The owner predicts the drain and gets corrected through the exertion SyncVar.
    - **Done (2026-12-04).** The correction rides the movement reconcile, not the SyncVar: a SyncVar arrives at no particular tick, so a replay from it would read the wrong speed below 25 % stamina.
      - `WalkStep` returns how hard the body sprinted (`BodyExertion.DrainFraction`: the run gait scaled by the share it really moved, 0 with no keys, as the owner's `OnSpeedChangeEvent` drain was), and `Move` hands it to `StaminaController.StepSprint`. On the server (a client's body or the host's own) it drains the pool and resets the regen delay; on a client owner it steps `PredictedExertion`, replays included.
      - `BodyMoveReconcile.Exertion` carries the server's pool at the tick: the penalty, the drain and regen a second in penalty units, and the seconds since the last sprint. The owner's replay steps on from it, regen included. Before the first reconcile the owner reads the synced penalty.
      - The step reads `StaminaController.StepExertionPenalty` (pool on the server, prediction on a client owner, the SyncVar elsewhere), and so does `LocomotionPlaybackRate`. The HUD, combat and the breathing cue keep the synced value.
      - Gone: `CmdDepleteStaminaScaled`, the owner's 0.2 s drain batching and `StaminaController`'s `OnSpeedChangeEvent` subscription (its `_player` field too). `IStamina` gained `RegenPerSecond`.
      - To fit `HumanoidLivingController` under its 900 lines, `CaptureLivingCoastVelocity` now reuses `WorldSpeedPerGaitFor`, so a body walking off into space coasts at its walking speed with worn gear's factor included, as it really walked.
      - Tests: `PredictedExertionTests` (the prediction follows the server's pool tick for tick through a sprint and the rest, a replay from a reconciled tick lands on the server's, bounds, the drain fraction). `mppm:server-walking`'s honest walk now asserts the server's pool drained (peak at least 0.02) and the owner's predicted peak sits within 0.01 of the server's: 0.087 and 0.087 at 150 ms.
      - No hand check: the owner couldn't easily run a client to exhaustion (2026-12-04), so the automated checks stand for it.
      - Validation (2026-12-04, load 2–5): `compile`, `editmode` (7001 of 7002, one ignored), `mppm:server-walking` (0 reconciles moved the owner), `mppm:float`, `mppm:drag`, `mppm:downed`, `mppm:body-timeline` and `mppm:oneshots` pass. `Protocol-Bump: yes` (the reconcile grew, an RPC went).
      - After merging upstream develop (#1606, #1610, #1614) the same day: `compile`, `editmode` (7006 of 7007) and `mppm:server-walking` pass. `mppm:body-timeline` passed 4 of 6 at load 6–9: once right after the EditMode run (watcher aim +95 ms mean), and once on a single presentation sample (+66 ms). The merge touches nothing on the body's clock, so this is the known load flake.
  - **P4.4 Zero-G and outside pushes into the step.**
    - Floating and coast velocity become reconciled state. Support comes from the server's map and is never queried on the client.
    - Push-off stays predicted: its reach overlap hits walls and floors only, which match on both peers.
    - Wind, blast and throw recoil become impulses the server adds to its step at a tick. `RpcWind`, `RpcBlast` and `TargetThrowRecoil` go. The owner sees a shove when the reconcile brings it, about a round trip late; Decision 13 accepts that.
    - **Done (2026-12-04).**
      - `BodyMoveState` (and so `BodyMoveReconcile`) carries `Floating`, the coast, the felt wind and a blast's shove; the rules are pure in `BodyPushStep` (`BodyPushStepTests`). The owner's input always carries its keys, and the step floats or walks by the state's `Floating`.
      - Only a peer that is the server decides floating, each step, from its map (`HumanoidLivingController.TakePushes`, `BodyPushStep.SetFloating`), and sets the Floating body state there. Entering the float, the body coasts with the walk's velocity at that tick, or else with the coast it carries. `ServerReconcileSpaceSupport` now packs Floating only for bodies no one owns. The owner never decides floating; its own `Unknown` support only skips gravity while no floor collider is under it (`OwnerHasNoFloor`). `TryProcessSpaceFloat`, `_lastGroundedVelocity`, `ServerSaysFloating` and the #124 workaround are gone: the server captures the coast on the tick it floats the body, and the reconcile brings both.
      - Push-off stays predicted: the step's reach check (`ZeroGravityReach`) sees walls and floors on both peers.
      - Wind: `Ragdoll.ServerApplyWind` keeps the gust on the server (`ServerWindTarget`), and the step eases the felt wind toward it, drifting an upright body or dragging a floating one's coast. The owner holds the last wind its reconcile brought, so a steady gust replays exactly and only its start and end arrive late.
      - A blast on a standing or floating owned body is a shove the server's next step takes (`ServerShove`, `ServerBodyPushes`); a throw's recoil is a coast impulse there (`ServerAddCoastImpulse`). `TargetThrowRecoil` is gone. `RpcWind` and `RpcBlast` stay only for a body lying knocked down: its owner simulates the bones until Phase 5. The owner no longer moves an upright body in the wind or a shove (`Ragdoll.TickWind`/`TickBlastShove` do so only for bodies no one owns).
      - A get-up's ragdoll drift (M15 R2) is the owner's to know until Phase 5, so its next input reports it (`BodyMoveFlags.Drift`); the server adds it to the coast only while the permit is open after a ragdoll (`OuterRootPermit.IsOpen`), capped at run speed.
      - Floating and wind no longer open `OuterRootPermit`, and `ServerOpenOuterRoot` is gone: the trust hole is down to drags, the Downed fall and the get-up (P4.5).
      - Found on the way: on a death `Human.RpcDestroyComponents` destroys the living controller without `OnStopNetwork`, so since P4.1 its tick handlers stayed on the `TimeManager`, threw `MissingReferenceException` each tick and skipped every later tick handler. `scenarios:Environment` hung after `CriticalAndDeadInSpace_RagdollIsWeightless` for it. `TickHandlers` now remembers the source and the controller leaves it in `OnDestroyed` too.
        FishNet still calls `OnOwnershipClient` and `OnStopNetwork` on the destroyed component later, and both touched `transform`; they now skip that. The exception in `OnStopNetwork` aborted the corpse's despawn on the client, so the next scenario's fresh body never spawned.
      - Validation (2026-12-04, load 1–3): `compile`, `editmode` (7019 of 7020, one ignored), `scenarios:Environment` (32/32), `mppm:server-walking`, `mppm:float` (wind carried the floating client 1.1–1.3 m), `mppm:breach`, `mppm:drag`, `mppm:downed` and `mppm:body-timeline` pass. `mppm:blast` sees the shove reach the client through the reconcile, then fails its known check ("a weak blast floored the body", failing since S2a). Not from this slice: `scenarios:Explosives` fails `C4_CracksFreshHullWithoutVenting…` on the plenum drawing at detonation (2 of 2 runs), and `scenarios:EvaGear` fails `Boots_…`/`Gloves_AreOneItemOn…` on unequip timing; neither touches body movement, and neither was checked on the parent commit. `PushesOffAStructure` now lets the walk come to rest before re-floating: a body put out over space mid-walk coasts on with that walk, which the old owner-side float missed when the server's Floating flip came first.
      - `Protocol-Bump: yes` (the replicate and the reconcile grew; `TargetThrowRecoil` went).
  - **P4.5 Steps the owner doesn't control.**
    - While the body falls Downed, is dragged, is seated or lies ragdolled, the owner's input is ignored and the server alone moves the root. The reconcile carries the result.
    - Dragging: the tether reads the dragger's server position. `TurnAfterPull` moves into the server step.
    - The Downed fall's root motion plays on the server only. The crawl is ordinary walking at 0.25.
    - Until Phase 5, the owner simulates the ragdoll. At get-up, the server takes the owner's last pose root once, inside `PoseRelayGuard`'s bounds, and the step continues from there.
    - **Done (2026-12-04).**
      - The owner reports no root any more: `BodyMoveFlags.HasRoot`, `RootOffset`, `RootYaw`, `OuterRootPermit` and the owner's `CarryOuterMove` are gone. A root the owner moved itself (a cheat) is corrected by the reconcile, so `mppm:server-walking`'s 1.5 m cheat is still held.
      - Drag: for a body an owner steps, `BodyDraggable.TryServerPull` gives the rope's move (tether and `TurnAfterPull`) to the server's step (`ServerOnlyMovers`), which reads the dragger where its own step left it: every stepped body is at its stepped root during the tick. The owner no longer steps its controller toward the tether; `BodyDraggable.Update` still does it for a body no one owns. A ragdoll's bones are still pulled by the owner until Phase 5.
      - Downed fall: `Ragdoll.OnAnimatorMove` hands the fall clip's travel to the server's step for an owned body (`ServerRootMotion`, `ServerAddFallMotion`), and the owner doesn't move. The owner takes the reconcile and eases the root between ticks while the fall plays (`StepMovesRoot`, `Ragdoll.IsPlayingDownedFall`), though its living controller is off. The server's animator picks the fall clip from the gait it draws, so it can pick a different clip from the owner's; the root is the server's either way.
      - Get-up: each peer still blends its own bones from its last pose and runs `TurnToHips`/`ClearRoot`. The owner ignores reconciles while a ragdoll or a blend has the root. When its blend gives the root back (`Ragdoll.Walk`, `PlayDownedPose`), its next input carries the root and yaw (`BodyMoveFlags.GetUp`) with the drift. The server takes the root once a window, within 1.5 m of its own (`GetUpWindow`, which replaced the permit), so replays and the server agree, and no pop is left when the ragdoll moved after the server started its get-up. The pose stream has no position bound, so the owner places a ragdoll's root anyway until Phase 5; the get-up root adds no new trust. In the MPPM runs the server's and owner's get-up roots matched (0.000 m, 3 get-ups) on a still ragdoll.
      - Seated: `ServerMayWalk` already refuses (`CanMove` false), and no prefab has a `SeatAnchor`; the seat placement is P4.6's.
      - Measured with a temporary probe (removed): while dragged or falling the owner's root moves 2–8 cm a tick by reconcile alone, which is the drag or fall itself, a round trip late (Decision 23). The 5–14 cm moves on standing bodies in `mppm:ragdoll-observer` come from three players spawning side by side, where soft contact pushes them apart (Decision 21); the 6–7 m ones are the scenario's server placement.
      - Validation (2026-12-04): `compile`, `editmode`, `mppm:drag` (owner dragged 3.98 m through the airlock), `mppm:downed`, `mppm:server-walking`, `mppm:float`, `mppm:ragdoll-observer`, `mppm:body-timeline` and `mppm:late-join-poses` pass. `mppm:blast` fails only its known check ("a weak blast floored the body"). `ragdoll-observer` failed once at load 12 (judder and a recovery wait) and once when Player 3 threw at `ready` (MPPM start-up), then passed 3 runs.
      - `Protocol-Bump: yes` (the replicate lost `RootOffset`/`RootYaw` and gained `GetUpRoot`/`GetUpYaw`).
  - **P4.6 One way for the server to move a body.** `BodyMover.ServerTeleport(position, rotation)` writes the server's step state and marks a teleport. The owner snaps without smoothing. Seats, station-bounds rescue and `PlaceStanding` use it, which fixes the seat bug.
    - **Done (2026-12-04).**
      - `BodyMover.ServerTeleport(body, position, rotation)` places the root through its `CharacterController`. For a living body, `HumanoidLivingController.ServerTeleport` also puts the step's state at rest there (`BodyMoveStep.Teleport`: no movement, coast or shove) and counts the teleport. `BodyMoveReconcile.Teleports` carries the count. When the owner sees a new count, it restarts its drawn root from the reconciled spot (`BodyRootSmoother.Restart`). FishNet reconciles after `OnPreTick` and before `OnTick`, so without the restart the owner drew one tick sliding across from the old spot.
      - No RPC tells the owner any more: `TargetPlaceStanding` and the standing half of `TargetMoveBodyTo` are gone, along with `Ragdoll.ServerPlaceStanding` and `TakeServerMove`. An RPC sent beside the reconcile could arrive before older reconciles, so the owner popped back and forth. The station-bounds rescue still moves a knocked-down body's bones on the owner (`TargetMoveBonesTo`), because the owner simulates them until Phase 5.
      - Seats: `SnapToSeat` and `CmdTryStand` go through `BodyMover`, which fixes the latent bug (the owner's next sample overwrote the server-only write). Still unreachable in play: no prefab has a `SeatAnchor`.
      - Watchers see the jump in the timeline. A move over 1 m jumps (`BodyMotionSample.TeleportMetres`); a shorter one, such as a seat snap, is eased over one tick. `BodyTimeline` is at its line cap, so a teleport bit in the motion sample is left for later.
      - The ghost keeps its own `HumanoidGhostController.ServerTeleport` (open question 3).
      - Tests: `BodyRootSmootherTests` covers a teleport before and after the step, and `BodyMover.Place`. `mppm:server-walking` now checks the owner's first frame away from its old spot, read at end of frame after the draw: it must be within 10 cm of the placement. With the restart disabled it fails (a frame drawn 6.3 m short); with it, 0.0 cm. The owner first waits for its root to rest, because the first reconcile after the spawn can still move it.
      - Validation (2026-12-04, load 2–6): `compile`, `editmode` (7020 of 7021, one ignored), `mppm:server-walking`, `mppm:float`, `mppm:drag`, `mppm:body-timeline` and `mppm:downed` pass.
      - `Protocol-Bump: yes` (the reconcile grew).
  - **P4.7 Close.**
    - Delete what the owner no longer sends: the root in `CmdMotion`, and its `OwnerTickOffset` use if nothing else needs it.
    - Range checks read the server's body at the input's tick. Measure whether `RangeLimit` still needs a lag margin (TECH_DEBT P1.9, `henkhooft/SS3D#192`).
    - Update the entities and networking-session maps.
    - Rerun `mppm:float`, `mppm:drag`, `mppm:downed`, `mppm:blast` and `mppm:body-timeline`.
- **Open questions for the owner.** Each has the agent's recommendation; none blocks P4.0–P4.2.
  1. **Shoves arrive late.** Settled 2026-12-04: accepted (Decision 22).
  2. **Downed fall.** Settled 2026-12-04: the fall's root motion plays on the server only, and the owner sees the result (Decision 23).
  3. **Ghosts and silicons.** They keep their client-side movers in Phase 4. Ghosts have no gameplay effect, and the borg's `ThreadController` is its own mover. Recommended: leave both for later.
- **Done when:** a client with simulated latency walks, sprints, floats and crawls with no visible correction at 150 ms; a client sending a position the server would not reach is corrected; `Protocol-Bump: yes`.

## Phase 5 — Ragdolls on the server

The server simulates every ragdoll, living or dead. The owner sees its own body through the Phase 1 snapshot like everyone else.

- **Change:** `Ragdoll.IsRagdollPhysicsAuthority` always names the server. Blast, wind and push impulses apply on the server only; the RPCs forwarding them to the owner go.
- **Drag:** `BodyDraggable` and `RagdollSmoothing` run on the server.
- **Cost:** the owner sees its own collapse about one round trip late. It has no control while ragdolled, and everyone now sees the same fall (Decision 13).
- **Done when:** `mppm:ragdoll-observer` passes with the owner as one of the observers, and a playtest's counters show the server's physics time with ragdolls on it.

## Testing

- `validate.sh --steps mppm:ragdoll-observer` (`RagdollObserverAutomation`): exists; the Phase 1 regression check.
- Phase 1 adds a hips-agreement check to it; Phase 2 adds `mppm:body-timeline` (`BodyTimelineAutomation`, arithmetic in `BodyTimelineSkew` with EditMode `BodyTimelineSkewTests`). A client walks a clear straight line, tying aim yaw to the distance walked, firing a one-shot at 1 m and breaking into a run at 1.5 m; the server collapses it at 3.5 m of its own copy. The server and a second client measure each channel's skew against the root they show. `assert_body_timeline <channels>` fails for each channel listed whose skew is over 50 ms; each slice adds its channel to the scenario files. Each viewer's frames land in `Temp/mppm-automation/body-timeline-<viewer>.csv`. Phase 4 adds a latency scenario and a cheating-client scenario.
- `mppm:late-join-poses` (`LateJoinPoseAutomation`, S5): a client rejoining after the host's body knelt or went Downed sees that loop state in its Animator.
- EditMode `BodyChannelPrefabTests`: `Human.prefab`'s `NetworkTransform` and `NetworkAnimator` counts, which only fall.
- The Decision 1 guard and the Phase 3 FishNet 3 ban are rules in the Roslyn analyzer gate, which runs in CI.
- Each phase runs `compile,editmode` plus the `mppm` steps above; Phase 3 also runs every `mppm` step and one `sandbox` run.

## Related docs

- [entities](systems/entities.md) — body presentation, ragdoll, and the Pitfalls this effort retires
- [networking-session](systems/networking-session.md) — FishNet patches and the protocol trailer
- [tech-debt paydown](2026-11_tech-debt-paydown.md) — Decision 1 (server derives positions), P3.2
- [procedural humanoid animation](2026-11_procedural-humanoid-animation.md) — the presentation layer that consumes the timeline
- [atmos edge flow](2026-11_atmos-edge-flow.md) — wind and prediction
- [game versioning](2026-10_game-versioning.md) — `Protocol-Bump` trailer
