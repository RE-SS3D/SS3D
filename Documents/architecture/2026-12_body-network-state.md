> Implements: Documents/design/networking.md §2 (no control input reaches a character from anyone else), §10 (server authority over outcomes); Documents/design/combat.md §3 (what you can't see, you can't hit), §5 (knockdown is always legible: everyone around sees the body fall)
> Touches systems: entities, networking-session, combat, interactions-runtime, atmospherics, inventory, and every networked system in Phase 3
> Status: planned

**Progress:** Planned on 2026-12-02 from the ragdoll observer bugs fixed in `henkhooft/SS3D#1587` and on `fix/aim-snap-and-ragdoll-sync`. No phase started. The owner's answers to the [open questions](#open-questions-for-the-owner) set the timing.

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

Proposed by the agent; the owner confirms or overrides them in the [open questions](#open-questions-for-the-owner).

1. **One timeline per body.** After Phase 2, one component replicates a body's state, and nothing else on the body sends continuous state. A guard test fails on any new `SyncVar`, `NetworkTransform` or `NetworkAnimator` on a body component outside it, with an allowlist that only shrinks (tech-debt Decision 8).
2. **Everything replicated carries the tick it belongs to.** Observers show the body at one render tick, a fixed interpolation delay behind the newest data, and apply every value and event at the tick stamped on it. Arrival order, declaration order and hand-tuned delays stop mattering.
3. **Continuous state and events travel differently on the same timeline.** Pose, position, aim and velocity go unreliably every tick while they change, quantized. Discrete changes (presentation, one-shots, hit direction, drag) go reliably, stamped with their tick. The tick is the shared part, not the packet.
4. **The producer is one seam.** The owner produces the body's state today. Phases 4 and 5 move that to the server. Consumers on other peers do not change when the producer does.
5. **Presentation stays local.** Gait, IK, `ProceduralHumanoidAnimator`, `RagdollPoseBlend` and `RagdollSmoothing` run on every peer from the timeline and are never replicated. This is already true; the effort keeps it true.
6. **Consolidate before porting.** Phases 1 and 2 build on FishNet 3 with APIs that barely change in 4 (unreliable RPCs or broadcasts, the tick), so the port has less to convert.
7. **The port changes no behaviour.** Phase 3 is one PR plus re-applying the four `SS3D patch` edits, with a `Protocol-Bump: yes` trailer ([game versioning](2026-10_game-versioning.md)). No feature or fix rides along.
8. **Predict walking, not ragdolls.** Rolling back and replaying about 14 jointed rigidbodies every correction is expensive and jitters. Ragdolls are simulated in one place and interpolated everywhere else.
9. **Tick rate stays 30.** Phase 4 measures before anything changes it.
10. **Each refactor starts with a test that can see the bug class.** `mppm:ragdoll-observer` is the model: a second client measures what it shows against what the server has ([testing philosophy](2026-11_testing-philosophy.md) rules 1–4).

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
- **Done when:** `mppm:ragdoll-observer` passes, plus a new check that the hips seen by a watching client stay within a few centimetres of the server's at the same tick through a fall, a roll and a drag. Bandwidth per ragdolled body is measured and no higher than today.

## Phase 2 — One timeline per body

Fold every channel in the starting-state table into one body-state component, on the same principle as Phase 1.

- **Continuous state, every tick while it changes:** root position and facing, aim yaw and pitch, locomotion velocity, movement intent, injury weights. This takes over from the root `NetworkTransform` and seven `HumanoidBodyStateMachine` SyncVars.
- **Events, reliable and tick-stamped:** presentation (`Ragdoll._presentation`, `_knockdownPush`), one-shots with their hit direction as one event, body state (sit, stand, combat mode), drag start and end, the procedural flag.
- **Ragdoll pose:** the Phase 1 snapshot joins the same timeline.
- **NetworkAnimator:** removed if every Animator parameter it carries can be derived from the timeline on each peer. Phase 2 audits which ones it carries first.
- **Delete:** `_showIntentAt` and `InterpolationSeconds`, the trigger sequence workaround, the declaration-order dependency, and the owner RPCs that only exist to set a SyncVar for others.
- **Guard:** the Decision 1 test lands at the start of the phase, with today's channels allowlisted, and the allowlist reaches zero by the end.
- **Done when:** a watching client shows aim, gait, one-shots and presentation at the same tick as the root, measured by an `mppm` scenario; the guard's allowlist is empty; `Protocol-Bump: yes`.

## Phase 3 — FishNet 4 port

Upgrade the vendored FishNet to the current 4.x release, in one behaviour-neutral PR.

- **Mechanical work:** `[SyncVar]` fields become `SyncVar<T>` fields read through `.Value`; `SyncObject` attributes go away; custom sync types take the renamed members (FishNet's [upgrading API](https://fish-networking.gitbook.io/docs/guides/upgrading-api) page). Most of it can be scripted.
- **Patches:** re-apply the four `SS3D patch` edits, or drop one where 4.x fixes the bug upstream. Each kept patch stays marked.
- **Timing:** a short freeze on other networked work, because the port touches most networked files. The owner picks the window.
- **Done when:** compile, EditMode, every `mppm` scenario and one `sandbox` run pass, and a playtest build behaves the same as the last 3.x build. `Protocol-Bump: yes`.

## Phase 4 — Server-authoritative walking

The owner sends input per tick; the server and the owner both simulate it with FishNet 4's prediction v2; the server's result wins.

- **Go/no-go spike first:** one predicted `CharacterController` body on the current map, measuring how it feels at 100–150 ms round trip, how often it corrects, and the server's CPU for 8 and 30 bodies. The owner decides after reading the numbers.
- **Input:** movement intent, sprint, aim, combat mode, jump or push-off. Everything else the owner sends today as a position or velocity goes away.
- **Replicated state:** position, velocity, floating and support state, the Downed crawl.
- **Moves into the simulated step:** wind and zero-G drift (`Ragdoll.Wind`, `HumanoidSpaceSupport`), the Downed fall's root motion, sprint drain. [Atmos edge flow](2026-11_atmos-edge-flow.md) already notes wind must move.
- **Pays off:** the server's copy of the body is exact at a known tick, so tech-debt Decision 1's lag margin becomes a rewind to that tick (combat §3), and `henkhooft/SS3D#192` closes. The remote `CharacterController` workarounds ([entities](systems/entities.md), [furniture](systems/furniture.md) Pitfalls) go away, because the server moves every body itself.
- **Observers:** get the Phase 2 timeline, now produced by the server.
- **Done when:** a client with simulated latency walks, sprints, floats and crawls with no visible correction at 150 ms; a client sending a position the server would not reach is corrected; `Protocol-Bump: yes`.

## Phase 5 — Ragdolls on the server

The server simulates every ragdoll, living or dead. The owner sees its own body through the Phase 1 snapshot like everyone else.

- **Change:** `Ragdoll.IsRagdollPhysicsAuthority` always names the server. Blast, wind and push impulses apply on the server only; the RPCs forwarding them to the owner go.
- **Drag:** `BodyDraggable` and `RagdollSmoothing` run on the server.
- **Cost:** the owner sees its own collapse about one round trip late. It has no control while ragdolled, so nothing is lost but immediacy. The owner confirms this is acceptable.
- **Done when:** server physics time for 8 and 30 ragdolled bodies is measured and within budget; `mppm:ragdoll-observer` passes with the owner as one of the observers.

## Open questions for the owner

1. **Timing against Playtest 1.** Proposal: Phase 1 may land before Playtest 1, because it fixes glitches players see; Phases 2–5 come after it.
2. **The Phase 3 freeze window.** When can networked work pause for a few days?
3. **Owner latency on its own collapse (Phase 5).** Acceptable, or should the owner keep simulating its own ragdoll and the server only check it?
4. **Bandwidth budget per body.** Proposal: measure today's per-body send rate in Phase 1 and treat it as the ceiling.
5. **Phase 4 go/no-go.** Confirm that the spike result decides it, and that a no-go keeps Phases 1–3 shipped and closes this effort without Phase 4 and 5.

## Testing

- `validate.sh --steps mppm:ragdoll-observer` (`RagdollObserverAutomation`): exists; the Phase 1 regression check.
- Phase 1 adds a hips-agreement check to it; Phase 2 adds an `mppm` scenario that measures aim, gait and one-shots against the root on a watching client; Phase 4 adds a latency scenario and a cheating-client scenario.
- The Decision 1 guard is EditMode, in the `AssetAudit` assembly with the tech-debt G1 audit.
- Each phase runs `compile,editmode` plus the `mppm` steps above; Phase 3 also runs every `mppm` step and one `sandbox` run.

## Related docs

- [entities](systems/entities.md) — body presentation, ragdoll, and the Pitfalls this effort retires
- [networking-session](systems/networking-session.md) — FishNet patches and the protocol trailer
- [tech-debt paydown](2026-11_tech-debt-paydown.md) — Decision 1 (server derives positions), P3.2
- [procedural humanoid animation](2026-11_procedural-humanoid-animation.md) — the presentation layer that consumes the timeline
- [atmos edge flow](2026-11_atmos-edge-flow.md) — wind and prediction
- [game versioning](2026-10_game-versioning.md) — `Protocol-Bump` trailer
