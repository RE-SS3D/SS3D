# Procedural humanoid animation review

Branch `feature/procedural-humanoid-animation` at `d69469962`, base `develop`. Reviewed 2026-11-30; the owner's decisions and in-game checks were added the same day. The review changed no code. **The plan was built afterwards: read [Implementation status](#implementation-status-2026-11-30) first** (what is done, the decisions to check, what is not verified).

## Summary

1. **Not ready to merge:** a knocked-down player can drop their item, and the size ratchet, a gait test and the in-game walking check fail.
2. **Legs are the biggest look problem:** after a quick turn a trailing foot is dragged off the floor, strafing legs pass through each other, and knees snap at lift-off.
3. **Turns read snappy, not smooth:** the head whips at up to 940°/s yet leads the hips by only 62 ms, and planted feet spin up to 120° under the body.
4. **Walking responds well** (first foot lifts at 67 ms, 90% speed at 367 ms); combat facing (90% at 650 ms, kept by the owner) and rapid direction tapping (a third of the speed lost) are the slow spots.
5. **Cost is about 150–165 µs per body in the Editor**, on client and server alike: 9–10 ms a frame at 60 bodies, no level of detail, and about 100 B of garbage per body per frame.

**Not measured:** a player or server build, multiplayer, `visual`, and the feel of the drop toss, knockdown push and get-up. See [Gaps](#gaps).

## Owner decisions (2026-11-30)

- **On by default stays.** The procedural body replaces the Animator system, and there will be no toggle to turn it off.
- **Class splits come after the fixes.** The size ratchet stays red until then.
- **Combat facing speed and the sharp-turn slowdown stay as they are** (former F1 and F2, closed).

## How to read this

- **[M]** measured in this review. **[I]** inferred from the code.
- **Severity:** Blocker (stops a merge), High (players see it often), Medium (players see it sometimes, or it slows development), Low (polish).
- **Size:** S up to half a day, M 1–3 days, L a week or more.
- Paths without a folder are under `Assets/Scripts/SS3D/Systems/Entities/Humanoid/`. `Animator.cs` means `Procedural/ProceduralHumanoidAnimator.cs`; `Gait.cs` means `Procedural/GaitGenerator.cs`; `Settings.cs` means `Procedural/ProceduralBodySettings.cs`.

## Findings

### Blockers

| ID | Area | Severity | Evidence | Player-visible effect | Proposed fix | Size |
|---|---|---|---|---|---|---|
| A1 | Architecture | Blocker | [M] In a hosted round, pressing Q while knocked down dropped the held taser (`CanUseHand` false; the same key press works standing). `Inventory/Containers/Hand.cs:215-226`: `CmdDropHeldItem` checks only that the hand holds something; the path it replaced re-checked the body and hand. `Inventory/Containers/Hands.cs:246-258` does not check either. Breaks the pitfall at `Documents/architecture/systems/inventory.md:152`. | A knocked-down player can drop and toss their item. | Refuse unless `CanUseHand` and the body can act; add a scenario check with the key. | S |
| B2 | Look | Blocker | [M] `ProceduralBody_Walks_WithAFootOnTheFloor` fails twice: a foot down in 67/80 and 48/59 frames (needs 95%). Offline replay at body scale 0.954: 83–85% at 30 Hz, 91% at 40 Hz, 92% at 60 Hz; with turn cadence off, 95% at 30 Hz and 100% at 40 Hz. In the failing frames the planted foot is 33–50 cm behind, its heel raised 36–50° (50° is the limit), its ball up to 7 cm above rest height. `Gait.cs:334-336`, `Gait.cs:542-582`, `Animator.cs:628-650`. | After a quick about-turn a "planted" foot lifts and trails in the air; at low frame rates a walk start can hop with both feet up. | Ease `StrideFrequency` instead of switching it with the yaw rate, and step at once when a planted leg cannot reach even with the heel fully up (today only past `CatchUpDistance`, 0.66 m). Then retune the cap: lowering it alone does not work (table in [Turn cadence](#turn-cadence)). | M |
| B3 | Look | Blocker | [M] `Turnaround_FeetPivotInsteadOfTwistingOrJumping` fails: a foot moves at 13.6 m/s (limit 12), `Tests/EditMode/ProceduralAnimation/GaitGeneratorTests.cs:340`. With `MaxTurnStrideFrequency` 0 it is 6.6 m/s; the pre-tuning foot spacing gives 14.2 m/s, so the 11-30 spacing values are not the cause. | A foot flicks across the floor at the end of a turnaround. | Same change as B2. | with B2 |
| B4 | Architecture | Blocker | [M] `ClassSizeRatchetTests` fails on four files (cap 900): the viewer 4071, the animator 3258, `Gait.cs` 996 (reported as `GaitSettings`; new since the effort doc listed three), the floor partial 988 (reported as `ProceduralFloorPhase`). The last is part of the animator, so the animator is really about 4250 lines. `Tests/AssetAudit/ClassSizeRatchetTests.cs:115-122`. | None directly; CI is red. | See [Size ratchet splits](#size-ratchet-splits). After the other fixes (owner). | L |

### Look

| ID | Area | Severity | Evidence | Player-visible effect | Proposed fix | Size |
|---|---|---|---|---|---|---|
| L1 | Look | High | [M] Combat strafing at walk: shin centre lines under 11 cm apart in 180–262 of 1410 frames (13–19%), minimum 0.1 cm; the ragdoll's shin capsules are 6 cm in radius. Run: 164–239 frames. Peaceful pose: 141. `Gait.cs:881-905`, `Gait.cs:934-960`. | Legs pass through each other whenever a fighter circles. | For crossovers, take more fore-aft clearance (`CrossOverClearance` and the bulge cap) and a higher swing; or shuffle without crossing at walk speed. | M |
| L2 | Look | High | [M] The knee pole jumps 28° (p95), up to 34°, in the frame a foot lifts (worked out from the gait's foot and landing yaw). Of the leg-bone steps over 25° in one frame, 8 of 11 in the zig-zag and 10 of 26 on 90° turns are within a frame of a lift-off or landing. A foot turns up to 53° in one frame on walking turns. A stagger's stumble turns a foot 51–54° in one frame (cause not traced). [I] cause of the lift-off snap: `Animator.cs:656` switches the pole from the foot's facing to halfway to the landing facing at once. | Knees and lower legs snap during turns. | Weight the lead toward the landing facing by swing progress (zero at lift-off and landing). | S |
| L3 | Look | High | [M] Head yaw peaks at 721–939°/s in turns (458–511 with the turn lead off). On a 90° turn the head reaches 45° at 82 ms and the pelvis at 144 ms; with the lead off, 133 and 144. The head leads the chest by only 7 ms. [I] the owner's target jumps up to ±60° when a key flips, and `StabilizeHead` takes back half of the lower bones' share before adding the head's own, so at full lead the head is 12° ahead of the chest. `Animator.cs:616-624`, `787-797`, `Settings.cs:138-147`. | The head and chest flick ahead instead of leading smoothly. | Rate-limit the lead (about 360°/s) and give head, chest and spine their own, successively slower smoothing. More lead time needs F3. | S |
| L4 | Look | Medium | [M] In walking turns pelvis yaw peaks at 484–821°/s while the root stays under 430; `PelvisFollowFeet` 0 lowers the 90°-turn peak from 821 to 677. Chest against pelvis reaches 70° (p95 50° in a walking reversal, 38° without the follow). `Animator.cs:518-520`. | Hips whip with the feet; the torso wrings past a natural twist. | Smooth the feet's average yaw (about 0.1 s) before the hips follow it; cap chest-to-pelvis twist near 45°. | S |
| L5 | Look | Medium | [M] Planted feet pivot up to 63–120° in one stance; the ball sweeps 4.6–8.9 cm per stance (median) in turns and zig-zags. `Gait.cs:699-706`. With `TurningFootTwist` 50 the sweep falls to 1.8 cm on 90° turns, but knee-to-foot over 25° rises from 2% to 6%. | Feet skate round on the spot during turns. | After L2 and B2, re-plant when a pivot would pass about 30° instead of rotating further. Needs the owner's eye. | M |
| L6 | Look | Medium | [M] Using the owner's intent makes rapid zig-zags worse (knee-to-foot over 25° in 27% of frames against 3% without) and circling input better (shins under 11 cm: 0 frames against 81). `Gait.cs:800-831`, `Procedural/ProceduralGameBody.cs:158-159`. | The player's own legs twist more than other people see. | Ease the intended velocity (0.1–0.2 s) before predicting landings. Do this before replicating intent (F6). | S |
| L7 | Look | Low | [M] Viewer course (ramps and stairs): planted ankles more than 3 cm off target in 5.4–5.6% of planted frames, worst 20 cm. Toe readings there also include toes overhanging step edges. Known since Phase 1. | Occasional stretched or floating foot on stairs and at turnarounds. | Re-measure after B2; then lift-off earlier on steps. | M |
| L8 | Look | Low | [M] Aiming at the floor 1.2 m ahead, the muzzle points 65° away from the aim point with either hand (Animator body about 45°); cause not traced. [I] Looks only: shots follow the camera's aim ray (`Combat/CombatInteractionNetwork.cs:254-309`). | The gun and its flash point well above a target at your feet. | Trace the pistol's pitch (`Procedural/ProceduralHumanoidAnimator.Combat.cs:374-405`), then point the arms down for close targets. | S |

### Feel

| ID | Area | Severity | Evidence | Player-visible effect | Proposed fix | Size |
|---|---|---|---|---|---|---|
| F3 | Feel | Medium | [I] The drawn body is the capsule: facing copies the heading (`HumanoidController.cs:369-370`), so only the head and chest can lag or lead, and the root turns 45° in 133 ms [M]. | Turns have little weight or anticipation. | Visual-only yaw slack on the skeleton (up to about 30°, recovering over about 0.15 s). Gameplay keeps reading the capsule. | M |
| F4 | Feel | Low | [M] After releasing the key the last settle step lands 817–867 ms later (two steps). | Feet keep shuffling after the character has stopped. | Aim the final stride at the predicted stop point so one closing step finishes it. | M |
| F5 | Feel | Low | [I] On release the body moves before the movement spring is updated, a frame of extra latency: `HumanoidLivingController.cs:237-240`. | Not noticeable alone. | Update the target first, as the input branch does. | S |
| F6 | Feel | Low | [M] Over the same root path, an observer (no intent, 30 Hz samples shown 100 ms late) measures like the owner except in the L6 cases and reversals (shins under 11 cm in 4 frames against 0). [I] only the owner sends intent (`Procedural/ProceduralGameBody.cs:158-159`). | Other players' legs occasionally cross in circles and reversals. | [Intent replication](#networking), after L6. | M |
| F7 | Feel | Medium | [I] The drop gesture starts on the hand's container change (`Body/HumanoidHandRelease.cs:236-243`); the key only sends the command (`Inventory/Containers/Hands.cs:257-258`), so the owner sees nothing for a full round trip. | At 100–150 ms ping the hand opens late after Q. | Play the gesture on the owner at the key press; the 0.25 s repeat guard absorbs the server's echo only below 250 ms ping, so skip the echo explicitly. | S |

### Performance

| ID | Area | Severity | Evidence | Player-visible effect | Proposed fix | Size |
|---|---|---|---|---|---|---|
| P1 | Performance | High | [M] In play in the Editor (Mono, Debug) the animator costs 148–158 µs per body hosted and 158–165 µs on the server, plus 6–8 µs for the bridge: 9.4 ms a frame at 61 bodies hosted, 9.9 ms at 60 on the server ([In play](#cost-in-play)). The Animator still evaluates under it: 1.2–1.9 ms of main-thread time at 60. [I] No distance or visibility level of detail (`Animator.cs:201-204`), on every peer including the server (`Body/HumanoidBodyStateMachine.cs:135-136`), over an Animator that always animates (`Human.prefab:7576`). | Lower frame rate in crowded rounds; more server load. | Off-screen and far bodies at 10–30 Hz without fingers; server at tick rate (30 Hz); then profile a build. | M |
| P2 | Performance | Medium | [M] Of the 152 µs: stance pose mix 31, arms and hands 19 (finger curl about 13 of it), gait 5; a run whose ground probes hit nothing is 11 cheaper. `Procedural/ProceduralHumanoidAnimator.Combat.cs:141-176`, `Animator.cs:757-785`. | Same as P1. | Skip the mix when weights are unchanged and drop negligible poses; skip fingers at low detail. Burst or Jobs is not worth it for the gait; revisit for transform writes after P1. | M |
| P3 | Performance | Medium | [M] `ProceduralGameBody` allocates 72 B per body per frame at every count, on client and server (4.3 KB a frame at 60); the animator averages 24–28 B per body. [I] The latter is 48 B for each body turning at 90°/s or more. Sources: `Hand.ItemInHand` runs LINQ over a struct view, which boxes (`Inventory/Containers/Hand.cs:80`, called from `Procedural/ProceduralGameBody.cs:241`), and `WoundFoot` builds an array (`Gait.cs:610`). | Garbage collection hitches add up with crowds. | `foreach` over the container; test the two feet without an array. | S |
| P4 | Performance | Low | [M] With the procedural body on, `HumanoidTurnLean` still takes 0.29 ms and `HumanoidIkController.LateUpdate` 0.28 ms at 61 bodies (0.35 and 0.43 ms at 60 on the server). [I] The pose overwrites what they write (`Body/HumanoidTurnLean.cs:86-104`, `Body/HumanoidIkController.cs:267-273`); the aim point and shot event are still needed. | None. | Skip those writes while the procedural body covers. | S |

### Architecture

| ID | Area | Severity | Evidence | Player-visible effect | Proposed fix | Size |
|---|---|---|---|---|---|---|
| A3 | Architecture | Medium | [I] Tunables are code defaults on a component added at run time (`Animator.cs:32-33`, `Procedural/ProceduralGameBody.cs:112-117`). The settings asset holds only libraries and the toggle. | Every retune needs a code edit and recompile, and in-game Inspector changes are lost. | Move `GaitSettings` and `ProceduralBodySettings` into `ProceduralAnimationSettings`. | S |
| A4 | Architecture | Medium | [I] No automated check covers leg clearance, knee direction, twist, snaps or planted-foot rise; L1–L5 went unnoticed. | Look regressions reach playtests. | Turn this review's offline probe into an EditMode metrics test with the thresholds in the plan. | M |
| A5 | Architecture | Low | [I] `Interactions/InteractionController.Animation.cs:258` is an observers RPC without `RunLocally`, so a dedicated server plays no interaction clip or reach, for either body. Shot kicks do run there. | Server hit zones differ from what players see during door, locker, switch and pickup motions. | Play it on the server too. | S |
| A6 | Architecture | Low | [I] The viewer driver copies controller constants and the movement rule (`Procedural/Viewer/ViewerLocomotionDriver.cs:38-53`, `202-246`), and the viewer twin copies `Ragdoll` and orchestrator logic. | Viewer tuning can drift from the game. | One pure movement step used by controller and driver; the twin copies go with Phase 6. | M |
| A7 | Architecture | Low | [I] Hidden coupling: `Inventory/Containers/Hands.cs:79-87` adds an entities component; behaviour depends on orders -20, 0, 5, 10, 20, 30, 100; two SyncVars must stay declared before the one they ride with (`Ragdoll.cs:55-60`, `Body/HumanoidBodyStateMachine.cs:56-61`). | A reorder fails silently. | Pack each pair into one SyncVar; state the order table once, in the entities map. | S |
| A8 | Architecture | Low | [I] Dead code: `_forwardAcceleration` is never read (`Animator.cs:415-416`); `_lean` and `_bank` are held at 0 yet still applied (`Animator.cs:438-443`, `596-597`); four lean settings are unused (`Settings.cs:50-57`). | None. | Delete. | S |
| A9 | Architecture | Low | [I] `Destroy` instead of Coimbra `Dispose`: `Procedural/ProceduralGameBody.cs:88`, `130`. | None. | Use `Dispose`. | S |
| A10 | Architecture | Medium | [M] The scenarios' "Animator" baselines (`Tests/PlayMode/Scenarios/ProceduralBodyScenarios.cs:62-72`, `208-214`) ran on the procedural body, because it is on by default (`Assets/Settings/ProceduralAnimationSettings.asset:20`): hips 0.789/0.789, head 1.262/1.262, aim 9.7°/9.7°. The log line at `73-74` also prints the procedural feet beside that label, which is the effort's "Animator feet 8.3 cm over the root" issue ([Re-checks](#re-checks-in-play)). The drop scenario's Animator case never switches the body off either (`Tests/PlayMode/Scenarios/InteractionAnimationScenarios.cs:90-99`, `127-130`): both cases read 207°, 31° and 207°. Decision 50 and the entities map still say off. | Tests that compare the body with itself pass whatever it does; the docs mislead. | Check absolute figures, or switch the body off explicitly and assert it; record default-on and no toggle in the effort doc and map. | S |
| A11 | Architecture | Medium | [I] Floating, sitting, being dragged and the states with no procedural clip still show the Animator's pose (`Procedural/ProceduralGameBody.cs:34-41`, `206-232`). | None today. The Animator cannot be removed until the procedural body draws them. | Cover each state before the Animator path goes (floating first: space is common). | M–L |

## Measurements

### Setup

- Windows 11, Unity 6000.3.28f1 Editor, Mono, code optimisation **Debug**. Timings are upper bounds for a player build.
- **Offline probe:** Edit mode, a temporary scene with the viewer course, one procedural Human driven by `ViewerLocomotionDriver` at a fixed 60 Hz, final bones read every frame. Flat scripts were added for reversals, 90° turns, zig-zags and a held 360. The probe is a temporary script outside the repo.
- **Not the game:** no `ProceduralGameBody`, reach IK or hand release offline, and no morph scale unless stated.

### Tests

| Run | Result |
|---|---|
| Compile | Up to date, no errors |
| EditMode, all | 5782 passed, 2 failed (B3, B4), 1 skipped |
| Procedural suites | All pass except the one gait case; `MovementFeelTests` 9/9 with the moved bounds |
| `ProceduralBodyScenarios` | 4/5; walking fails (B2). Standing and aim comparisons are void (A10) |
| `InteractionAnimationScenarios` | 9/9 passed; the drop case compares the procedural body with itself (A10) |

`Testing/ui/validate.sh` needs the MCP bridge and an X11 watchdog, so the same steps ran through the `unity` CLI. `gh` is not installed, so the nightly-failure issues were not checked.

### Ground contact and body shape (owner's body, 60 Hz)

Sweep is the horizontal travel of a planted foot's ball while the heel is up or the foot flat. Shins counts frames with shin centre lines under 11 cm.

| Script | Sweep per stance p50 / p95, cm | Ankle >3 cm off (worst cm) | Max pivot ° | Shins (min cm) | Knee-to-foot >25° | Peak head / pelvis °/s | Chest–pelvis p95 / max ° | Max bone step °/frame |
|---|---|---|---|---|---|---|---|---|
| Walk course | 1.9 / 6.1 | 5.6% (20) | 66 | 0 (14.1) | 5% | 717 / 530 | 27 / 56 | 50 |
| Run course | 1.4 / 6.1 | 5.4% (18) | 59 | 7 (1.1) | 4% | 628 / 619 | 30 / 69 | 56 |
| Strafe box | 0.7 / 2.8 | 0% (2) | 0 | 141 (0.9) | 2% | 663 / 183 | 46 / 50 | 49 |
| Start-stop | 1.1 / 15.2 | 1.2% (11) | 120 | 0 (14.4) | 1% | 939 / 551 | 37 / 52 | 29 |
| Turn in place | 0.1 / 5.9 | 0% (0) | 48 | 0 (23.9) | 0% | 821 / 505 | 47 / 55 | 18 |
| Circle | 1.5 / 1.9 | 1.0% (18) | 0 | 0 (14.6) | 1% | 106 / 211 | 38 / 43 | 22 |
| Reversal, walk | 3.6 / 9.7 | 6.6% (12) | 78 | 0 (13.7) | 2% | 721 / 659 | 50 / 66 | 53 |
| Reversal, run | 1.6 / 5.9 | 11.5% (10) | 65 | 19 (2.4) | 2% | 631 / 793 | 59 / 67 | 71 |
| 90° turns | 4.6 / 8.7 | 7.7% (12) | 63 | 15 (2.4) | 2% | 739 / 821 | 35 / 70 | 53 |
| Zig-zag 0.5 s | 6.8 / 8.6 | 0.5% (6) | 67 | 22 (1.6) | 15% | 748 / 686 | 55 / 61 | 43 |
| Zig-zag 0.3 s | 8.9 / 10.5 | 4.0% (20) | 103 | 0 (14.9) | 27% | 873 / 484 | 48 / 70 | 32 |
| Held 360 | 4.0 / 4.0 | 0% (2) | 31 | 0 (13.7) | 5% | 223 / 412 | 53 / 56 | 34 |

- **No foot down:** the gait itself never had both feet swinging while walking on these scripts except 3 frames on the circle. B2 is mostly a planted foot whose leg cannot reach.
- **Turn lean:** switching it off hardly changed sweep, ankle miss or snaps, so it is not a cause.

### Transitions

Largest one-frame bone turn in the 0.6 s after each switch, offline, standing and walking in a slow circle (walking's own is about 10°).

| Switch | Standing | Walking |
|---|---|---|
| Between Peaceful, melee, rifle and pistol | 7–19° | 8–14° |
| Swing start / throw start | 21° / 33° | 21° / 33° |
| Reload, flinch, door reach | 4–10° | 11–12° |
| Stagger | 54° (stumbling foot) | 51° (stumbling foot) |

The hips move at most 2.3 cm in a frame. Stance and action switches need no inertialization today; the swing and throw figures are the captured motion's own speed. The in-game `AnimatorUnderlay` fade was not measured.

### Turn cadence

`MaxTurnStrideFrequency`, strides/s. Walking check at 30 Hz, body scale 0.954; zig-zag at 0.3 s.

| Cap | Gait test foot speed, m/s | Walking check (needs 95%) | Zig-zag shins / sweep p50 cm | Reversal shins / crossed frames |
|---|---|---|---|---|
| 0 (off) | 6.6 | 95% | 69 / 13.5 | 21 / 103 |
| 1.3 | 6.0 | 92% | 59 / 5.1 | 20 / 48 |
| 1.5 | 8.7 | 90% | 0 / 2.2 | 18 / 42 |
| 1.7 | 9.0 | 88% | 0 / 1.1 | 19 / 41 |
| 2.2 (now) | 13.6 | 85% | 0 / 8.9 | 0 / 7 |

The quicker cadence protects against crossed legs and causes both test failures, so the fix is in how it starts and stops, not its value.

### Movement response (viewer driver: same spring, speeds and facing rule as the controller)

| Action | Walk | Run |
|---|---|---|
| Start, facing the input: 50% / 90% speed | 167 / 367 ms | 167 / 367 ms |
| Start, facing away: heading within 10° | 483 ms | 483 ms |
| Stop: under 5% speed, distance coasted | 300 ms, 19 cm | 300 ms, 51 cm |
| Reversal: past the switch point, arc width | 12 cm, 12 cm | 35 cm, 37 cm |
| Reversal: 90% speed back, peak yaw rate | 650 ms, 413°/s | 700 ms, 362°/s |
| 90° turn: heading within 10°, 90% speed | 250 / 433 ms | 300 / 450 ms |
| Zig-zag 0.3 s: net speed (full-speed path) | 0.71 (1.06) m/s | 1.84 (2.83) m/s |
| Combat strafe reversal: 90% back | 433 ms | not measured |

Body, from the key: root moves 3 cm at 100 ms, first foot lifts at 67 ms.

### Cost offline (Editor, 60 bodies walking, 300 frames)

| Item | Per body | 60 bodies |
|---|---|---|
| `Tick`, all layers | 152 µs | 9.1 ms (p95 11.0) |
| `Tick` without finger curl | 139 µs | 8.3 ms |
| `Tick` without ground hits | 141 µs | 8.4 ms |
| Gait planner alone | 5 µs | 0.3 ms |
| Animator evaluation, one at a time | 134 µs | 8.0 ms |

- Single stages: stance pose mix 31 µs, arms and hands 19, stance update 3.8, turn lean 3.2, final pose record 2.6, action pose 2.1.
- The Animator row runs bodies one by one. In play it uses worker threads and costs far less frame time (below).

### Cost in play

Profiler captures of 200 frames in the Editor with dummies walking circles, procedural body on and off. Hosted means a look-dev round (host, station, one player plus the dummies). Server means the Editor started in the dedicated-server role on a temporary floor with no station. Times are main-thread ms per frame.

| Run | Bodies | Animator script | Per body | Bridge | All `LateUpdate` scripts, on / off | `Animators.Update`, on / off |
|---|---|---|---|---|---|---|
| Hosted | 21 | 3.23 | 154 µs | 0.13 | 4.98 / 1.55 | 0.59 / 0.49 |
| Hosted | 41 | 6.56 | 158 µs | 0.28 | 8.88 / 1.64 | 1.10 / 0.87 |
| Hosted | 61 | 9.00 | 148 µs | 0.38 | 11.47 / 1.92 | 1.41 / 1.17 |
| Server | 20 | 3.22 | 161 µs | 0.13 | 4.36 / 0.59 | 0.78 / 0.74 |
| Server | 40 | 6.62 | 165 µs | 0.31 | 8.01 / 0.89 | 1.52 / 1.21 |
| Server | 60 | 9.51 | 158 µs | 0.44 | 11.40 / 1.29 | 2.12 / 1.92 |

- **Whole-frame time is not reported:** it swung more between runs than the animation cost (the Editor was unfocused; one run with the body off was slower than with it on).
- **Garbage:** the bridge 72 B per body per frame in every run; the animator 24 B per body on average on the server, 26–28 B hosted (P3).
- **Allocations outside the procedural code,** present with the body off too: `HumanoidIkController.LateUpdate` about 80–150 B per body per frame hosted and 216 B on the server, `HumanoidBodyStateBridge.Update` up to about 300 B per body hosted, and `Ragdoll.Update` 17–23 KB a frame in all (hosted).

### Re-checks in play

- **Drop while knocked down (A1):** standing, Q drops the held taser (control). Knocked down, with `Hand.CanUseHand` false and `Hands` still enabled, the same key press drops it.
- **Left-handed taser (the effort's 47–56°): not reproduced.** The left hand aims about as well as the right. Muzzle error in degrees, aim point set directly:

| Hand, body | 1.5 m ahead | 5 m ahead | Floor, 1.2 m | 30° right | 30° left |
|---|---|---|---|---|---|
| Right, Animator | 61.7 | 2.8 | 46.4 | 6.3 | 12.3 |
| Right, procedural | 5.8 | 0.3 | 65.2 | 7.5 | 11.2 |
| Left, Animator | 61.9 | 2.8 | 44.8 | 13.7 | 5.8 |
| Left, procedural | 5.8 | 0.4 | 65.6 | 10.7 | 8.1 |

  The floor target at 1.2 m misses badly for both bodies and both hands (L8); the Animator also misses by 62° at 1.5 m ahead. Aiming by mouse gave 11.0° and 10.4° for the Animator, 5.2° and 4.5° procedural (right, left).
- **Feet height (the effort's "Animator 8.3 cm"):** the Animator's ankles are 5.3 cm over the root. The procedural ankles read 7.6 and 8.3 cm in one standing run and 5.0–5.2 cm on the left in another, so 8.3 was a procedural ankle (A10). Soles were not measured.

### Budgets (to confirm in a build)

| Where | Proposed, at 60 bodies | Today (Editor, Debug) |
|---|---|---|
| Client, mid-range PC: all procedural scripts, main thread | 3 ms per frame (50 µs per body) | 9.4 ms (61 bodies) |
| Dedicated server | 2 ms per 30 Hz tick | 9.9 ms per frame, which runs every frame today |
| Managed allocations from procedural code | 0 B per frame | 72 B per body, plus 48 B while turning (P3) |

## Gaps

- **Editor only:** every timing is Editor Mono with Debug code. A player build will be faster; none was made.
- **Dedicated server:** measured as the Editor in the server role with no station loaded, not as a server build. No current server build exists; making one was left to the owner.
- **Soles:** foot height was compared at the ankles only; the mesh-baking reading was unreliable.
- **Not run:** `visual`, multiplayer, the viewer scene in Play mode and its `AimSweep` program.
- **Latency:** one case, 100 ms. In the offline model a longer delay only shifts the same path; jitter and loss were not modelled.

## Architecture notes

### Size ratchet splits

Extract plain C# classes owned by the animator, as `MovementInertia` and `TurnLeanModel` are, each with EditMode tests. The owner schedules this after the fixes (phase 7).

| New type | Takes from | About, lines |
|---|---|---|
| `GaitSettings`, `FootState` in own files | `Gait.cs` (gets under 900) | 180 moved |
| `LegPoser` (foot pose, heel roll, knee pole, foot geometry) | `Animator.cs` | 200 |
| `TorsoPoser` with a pure `TurnLeadModel`; `PelvisPoser` | `Animator.cs` | 250 |
| `ArmPoser`; `RootMotionTracker` | `Animator.cs` | 200 |
| `StanceMixer`; `AimLayer` | `.Combat.cs` | 300 + 320 |
| `ActionPlayer`; `ReachSolver` | `.Actions.cs` | 450 + 350 |
| `FloorTimeline` (pure phases and clocks); `FloorPoser` | `.Floor.cs` | 350 + 550 |
| `LimpModel`, `HitReactions`, `Recoil` | `.Injuries.cs`, `.Reactions.cs`, `.Guns.cs` | 550 |

The animator left behind holds state, the frame order and the settings: about 400 lines. The viewer (4071 lines) is not in the build and its twin half goes with the Animator path, so split or trim it last.

### Data flow

Snapshot and game events → `ProceduralGameBody` → `ProceduralBodyState` and `ProceduralCombatState` → animator → rig. That direction holds. The exceptions: the bridge moves the held item and adds marker objects under it (`Procedural/ProceduralGameBody.cs:258-341`), which adds a writer to the item-placement debt in TECH_DEBT §1.21; action mark times use `Time.time`, not the `dt` passed to `Tick`.

### Networking

- **Intent:** one SyncVar byte on `HumanoidBodyStateMachine` (an existing NetworkBehaviour): 6 bits of world direction, 2 of standing, walking or running. The owner sends it on change through a ServerRpc, coalesced as velocity is (`Body/HumanoidBodyStateMachine.cs:263-274`, `426-435`). Stamp it with the tick and apply it on observers when their interpolated transform reaches that tick (30 Hz, `Boot.unity:301`), or it arrives early. Protocol bump.
- **Server layers:** keep everything that moves a hit zone (stance, gait, pelvis, spine and turn lead, aim, actions, reactions, floor states) identical to the clients. Skip finger curl, grip finger shapes, wrist springs and debug drawing. Updating at tick rate is enough for ray hit tests.

## Phased plan

Revised for the owner's decisions. Ordered by what players see per unit of work, with the class splits after the fixes. Each phase ends with `compile,editmode`, the named scenarios and the owner's look.

| # | Phase | Findings | Done when | Size |
|---|---|---|---|---|
| 0 | Fix the drop and make the checks honest | A1, A10, A3, A4, A8, A9 | A scenario shows Q does nothing while knocked down; no scenario compares the body with itself; the docs record default-on and no toggle; tunables edit from the asset; the probe runs as an EditMode test that records today's numbers | M |
| 1 | Feet stay down, knees stop snapping | B2, B3, L2 | Both failing tests pass; walking check 97% or better offline at 30, 40 and 60 Hz and scales 0.88–1.12; no trailing planted foot's ball more than 3 cm above rest on flat scripts; no leg step over 25°/frame within a frame of lift-off or landing; the 0.3 s zig-zag keeps 0 frames of shins under 11 cm | M |
| 2 | Smooth turns | L3, L4, L6 | Head yaw peaks at 450°/s or less while the head still reaches 45° at least 60 ms before the pelvis (62 ms today); chest–pelvis at most 45°; zig-zag knee-to-foot over 25° in 5% of frames or less | M |
| 3 | Strafing legs | L1, L5 | Shins under 11 cm in 1% of frames or less in every stance at walk and run; largest planted pivot 45° or less | M |
| 4 | Performance | P1–P4 | Budgets met in a build at 20, 40 and 60 bodies on client and dedicated server (today 9.4 and 9.9 ms at 60 in the Editor); the bridge and animator allocate 0 B per frame | M–L |
| 5 | Feel and aim | F3, F4, F5, F7, L7, L8 | Each change is accepted by the owner in a round; start, stop and reversal times recorded as tests | M |
| 6 | Remote intent and server | F6, A5, A6, A7 | At 100–150 ms latency, observer plants are within 10 cm of the owner's on 90% of steps | M–L |
| 7 | Split the classes | B4 | The ratchet passes | L |
| 8 | Remove the Animator path | A11 | Every state is procedural; the effort's Phase 6 is done and the double evaluation in P1 is gone | L |

## Standards review

From a read-only reviewer following `.claude/skills/spec-review` over `1715b6ed9...HEAD`. "Checked" means this review confirmed it.

**Documented rules broken**

- The drop command skips `Hand.CanUseHand` (inventory map pitfall). Checked in play: A1.
- `OnByDefault: 1` against decision 50 and the entities map. Checked. The owner keeps it on, so the docs change: A10.
- Class-size ratchet. Checked: B4.
- `HumanStancesDef.fbx` was imported without regenerating the art index (`Documents/art-available-for-import.json:160` still lists it). Checked; the effort's open questions record it.
- Docs (`Documents/SKILL.md`): the effort doc reads as a dated diary with test counts, and new entities pitfalls carry stories and measurements. Checked: the entities map names `_movementRate` (line 124) where the field is `_movementState`, still calls the animator viewer-only with the Animator off (line 53), and the console map omits `procedural`.
- `.editorconfig` naming: event `Posed` lacks the `On` prefix (`Animator.cs:113`); private statics `_mask` (`StandUpClearance.cs:18`) and `_frame`, `_material`, `_hooked` (`Procedural/ProceduralDebugLines.cs:21-23`) should be `PascalCase`. Checked.

**Judgement calls**

- The floor and blocker layer masks are repeated in `Ragdoll.cs`, `StandUpClearance.cs` and `ProceduralGameBody.cs` (not checked).
- `AlignRootToFrame` (`.Floor.cs:176-196`) copies `RagdollPoseBlend`; the stop-dead triplet repeats in both controllers (not checked).
- `HumanHealthController.HitFrom()` only forwards a property (not checked).
- Stale comments say the game sends no hit direction or target yet (`Procedural/ProceduralCombatState.cs:58-72`) and that the animator disables the Animator (`Animator.cs:11`). Checked.

## Spec review

Against the effort doc's decisions and the animation pass's timing contracts. Static reading only.

**Implemented wrongly**

- Decision 50, "a server setting for the default, off": it is committed on. Checked. The owner keeps it on; the decision needs updating (A10).
- Animation pass decision 15, "a knockdown, stun or hand swap before then cancels it": the drop no longer checks anything. Checked in play: A1.

**Missing or partial**

- Decision 55, "a running action picks up at its time": the animator ignores whatever was playing when it was added (`.Actions.cs:207-213`). Checked.
- Decision 44, "drops its three captured reach clips": still in `HumanActions.asset` (lines 8234, 12746, 13566), the viewer and tests; the game does not play them. Checked in the asset and the game path.
- Decision 49, "check whether the dedicated server animates bones today": no result recorded. The Animator always animates (`Human.prefab:7576`), but interaction motions never play there (A5). Checked.
- Decision 53, "the cost per body": not reported; this review has Editor figures only.

**Not asked for**

- Changes that apply with the toggle off. Settled by the owner: there will be no toggle.
- `reports/` and `research_notes/` are committed.
- Left-handed items are still moved by the mirrored grip, which the effort says did not fix the aim (`Procedural/ProceduralGameBody.cs:323-341`).

**Unstated design deviations**

- `Documents/design/inventory-storage.md` §9 places a dropped item at the character's feet; it is now tossed to the side. Checked. The owner asked for it, but the effort does not call it a deviation.
- The drop no longer waits for the contact frame; the inventory map says so, the effort's header still claims the timing contracts hold.

Standards: 6 rule breaks and 4 judgement calls, worst the unguarded drop. Spec: 2 wrong, 4 partial, 3 unasked, 2 deviations, worst the unguarded drop.

## Next decision

Approve the [phased plan](#phased-plan), or change its order. No code changes until then. Phase 0 starts with the drop check. The size ratchet keeps CI red until phase 7, as decided; a temporary grandfather entry is the alternative if a green CI is wanted sooner.

## Implementation status (2026-11-30)

The plan was built on `feature/procedural-humanoid-animation`. You asked me to take every decision; they are listed below, and you accepted them as they are on 2026-11-30.

### Where each phase stands

The offline numbers come from `ProceduralLocomotionMetricsTests` on the final code (`Report_TheNumbersOfEveryScript` prints them).

| # | Phase | State | Measured |
|---|---|---|---|
| 0 | Drop fix, honest checks | Done | Q does nothing while knocked down (scenario). Scenarios compare against the real Animator. |
| 1 | Feet and knees | Done for forward and turning walks | A foot down in 100% of walking frames (was 83–97%), at 30, 40 and 60 Hz and scales 0.88–1.12. Trailing ball ≤ 2.4 cm and leg step at lift or landing ≤ 25° walking forward and turning; **start/stop reaches 37°, strafing walks 42° and 6.4 cm.** Part of the cause: leg lengths never followed the height morph. |
| 2 | Turns | Done | Head yaw ≤ 436°/s in turning walks, ~500°/s in start/stop and turn in place (was 940). Head leads hips 82–95 ms. Chest–pelvis ≤ 44° (was 70°). Knees off in zig-zags 5% and 3% of frames (was 27%). |
| 3 | Strafing | Two targets missed | Shins crossing: walk ≤ 0.2%, run up to 1.7% (target 1%; was 19%). Planted pivot up to 54° in about-turns (target 45°; was 120°). |
| 4 | Performance | Partly | No managed allocations per frame; detail levels added. **Budgets (3 ms client, 2 ms server tick at 60 bodies) not met in the Editor, and no build or dedicated-server profile was taken.** |
| 5 | Feel and aim | Done, needs your eye | Stop settles in 0.31–0.88 s (was up to 1.45). Aim 0.0–0.2° for either hand, floor spots included (fixes the left-hand taser). Yaw slack on the skeleton (F3) was not added: the head lead and pelvis lag cover it. |
| 6 | Remote intent and server | Done, differently | Observers no longer cross their shins in spins (0% against 14.6%). The "plants within 10 cm" target cannot be met: gait phase is chaotic, so peers never step alike. A shared movement step (A6) and SyncVar packing (A7) were not done. |
| 7 | Split the classes | Done | The ratchet passes with no new exemption. The animator split posed 9192 recorded frames identically; the viewer's timing check passes before and after its split. |
| P | Pocket take-out and put-away (your second task) | Done, needs your eye | Scenarios on both bodies at 0.88 and 1.12 height; every spot within 5 cm of the hand (12 cm for the other hand); pictures of each spot checked. [Plan](../Documents/archive/plans/pocket-reach.plan.md). |
| 8 | Remove the Animator | **Not done, on purpose** | See below. |

### Decisions taken for you

| Area | Decision | Where to change it |
|---|---|---|
| Order | Split (7), then pockets, then 8: the pocket task needs both bodies | — |
| Drop | The key is refused while the hand cannot act | `Hand.CanDropHeldItem` |
| Aim | Aim from the barrel line level with the pivot; points nearer than 0.8 m are read from further back | `MinAimDistance` |
| **Turns** | **The turn-lead shares you liked on 2026-11-30 were replaced**: spine, chest and head each have their own smoothing and rate limit, with the chest twist capped at 36° | `UpperBodyTurn` and its settings |
| Feet | New cadence easing, hurried landings, wider walk, pivot caps | `GaitSettings` |
| Detail | Fingers and every frame only when driven or large on screen; then 30, 20 and 10 Hz; dedicated server 30 Hz without fingers | `ProceduralDetail` |
| Stop | The last step lands where the body will stand | — |
| Network | Movement intent as 16 bits (256 directions, 5 cm/s), shown one tick late, forgotten when the body changes hands; protocol 74 | `MovementIntentCode` |
| Tunables | Gait and body settings moved into `ProceduralAnimationSettings.asset`. Your copy is restored to how you left it; the new values appear when Unity next saves it | — |
| Pockets: contact | Pocket, belt, ID, other hand 0.2 s; suit storage 0.24; world 0.25; back 0.28 | `BodyStorageSpots` |
| Pockets: what reaches | Only hand ↔ storage. Hand ↔ hand, panel ↔ panel and clothing slots stay instant. A world container is reached at the middle of its body | `StorageMovePlanner` |
| Pockets: quick clicks | A second move lands the first at once and its reach carries on from where the arm is. An item still on its way can be put back, but not moved instantly (click again once it arrives) | `PendingHandAction.Replaceable` |
| Pockets: refused or cancelled | Every client takes back what it showed. Nothing is predicted while the hand cannot act | `RpcCancelStorageMove` |
| Pockets: gesture | Putting away shrinks the item and flexes the fingers; the arm toss is only for items let go into the world | `HumanoidHandRelease` |
| Pockets: scale | Grows 0.2 → 1.06 → 1 over 0.15 s; shrinks to 0.05 over the last 0.12 s | `ItemTransferCurve` |
| Pockets: HUD | The moving item's well dims from the click | `.inventory-slot--pending` |
| Pockets: facing | Reaching into your own storage never turns the body; a world container does | — |

### Why the Animator is still there

The effort's decision 52 puts its removal after your playtest, and it is not a deletion: `Ragdoll` takes the fall's choice, travel and end from the Animator, get-ups end on its states, the aim and reload reads come from it, the reach and the turn lean use `Animator.enabled` as "not ragdolled", and floating, sitting, being dragged and several one-shots have no procedural pose. The effort's Later phases section lists them.

### What to check in the Editor

- Walking, stopping, strafing and quick turns, especially the upper body against what you liked before.
- Taking from and storing into each pocket, the belt, the bag, a held container and a locker; quick repeated clicks.
- The dimmed HUD slot during a move.
- A second client in another window watching your pocket reach and your walk.
- A knockdown in the middle of a reach.

### Known limits and not verified

- **Not tried:** a second client in another process; the HUD dimming by eye; any build or dedicated-server run after these changes; the viewer's capture functions (they write assets), its mouse aim and its Scene handles.
- **Latency:** with a round trip above about 0.28 s your hand is back before the item appears, as pickups already behave.
- **Two hands at once:** a quick second click that uses the other arm drops the first arm to rest at once.
- **Early landing:** any transfer request, including rearranging a panel, lands a waiting move early.
- **Pistol and armed strafes:** the probe reads the knees away from the feet in 97–100% of pistol frames and 19–24% armed with melee or rifle. Probably the bladed stance poses; not compared with the code before this work.
- **Running about-turn:** a foot down in 89% of frames, shins crossing in 3.6%. No target covered it.
- **System maps:** their `Verified` stamps are unchanged; only the edited sections were checked against the code.
- **Two intermittent Play-mode checks** (both `EnvironmentScenarios`): the wind drift check sometimes sees a single step of about 1 m (3 runs; what one long frame at wind speed gives), and the face-up get-up once drifted 0.30 m against a 0.20 m limit. The get-up passed in 11 further runs, including two with an injected 0.4 s stall; this work changed no ragdoll logic. Not explained.

### Last test results

EditMode 5845 passed, 1 skipped by design, on the final production code. `InteractionAnimationScenarios` 24/24. Storage, nested storage, despawn, EVA gear, taser, pistol hold, throw, stun baton, reach, procedural body, respawn and medical scenarios pass; `EnvironmentScenarios` 16/16 in the last two full runs, with the two intermittent checks above.
