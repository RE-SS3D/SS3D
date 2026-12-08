> Implements: owner request, 2026-11-24 (no design doc covers body animation). Keeps the gameplay timing contracts of [2026-11_humanoid-animation-pass.md](2026-11_humanoid-animation-pass.md) (strike, release and contact times). Phase 3 follows [combat.md](../design/combat.md) §2 (windup, hit, recovery) and §5 (stagger). Phase 4 follows [health.md](../design/health.md) §4 (Downed, getting back up) and §5 (a limp, both legs down), [combat.md](../design/combat.md) §5 (knockdown) and [stamina.md](../design/stamina.md) §3 (collapse).
> Touches systems: entities, core-subsystems (the `StandaloneSceneMarker` opt-out)
> Status: in-progress

**Progress:** Decisions 1–4 settled with the owner on 2026-11-24. Phase 1 (viewer and procedural locomotion) was built on 2026-11-25. The owner's first look check found it stiff, with the legs flickering and twisting in the walk course's turnaround; a second pass the same day added secondary motion and fixed the turnaround, a third gave walking and running their own posture, a fourth took the arms off the body's sides, and a fifth loosened the hands and brought the running forearms across the body. The owner accepted the look the same day, and Phase 1 closed after a check of every viewer program fixed strafing (findings below). Phase 2 (stances and aim) started the same day with decisions 9–13: stances, aim, combat strafing, held weapons with authored grips and the debug panel are built and pass their tests (findings below). The owner's first look found the baton and M4 grips off and the positioning gizmos and controls unclear; grips now start from the twin's animation (decision 14) and the positioning tools were reworked. The second look found the baton still clearly off: the armed stances themselves did not match the game's clips, so they are now captured from the twin too. The owner accepted that, and Phase 2 closed the same day after a close-out pass: walking and running poses for every direction, the pistol from the twin, every item's grip, left-handed holds mirrored, and a check of every program in every stance (findings below). Phase 3 (actions) was planned with the owner on 2026-11-26 (decisions 15–22). Its first group, the melee swings, was built on 2026-11-27 and waits for the owner's look; the throws followed the same day, and the interactions, recoil and the rifle reload, and the hit reactions on 2026-11-28 (findings below). Every Phase 3 group is now built; the phase waits for the owner's look. Phase 4 (floor states) was planned with the owner on 2026-11-28 (decisions 23–41). Its first group, injured movement, was built the same day, and the second and third, Downed from standing and the ragdoll, on 2026-11-29 (findings below). Every Phase 4 group is now built; the phase waits for the owner's look. Phase 5 (game integration) was planned with the owner on 2026-11-29 (decisions 42–55), after checking develop's character controller port. Its first group, catching up with develop, was built the same day, and the owner kept the procedural Peaceful look. Groups 2–5 (the procedural body in the game, behind a default-off toggle) followed the same day. The owner's first looks in a round, the same day, reworked knockdowns, get-ups, the movement's inertia and turning, the feet in turns and letting go of items (findings below); the owner put it at about 70% of the way and asked for research toward a motion matching / GTA V quality. On 2026-11-30 the owner made the procedural body on by default, with no player toggle (see "On by default, and the review's fixes" below).

# Procedural humanoid animation (Nov 2026)

The Human plays about 90 Mixamo clip slots through `HumanCharacterAnimator.controller`. The owner wants to try replacing them with a procedural animator: code generates the motion from the replicated body state, the floor under the feet and the targets of each action. The SS3D-Art repo cannot replace the clips one for one. It has about 27 takes, all forward-only, so a clip swap would leave most states without motion.

This effort builds the procedural animator in an offline viewer scene first, side by side with today's Animator-driven Human. Nothing changes in a round until the procedural version looks better there.

Which clip each baked pose and action came from, and where to tune them: [procedural body poses](systems/entities-procedural-poses.md).

## Starting state (2026-11-24, `49b0c9702`)

**Already usable:**

- **Input:** `BodyAnimationSnapshot` replicates everything a procedural animator reads. That covers body-local gait velocity, aim yaw and pitch, stance, hold pose, active hand, injuries, triggers with variant and windup, and the kneel, work, float, crawl and seat flags. A procedural animator can read it next to `AnimationOrchestrator`, with no protocol change except a hit's direction and an interaction's target point (decision 21).
- **Timing:** strike, release and contact times live in tables (`MeleeSwingAnimation`, `ThrowAnimation`, `InteractionAnimation`). The server never reads the Animator for them. The exception is the Downed falls, which move the controller by the clip's root motion (`Ragdoll.Downed`, `OnAnimatorMove`).
- **Post-animation bone layers:** `HumanoidIkController` already corrects spine and chest for muzzle aim, twists the torso for throws, kicks the forearms on pistol shots and poses the magazine handoff, all in `LateUpdate`.
- **Pose blending:** `RagdollPoseBlend` captures and blends every humanoid bone.
- **Offline host:** `CharacterPreviewBooth` instantiates `Human.prefab` inactive and strips networking and gameplay, so it never touches a session.
- **Rig:** the Human uses the SS3D skeleton (`HumanArmature`: `hips`, `thigh_l`, …, 63 bones), the same one the SS3D-Art takes were authored on.

**Missing:** an IK solver (only Unity's built-in head look-at exists; foot placement, #937, was never built), a gait generator, a pose stack of our own (today Animator layers and masks blend, mask and mirror), and spring-driven secondary motion. Every one-shot (swings, throws, reaches, get-ups, kneel, falls) needs a procedural or key-pose replacement.

## Decisions

Settled with the owner on 2026-11-24.

1. **Key poses are allowed.** Code drives all motion, but stance shapes come from a small library of authored static poses, starting with the SS3D-Art stances (`HumanStancesDef.fbx`: Idle, Rifle, Melee, SpineBend, Crouched, Crawl, Prone). Code interpolates between them, plants the feet and solves IK on top.
2. **The first milestone is locomotion only:** idle, walk and run in every direction, turning in place, and feet planted on slopes and steps. It is the hardest and most visible part, and the go/no-go for the rest.
3. **Viewer scene only.** The game keeps the Animator untouched until the procedural version wins in the viewer.
4. **Side by side.** The viewer shows the Animator-driven Human next to the procedural one, both fed the same input.

Technical choices (agent, 2026-11-24):

5. **Bones are written in `LateUpdate` on the main thread, with the Animator disabled on the procedural body.** That is about 60 transforms per body, so the main thread can carry a full round. Animation jobs (`IAnimationJob`) stay an option if profiling asks for them; the Animation Rigging package is not needed.
6. **Key poses are baked to data.** `HumanoidKeyPoseBaker` samples each take of the source FBX and stores local bone rotations, plus the hips position and rotation relative to the character root, in a `HumanoidKeyPoseLibrary` asset. Runtime needs no Animator and no clip. The stance FBX shares the Human's bone frames (fingers, head and shoulders match to 0.0°); only the armature root frame and units differ, which the root-relative hips pose absorbs.
7. **The gait is phase-driven while moving and step-on-demand while standing.** A stride clock sets lift-off times from speed (cadence and duty factor by speed); each swing aims at where the hip will be at landing. Standing, a foot steps only when it drifts too far or twists too much from its rest spot (turning in place, stopping with feet apart). Feet are world-locked while planted, so they cannot slide.
8. **Legs use an analytic two-bone IK** that keeps the knee hinge aligned with the bend plane (no sideways knee), with the pole along the foot's facing.

## Layers

The procedural animator writes a full pose every frame, in this order:

1. **Base:** the stance key pose (Decision 1) on every bone it covers, carried toward the stance's moving pose as the body moves when it has one; the rest keep the rig's rest pose.
2. **Gait:** foot plants and swings, stride phase (Decision 7).
3. **Pelvis:** height from the base pose minus a stride bob, kept low enough that both legs reach their planted feet; lateral sway toward the stance foot; yaw and roll with the swinging leg; lean into acceleration and turns. Smoothed with critically damped springs.
4. **Legs:** two-bone IK onto the foot targets (Decision 8); feet aligned to the ground normal, with toe-off and heel strike pitch during a swing.
5. **Spine and arms:** the chest counter-rotates the pelvis; arms swing opposite the legs, elbows bend more with speed. While moving, a posture replaces the stance's: the trunk pitches forward from the hips and lower back, the hips and shoulders square up to the direction of travel, and both arms swing about the same hang. The hands hang relaxed at the wrist, trail the swing through a spring, and curl their fingers toward a loose fist with speed.
6. **Head:** stabilised toward the facing direction.

Phase 2 added the aim layer (the game's spine and chest correction). Phase 3 adds actions played from key poses captured off the game's clips, and spring reactions for hits (decisions 15–22).

## Phases

### Phase 1 — viewer and procedural locomotion (done 2026-11-25)

- Import `HumanStancesDef.fbx` to `Assets/Art/Animations/Characters/Humanoid/Stances/` as Generic, and bake `HumanKeyPoses.asset` next to the Human's animator controller. The art index targets `…/Humanoid/Misc/`, the SS3D-Art folder, but the asset taxonomy bans new Misc folders (`AssetTaxonomyTests.NoUndocumentedMiscFolders`).
- `ProceduralHumanoidAnimator` with layers 1–6 above, `TwoBoneChain`, `GaitGenerator`, and spring helpers, under `Assets/Scripts/SS3D/Systems/Entities/Humanoid/Procedural/`.
- `ProceduralAnimationViewer.unity` (`Assets/Content/Scenes/`, not in the build list). One bootstrap object builds the rest at runtime, as the preview booth does. That covers two lanes with identical test courses (flat run, slope, steps, a stair), a procedural Human and an Animator twin each in a lane, an orbit camera, and the input driver. The driver moves both roots the way `HumanoidController` does: Peaceful walk 1.5 m/s and run 4.0 m/s facing the movement, or strafing with a fixed facing at the combat speeds (1.05 and 2.5 m/s). It also has scripted programs (walk loop, run loop, strafe square, start-stop, turn in place), time scale and pause. Gizmos show plants, swing targets, IK chains and the pelvis.
- EditMode tests for `TwoBoneChain` (reaches reachable targets, clamps unreachable ones, knee toward the pole) and `GaitGenerator` (planted feet do not move, cadence and stride from speed, alternating feet, idle correction steps).
- **Done when** the procedural Human idles, walks and runs forward, back and sideways, turns in place and walks the slope and steps with no foot sliding or knee popping, and the owner judges it against the twin in the viewer.

**Phase 1 findings (2026-11-25):**

- **Key poses:** `HumanoidKeyPoseBaker.BakeStances` samples the seven takes of `HumanStancesDef.fbx` (imported as Generic, no avatar) into `HumanKeyPoses.asset`. The Idle pose applied to the Human rig lands every checked bone within 1.3 cm of the source. Idle stands staggered (right foot about 16 cm back), so standing feet rest where the pose puts them, not symmetrically.
- **Code:** `HumanoidKeyPose(Library)`, `HumanoidBoneNames`, `ProceduralRig` (binds by bone name, no Avatar), `TwoBoneChain` (hinge fixed in the upper bone's frame), `GaitGenerator`, `ProceduralBodySettings`, `ProceduralHumanoidAnimator`, `ProceduralDebugLines` (GL lines over every camera). Pelvis, lean and floor height use `SmoothDamp`; the second pass added `SecondOrderDynamics` for the springy layers, the third `SpinePosture`.
- **Gait:** each foot owns a swing window that opens at its phase offset. A foot that cannot lift on the beat (the other is still in the air while walking) lifts late within the first half and still lands on time. Side steps keep a 16 cm gap so the legs never cross (since the close-out, a step faster than a shuffle crosses over instead). Standing, the foot furthest out of place steps when it drifts 13 cm or turns 32°.
- **Feet:** heel strike lifts the toes about the heel; a trailing foot rolls onto its ball, first by distance behind the hip, then as far as the leg needs to reach. The hips sink only for a leading foot out of reach. The swing arc peaks early, earlier when running, so the heel kicks up behind.
- **Tuned in the viewer:** walk 1.06 strides/s, duty 0.6 (1.10 and 0.56 since the third pass); run 1.6 strides/s, duty 0.32, 20 cm swing height. The first run settings (1.45 strides/s, 6 cm crouch) gave lunge-length strides on this rig's 0.76 m legs and a 13 cm hip drop. Arm swing and elbow bend add to the Idle pose's own 22° elbow bend, so they are much lower than real-gait figures (walk 18° max swing, run 32°).
- **Measured** in the viewer: hips stay within 0.79–0.81 m walking on the flat and 0.77–0.81 m running. Each foot lands on its own step on both staircases. Turning in place turns the body first, then two correction steps follow. Climbing the steep stairs (15 cm rise, 35 cm run, two treads per step at 1.5 m/s) still crouches. The hips follow the floor under the feet, biased halfway toward the higher foot, rather than the root, which jumps a whole step at a time.
- **Viewer:** Play Mode in any scene cold-started the game (`SystemsBootstrap` loaded Intro over the viewer). `StandaloneSceneMarker` on the viewer's root opts a tool scene out. The UI hosts still self-bootstrap but show nothing. `CharacterPreviewBooth`'s strip-and-stage code moved to `OfflineHumanoid` so the viewer shares it.
- **Compared with the Animator twin,** the procedural walk plants cleanly and never slides, but reads stiffer than the Mixamo walk: the upper body barely follows the legs. That is the first thing to work on after the owner's look check.

**Second pass findings (2026-11-25, after the owner's look check):**

- **Stiffness, against the twin side by side:** the arms hung wide in the Idle pose and barely swung; the shoulders did not turn against the hips; the leading knee was already bent at heel strike, where the twin lands on a straight leg and vaults over it; the feet were about twice as far apart; and nothing lagged, overshot or followed through.
- **Secondary motion:** `SecondOrderDynamics` (`SpringShape`: frequency, damping, response) drives the arm swing, a trailing elbow per arm, the upper body as a mass above the hips (`TorsoSpring`, response 2 so steady travel shows no lag, only bobs, sways and changes of speed) and the hips' weight (`HipsWeightSpring`, which may only dip below what the legs need, never rise above it). The shoulders turn with the arm swing, the arms tuck in from the Idle pose while moving (replaced by a spread in the fourth pass), and standing breathes and shifts its weight.
- **Posture:** feet 6 cm either side of the line while walking (was 10), 3 cm of stance knee bend (2 cm since the third pass) with a 1.2 cm bob over the planted foot, more pelvis turn (14°/m) and chest counter-turn (1.6).
- **Arm spring frequency matters:** at 1.7 Hz it resonated with the run (1.6–1.7 strides/s) and the arms fell a quarter cycle behind the legs. At 2.8 Hz (elbow 3.5 Hz) they follow with a small lag. Running arms are now near-vertical upper arms with forearms bent about 90°, as the twin carries them.
- **Turnaround (the owner's flicker):** the walk course reverses at full speed. The velocity flips in about 0.06 s while the body turns 180° at the Peaceful turn rate. Measured over the turnaround before the fix: a knee at 26.9 m/s (a knee flip), a planted foot facing fully backward relative to the body (180°), knees up to 125° off the body's forward. Causes and fixes: the knee pole blended two near-opposite vectors with `Vector3.Slerp`, which is undefined there, and now blends yaw angles. Planted feet kept their old facing and wound the leg up; they now pivot in place past 50° (`MaxFootTwist`). Swing targets jumped when the velocity flipped; they now move at most 6 m/s (`MaxRetargetSpeed`). The gait dropped out of walking as the speed passed zero; moving now has hysteresis. A planted foot left behind by the reversal stretched the leg until its turn in the stride came; past 0.66 m from its hip it now steps at once and re-syncs the stride (`CatchUpDistance`), hopping if the other foot is still in the air when it is 0.1 m further.
- **Measured after the fix,** at 1× over the turnaround: feet within 50° of the body, knees within about 40° of its forward, peak knee speed 11–14 m/s against the twin's 9–13 m/s in the same turn (what remains is the root itself turning up to 45° a frame). A frame-by-frame check over the whole course found no knee faster than 15 m/s.
- **Straight-walk reach:** a probe of the distance between each planted foot's IK target and where the ankle ended up showed the trailing foot up to 5.9 cm off its plant at the end of stance, 0.56 m behind the body even with the heel fully up. Walking now lands a little further ahead (`LeadFraction` 0.42, was 0.35; 0.40 since the third pass); the worst miss is 0.6 cm.
- **Left as is:** the Idle pose's arched back and lifted chest still shape the walking silhouette (taken up in the third pass). The root's own turn rate (Peaceful's 15/s Slerp) belongs to the controller, not this effort.

**Third pass findings (2026-11-25, walking posture):**

- **Measured against the twin** as spine segment angles from vertical in the root's frame, averaged over a stride: walking, the procedural trunk leaned 2.4° forward hips to head against the twin's 7.5°, and its upper chest tilted 3.6° back where the twin's tips 2.7° forward. Standing, the two are close (−1.8° and +0.4°).
- **The Idle pose stands twisted:** hips turned 14° to the right, shoulders 5°, the right arm hanging 17° back and the left 3°. Walking kept all of it: the pelvis travelled 11° (4–20°) off its path, where the twin's averages −2°, and the arms swung about uneven centres.
- **Posture layer:** `SpinePosture` is forward pitch per bone (hips, spine, chest, neck). `WalkPosture` (5°, 6°, 1°, −4°) and `RunPosture` (11°, 10°, 3°, −7°) blend in with movement and replace `WalkLean`/`RunLean`; the lean left is acceleration only. `SquareUpWhileMoving` takes the stance's hip and shoulder twist out while moving, measured from the thigh sockets and upper arms when the stance is read. Both upper arms swing about `WalkArmHang` (−5°) or `RunArmHang` (−20°), wherever the stance holds them, and take back the chest's forward pitch so it does not carry them backward.
- **Result:** walking spine segments within 0.6° of the twin's (hips to head 7.3° against 7.4°), the pelvis 0° ± 8° off the path, the arms' mean hang −5° and −3° against the twin's −6° and −5°. Running leans 16° against the twin's 18.5°, with the hips 4 cm lower than walking (the twin's are 10 cm lower).
- **Hips height:** walking hips averaged 2.8 cm below the twin's and dipped 6 cm at every landing (0.75–0.81 m). The stance foot swept 0.86 m under the body (the twin's about 0.70 m), so the leading leg reached full extension. Walk 1.10 strides/s (was 1.06), duty 0.56 (was 0.6), `LeadFraction` 0.40 (was 0.42) and 2 cm of crouch (was 3) keep the hips within 0.78–0.82 m, averaging 0.805 m against the twin's 0.818 m, with no planted-foot miss in steady walking.
- **Turnaround knee flip:** a swinging foot's facing was clamped to whichever side of its 50° limit was nearer. When the body spun past the foot, the nearer side switched and the foot and knee flipped across (a knee at 35–41 m/s in one run of the course). The swing now works the facing as a twist from the body that keeps to its side and turns at most 720°/s. `Turnaround_SwingingFootNeverFlipsSides` covers 12 reversal timings; 10 failed before the fix.
- **Starting from standing:** the first swing's length was fixed when it lifted, at a crawl (0.6 s), while the body reaches walking speed in about 0.1 s. Walking keeps a foot down, so the planted foot could not lift: it dragged 0.74 m behind (an 18 cm miss) and then hopped. A stride step now lands when its swing window closes, so speeding up shortens a swing already in the air, and the stride starts 45% into the leading foot's window: a short, quick first step. The first trailing foot lifts 0.42 m behind the body (steady walking lifts at 0.47 m). `StartingToWalk_NoFootIsLeftBehind` failed before the fix.
- **Measured after,** over the whole walk course: no knee faster than 15 m/s at 1× and 2× (three runs), and every planted foot within 0.2 cm of its target after a start.
- **Left as is:** running arms swing straight fore and aft, where the twin's forearms come across the body (taken up in the fifth pass); the run lifts its knees high in front, where the twin's heel folds up behind; the twin runs lower (hips 0.72 m against 0.76 m).

**Fourth pass findings (2026-11-25, arm clearance, after the owner's look check):**

- **The owner's report:** the hands clip into the waist (an old issue) and the elbows sit too close to the body.
- **Measured** by skinning the body each frame and taking every hand vertex's signed distance to the torso mesh, signed by the smoothed normal at the closest point. The torso is open at the neck, shoulders and legs, so a reading deeper than 8 cm is a far point read off a hole and is dropped; even so, points beside the shoulder and leg holes can still read as inside. With the second pass's tuck (4° standing, 12° walking) the walking hands sank up to 5.7 cm into the hips and the elbows 0.9 cm into the ribs; standing, the hands sank 1.1 cm. Running, the forward hand rose into the chest (up to 7 cm) because the elbow bent past 100° at the top of the swing while the trunk leaned forward.
- **Spread and flare:** `IdleArmSpread`, `WalkArmSpread` and `RunArmSpread` turn the arms out from the stance pose (2°, 9° and 16°), replacing the tuck. Spreading alone moves the hands out three times as far as the elbows, and the Idle pose's forearms already angle outward, so the walking arms made an A shape. `WalkElbowFlare` (36°) rolls the upper arm inward about its length while walking: the bent elbow points out and the forearm comes back in under it, the bowed arm the twin walks with. `RunElbowFlare` stays at 0: with the elbow near 90° the roll swings the hand straight into the belly. Running bends the elbow 65° on top of the pose (was 75°), and a forward swing adds 0.2° per degree (was 0.35°).
- **Result:** standing, the hands clear the hips by 3.8 cm and the elbows the ribs by 2.9 cm. Walking, the hands clear by 1.4–3.4 cm and the elbows by 3.7–3.9 cm, with the elbows 23 cm from the centre line (the twin's 19 cm). Running, the chest clip is gone; the right hand still brushes the hip by up to 1.5 cm on a vertex or two in some frames, about as much as the twin's (1.8 cm). The right hand comes closer than the left because the Idle pose holds the two arms differently.

**Fifth pass findings (2026-11-25, hands and running arms, after the owner's look check):**

- **The owner's report:** the hands look stiff.
- **Measured against the twin** (wrist angle between the forearm and the wrist-to-knuckle line, in the side view; finger curl between that line and the middle finger): the procedural wrist never moved, holding the Idle pose's angle with the hand cocked 8–12° back. The twin's hand hangs 6–11° forward of its forearm and flops through about 30° walking and 40° running. The procedural fingers held 25° of curl; the twin's hold 31° standing, 42° walking and about 115° running (a loose fist).
- **Hands:** `IdleWristDroop`, `WalkWristDroop` and `RunWristDroop` (17°, 17°, 25°) let the hand hang forward at the wrist. `WristSpring` (2.5 Hz, damping 0.4) makes the hand trail the arm's swing and flick past at each end, at most `MaxWristLag` (20°). `IdleFingerCurl`, `WalkFingerCurl` and `RunFingerCurl` (4°, 11°, 55° per joint) curl the index, middle and ring fingers about their own bend plane; the thumb keeps the pose's. `ProceduralRig` finds the finger joints by name (`HumanoidBoneNames.FingerJoint`); a hand missing a finger joint skips that finger.
- **Result:** standing, the hands hang 8–9° forward with 31° of finger curl (twin 6–10°, 31°). Walking, they hang 5–8° forward and flop through about 23° (twin about 30°), with 41° of curl (twin 42–44°). Running, they flop through about 42° (twin 40°), with 103° of curl (twin 110–118°).
- **Running arms across the body:** `RunCrossBody` (55°) rolls the upper arm inward in proportion to how far it has swung forward, so each forearm comes across the body at the front of its swing and back out behind. The hands come within 5.6 cm of the centre line (the twin's reach it). At 70° they clipped the belly; at 55° every hand clears the torso: by 6.2 cm standing, 1.2 cm walking and 0.8 cm running.
- **Hands culled close up:** in a contact sheet framed from 1.3 m, both bodies' near hands vanished, leaving the arm's red stump cap. At 1.9 m they render. The hand's skinned mesh is culled by its bounds when the camera is that close; it happens to the Animator twin as well, so it is not the procedural pose. Every Human's hand and arm meshes keep their T-pose bounds (entities map, Pitfalls).

**Phase 1 close-out (2026-11-25):**

- **Checked** every viewer program with one probe per frame: knee speed, each planted foot's miss (IK target against the ankle), planted-point slide, the feet's gap across the body, and both feet off the floor while walking.
- **Strafing crossed the legs through each other.** Strafing right, the left foot swung from 0.73 m left of the body to 0.20 m right of it, past the planted right foot. The rule meant to keep each foot on its side gave up whenever the other foot was on its side of where the body would be, which sideways travel always causes. The twin crosses too (down to −52 cm) but, while crossed, its feet stay at least 31 cm apart along the body; ours were side by side. At 1.05 m/s a shuffle cannot keep up without crossing, so a foot that would need pulling more than 15 cm back to its own side (`MaxSideStepPull`) now crosses over: it lands at least 25 cm in front of or behind the other foot (`CrossOverClearance`), whichever way it was stepping, and any swing that passes the other foot bows round it by as much. `Strafing_FeetNeverPassThroughEachOther` (left and right, 1.05 and 2.5 m/s) failed before the change; `StrafingThenStopping_LeavesEachFootOnItsOwnSide` replaces the old end-of-strafe check.
- **Sideways strides overreached.** A leg reaches much less far to the side than ahead, and a planted foot was left up to 0.6 m out to the side (misses up to 21 cm, some hops). Stepping sideways or backward now quickens the stride by up to 60% (`OffAxisCadence`), but not while the body turns faster than 90°/s: a turnaround passes through travelling backward, and the quicker cadence cut a swing short there and landed it behind the turned body.
- **A root moved less than 2 m in a frame read as a burst of speed** (the viewer's restart, potentially a network snap): the gait chased 100 m/s for a few frames, with misses up to 2.4 m. A root that moves across the floor faster than 12 m/s in a frame now counts as placed and re-plants the feet. Height is ignored, because the controller drops the root a whole stair step in one frame.
- **Measured after,** past each program's first second: the strafe square has no knee faster than 10 m/s, no frame with both feet up, and 0.9–4% of planted frames more than 3 cm off their target (worst single frames 8–17 cm at its corners). Start-stop, turning in place and the circle show no misses over 3 cm beyond 2.3% of frames and no knee faster than 15 m/s. The walk course shows no knee faster than 15 m/s.
- **Known issues, carried into Phase 2:**
  - Turnarounds. The controller reverses the velocity in about 0.06 s, so a foot in the air lands behind the turned body. Walking, the planted foot then stretches up to 23 cm off its target for about 0.3 s before it steps. Running, the landing is up to 1 m behind, the miss up to 50 cm, and the knee jumps (one run read 107 m/s). Fixing it means letting a swing follow a body that reverses under it.
  - The run's knees move 16–22 m/s at every toe-off, the leg carrying the body's 4 m/s, so the 15 m/s flip threshold only suits walking.
  - About 5% of planted frames on the walk course miss by more than 3 cm, mostly the trailing foot on the ramps and stairs.
  - The strafe square's corners still give the odd close pass or miss.

### Phase 2 — stances and aim (done 2026-11-25)

Decisions settled with the owner on 2026-11-25:

9. **Aim input:** the mouse aims in Manual, and scripted aim programs sweep a target for repeatable checks.
10. **Real item models:** the bodies hold the game's rifles, pistols and stun baton. The viewer copies only a prefab's transforms and meshes, never a networked item, and places the copy in `hold.l` or `hold.r` with the game's grip (`GripSocket` reference rotation, the item's `AttachmentPoint`, `HeldItemGrip`). A gun's stance comes from its profile's `HoldStyle`, as in the game.
11. **Turnarounds stay a known issue** for now (owner).
12. **Debug panel:** an IMGUI window, as the game's Health and Atmos debug panels are, for the program, stance, held item, aim, key-pose preview, twin, debug lines and time.
13. **Authored grips (owner, after the first look):** each item gets a procedural grip in `HeldItemPoses.asset`: where the item sits, where the primary and secondary hands go, and how every finger and finger joint closes over a grip base. An Item positioning mode in the viewer draws both hands and edits them live: Scene view handles on the item or either hand, and an Inspector on the viewer with sliders for every finger and joint.
14. **The animation is the starting point (owner, after the second and third looks):** the twin's clips are the starting point for each armed stance and each item. The viewer captures the armed melee, rifle and pistol stances from the twin (standing, and over a walk and a run cycle in each direction), and each item's placement, both hands and every finger from the twin's held pose. Tuning beyond what the clips give comes later.

Plan:

- **Stances** follow the game's `HumanoidCombatMode` (Peaceful, Melee, Ranged) plus the pistol hold, each cross-fading with Idle. Combat stances keep their own twist and arm shapes (no square-up, hang or swing on a gripping arm); Peaceful keeps Phase 1's walking posture. (Built: the armed stances are the twin's own, below.)
- **Aim layer**, as the game corrects the Animator today: the spine (0.4) and chest (0.6) turn toward the aim, yaw capped at 35° and pitch at 60°, and the head looks at the aim point. With a rifle the correction turns the muzzle onto the target; with a pistol the grip sits on the aim line.
- **Combat strafing:** in combat the body faces the aim at the game's combat turn rate (`Slerp` 3.5/s) and strafes at 1.05 and 2.5 m/s.
- **Twin:** driven as `AnimationOrchestrator` drives the Animator (`CombatMode`, `CombatStance`, `PistolHold`, `AimYaw`/`AimPitch`, `RangedVelX`, Upper Body weight, Rifle/Pistol Aim Idle on entering Ranged) and holding the same item.

**Phase 2 findings (2026-11-25):**

- **Code:** `ProceduralCombatState` is the input (mode, arm hold, pistol hold, weapon hand, off hand busy, aim point, muzzle, secondary grip, finger shapes and grip base), shaped like the combat fields of `BodyAnimationSnapshot` for Phase 5. `ProceduralHumanoidAnimator.Combat.cs` cross-fades the stance key poses (each pose's feet, hips, head and arm hang measured once and blended), fades the Peaceful posture and square-up out in combat, and takes gripping arms out of the walking swing. `ProceduralRig.ApplyPoseMix` writes a weighted mix of key poses, `BlendArmToward` one arm toward another pose, and `Mirror`, `MirrorInBone`, `MirrorHandOnItem` and `MirrorLocalRotation` reflect poses and grips across the body; `HandAxes` gives each hand's finger and palm directions. `HumanoidKeyPose.Capture` and `Average` take a pose from live bones; `HumanoidKeyPoseLibrary.SetPose` adds or replaces one (the baker now replaces only its own). The viewer: `ViewerHeldItem` copies only a prefab's transforms and meshes, `ProceduralAnimationViewer.Panel.cs` is the debug panel, `ProceduralAnimationViewer.StanceCapture.cs` captures the armed stances and every item's grip, `ProceduralAnimationViewer.ItemPositioning.cs` the grips and their capture, `ViewerHandGizmo` the wire hand, `ProceduralAnimationViewerEditor` the Inspector and Scene tools. `HeldItemPoseLibrary` holds the grips.
- **Stances:** the SS3D-Art Rifle and Melee poses did not match the game's clips: with them the baton hung at the hip where the twin raises it, and the M4 pointed up without an aim. Armed melee (`MeleeWeapon`), the rifle (`RifleAim`) and the pistol (`PistolAim`) are now the twin's own standing poses, the base clip's legs and hips under the upper-body clip's arms as the Animator blends them. "Capture the armed stances and grips from the twin" (panel or Inspector, about 3.5 minutes) also captures each stance's whole body averaged over a walk and a run cycle in place in eight directions (`.Moving…` and `.Running…` poses), then holds every viewer item of the stance's kind in turn and captures its grip, and saves `HumanKeyPoses.asset` and `HeldItemPoses.asset`. The upper-body layer rides the base layer's hips, so walking turns the twin's chest about 30° on its hips and lifts the baton, and its strafe and run clips each move the arms differently again. The procedural body mixes its stance with the walking and running poses by its move blend, the gait's run blend and its direction of travel (between the two neighbouring directions, smoothed at 720°/s), as the Animator's blend tree has a clip for each. Armed, both arms stay in the pose (no walking swing). The captured pistol is aimed by the torso, as the rifle is; with the off hand busy that arm takes the standing pose's. Unarmed melee keeps the SS3D-Art Melee pose with both fists guarding, and without a captured pistol pose the pistol falls back to Idle with both arms reaching a grip on the aim line.
- **Match** (both hands against the twin's, root space, mean over a program): standing within 1 cm; walking 3–7 cm; strafing the square 4–7 cm (the twin's hips swing with each stride, which an averaged pose does not follow; the rifle's worst moment 22 cm at a reversal, where the twin's blend switches at once); running 7–10 cm, mostly the run's hip bob, which is 6 cm deeper than the twin's. With only a forward pose strafing was up to 35 cm off, and running reused the walk and held the baton 21 cm forward of the twin's.
- **Left hand:** the poses and grips are captured right-handed. A weapon in the left hand holds them mirrored across the body: the rig reflects every bone's root-space rotation and corrects for the two sides' bone axes, measured once on the T-pose (the Human's left and right bones mirror exactly). The item, both grip markers and the finger bases mirror the same way, and walking right left-handed takes the right-handed walking-left pose, mirrored. Left-handed holds land within 1.4 cm of the right-handed ones reflected, and aim within 0.4°. Grip capture and the Scene handles are off while the item is in the left hand (they would write mirrored numbers). The twin's own left-handed baton and rifle look wrong (the game's Animator mirror), so the twin is no reference there.
- **Staggered stances:** the pelvis turned with the feet's fore-aft offset, which counted a fighting stance's lead foot twice (its hips already hold that turn): 8° more hips and 13° less chest than the pose in melee. Only stagger beyond the stance's own turns the pelvis now; Peaceful standing loses 2° of hip turn.
- **Aim, measured as the angle between the held gun's muzzle and the target:** the game's correction smooths the correction itself, which with the procedural pose left the rifle up to 10.5° off while strafing (it could not follow the gait's bob and sway). The aim point is smoothed instead and the muzzle corrected exactly each frame in two passes (the muzzle moves as the chest turns): the rifle stays within 0.4° standing and 1.5° on average strafing, the pistol within 0.4° standing and 0.7° strafing. A target sweeping at up to 55°/s trails by 3–4°, the intended smoothing.
- **Grips (decisions 13–14):** each entry places the item from an anchor: the primary hand, the chest bone or the body root. Captured items hang from the primary hand: the arms already carry the hand where the twin's goes, standing and walking, and a chest-placed baton stayed 28 cm behind the twin's while walking (the twin's arm moves on its chest as it walks). With a hand anchor only the secondary hand reaches its grip; with a chest or body anchor both hands reach theirs by IK and take their rotations (for tuning by hand). With a pistol and no secondary grip the off hand cups the gun hand as before. Fingers take the item's grip base, then each finger's curl, per-joint curl and spread.
- **Capture from the twin:** an item that has never been captured is captured 2 s after the bodies take it (the twin has finished its transition into the hold by then), and the panel and Inspector can capture again. The capture stores both hands relative to the item, the item's pose on the chest (used when the anchor is switched), and the twin's finger rotations as the item's grip bases, and resets the finger sliders. The stance capture captures every viewer item again; all ten are captured.
- **The twin's off arm depends on its last stance:** its Hold Weapon state does not write defaults, so after the rifle its off arm stays crossed over the chest in Melee; from Peaceful it hangs low. The stance capture rebinds the twin's Animator first. The game's Animator plays the same states, so a round may show it after a rifle-to-melee switch (not checked).
- **Positioning tools:** turning Item positioning on stops the program and moves the camera close on the hands. Each grip is a wire hand (palm, four fingers, thumb, a line out of the palm): yellow for the primary hand, cyan for the secondary, with a box round the item. One handle edits the chosen target (Item, Primary hand or Secondary hand; Move or Rotate), picked from the panel or the Inspector, and Unity's own tool is hidden while the viewer is selected. The Scene view tools hang off `SceneView.duringSceneGui`, so they draw whatever the Inspector shows (`OnSceneGUI` only runs while the viewer's Inspector is open). The Inspector opens with Item positioning, then the numbers (anchor, item pose, both grips) and labelled finger sliders (Curl, Spread, Knuckle, Middle joint, Tip joint), with the viewer's own settings folded below.
- **Viewer:** the bodies' skinned meshes update their bounds every frame (viewer copies only): the hand meshes keep T-pose bounds and were culled in close-ups (entities map, Pitfalls). Peaceful walking measures the same as at the Phase 1 close-out.
- **Close-out check** (every program in every stance, one probe per frame, past each program's first second): no new foot faults against Phase 1. The walk, circle, turn-in-place and aim-sweep programs have no knee faster than 15 m/s and at most 3.4% of planted frames more than 3 cm off their target. The strafe square's worst single frames are 9–22 cm at its corners, 1–6% of planted frames over 3 cm (the wider combat stances sit at the top of that). The run course's turnaround (up to 70 m/s at a knee and a 66 cm miss) and start-stop's reversal (a 24 cm miss, both feet up for 13 frames) are the known turnaround issue.
- **Known issues, carried into Phase 3:**
  - Turnarounds (decision 11), as above.
  - Strafing and running follow averaged poses, so the twin's per-stride hip swing is missing (4–10 cm), and the procedural run bobs deeper than the twin's.
  - A gun's off-hand item (pistol with the off hand busy) uses the game's placement, not a grip; the viewer's twin doesn't play the game's Off Hand layers, so it still cups the pistol with that hand.
  - The game's Animator: the Hold Weapon state keeps the last stance's off arm (above), and its mirrored left-handed baton and rifle look wrong. Both are outside this effort (Out of scope).

### Phase 3 — actions (built, waiting for the owner's look)

Decisions settled with the owner on 2026-11-26. The timing tables stay the gameplay source of truth: a hit resolves when the windup ends ([combat.md](../design/combat.md) §2), and stagger follows §5.

15. **Scope.** In: the three melee swings (`MeleeSwingAnimation`), both throws (`ThrowAnimation`), the eight interaction one-shots with their returns and the kneel and wall-work loops (`InteractionAnimation`), flinch, stagger, shot recoil for the rifle and the pistol, and the rifle reload. Out: the stab, downward and kick swings (no code path reaches them), jump and turn-90 (no callers) and dragging (`IsDragging` reaches no state). The knockdown fall and get-up, and injured movement (limp, injured arms, the injured wave), move to Phase 4.
16. **Actions are captured from the twin's clips.** Each action is a set of timed key poses. The table's timing marks (contact, release, the reload's marks) are always keys; the other keys are chosen automatically to keep both hands and the item's tip within 2 cm of the clip. The body moves along a smooth curve through each bone's keys, and the key choice measures its error along that same curve. Actions are captured right-handed, standing and aiming straight ahead; a left-handed action is the right-handed one mirrored, as decision 14's holds are.
17. **The tempo copies the game.** A swing's windup is stretched to the weapon's exertion-scaled windup within `MeleeSwingAnimation`'s 0.6–2.5× clamp, and the follow-through plays at clip speed, as `AnimationOrchestrator.BeginSwingTempo` does. Every weapon's windup fits the clamp, fully exhausted too (knife 0.2 s to crowbar 0.35 s, up to 1.6× slower), so contact always lands on the hit. The follow-through (about 0.8 s) can outlast a quick weapon's recovery (0.55 s); the next swing then cuts it short through the blend (decision 18). Fitting the follow-through to the recovery would be a combat-feel change, left for later.
18. **The Animator's split and blending.** Upper-body actions (swings, throws, standing reaches, recoil, the reload) replace the stance on the spine, chest and arms while the legs keep walking. Whole-body actions (floor pickup and put-down, kneel, wall work) stop the gait, and fall back to the standing reach while the body moves, as the game does. An action replaces the stance outright: it blends in from a snapshot of the current pose of the bones it owns, and back out to the stance, over the controller's transition times. The latest action wins; a flinch adds on top and a stagger cuts the action off. Actions own both arms, except an off arm that holds something, which keeps its holding pose; the reload always owns both.
19. **Aim and targets.** The torso's aim steps aside during a swing, as `HumanoidIkController` does; throws and reaches turn the torso toward the target, up to 70°, as the game's throw twist does. From windup start to contact, IK pulls the weapon's striking end (its far end, from the item's bounds; the knuckles for fists) toward the aimed zone's point, by at most 25 cm, easing off during recovery. A reach keeps the game's clip choice by height, and at contact IK puts the hand on the real target point, by at most 30 cm, with the torso leaning to help. Beyond those limits the captured motion plays unadjusted.
20. **Reactions are springs.** A flinch is a jolt to the spine, chest and head springs, the arms trailing, pushed away from the hit and scaled by its strength; it never interrupts the action. A stagger is a bigger jolt plus one forced stumble step along the hit direction, up to 30 cm, with the foot in the air (the hit side's when both are planted). The gait then resumes, and a standing body takes a second step to bring its feet back under it. The stagger cuts the action off for the server's stagger time. The body's position never moves: a staggered body can still walk (no running, no hands) and the server does not push it. Shot recoil is one spring kick per shot for both guns, in place of `Mix_FiringRifle` and the game's IK kick: the pistol kicks the forearms, matched to the peak and length of `PistolStanceAnimation.EvaluateShotKick`, and the rifle kicks the arms and chest. The procedural body has no shot reaction yet.
21. **Actions arrive as state, shaped like the snapshot.** `ProceduralCombatState` gains the action's kind and variant with a sequence number (a new action starts when it changes), the windup, the target point and the hit direction, a flinch strength with its own sequence number, and kneel, wall-work and staggered flags. The viewer fills them, and the game stays untouched (decision 3). The game sends neither a hit's direction (a flinch carries only its strength) nor an interaction's target point (the interaction message carries only a yaw); both are Phase 5 protocol work. Without them a flinch comes from the front and a reach plays unadjusted.
22. **Viewer test bed:** an Actions section in the debug panel; a target dummy with the seven hit zones ([main-hud.md](../design/main-hud.md) §6); reach targets at floor, table, wall and overhead heights; the twin triggered the same way as the procedural body; and an automated timing check. A thrown item leaves the hand at release and flies toward the aim point (viewer only).

Plan:

- **Action library:** `HumanActions.asset` next to `HumanKeyPoses.asset`. Each action holds its name, length, named timing marks, the part of the body it owns (upper body, whole body or loop) and its timed keys (`HumanoidKeyPose`). The key pose library keeps only stances.
- **Capture:** a viewer button per group ("Capture the swings from the twin", then the throws, interactions and the reload), added with each group, and one for all. Each plays its actions on the twin at natural speed, standing and right-handed with the group's item (the baton for the swings; fists reuse those keys), samples every frame, picks the keys and saves. A loop captures one cycle and wraps.
- **Frame order,** added to the layers above:
  1. The action's pose enters the pose mix in `ApplyStancePose`, replacing the stance on the bones it owns.
  2. The walking arm swing (`PoseArms`) leaves owned arms alone, and the aim steps aside.
  3. The strike pull and the reach IK run after the aim.
  4. The springs (recoil, flinch, stagger) run last, after the head stabilisation and the look-at, so neither cancels the jolt.
- **Reload:** captured keys at `RifleReloadClipTiming`'s marks, with the magazine handed to the left hand on the procedural rig, as `HumanoidIkController` poses it in the game.
- **Build order:** melee swings, throws, interactions, recoil and the reload, then hit reactions. Each group closes with the twin comparison and the timing check. The owner looks after melee and at the end of the phase.
- **Done when,** for each group, checked in the viewer:
  - standing and right-handed, with the strike pull and the reach IK off, both hands and the item's tip stay within 3 cm of the twin on average over each action, and 6 cm at worst;
  - every timing mark lands within one frame (17 ms at 60 fps) of its table time, at natural speed and at both ends of the windup clamp;
  - with the pull on, the striking end gets within 5 cm of a zone point inside the 25 cm limit, and the reaching hand within 3 cm of a target inside 30 cm;
  - the quality probe finds no new foot faults while the body acts and walks;
  - EditMode tests cover the key choice (within 2 cm), the marks landing on their times, the windup stretch, mirrored actions and the springs settling;
  - for throws, the viewer reports how far the releasing hand is from the game's release point (an offset from the body's root), which Phase 5 needs (reported, not a gate);
  - the owner judges it against the twin.

**Melee swings (built 2026-11-27, waiting for the owner's look):**

- **Code:** `HumanoidAction` and `HumanoidActionLibrary` (`HumanActions.asset`) hold each action's keys, marks and blend times. `ActionCurve` plays them: a cubic curve through each bone's keys, each key's slope that of the parabola through it and its neighbours. `ActionKeyPicker` picks the keys and `ActionClock` keeps the game's tempo. `ProceduralHumanoidAnimator.Actions.cs` starts an action when `ProceduralCombatState.ActionSequence` changes (the state's new fields: `Action`, `ActionVariant`, `ActionSequence`, `ActionWindup`, `HasActionTarget`, `ActionTarget`, `StrikePoint`). It blends in from a snapshot over 0.1 s and out to the stance from 90% of the clip over 0.15 s (the controller's own transitions), steps the torso's aim aside at 6/s while swinging (`SwingAimStepAsideRate`; the head keeps looking), and pulls the striking end (`MaxStrikePull`, `StrikePullRecoverySeconds`). `ProceduralRig.UpperBodyBones` is the Upper Body mask's set: spine, chest, shoulders, arms, hands and fingers; the neck and head stay on the stance. The viewer's `ProceduralAnimationViewer.Actions.cs` adds the panel's Actions section (Swing on Q or per variant, the windup, Empty-handed for fists, a target dummy with the seven zones in each lane in Manual, a Dummy aim mode, the strike pull, the capture and the timing check). It plays the twin's swing as `AnimationOrchestrator` does: the variant, `AttackRate`, the trigger, and the rate back to 1 at the strike.
- **Capture:** "Capture the swings from the twin" holds the stun baton in Melee and sets the twin's Upper Body layer to each moment of each clip 60 times a second, so each sample is the clip itself, not a blend. It keeps the keys that hold both hands and the baton's far end within 2 cm along the curve the body plays: 27, 23 and 30 keys for the horizontal, overhead and backhand swings (worst 1.7–1.9 cm).
- **Timing:** the procedural strike lands 0–10 ms after the game's tempo puts it, within a frame, for every swing at natural speed, at the clamp's top rate (2.5×) and at the slowest windup the snapshot carries (0.62 s; the clamp's bottom, 0.6×, is out of reach for every swing). The twin lands about 10 ms later again: its Animator starts a triggered state a frame late.
- **Match** (at equal swing time, while both bodies are fully in the swing): both hands 1–3 cm from the twin's on average (worst under 6 cm), the baton's far end 2–6 cm (worst 5–11 cm). Measured on the hips, the hands are within 1–1.5 cm and the far end within 2 cm (worst 5): the rest is the two bodies' standing idle, the twin's idle clip turning its hips up to 4.6° in a second while the procedural body sways its own way.
- **The twin's blends are no reference:** in its entry and exit transitions its off arm swings across the chest to the other side, then snaps back to the stance when the transition ends, a 28 cm jump of the left hand at the end of every swing. Its Hold Weapon state does not write defaults (entities map, Pitfalls). The procedural body blends straight between the stance and the swing.
- **The strike frames miss the target:** at the strike mark the baton is not on the dummy. In the horizontal swing it points out to the right; in the overhead swing it is still behind the head. Every zone is 0.8–1.9 m from where it strikes, so the 25 cm pull never takes hold. Over the whole swing its far end comes closest in the backhand (9 cm from the groin, 23 cm from the right arm, 30 ms before the strike mark), then the horizontal (21–31 cm, 0.1–0.5 s after it), and the overhead never within 60 cm. `MeleeSwingAnimation`'s strike frames are the hand's peak speed in sword clips, not where a baton in the game's grip lands. The game shows the same (the twin matches). Open question for the owner, below.
- **Feet:** no new foot faults swinging every 1.4 s on the walk course and the strafe square; the walk course's both-feet-up frames come and go at its known turnaround with or without swings.
- **Left hand:** the keys play mirrored; at the strike the left hand lands within 1 cm of the right's reflection.
- **Tests:** `ProceduralActionTests` (13 EditMode cases at first) passes: the curve through every key and smooth across them, the key picker within its tolerance and keeping the pinned marks, the windup-only stretch and the game's windup rate, the three captured swings timed by `MeleeSwingAnimation`, the mirrored swing, and the upper-body bone set. The earlier procedural suites still pass. The springs' test comes with the hit reactions.
- **Not covered yet:** the fists play the baton's keys and strike with the middle knuckle (as decided), unmeasured against the twin's fists; an off hand holding something during a swing (only the pistol has a busy off hand in the viewer).

**Throws (built 2026-11-27):**

- **Code:** `ProceduralAction.Throw` plays `ThrowAnimation`'s two clips (overhand and the grenade lob) as upper-body actions with a `Release` mark, at clip speed (no tempo stretch), blending in over 0.1 s and out from 85% of the clip over 0.25 s (the controller's transitions). `ProceduralHumanoidAnimator.ApplyThrowTwist` turns the spine (40%) and chest (60%) toward `ActionTarget` by whatever the body's facing leaves, up to 70° (`ThrowMaxTwist`, `ThrowTwistSpineShare`, `ThrowTwistBlendRate`, `ThrowTwistSmoothing`), after the aim. An action now owns both arms against the gun poses too: the pistol pose, the rifle's grips and the muzzle's steer of the torso give way while it plays, so the off hand leaves a rifle. The viewer's `ProceduralAnimationViewer.Throws.cs` adds the Throws part of the Actions section (T, or per throw) and plays the twin's throw as `AnimationOrchestrator` does: the variant, the Upper Body layer held up for `PlaySeconds` (Peaceful keeps it at zero), the trigger. Standing or in combat the body snaps to the target until just after the release (`ViewerLocomotionDriver.HoldFacing`, as `HumanoidController.HoldFacing`); walking in Peaceful the torso twists, on the twin too (a copy of `HumanoidIkController.ApplyThrowTwist`, which the viewer strips). The held item, or the minibomb (`_throwable`) from an empty hand, leaves each hand at its body's release and flies to the target as `ThrowRules.LaunchVelocity` launches it; the hands hold the stance's item again when the throw ends.
- **Capture:** "Capture the throws from the twin" settles the twin standing in Peaceful, empty-handed, with its Upper Body layer at full weight; the right middle finger's last joint stands in for the item. 21 keys each (worst 1.6 and 1.8 cm).
- **Timing:** the release lands 10–11 ms after the clip's (overhand 567 ms, grenade 500 ms), within a frame (19–21 ms in that run); the twin's lands 28–30 ms after. The timing check now runs the swings and then the throws.
- **Match** (standing in Peaceful, right-handed, while both are fully in the throw): on the hips both hands are within 0.3–1.3 cm of the twin's on average (worst under 2.5 cm) and the middle finger within 0.7–1.5 cm (worst 3.2). In root space the hands are 3.3–7.6 cm off (worst 4.7–9.4): standing in Peaceful the twin's idle clip turns its hips 7.2° to the left (and 2.6° of roll) of the procedural body's, and the throw rides on the hips. Left-handed and in Rifle the hips-frame match is the same; in Rifle the root-space match is 0.8–1.2 cm (its stance hips match the twin's). In Melee the fingers differ (the procedural hand keeps its grip on the baton until the release; the twin's fingers play the clip's).
- **Twist:** walking the course in Peaceful and throwing to the side, both bodies twist to 70° for a target at 90° or behind, and 45° for one at 45°; the two stay within 1° of each other on average. Standing, the body turns instead (90°) and neither twists. The game's twist snaps back at the end of every twisted throw: `HumanoidIkController` drops its smoothed twist to zero once the blend is out, while the smoothing still lags 30–40° behind (the twin's largest one-frame step 21–35°). The procedural twist eases back over about half a second instead (largest step 4.5–8.5°), the one place it deviates from the game's.
- **Release point** (for Phase 5; where the hand lets go relative to the feet, along the throw: right, up, toward the target; the game launches from 0.15, 1.60, 0.45 m, mirrored for the left hand):
  - standing in Peaceful, overhand: procedural 0.35, 1.50, 0.33 (25 cm from the launch point); twin 0.27, 1.54, 0.35 (17 cm);
  - standing in Peaceful, grenade: procedural 0.23, 1.64, 0.26 (20 cm); twin 0.15, 1.65, 0.30 (16 cm);
  - left-handed in Peaceful: procedural −0.22, 1.50, 0.44 and −0.10, 1.65, 0.33; twin −0.30, 1.50, 0.41 and −0.20, 1.62, 0.33;
  - in Melee the throw rides on the fighting stance's turned hips and goes out to the right: both bodies let go at about 0.65, 1.2, 0.11 (overhand) and 0.57, 1.37, 0.14 (grenade), 56–74 cm from where the game launches the item;
  - in Rifle: about 0.36, 1.55, −0.05 and 0.22, 1.65, −0.07 (52–55 cm).
- **Feet:** throwing to the side every 1.8 s on the walk course adds no foot faults. On the start-stop course the known turnaround fault shows with or without throws (a 22 cm planted-foot miss and about 20 frames with both feet up as the body turns 180° into the walk back). Standing, a throw's snap turn of 90° or 180° makes the feet step round fast (knees up to 11.5 and 13.6 m/s) with no planted foot more than 3 cm off; 30° is clean.
- **Tests:** `ProceduralActionTests` (20 cases then) passes with the two captured throws (timed by `ThrowAnimation`, no strike mark so no tempo stretch, the controller's blend times), the twist's cap and wrap-around, and the viewer's held facing; `ProceduralCombatTests` still passes with the gun poses giving way to actions.
- **Not covered yet:** a throw while the off hand holds something; throws while running.

**Interactions (built 2026-11-28):**

- **Code:** `ProceduralAction.Interact` plays the eight `InteractionAnimation` one-shots, with a `Contact` mark where the game's table has one (the server runs the interaction then).
  - **Reaches** (the table pickup and drop, the door, the three locker clips, the light switch) are upper-body actions. They play through their return segment, blend in over 0.15 s, and blend out as the orchestrator fades the Upper Body layer in Peaceful (from `PlaySeconds`, over a third of a second). The throw twist turns the torso toward their target, as the game's does.
  - **Floor bends** (the pickup and the put-down) are whole-body actions. `ProceduralHumanoidAnimator.ApplyWholeBodyPose` writes every bone and the hips over the body's own pose, after the aim and the strike pull. They blend in over 0.15 s from the pose the body last showed, its hips anchored in the world, so a body that turns to its target turns over the blend instead of pivoting in one frame. They blend out from 85% over 0.3 s, and leave for the walk over 0.15 s as soon as the body moves (`WholeBodyMoveExitSpeed`, `WholeBodyMoveExitSeconds`).
  - **Loops:** the kneel and wall-work loops are whole-body loops held by `ProceduralCombatState.Kneeling` and `WorkingAtWall`, blending in and out over 0.35 s. `ActionCurve` takes a cyclic option, so a loop runs on smoothly across its wrap. While a whole-body action or loop holds the body, the head's stabilisation and look stand aside.
  - **Reach IK:** at contact the hand's item display is carried onto `ActionTarget`, by at most 30 cm (`MaxReach`). The correction comes in from the action's start and goes out over 0.35 s after contact (`ReachRecoverySeconds`). The torso leans from the spine for 40% of it (`ReachLeanShare`), and further where the arm cannot reach, up to 30° (`MaxReachLean`). A floor bend sinks its hips for the part below, up to 25 cm (`MaxReachCrouch`), with leg IK keeping the feet. The contact hand is predicted from the captured contact pose. Each frame the prediction is carried by whatever the spine and chest do on top of the action (the twist, the breath, the sway), so it is exact at contact.
  - **Viewer:** `ProceduralAnimationViewer.Interactions.cs` adds the Interactions part of the Actions section: E picks up; buttons play the put-down, door, light switch and lockers; toggles set Kneel, Wall work and Reach IK; a target stands at floor, table, wall or overhead height, moved by sliders.
  - **Twin:** the viewer plays the twin as `AnimationOrchestrator.PlayInteraction` does: the clip after `ResolvePlayback`'s moving fallback, the trigger, the Upper Body layer held up for a reach and down for a floor bend or loop, and the kneel and work bools. Nothing plays over a held loop, an aimed rifle, a swing or a throw.
  - **Facing and report:** standing or in combat, the body faces the target until 0.3 s after contact (`InteractionController.BeginOwnerHandAction`). The viewer reports each hand's distance from the target at contact.
- **Capture:** "Capture the interactions from the twin" captures standing in Peaceful, empty-handed.
  - **How:** the reaches are captured on the Upper Body layer, through the crossfade into their return. The floor bends and loops are captured on the Base Layer with the Upper Body at zero. A whole-body clip's keys also keep both feet and the head within 2 cm.
  - **Keys:** 9–15 per one-shot, 13 for the kneel and 31 for wall work (worst 1.2–2.0 cm).
- **Timing:** every contact lands within a frame of the table, +1 to +14 ms. The twin's land +13 to +26 ms, once +149 ms in a 90 ms frame. The timing check now runs the interactions after the swings and throws.
- **Match** (standing in Peaceful, reach IK off; left-handed the same):
  - **Floor bends:** the hands, finger, feet and head match the twin within 0.3–0.9 cm on average (worst 2.4 cm).
  - **Loops:** within 0.6 cm.
  - **Reaches:** relative to the hips, 0.4–1.6 cm on average (worst 2.9). In root space, 1.3–5.7 cm on average (worst 7.0, the finger 8.9); the cause is the Peaceful idle hips again (open question).
- **Reach IK** (the hand's item display at contact, against the target):
  - **Inside the 30 cm limit:** every target is reached within 1.3 cm, with either hand. The table pickup lands 0.1–0.8 cm off; the floor pickup and put-down 0.0; the light switch 0.1–0.2; the left-handed lockers 0.3–0.5.
  - **Right-handed lockers:** their hands land 33–39 cm from a handle straight ahead, so they stop 30 cm closer, as designed. Their contact is 25–27 cm to the right of the feet, and the procedural idle hips add 5 cm.
  - **The game's own hand** misses the target by 9–36 cm at contact. The body faces the target from its feet, and the clip's hand lands where the take put it: 25 cm right for the lockers, 25 cm above the floor for the floor pickup.
  - **Contact hand of each clip** (right hand; x right, y up, z ahead of the feet):

    | Clip | Right | Up | Ahead |
    |---|---|---|---|
    | Reach | 0.03 | 0.97 | 0.38 |
    | Locker Open | 0.25 | 1.05 | 0.48 |
    | Locker Close | −0.11 | 1.01 | 0.19 |
    | Locker Tap | 0.27 | 1.03 | 0.45 |
    | Light Switch | 0.02 | 1.12 | 0.26 |
    | Floor Pickup | 0.02 | 0.24 | 0.18 |
    | Floor Put Down | −0.04 | 0.23 | 0.29 |
- **Loops:** the procedural loop wraps smoothly where the game's wall-work loop jumps. Over two runs, the hand's largest one-frame step was 0.9–2.9 cm, against the twin's 3.2–7.7 cm (the larger figures in a run with long frames).
- **Feet:**
  - **Walking:** reaching every 1.6 s on the walk course adds no faults.
  - **Start-stop:** with a floor pickup every 1.3 s (14 bends, most cut short as the body sets off), the known start fault lasts about five frames longer per start. That fault is a planted foot left behind for about half a second.
  - **Standing:** a floor bend toward a target at 30°, 90° or 180° turns the body over its blend, with knees at most 1.6, 3.1 and 6.3 m/s and no planted-foot misses. Before the world-anchored blend, the body pivoted in one frame (knees 19 m/s), as the twin still does.
- **Tests:** `ProceduralActionTests` (now 24 cases) adds four:
  - the ten captured interactions, timed by `InteractionAnimation`;
  - the whole-body bone set;
  - the cyclic curve's wrap;
  - the reach's limit and weight.
- **Not covered yet:** an interaction while the off hand holds something; reaches while running; a whole-body reach on stairs (the clip's feet are flat).

**Recoil and the rifle reload (built 2026-11-28):**

- **Code:**
  - **Shots:** `ProceduralCombatState.ShotSequence` changes once per shot, as the game's muzzle flash reaches every peer. Each change kicks one spring (`SpringKick`, stepped exactly, so it moves the same at any frame rate; kicks closer together add up). `ProceduralHumanoidAnimator.ApplyRecoil` runs last in the frame, after the head's look.
  - **Pistol:** the gun forearm pitches up by the kick, as the game's IK kick does (`PistolKickDegrees`).
  - **Rifle:** the spine and chest pitch back (`RifleKickDegrees`, `RifleKickSpineShare`) and both hands push back along the barrel (`RifleKickHandsBack`).
  - **Support hand:** with either gun it is solved back to where it held the gun relative to the gun hand, so it stays on the gun.
  - **Spring:** `ShotKick` (4.83 Hz, damping 1.3) is fitted to `PistolStanceAnimation.EvaluateShotKick`: its slow decay is the game's 70 ms, and its peak lands at 30 ms.
  - **Reload:** `ProceduralAction.Reload` plays the captured "Reload Rifle" as an upper-body action, only in Ranged with a rifle (the controller's transition needs the Ranged stance; the pistol has no reload clip). It blends in over 0.1 s and out from `ReadySeconds` over 0.15 s (the controller's transitions). The torso's aim and the rifle's grips give way while it plays, as for any action, as the game's aim correction does during its reload.
  - **Reload timing:** `ProceduralHumanoidAnimator.ReloadNormalizedTime` gives the magazine's presentation the reload's time, as the game reads its reload state. `TryGetMarkTime` gives when the action passed any of its marks.
  - **Viewer:** `ProceduralAnimationViewer.Guns.cs` adds the Guns part of the Actions section. X fires, and held fires again at the gun's cooldown, as the game's held fire button does; Z reloads the rifle.
  - **Twin:** the viewer plays the twin's rifle fire clip and reload, and for a pistol a copy of `HumanoidIkController.ApplyShotKick`.
  - **Magazine:** each body's magazine moves into its left hand between the grab and the insert, by `ReloadMagazineHandoff.HandWeight`, as the game poses it.
  - **Shot report:** the viewer reports each muzzle's climb after a lone shot.
- **Capture:** "Capture the reload from the twin" captures standing in Rifle with the M4, right-handed. Its keys keep both hands, the muzzle and the left middle finger (the magazine rides the left hand) within 2 cm: 32 keys, worst 2.0 cm. All six of `RifleReloadClipTiming`'s marks are keys (`ProceduralAnimationViewer.ReloadMarks`).
- **Timing:** every reload mark lands within a frame, +2 to +15 ms (the twin's +16 to +29 ms). The timing check now runs the reload after the interactions, and the whole check passes.
- **Reload match** (standing in Rifle, right-handed, while both bodies are fully in the reload):
  - **Root space:** both hands are within 0.8–1.1 cm of the twin's on average (worst 2.4), the muzzle 1.9 (worst 3.7), the magazine 1.1 (worst 2.2) and the left middle finger 1.2 (worst 2.5).
  - **Relative to the hips:** the hands are within 0.7–1.0 cm (worst 2.6) and the muzzle 2.6 (worst 5.3).
  - **Magazine:** while carried it sits 7.6 cm from the left hand on both bodies.
- **Recoil** (standing, aim off; muzzle pitch from the frame before the shot):

  | Shots | Procedural | Twin |
  |---|---|---|
  | Pistol, one shot | +8.7° at 36 ms | +7.9° at 36 ms |
  | Pistol, five 0.25 s apart | +10.9° at most | +9.9° at most |
  | Rifle, one shot | +2.5° at 31 ms, back within 0.1° by about 270 ms | −1.5° at 140 ms |
  | Rifle, ten at the M4's 0.12 s | climbs to +4.0° | about −1.3° throughout |

  - **Support hand:** the procedural body's stays within 0.03 cm of its place on the gun hand. The twin's drifts 2 cm with a pistol, because the game turns both forearms by the same angle about their own elbows.
  - **The game's rifle fire clip barely moves the gun:** `Mix_FiringRifle` (0.27 s) dips the muzzle 1.6° and drops it 3 cm. Its exit restarts Rifle Aim Idle, so each shot also jumps the idle's breathing phase (the chest stays 3° lower for about a second). The procedural rifle kick climbs instead. Its size (2.5°, 1.5 cm back) is a starting value for the owner's look, not a match.
- **Feet:** walking the course in Rifle with a reload every 3.2 s and a burst between, or in Pistol with a burst every 1.6 s, the planted-foot misses over 3 cm stay in the course's run-to-run range. That range was 0.6–7.5% across eleven runs, the pistol without a shot fired at 7.3%. The worst misses stay at the known spots (the ramp at about 13 s, the turnaround at about 19 s), and no knee went over 15 m/s. The kick and the reload move only bones above the hips, after the legs are solved.
- **Fixed on the way:** since the throws, the viewer rebuilt both bodies' held items every frame whenever no throw was waiting to put its item back (`TickThrows` compared the time with a negative-infinity "nothing pending" value). That cost a rebuild per frame and would have broken the item positioning handles. Earlier measurements were not affected: the rebuild never ran during a throw, and it refreshed the muzzle and strike points each time.
- **Tests:** `ProceduralActionTests` (now 26 cases) adds the captured reload, timed by `RifleReloadClipTiming` with the controller's blend times, and the pistol kick against `EvaluateShotKick`'s peak and length. `SecondOrderDynamicsTests` (now 12) adds three on `SpringKick`: the peak where its shape puts it, then settling; the same motion at 20, 60 and 144 fps; and kicks adding up.
- **Not covered yet:** a left-handed rifle reload (the game requires the M4 in the right hand, and poses the magazine on the left hand only); shots and reloads while running; a shot during a throw or reach (the game cannot fire then).

**Hit reactions (built 2026-11-28):**

- **Code:**
  - **State:** `ProceduralCombatState.FlinchSequence` changes once per hit, as the game's Flinch trigger does. `FlinchStrength` is 0–3 (`HitReaction.FlinchStrength`), and `Staggered` is the game's Staggered state. `HitDirection` is the way the hit travels; the game sends none yet, so without it a hit comes from the front.
  - **Flinch:** `ProceduralHumanoidAnimator.Reactions.cs` kicks a torso spring away from the hit, 5–24° by strength (`FlinchMinDegrees`, `FlinchMaxDegrees`; `FlinchSpring` 1.4 Hz, damping 0.5, peaking at 137 ms). The spine and chest share the tip (`FlinchSpineShare`). The head and upper arms follow through a slower spring (`FlinchTrailSpring`, `FlinchHeadTrail`, `FlinchArmTrail`): they lag, then swing past and settle. The support hand stays on a two-handed item, as with recoil. A flinch never touches the action.
  - **Stagger:** a hit that arrives with `Staggered` (or `Staggered` on its own) tips the torso 30° (`StaggerDegrees`). It cuts the action off over 0.1 s (`StaggerCutSeconds`) and lets go of a held loop. No action starts until the stagger ends; the game's capabilities take the hands away.
  - **Stumble:** `GaitGenerator.Stumble` steps one foot 30 cm along the hit (`StumbleDistance`). The foot in the air takes it, landing the push away from where it was going to land. With both feet down, the foot on the side the push goes toward steps, so the legs do not cross (decision 20's "the hit side's", read that way; see Open questions). The step keeps its landing however the body moves.
  - **After the stumble:** standing, the correction step brings the foot back under the body. Walking, the stumble keeps the rest of the swing's time, and the stride runs faster while it is in the air by as much as the step went back against the walk. The other foot may then lift late in its turn.
  - **Frame order:** the reactions run last, after the recoil. The body's position never moves.
  - **Viewer:** `ProceduralAnimationViewer.Hits.cs` adds the Hits part of the Actions section. J flinches at the chosen strength (Twitch, Light, Hard, Heavy); K staggers for the server's time (0.55–0.85 s, a slider). The hit can come from the front, left, right or back.
  - **Twin:** the viewer plays the twin's Flinch trigger and Additive layer as `AnimationOrchestrator` does (`AdditiveLayerWeight`).
  - **While staggered:** neither body runs, swings, throws, interacts, fires or reloads.
  - **Report:** the viewer reports how far each body's chest and head moved after a hit, and when.
- **The game's flinch is two clips, not a jolt:** every Flinch trigger takes the Base Layer to a whole-body hit clip, picked by stance: Getting Hit in Peaceful (4.6 s, leaving at 3.2 s), Standing React Large Gut in Melee (1.6 s, leaving at 1.1 s), Hit Reaction in Ranged (0.43 s). It also lays the gut clip over the upper body on the Additive layer, at 0.3–0.75 by strength for 0.45 s, held at 0.75 while staggered. Peaceful's and Melee's clips double the body forward whichever way the hit came; the procedural body is pushed away from the hit.
- **Size and timing** (standing, a hit from the front; the head's largest move in root space, and when):

| Hit | Procedural head | Twin head |
  |---|---|---|
  | Peaceful, strength 0 | 2.4 cm at 119 ms | 7.6 cm at 449 ms |
  | Peaceful, strength 1 | 5.6 cm at 137 ms | 10.8 cm at 448 ms |
  | Peaceful, strength 2 | 8.5 cm at 142 ms | 14.7 cm at 436 ms |
  | Peaceful, strength 3 | 11.4 cm at 134 ms | 17.9 cm at 449 ms |
  | Peaceful, stagger | 14.2 cm at 141 ms | 19.9 cm at 611 ms |
  | Melee, strength 3 | 11.4 cm at 141 ms | 25.1 cm at 441 ms |
  | Melee, stagger | 14.2 cm at 131 ms | 37.9 cm at 489 ms |
  | Rifle, strength 3 | 11.2 cm at 145 ms | 17.2 cm at 441 ms |
  | Rifle, stagger | 13.8 cm at 139 ms | 19.4 cm at 646 ms |

  The procedural jolt is quicker and smaller than the twin's clips, and its chest is back within 2 cm by 0.2–0.26 s. The flinch sizes were set by eye on a contact sheet (the head trails, then whips through); the twin's clips run 0.3–3.2 s.

- **Stumble:** standing, the stepping foot lands exactly 30 cm along the push, and one more step brings it back under the body, with knees at most 5 m/s. Hit from the front, the right foot steps back; from the left, the right foot steps right; from the right, the left foot steps left.
- **Cut:** a stagger 0.2 s into a swing, a reload or a throw takes the action's weight to zero 108–113 ms later. A new action sent during the stagger does not start, and a flinch mid-swing leaves the swing playing.
- **Feet:**
  - **Strafing the box** with a hard flinch and a stagger every 3 s: planted-foot misses over 3 cm are 2.0–3.0% (plain strafing 0.9–1.7%), with no knee over 10 m/s. The worst misses (23–37 cm) last a few frames just after a stagger.
  - **Walking the course at full speed** with the same hits: misses are 1.7–10.2% (plain walking 0.6–7.7%), with worst misses of 23–52 cm 0.4–0.6 s after some staggers. In one run three frames had a knee at 16–17 m/s, on the stairs.
  - **Why:** the body keeps walking forward at full speed through a backward stumble, since the server never slows a staggered body, so a planted foot is sometimes left reaching behind.
  - **How it got there:** before the quick stride and the late lift this was 13–18%, with emergency hops.
- **Tests:**
  - **`GaitGeneratorTests`** (now 33 cases) adds three. A standing stumble steps the push-side foot along the push and back. A walking stumble is taken by the foot in the air and the walk carries on, a foot always down. A stumble without a push does nothing.
  - **`ProceduralActionTests`** (now 29) adds three: the flinch grows with strength and the stagger jolts hardest, a hit without a direction pushes backward, and the flinch spring peaks at the flinch and settles.
- **Not covered yet:** hits while running (a staggered body cannot run; a flinch while running is untested); a stagger on stairs; hits while kneeling (a stagger lets go of the loop).

### Phase 4 — floor states (built, waiting for the owner's look)

Decisions settled with the owner on 2026-11-28.

**How the game does it today** (read from the code, not measured):

- **Downed:** animated, not a ragdoll (`Ragdoll.Downed.cs`, `DownedAnimation`, Full Body Override layer).
  - **Fall:** a standing body falls by its gait, moving the controller by the clip's root motion. Standing, Dying lasts 3.5 s; walking, Walking To Dying lasts 2.3 s and travels about 2 m; running, Rifle Run To Dying lasts 1.5 s and travels about 3.4 m.
  - **Lying:** a 0.5 s bone blend into lying, face down (a still pose from Dying) or face up (Laying Breathless).
  - **Crawl:** a 1D blend by speed from the still pose to Zombie Crawl, at 0.375 m/s. A face-up body rolls onto its belly with the same 0.5 s blend the first time it crawls.
  - **Standing up:** the get-up below.
- **Knockdown, Critical, Unconscious and death:** physics ragdolls with no fall clip (Collapsed, Dead).
  - **Recovery:** a 0.5 s blend into the first frame of Stand Up From Back or Standing Up From Stomach (`GetUpAnimation`, picked by the hips' facing). The clip plays at 2.5×, and control returns at 80%, about 2.1 s face up and 2.2 s face down after recovery.
  - **The root:** it follows the hips while ragdolled (`AlignToHips`).
- **Injured movement:**
  - **Limp:** one Injured Locomotion tree replaces the Base Layer while `LimpSide` is set (leg damage over 30% of its limit), in every stance. It is not mirrored, so both sides limp alike.
  - **Idle:** by `InjuredLeg` (injured idle, or the stumble idle at 0.7).
  - **Arms:** arm injury shows only as the Additive layer's hurting idle, weighted 0.15–0.55 by the worse arm. `InjuredArmLeft` and `InjuredArmRight` reach the Animator but nothing uses them.
  - **Wave:** a rare injured wave when a leg is badly hurt and the body stands still.
- **Sitting:** wired but unreachable. No prefab or scene has a `SeatAnchor`, nothing creates a `SitInteraction`, and the Sit and Stand Up clips are generic copies of the idle that pose nothing on the humanoid rig.
- **The viewer has no ragdoll:** `OfflineHumanoid` strips `Ragdoll` and makes every bone's rigidbody kinematic with no collisions.

23. **Scope.**
    - **In:** Downed (the three falls, lying face down and face up, the crawl, the roll-over, standing up); the ragdoll hand-off for knockdown, Critical and death, and both get-ups; injured movement (the limp, the injured idles, the arm-injury overlay, the wave).
    - **Out:** sitting (nothing reaches it and nothing to match; revisit when a seat exists), the injured jump and turns (no callers), the shelved lying clips (cough, seizure, sleeping).
    - **Moved here from Phase 3** (decision 15): the knockdown fall and get-up, and injured movement.
24. **One-shots are captured from the twin,** as decision 16's actions are. The three falls, both lying poses, both get-ups and the wave become whole-body timed key poses with the hips' motion.
25. **The crawl is the captured Zombie Crawl loop.** The body follows the floor; hands and knees are not planted. A procedural four-limb crawl gait comes only if the owner's look asks for planted hands.
26. **Injured movement is a captured stance plus a procedural limp.** The limp goes on the leg that is actually hurt, a deliberate deviation from the twin.
27. **Arm injury copies the game's hurting overlay.** A per-arm guard using `InjuredArmLeft` and `InjuredArmRight` is a later improvement.
28. **The viewer gets a local ragdoll.** The copies' bone rigidbodies, joints and colliders turn back on for a knockdown, viewer only. A viewer driver runs the game's timeline: the push from movement, the timer, and the root following the hips.
29. **The ragdoll hand-off follows the game's timing.**
    - **While ragdolled:** the procedural animator writes no bones and drops its gait.
    - **On recovery:** it blends from the ragdoll's pose into the get-up the game would pick by the hips' facing: 0.5 s blend, 2.5× playback, control back at 80%. The feet then go to the gait where the clip leaves them.
    - **Into Downed:** recovering into Downed blends straight into lying. A body that starts Downed (a late joiner) snaps to lying, as the game's does.
    - **Why:** when the hands come back is a gameplay contract, as strike times are in Phase 3.
30. **Floor states arrive as state.** A `ProceduralBodyState`, separate from `ProceduralCombatState`, is shaped like the snapshot's body fields plus the ragdoll's presentation. It carries the presentation (standing, Downed, Collapsed, Dead), `LimpSide`, `InjuredLeg`, each arm's injury, and a wave with its own sequence number. The viewer fills it (decision 3).
31. **The falls' travel is exposed.** The capture records each fall's root path from the clip's root motion, and the procedural fall exposes it frame by frame as a root delta. Whatever moves the root applies it: the viewer's driver moves both bodies by it, and in Phase 5 the controller will, as `Ragdoll.OnAnimatorMove` does today.
32. **Lying and crawling bodies follow the floor.** Probes under the chest and hips tilt the body to the floor and keep the hips on it (a deviation from the twin, whose lying clips ignore the slope).
33. **The crawl's clock follows distance.** The cycle advances by distance travelled, at the rate that matches the game's at full crawl speed, so slower crawling does not slide the hands more. Turning in place advances it too, and a stopped body blends to the still pose over the game's blend. Full-speed crawling matches the twin; slower crawling and turning deviate.
34. **The Injured stance is captured like the armed stances** (decision 14).
    - **Standing:** the idle by severity (the injured idle, and the stumble idle from 0.7).
    - **Moving:** walking and running poses in each direction.
    - **In use:** while limping it replaces the base stance on the legs, hips and spine. In combat the combat stance's upper body stays on top, as the twin's Upper Body layer does.
35. **The limp is measured, then put on the gait.**
    - **Reference:** the twin's injured walk (how long each foot is planted, the hip drop, the trunk lean). At full injury the procedural gait limps by that much.
    - **Mechanics:** the bad leg spends less time planted, the hips drop and the trunk leans over it while it bears weight, and the good leg's step shortens. (Expected before measuring; the measurement corrected it, see the injured movement findings: the bad foot hovers while the body passes over it, and the hips rise over it.)
    - **Scale:** from no limp at the game's limp line (30% of a leg's damage limit) to full at a disabled leg, on the leg `LimpSide` names.
    - **Speed:** the server already slows the body (0.35–0.85×), and the gait follows the root.
36. **The hurting overlay is additive.** The capture keeps each upper-body bone's rotation offset from the clip's reference frame, played as a loop. It is weighted by `AnimationOrchestrator.ApplyInjuries`' formula (0.15–0.55 by the worse arm, a quarter of the arm's injury when a leg is past 0.65 and worse) and moves at 8 per second. It is not raised for a stagger, since decision 20's springs cover those.
37. **Downed with a one-handed gun takes a prone aim** ([health.md](../design/health.md) §4: a Downed body can still fire a one-handed weapon). With an aim the body stops crawling, the gun arm reaches toward the aim by IK from the lying pose, and the head looks. Held items stay in the hands, crawling or not. The twin turns its crawl pose's spine to the aim, which the procedural body does not copy.
38. **Both bodies get up from one ragdoll pose.** Only the twin's ragdoll is simulated, and its bone pose and root are copied onto the procedural body every frame while it is down. Both bodies then get up from the same pose: the twin through a copy of the game's get-up, the procedural body through its own.
39. **The viewer's Floor section:**
    - **Downed:** a button that falls by the current gait; crawling with WASD at the game's crawl speed with no running; Stand up; Help up.
    - **Ragdoll:** Knock down (2.5 s, with the push from movement), Collapse (Critical, untimed), Recover, Kill.
    - **Injury:** sliders for each leg's and arm's damage and the shock stumble.
    - **Wave:** a button.
    - **Twin:** driven as the game drives it, including copies of `Ragdoll`'s fall, lying, roll-over and get-up logic.
40. **Done when,** for each group, checked in the viewer:
    - the captured one-shots and loops keep both hands, both feet, the head and the hips within 3 cm of the twin on average and 6 cm at worst, wherever the twin is the reference;
    - the fall's end and the get-up's control return land within one frame of the game's;
    - a get-up starts from any ragdoll pose without a visible pop (no bone faster than the get-up's own motion);
    - at full injury the limp matches the twin's measured asymmetry within 20%, on the correct side;
    - limping adds no foot faults on the quality probe;
    - EditMode tests cover the root travel, the crawl clock and the limp's scaling;
    - the owner judges it against the twin.
41. **Build order:**
    1. Injured movement (the stance, the limp, the overlay, the wave); it extends locomotion and needs no ragdoll. The owner looks after this group.
    2. Downed from standing (the falls with their travel, lying, the roll-over, the crawl, the prone aim, standing up).
    3. The viewer ragdoll with knockdown, collapse and death, and both get-ups.

    Each group closes with the twin comparison; the owner's look closes the phase.

**Injured movement (built 2026-11-28, waiting for the owner's look):**

- **The game's limp, measured** (the twin's Injured Locomotion at a walk, sampled over its clip):
  - **One side only:** the clips limp on the right leg whatever `LimpSide` says (one unmirrored tree), so a left-leg wound limps on the right.
  - **The bad leg bears no weight.** While the body passes over it, the bad foot is held off the floor: its heel about 11 cm up on average and its toes 9 cm, against the good foot's heel at 5 cm (a healthy walk's at 3.5–4). It is then dragged forward along the floor, 1–2 cm up. The good leg carries the body in hops.
  - **Hips:** they swing 7.6 cm over a stride (a healthy walk's 1.4), 2 cm down while the good leg bears the body alone and 2 cm up while the bad one is down, and sit about 6 cm lower.
  - **Chest:** 2.4 cm toward the bad side of the hips while that leg is down, 0.4 cm while the good one is.
  - **Steps:** the bad foot travels 52 cm a stride to the good one's 61.
  - **Against decision 35's expectation:** the bad leg's planted time is not shorter (each foot travels back under the body 58% of the stride), the hips rise over the bad leg instead of dropping, and the good leg's steps are longer. The procedural limp follows the measurement, as decision 35 says.
- **Code:**
  - **State:** `ProceduralBodyState` (presentation, `LimpSide`, `InjuredLeg`, each arm's injury, `WaveSequence`), set on `ProceduralHumanoidAnimator.BodyState`.
  - **The Injured stance:** `ProceduralHumanoidAnimator.Injuries.cs` mixes it in under the stance while the body limps (over 0.2 s, the controller's limp transitions): the injured idle, turning into the stumble idle as `InjuredLeg` passes 0.55–0.7, and the walking and running poses by direction. In Peaceful it takes the whole body; in a combat stance the stance keeps the spine, chest, shoulders and arms, as the game's Upper Body layer does over Injured Locomotion. The healthy walking posture stands aside for it, as for the armed stances.
  - **Mirrored for the left:** the twin's injured clips limp on the right; a left limp takes every Injured pose (and the wave) mirrored.
  - **Feet and hips under the stance:** the feet stand where the Injured stance puts them but keep the base stance's foot shape (the averaged idles hold the feet off the floor at moments). The walking poses carry their feet about 10 cm behind the root where the gait centres its steps on it, so the hips come forward by that much (without it the hips sat 11 cm behind the feet and sank up to 25 cm to reach the leading foot).
  - **Walking pace:** a limping body walks slower (health's multiplier, down to 0.35 at a disabled leg) and counts as fully walking at that share of the healthy walking speed (`LimpSlowestShare`), as the game's blend tree goes by its gait input.
  - **The limp** (`LimpAmount`: none at the game's limp line, 30% of a leg's limit, full at a disabled leg; eased at `LimpBlendRate`):
    - the bad foot's swing lifts 15% of a normal step and lands 85% as far ahead (`GaitGenerator`, `GaitInput.LimpFoot` and `Limp`, `LimpSwingHeight`, `LimpStepShare`);
    - while planted, the bad foot stays where it is but rises off the floor on a smooth bump over its stance, up to 8 cm (`LimpHover`), and tips 10° onto its toes (`LimpHeelLift`);
    - the hips rise over the bad leg and drop over the good one (`LimpHipsSeeSaw`, 3.5 cm at the swing's peak);
    - the chest rocks over whichever leg bears the body, 20° each way at the swing's peak (`LimpLean`), which outweighs the healthy walk's own sway of the chest away from the planted foot.
  - **Hurting overlay:** the Additive layer's hurting idle as offsets laid over the upper body (`ApplyHurtingOverlay`, after the action), weighted by `AnimationOrchestrator.ApplyInjuries`' formula (`HurtingOverlayTarget`) and moving at 8 per second, the same for both arms (the game's).
  - **Wave:** `ProceduralBodyState.WaveSequence` plays the captured injured wave as a whole-body action (`ProceduralAction.Wave`) while limping, not staggered. It leaves for the walk when the body moves, as the floor bends do; the game's plays on to its exit with the feet sliding.
  - **Viewer:** `ProceduralAnimationViewer.Floor.cs` adds the Floor section's injuries: sliders for each leg's and arm's damage (a share of the 75-brute disabled line, with its wound tier) and the shock, Healthy, Wave, and a readout. From them the viewer works out what the game would send (`HumanoidBodyStateBridge`'s limp side and `InjuredLeg`, health's movement multiplier on the driver's speed), drives both bodies, and gives the twin's Additive layer the game's injury weight under a stagger's or flinch's.
- **Capture:** "Capture the Injured stance, wave and hurting overlay from the twin" captures limping on the right in Peaceful.
  - **Stance:** the injured idle (at `InjuredLeg` 0.4) and the stumble idle (0.75), each averaged over its whole clip (9.3 and 5.1 s). One moment of the injured idle had caught the hips 8 cm high, the feet 17 cm off the floor. Then walking and running in each direction, averaged over a cycle in place, as for the armed stances: 18 poses.
  - **Wave:** 28 keys (worst 1.9 cm), whole-body, at the controller's 0.05 s entry and 85% exit over 0.1 s.
  - **Overlay:** each moment of the Additive layer's "Empty Additive" state, with the layer at full weight against none, the Base Layer held still: 50 keys, keeping both hands and both middle fingers within 1.0 cm when laid over the standing pose.
- **Limp against the twin** (the walk course's first straight in Peaceful at a disabled leg, speed 0.35×; the procedural planted feet against the twin's backward-travel phase):

  | | Twin | Right limp | Left limp |
  |---|---|---|---|
  | Bad foot above the good one, planted | 5.8 cm | 7.0 cm | 4.8 cm |
  | Hips, good leg alone / bad leg alone | 2.0 down / 2.0 up | 2.4 / 2.1 | 1.9 / 2.4 |
  | Chest toward the bad side, good leg alone / bad leg alone | 0.4 / 2.4 cm | 0.4 / 2.7 | 0.4 / 2.7 |
  | Hips range | 7.6 cm | 7.3 cm | 7.3 cm |

  Averaged over both sides each is within 20% of the twin's. The right limp's foot is 21% high and the left's 17% low, from the base stance's own feet (the twin's idle stands with its right ankle 1 cm higher).
- **Wave against the twin** (standing, limping right): both hands, both feet, the head and the hips within 0.1–0.6 cm on average, 2.7 cm at worst.
- **Feet** (the walk course): a disabled leg on either side, 0.0% planted-foot misses over 3 cm and no knee over 3 m/s (the body walks at 0.35×); a leg at 60% (speed 0.6×), 1.2% in Peaceful and 0.5% in Rifle with knees under 8.5 m/s; plain walking measured 8.3% in the same session (its known 0.6–8% spread).
- **Tests:** `ProceduralInjuryTests` (new, 9 cases): the limp's scale, the hurting overlay's weight against the game's formula, the captured wave and overlay, the Injured stance's poses. `GaitGeneratorTests` (now 36) adds a limp on either side (the bad foot drags low and lands short, a foot always down) and no limp leaving both feet alike.
- **Not covered yet:** the hurting overlay against the twin over time (only the capture's 1 cm); a limp on stairs; a limping run (health slows a limping body below a run); the wave in a combat stance (the game's Upper Body layer keeps the stance's arms over it; the procedural wave holds the whole body).

**Downed from standing (built 2026-11-29, waiting for the owner's look):**

- **Code:** `ProceduralHumanoidAnimator.Floor.cs` follows `ProceduralBodyState.Presentation` through the game's `Ragdoll.Downed` timeline, as phases (`ProceduralFloorPhase`): falling, the bone blend into lying, lying (face down still or crawling, or face up), rolling over, the blend into the get-up, getting up. Its floor pose goes over everything the body did that frame, so actions, hits and the standing layers do not show while it holds the body (as Full Body Override covers them on the twin), and no new action starts on the floor.
  - **The fall:** picked by the gait as the game picks it (`DownedAnimation.FallFor` on `ProceduralBodyState.GaitSpeed`, the Animator's Speed the frame before), cross-faded in over 0.15 s from the pose the body showed. Its captured travel goes out frame by frame (`TakeRootTravel`) for whatever moves the root (decision 31).
  - **The bone blend:** at the fall's end, and to stand up, the shown pose blends over 0.5 s into the target's first frame, the root moved so the frame's hips land on the body's and, into lying, turned so its head points the body's way (`AlignRootToFrame`, as `RagdollPoseBlend.Begin`). The body moves its own root for it and reports the move (`TakeRootShift`).
  - **Lying:** face down or face up by the hips' facing, as the game picks. A face-up body that moves rolls onto its belly over the same blend.
  - **The crawl** (decision 33): the captured crawl loop mixed with the still pose by speed (turning counts), its clock a second per 0.375 m crawled or turned at 0.4 m radius, so full speed runs the twin's 3.06 s cycle.
  - **Getting up:** the get-up for the hips' facing, captured at the controller's 2.5×. At 80% the stance takes over across the rest as the controller's exit transition does, the gait's feet planted where the get-up leaves them (`GaitGenerator.PlantAt`), and control comes back a frame later, as the game sees it (`BodyCanMove`).
  - **Floor following** (decision 32): lying and crawling, probes under the feet, the hips and the neck give the floor's slope along the body (a line through the three, so a step edge reads as the stairs' slope) and across it, and the body tilts by that about the point under the hips (up to 30°) and rises to it.
  - **Prone aim** (decision 37): Downed with a pistol and an aim, the crawl stops, the gun arm reaches from the lying pose toward the aim by IK with the muzzle turned onto it (kept 10 cm off the floor), and the head looks. A held item's hand keeps its grip, crawling or not.
- **Viewer:** `ProceduralAnimationViewer.Downed.cs` adds Go down and Stand up (N) and Help up (then unsteady, 0.6× for 3 s) to the Floor section, a status line, and the capture.
  - **Movement:** Downed, the driver crawls at health's `DownedCrawlSpeedMultiplier` (0.375 m/s at a walk) with no running, stands still while the procedural body falls, blends, rolls or gets up (the game's controller is off then), and a prone aim stops the crawl. In a combat stance the body still turns to its aim, as the controller turns a crawling body.
  - **The root:** the driver applies the procedural body's fall travel and bone-blend moves to both bodies. The twin keeps an offset of its own while a Downed sequence moves it differently, and eases back onto the driver once both stand.
  - **The twin:** a copy of `Ragdoll.Downed` drives it: the fall's cross-fade on Full Body Override with its root motion applied (`ViewerRootMotionSink` takes it, as `Ragdoll.OnAnimatorMove`), the game's own `RagdollPoseBlend` into lying, the roll and the get-ups, its drivers off meanwhile, and control back once the get-up passes 80%.
- **Capture:** "Capture the falls, lying, crawl and get-ups from the twin" captures eight clips with every Downed state's `IsCrawling` held (they leave for Empty Override the moment it clears):
  - **The falls,** on Full Body Override, each with its root path stepped through at 60 a second: standing 33 keys, 0.31 m; walking 30 keys, 2.07 m; running 26 keys, 3.33 m (worst 1.7–2.0 cm).
  - **The loops:** the still pose (0.87 s, 2 keys), the crawl at full crawl speed (3.06 s, 52 keys, worst 2.0 cm) and face up (0.83 s, 3 keys).
  - **The get-ups,** on the Base Layer at 2.5×: face up 1.95 s, 26 keys; face down 2.16 s, 27 keys (worst 1.9 cm).
- **Against the twin** (the viewer, Peaceful, going down standing, walking and running, lying 2.5 s, standing up):

  | | Standing fall | Walking fall | Running fall |
  |---|---|---|---|
  | Fall's end, procedural / twin | 3.512 / 3.512 s | 2.374 / 2.374 s | 1.499 / 1.499 s |
  | Control back after Stand up, procedural / twin | 2.247 / 2.247 s | 2.257 / 2.257 s | 2.092 / 2.092 s |
  | Fall, after the cross-fade (mean / worst) | 0.1–0.5 / 1.7 cm | 0.2–0.5 / 1.9 cm | 0.1–0.4 / 2.0 cm |
  | The blend into lying | 0.0 cm | 0.0 cm | 0.0–0.1 cm |
  | Lying | 0.0–0.4 / 0.7 cm | 0.1–0.5 / 0.7 cm | 0.1 / 0.3 cm (face up) |
  | Get-up to the hand-back | 0.2–0.5 / 2.0 cm | 0.2–0.5 / 2.0 cm | 0.2–0.5 / 1.9 cm (face up) |
  | Hips' travel through the fall | within 3.6–4.2 cm | within 5.8–7.2 cm | within 4.8–9.8 cm |

  Points are both hands, both feet, the head and the hips in each body's root space; the fall's end and the control return land on the same frame in every run (frames 14–27 ms). Both bodies hand back on the same frame, and the procedural stance's fade starts on the frame the twin's exit transition does. After that both blend toward their own standing poses, 14–17 cm apart at the hands (the procedural arms stand off the body since Phase 1). The fastest point while standing up moves 6.1 m/s on the procedural body and 5.8 on the twin.
  - **Timing found by measuring:** the controller's cross-fade into a fall, and its `Play` into a get-up, do not advance the state on their first frame, and the game sees a fall's end or a get-up's 80% a frame after the Animator reaches it. The procedural clocks do the same.
  - **The fall's root motion is not cross-faded:** the twin travels at the fall's full speed from its first frame. The procedural travel does too (it first eased in, and fell 17 cm behind on the running fall).
  - **A fall ends lying still:** the root still drifts at a few cm a second as a fall ends, and reading that as crawling mixed some of the crawl into the lying frame, which turned the root 4.4° less than the twin's (8 cm at the head through the blend). The controller is off through a fall, so the blend now goes to the still pose; only a roll takes the crawl as the body moves.
  - **What is left of the travel's difference** (3.6–9.8 cm across runs) is set during the cross-fade, where the twin starts from Empty Override's pose (next point), and holds from there.
- **The game's fall starts from an empty pose:** `Ragdoll.StartDownedFall` sets Full Body Override to full weight and cross-fades from its current state, Empty Override, whose clip poses nothing: the twin's hips sit 2–4 cm off the floor on the fall's first frame and rise into the fall over the 0.15 s cross-fade (measured; the procedural body cross-fades from the pose it showed). In a round this should read as a drop to the floor and a spring back at the start of every fall; not checked in a round.
- **Crawling:** the procedural crawl clock and the twin's Crawl state run at the same rate at full speed (the twin 0.327 cycles a second, 1/3.06; the procedural 1.00 s a second), their phases apart by when each started (decision 33). Slower crawling and turning deviate by design.
- **Floor following** (the course's ramps and both stairs, crawling at full speed): on the ramps the procedural body tilts with the slope (about 9° down the ramp and 7° more than the twin up it) and keeps every point within 1–6 cm of the surface, where the flat twin puts its feet 4–10 cm into the ramp. Across both stairs its lowest point sits 2.2 cm into the floor on average (worst 23 cm) against the twin's 6.3 cm (worst 26 cm). The worst on both is a hand reaching into the next step up: the crawl's hands are not planted (decision 25). The first fit, through the hips and neck only, read a step edge as 22–27° and swung the feet 23 cm into the step below.
- **Prone aim** (Pistol, going down standing, a fixed aim ahead then the sweeping aim): the muzzle points within 1.2° of a fixed aim and 2.1° of a sweeping one once the aim is in, and the crawl stays off throughout. The twin crawls with its pistol in the crawling hand (the game draws no prone aim).
- **Tests:** `ProceduralDownedTests` (new, 9 cases): the root travel's sampling and its frame-by-frame total, the crawl clock and weight, the bone blend's root (`AlignRootToFrame`), the floor line on a ramp and a step, `GaitGenerator.PlantAt`, the captured falls' travel and timing, and the lying loops and get-ups as the controller plays them.
- **Not covered yet:** going down mid-roll or mid-get-up and standing up mid-fall (written as the game does them, not measured); the prone aim face up; floor following on a face-up body; the twin's crawl turning its spine to the aim (not copied, decision 37); a body that falls off a ledge (the game drops it 2 m a second during a fall; the viewer's driver snaps to the floor).

**Ragdoll (built 2026-11-29, waiting for the owner's look):**

- **Code:** `ProceduralHumanoidAnimator.Floor.cs` adds a `Ragdolled` phase for Collapsed and Dead (decision 29). The body shows its bones as the ragdoll left them that frame: it reads them before its layers run and writes them back over what the layers wrote, so its gait, stance and actions run on unseen and the get-up plants the feet afresh. Recovering records that pose and blends from it over 0.5 s, as `Ragdoll.BonesReset` does: into the get-up for the hips' facing (then the get-up as from Downed, control back at 80%), or straight into lying while the body is still Downed. `LateUpdate` now calls a public `Tick(dt)`, so a test can step a body.
  - **The joints stretch:** a ragdoll's joints pull its bones 1–2 cm off their rest offsets (thighs, shins, the head), and the stance pass puts every bone back at rest each frame. Lying ragdolled, the body keeps the stretch, and the blend eases it out over 0.5 s, as `RagdollPoseBlend` lerps the bones' positions. In Phase 5 the ragdoll will stretch the procedural body's own bones, and without this the get-up would snap them back 2 cm.
  - **No floor tilt on a get-up from a ragdoll:** a ragdoll already lies on the floor as it is, so the floor tilt (decision 32) only comes in when it lies down Downed, and a get-up from it has none to take off. With the tilt, the get-up started up to 6.9 cm off the twin's on the course's 9° ramp.
- **Viewer:** `ProceduralAnimationViewer.Ragdoll.cs` adds Knock down (B; the taser's 2.5 s, the longer of that and the time left, as `ServerKnockdownAtLeast`), Collapse (Critical, until Recover), Recover and Kill to the Floor section, with a status line. The presentation follows the game's order: dead, then a collapse (Critical or a knockdown's timer), then Downed, then standing. A knockdown that runs out on a Downed body lies back down, as a client sees it (but see the server's case below).
  - **The twin's ragdoll** (decision 28): its 13 ragdoll bones' rigidbodies and colliders come back on (the trigger hit boxes stay off), and a copy of `Ragdoll` runs it. That copy turns the Animator off, pushes the body by 3× its movement as a velocity change on every part (only from standing), keeps the root under the hips (`AlignToHips`), and blends with the game's bone blend on recovery. A restart puts its bones back at the prefab's offsets.
  - **The procedural body copies it** (decision 38): every frame the twin lies, the driver follows its root and the procedural body takes its pose, every bone's local pose with the stretch, so both bodies get up from the same pose. As the ragdoll starts, the procedural body eases into the twin's pose over 0.1 s. That ease is viewer only: the two bodies' poses differ at that moment, while in the game the ragdoll starts from the procedural pose itself. The twin stays shown while its ragdoll runs.
- **Against the twin** (knockdowns standing, walking and running along the course, 12 in a row, two of them ending on the ramp):

  | | Face down (11 runs) | Face up (1 run) |
  |---|---|---|
  | Control back after recovery | 2.17–2.30 s, same frame on both | 2.076 s, same frame on both |
  | Pose while ragdolled | identical | identical |
  | The blend from the ragdoll | 0.0 cm | 0.0 cm |
  | Get-up to the hand-off (mean / worst) | 0.3–0.4 / 1.8–2.0 cm | 0.4 / 1.9 cm |
  | Fastest point in the blend, procedural / twin | 2.1–2.8 m/s on both | 3.0 / 3.0 m/s |
  | Fastest point in the get-up itself, procedural / twin | 6.7–7.0 / 6.4–6.6 m/s | 6.4 / 6.3 m/s |

  Points are as for Downed; control back varies with the frame times (14–27 ms). No get-up pops (decision 40): from every ragdoll pose, the fastest point in the blend moves less than half as fast as the get-up itself moves it.
  - **Collapsing from lying, then recovering while Downed:** both bodies lie back down within 0.49 s in the same pose on a flat floor (0.0 cm). On the ramp they are 7.4 cm apart at worst, which is the procedural body tilting to the slope (decision 32).
  - **Death:** both bodies stay ragdolled in the same pose.
  - **Interrupted:** a knockdown 0.5 s into a get-up sends both bodies back to the ragdoll, and the second get-up hands back on the same frame, within 1.8 cm. A collapse 1 s into a Downed fall lies back down the same on both.
  - **The knockdown's first 0.2 s:** the fastest point on the procedural body moves 6.5–11.9 m/s, the twin's 3.9–12.5 m/s. The difference is the viewer's ease.
- **Read from the game's code, not measured: a knockdown that runs out on a Downed body may stand it up on the server.**
  - **The nested writes:** `ServerRecover` writes Locomotion. The knockdown change re-applies health's presentation inside that write (`HumanHealthController.HandleKnockdownChanged`), which writes Downed and starts the blend into lying.
  - **The outer write wins:** the outer write then applies Locomotion over it. The state is now `BonesReset`, so it starts the get-up while the presentation stays Downed.
  - **Clients:** they see only the last value (Downed) and lie down.
  - Not checked in a round.
- **Tests:** `ProceduralRagdollTests` (new, 4 cases) steps a procedural body over a floor in Edit Mode. It checks that:
  - ragdolled, the body shows the bones as the ragdoll leaves them, stretch included, and cannot move;
  - getting up starts from that pose without a jump, picks the get-up from the stomach, and hands control back within 2.5 frames of the game's time;
  - the stretch eases out over the blend;
  - recovering while Downed lies down without getting up.
- **Not covered yet:**
  - the ragdoll's floor support (the game turns gravity off with no deck under the hips, `UpdateRagdollGravity`; the viewer always has a floor);
  - the wind and blast shoves;
  - a ragdoll on the stairs;
  - the knockdown's push into a wall.

### Phase 5 — game integration (built, waiting for the owner's look in a round)

Decisions settled with the owner on 2026-11-29. Everything here runs behind a per-body toggle (decision 50), which the owner turned on by default on 2026-11-30.

**How develop changed the game** (checked 2026-11-29 against `1715b6ed9`; the character controller port is `RE-SS3D/SS3D#1563`):

- **The merge:** the code merges cleanly into this branch, and the merged URP, Systems and EditMode test assemblies compile. The only conflict is in the entities system map.
- **Untouched:** `Ragdoll`, the Downed and get-up tables, `RagdollPoseBlend`, `HumanoidIkController`, `BodyAnimationSnapshot`, combat and `OfflineHumanoid`, so Phase 4's Downed and ragdoll work stands.
- **Throws** play the hand-keyed `ThrowItem` take for both variants, and the server releases at 0.27 s (frame 8) instead of 0.57 s. The captured throws release at the old mark.
- **Pickup and put-down** play `HumanoidReachIk`, not their clips: the body bends at the waist and two-bone IK takes the arm to the actual spot, arriving at the clip's contact time. The interaction RPC now carries that point (protocol 70), half of decision 21's protocol gap.
- **Peaceful** idle, walk and run are hand-keyed (the Space Station 3D Deluxe clips). Phase 1's look was tuned against the Mixamo ones.
- **`HumanoidTurnLean`** banks and pitches the skeleton after animation, only while the Animator is enabled: on a procedural body it does nothing. Its arithmetic is the plain `TurnLeanModel`.
- **Smaller changes:**
  - The owner's locomotion blend eases at 12/s.
  - The published gait follows real movement (`MovedShare`), which the procedural body already does by measuring its root.
  - Every interaction snaps the body to face its target.
- **The server's hit zones** come from rays against the armature's colliders (`ZoneTargetResolver`), so whatever poses the bones on the server decides what a swing or a shot hits.

42. **Merge develop first.** The entities map's conflict keeps both sides.
43. **The throws are recaptured** from the twin's `ThrowItem`, and the release timing and release point are checked again.
44. **Pickup and put-down use the game's reach.** The procedural body runs `HumanoidReachIk` over its own pose and drops its three captured reach clips.
45. **The procedural body runs `TurnLeanModel`** after its own pose, dropping its own speed lean where the two overlap. `HumanoidTurnLean` stays as it is.
46. **Peaceful keeps the accepted look.** After the merge the owner compares it with the hand-keyed walk and run and decides whether a retune pass is worth it.
47. **The viewer's twin follows develop:** the 12/s blend ease, the throw's layer fade, the reach and the turn lean on, and the fall picked from the eased Speed.
48. **The Animator keeps evaluating underneath** as the game's timing source (`Ragdoll`'s falls and get-ups, the IK controller), and the procedural animator overwrites the whole pose in `LateUpdate`. It runs after the Animator and the IK controller (overwriting its aim, twist and kick) and before the reach. Turning the Animator off is Phase 6.
49. **Every peer runs it:** the owner, observers and the server, so hit zones follow the drawn body. First, check whether the dedicated server animates bones today.
50. **A per-body toggle, replicated and server-set:** a console command, with a server setting for the default, on (the owner, 2026-11-30; off until then). The procedural animator is added to the body at runtime, not to `Human.prefab`. The flag lives on an existing NetworkBehaviour, since FishNet cannot add one at runtime.
51. **A hit's direction:** a quantized hit yaw, relative to the body, goes on the flinch's replicated state, with a protocol bump.
52. **Scope:** every state is integrated behind the toggle: locomotion, stances and aim, actions, reactions and floor states. Removing the Animator path state by state is Phase 6, after the owner's playtest.
53. **Done when**, in a hosted session with an observer, a procedural body next to an Animator body:
    - the timing contracts hold on the owner, the observer and the server: strike, release, contact and reload on the frame the game's tables give, and a fall's end and a get-up's control return within one frame of the Animator body's;
    - the server's hit zones come from the procedural pose: shots and swings at set zones (head, chest, arms, legs) on a standing, walking and Downed body hit them;
    - the observer's procedural body stays within a few cm of the owner's for the same snapshot, at rest and in each stance;
    - the toggle flips on and off mid-round with no error, and movement, interactions, hands and the ragdoll work as with the Animator;
    - the cost per body, on the server and on a client, is reported (not a gate);
    - the owner judges it in a real round.
54. **Build order:**
    1. Catch up with develop (decisions 42, 43, 47), and set up the Peaceful side-by-side for the owner's look (decision 46).
    2. The toggle, the bridge from the game's state to the procedural inputs on every peer, and locomotion, stances and aim in game.
    3. Actions and reactions: swings, throws, interactions with the game's reach, shots and the reload, flinches with the hit yaw, and the turn lean.
    4. Floor states: injured movement, Downed and the ragdoll.
    5. The server and the hit zones. The owner looks in a real round.

    Each group closes with its checks.
55. **The toggle flips any time.** A body switched on joins its current state as a late joiner does: lying snaps to lying, a ragdoll shows as it is, a running action picks up at its time. A body switched off goes back to the Animator at once.

**Catching up with develop (built 2026-11-29):**

- **The merge** is `bb72977fc`. Before it, a local edit to `EngineeringBorg.prefab` that changed only line endings was put back to the branch's copy, since develop changes the same file (FishNet's PrefabId). The entities map's conflict kept both sides.
- **The twin follows develop** (decision 47):
  - **The game's body motion runs on it again:** `OfflineHumanoid` turns every behaviour off, so the viewer turns `HumanoidReachIk` back on. Pickups and put-downs then reach for the target with it, with the hand the procedural body uses, instead of playing their clips.
  - **The turn lean only while standing:** `HumanoidTurnLean` runs only while the body stands. It checks `Ragdoll.Presentation`, which the twin lacks, and without that it would lean a crawling body.
  - **The owner's blend:** the blend eases at 12/s, and the fall is picked from that eased Speed, as `Ragdoll` reads it.
  - **Throws fade back gently:** a throw's Upper Body layer fades over the reach fade.
- **The throws, recaptured** from `ThrowItem` (decision 43): 28 keys each (worst 1.8 cm). They hand back as the game does in Peaceful: the layer fades from `ThrowAnimation.PlaySeconds` (0.33 s) over 0.33 s and has gone as the arm reaches the side at frame 20. In a combat stance the game keeps the layer up and the throw leaves at its exit time instead, which the procedural body no longer copies.
- **Timing:** every strike, release, contact and reload mark lands within one frame of the game's table, with the throws releasing at 267 ms.
  - **The twin's reach:** the timing check now times the twin's reach by where its weight peaks. Both bodies arrive within 14 ms of contact. Before, the twin's column read stale times from the last clip.
- **Release point** (where the hand lets go, relative to the feet along the throw; the game launches the item from 0.15, 1.60, 0.45 m, as in Phase 3):

  | Stance | Twin, `ThrowItem` | Twin, Phase 3 (Mixamo) | Procedural |
  |---|---|---|---|
  | Peaceful | 0.35, 1.46, 0.28 (30 cm) | 16–17 cm | 0.37, 1.48, 0.11 (42 cm) |
  | Melee | 0.54, 1.22, −0.10 (77 cm) | 56–74 cm | 0.54, 1.23, −0.09 (75–77 cm) |
  | Rifle | 0.30, 1.45, −0.23 (71–72 cm) | 52–55 cm | 0.30, 1.46, −0.23 (71–72 cm) |

  - **Why Peaceful differs:** in Melee and Rifle the procedural body matches the twin. In Peaceful it lets go 17 cm less far ahead: the throw rides on different hips, the twin's hand-keyed idle against the procedural Peaceful stance (decision 46).
  - **How fast the hand moves:** `ThrowItem` whips the hand from behind the head (frame 7) to 0.27 m ahead (frame 8) at 11 m/s, about 38 cm in one 30 fps frame, so where a release lands is very sensitive to its frame.
- **The game's new throw lets go further from where the item appears** (measured on the twin, not checked in a round): 30 cm in Peaceful, 71–77 cm in a combat stance. `ThrowRules.ReleasePoint` (0.15, 1.60, 0.45) predates the clip.
- **Peaceful side by side** (decision 46; contact sheets of a walk and a run cycle from the side):
  - **Walk:** the hand-keyed twin walks more upright, its arms close to its sides with a short swing. The procedural walk swings the arms wider and further forward, and lifts the knees more.
  - **Run:** the twin strides longer with a more upright chest. The procedural body runs more compactly with its arms higher.
  - **The owner kept the procedural Peaceful look** on 2026-11-29: no retune pass.
- **Tests:** `ProceduralActionTests`' throw case checks the new hand-back. All twelve suites pass:
  - the procedural ones: ragdoll 4, Downed 9, injury 9, actions 29, combat 26, rig 1, gait 36, two-bone 5, springs 12;
  - `GetUpAnimationTests` 4;
  - develop's `HandKeyedAnimationTests` 4 and `TurnLeanModelTests` 4.
- **Not covered yet:** the procedural body still plays its own captured pickups and put-downs and has no turn lean. Both land in group 3 (decisions 44, 45).

**In the game: groups 2–5 (built 2026-11-29, waiting for the owner's look in a round):**

- **Turning it on** (decision 50):
  - **Per body:** the admin console's `procedural <target> on|off|status`.
  - **For every body that spawns:** `OnByDefault` in `Assets/Settings/ProceduralAnimationSettings.asset`, a preloaded Coimbra settings asset that also holds the three libraries and the gait and body tunables. It is on.
  - **How it replicates:** the flag is a SyncVar on `HumanoidBodyStateMachine` (protocol 73).
  - **What runs:** every peer, the server included (decision 49), adds `ProceduralGameBody`. That adds `ProceduralHumanoidAnimator` over the Animator, which stays enabled (`RunOverAnimator`).
  - **Rest pose:** the rig reads its hinges from the rest pose, so the bridge first puts the live bones at rest with `Animator.WriteDefaultValues`. Mid-animation that restores the prefab's pose exactly (0.00°, from 70.9° off).
- **The bridge, `ProceduralGameBody`** (order 5; the procedural animator runs at 10, after the Animator and `HumanoidIkController`, and before `HumanoidReachIk` at 20). It feeds the procedural body:
  - **Stance and hold:** the mode, arm hold, pistol hold, mirrored hold and busy off hand, from the replicated snapshot.
  - **Aim:** `HumanoidIkController.TryGetCombatAimPoint`, so the owner's precise point, else the point rebuilt from the synced yaw and pitch, as the game's look-at builds it.
  - **The held item:** a second-hand grip marker on the item and the gun's muzzle (its own transform, else 35 cm along the item).
  - **Floor and injuries:** `Ragdoll.Presentation`, the snapshot's limp and injuries, and the Animator's eased Speed (what `Ragdoll` picks the fall by).
  - **Actions:** `AnimationOrchestrator.OnOneShotStarted`, raised where the Animator starts a one-shot (the owner's prediction, else the replicated trigger), for swings with their windup, throws toward the game's throw yaw, the rifle reload, flinches and staggers, and the injured wave. `InteractionController.OnInteractionAnimationPlayed` gives an interaction clip and the point it acts on, and `HumanoidIkController.OnShotKick` gives every shot.
  - **Pickups and put-downs** play no clip: the game's `HumanoidReachIk` reaches over the procedural pose (decision 44).
- **A hit's direction** (decision 51): `HitDirectionCode` packs where a flinch or stagger came from, relative to the body, into one byte (254 steps; 0 unknown), replicated as `HumanoidBodyStateMachine.HitDirection` ahead of the trigger sequence. Health takes the origin from `ServerNoteHitFrom`, which the shot (the muzzle), napalm and a melee connect (the striking hand) call just before the damage.
- **Coverage:** the procedural body draws every state except floating, sitting, and the Animator states it has no clip for (the jump and quarter turns, the stab, downward and kick swings nothing calls, Sit and Stand Up, and the emote while not limping). There the Animator's pose shows: `AnimatorUnderlay` reads it before the procedural layers write and lays it back by the share not covered, fading over 0.2 s either way.
- **Floor states in the game:** `Ragdoll` moves the root itself (a fall's root motion, its bone blend's shift and turn) the same frame, so over the Animator the procedural body leaves the root alone and blends from where `Ragdoll` put it. A ragdoll is covered with the Animator off: the procedural body shows the bones as the physics leaves them (group 3 of Phase 4).
- **Turn lean** (decision 45, the viewer too): the procedural animator runs `TurnLeanModel` after its pose, banking into turns and pitching into starts and stops, rotated about the feet. It replaces the body's own lean into acceleration and its own bank (Phase 1), and its lean with speed stays off, since the moving posture leans the walk and the run.
- **Body height, found in the game:**
  - **The problem:** `HumanoidMorphApplier` scales a body's armature 0.88–1.12 by the character's height, while key poses and actions hold the hips where a body of scale 1 has them. A 0.954 body's procedural feet hung 3 cm off the floor, and a foot was down in only 67% of its walking frames.
  - **The fix:** the rig scales those hips by `ProceduralRig.BodyScale` (the armature's scale against the root) and measures the stance again when it changes.
  - **After:** the feet stand on the floor, and a foot is down in 98% of walking frames.
- **Checked** (`ProceduralBodyScenarios`, PlayMode, a hosted session, 5 cases):
  - **The toggle:** on puts the procedural body over a running Animator, and off takes it away.
  - **Standing:** within 1 cm of the Animator at the hips (0.788 m against 0.795) and the head, with the feet on the floor.
  - **Walking:** 3.6 m out and back, drawn every frame, with a foot on the floor in 98% of steady frames.
  - **A knockdown:** the procedural body shows the ragdoll, plays the get-up, and stands when the game hands control back.
  - **A right-handed taser in Harm:** grips with both hands (7 cm apart) and points 0.1° off a far aim point, 9.7° off a point 1.5 m away where the Animator is 17.7° off.
  - **A dummy the host does not own**, turned on with the console command, stands on the floor.
  - **The rest:** the EditMode suites pass, plus `ProceduralRigTests`' new cases for the body scale, the grip lookup by a spawned item's name and the hit-direction byte. The viewer's timing check still lands every mark within a frame.
- **Known issues:**
  - **A left-handed taser in the game** pointed 47–56° off the aim point with the procedural body. Fixed on 2026-11-30 by aiming from the barrel anchor (see "On by default, and the review's fixes"); the scenario covers both hands.
  - **The game's Animator body** stands its feet 8.3 cm over the root where its scale gives 5.2 (the viewer's twin scales evenly). Not explained.
- **The owner checks in a round** (decision 53):
  - the timing contracts on owner, observer and server;
  - the server's hit zones on a procedural body;
  - an observer client in another process;
  - the toggle mid-round;
  - each action, the Downed and ragdoll states and the prone aim in game;
  - the turn lean's look;
  - the cost per body.
- **The class-size ratchet** (`ClassSizeRatchetTests`) failed on this branch (the viewer, the animator and the floor file). The classes were split on 2026-11-30 and it passes.

**The owner's first look in the game (2026-11-29), and what changed:**

- **The drop hotkey** (the owner: Q "should just let go, not try to place them near you"):
  - **Now:** `Hand.CmdDropHeldItem` lets go at once, where the hand is, and the item falls. The hand goes back to its hold pose, and there is no reach and no placement ahead of the body. `InteractionAnimation.DropPointAhead` is gone.
  - **Unchanged:** the radial menu's Drop and dragging an item into the world still reach for the spot and place the item there.
- **Movement inertia** (the owner: the legs lag "because the movement is instant", and asked for movement "more inertia driven, like GTA"):
  - **The spring:** `MovementInertia` replaces the controller's linear ramp (0.1 s to a run, 0.08 s to a stop) with a critically damped spring on `TargetMovement`. Its smooth time is 0.18 s speeding up or turning and 0.12 s slowing down.
  - **What it gives:** a run reaches 90% speed in about 0.36 s and a stop settles in about 0.25 s at any frame rate, and a change of direction curves instead of snapping.
  - **Where it runs:** the viewer's driver uses the same spring. The owner's 12/s Animator blend ease still sits on top.
  - **Prefab fields:** the new ones were `_accelerationSmoothTime` and `_decelerationSmoothTime` (folded into `_movementFeel` the same day). `Human.prefab`'s old `_accelerationTime` and `_decelerationTime` values are now unused.
- **The legs falling behind, found under the inertia:**
  - **Symptom:** the walk scenario (out to a wall and back) failed. About 0.4 s into a start, 20 of its 170 steady frames had no foot on the floor. A planted foot was left up to 0.75 m behind the body, its leg stretched and its heel pulled up, until an urgent catch-up hop.
  - **Cause:** a turn on the spot, or the feet settling after a stop, had one foot in a correction step when the walk started. The gait led with the planted foot, which cannot lift while the other is in the air (a walk keeps a foot down). By the time the other foot landed, the planted foot's turn had passed, so the swinging foot took the next step as well. The inertia makes this common, because the body spends longer below walking speed while it turns.
  - **Fix:** in `GaitGenerator.StartMoving`, a correction step less than halfway through becomes the walk's first step, and the planted foot follows in its turn. A correction step further through lands where it was going, and the planted foot then leads, allowed to lift late in its window (the late lift a stumble already used).
  - **After:** in the game every frame of the walk has a foot on the floor, the starts and the turnaround included, and no planted foot trails more than 0.51 m. `GaitGeneratorTests.StartingToWalk_DuringACorrectionStep_NoFootIsLeftBehind` starts a walk at six points through a correction step.
- **Knockdowns from a hit** (the owner: hits should be "a bit more impactful, the character takes a while to fall down"):
  - **The push:** a melee knockdown now throws the body away from the hit. `KnockdownPush` adds 3.5 m/s to the ragdoll parts above the hips and 1.5 m/s to the hips, on top of the movement the body carried (as before), so the body topples at once instead of folding where it stands.
  - **The hit's direction** travels with the knockdown as a `HitDirectionCode` byte in `Ragdoll._knockdownPush`. That SyncVar is declared before `_presentation`, so it is read first. `ServerKnockdownAtLeast` takes the hit's origin from health's `NotedHitFrom`, which the melee connect already notes.
  - **Who applies it:** the peer that runs the ragdoll's physics, once per knockdown. Before, only the server applied the movement push, and to a living body owned by a remote client it does not simulate, so that body got none. The owner now applies it when the presentation arrives (Collapsed from Locomotion).
- **Getting up beside a wall** (the owner: "when getting up the player clips through walls"):
  - **Cause:** the get-up's bone blend puts the root where the clip's first frame lands the hips on the body's, up to 0.7 m from them, so a body lying against a wall stood up inside it.
  - **Fix:** `StandUpClearance` sweeps the standing capsule (the body's `CharacterController`) from where the body lies toward that root, stops it 2 cm short of a wall, and pushes it out of anything it still overlaps. `Ragdoll.BonesReset` moves the root there with `RagdollPoseBlend.ShiftRoot`, which keeps the bones where they lie, so the blend starts from the same pose. A body going Downed is not moved.
- **Putting an item in a locker broke the procedural body** with a null reference:
  - **Cause:** `ProceduralRig` collected every transform under the armature once, held items included, since they hang under the hold bones. An item put away in a locker leaves the hand (with the inventory's temporary pivot), and the rig then wrote to a destroyed transform.
  - **Fix:** the rig collects the skeleton down to the hold points, not what they hold.
- **Checked:**
  - **EditMode:** `MovementFeelTests`, 3 cases: the run and stop times at 30, 60 and 144 fps; a turn curving and the body coming to rest; standing up beside a wall. The gait suite has 42 cases. Of the other suites, only the class-size ratchet fails, as before.
  - **PlayMode:** `ProceduralBodyScenarios` 5/5, `TaserScenarios` 5/5, `EnvironmentScenarios` 16/16 and `InteractionAnimationScenarios` 7/7.
  - **Not checked in a round:** how the inertia, the knockdown push and the stand-up clearance feel.

**Turning and letting go, tuned with the owner (2026-11-29, four more looks the same day).** The owner found the hits "great now" and asked for movement closer to GTA, above all in turns, for a hand that lets go visibly, and for a walk-first tuning ("this is a slow game ... probably walking more than running"). Where it ended:

- **Turning round** (`MovementInertia.StepTurning`, tunables in `HumanoidController._movementFeel`, a `MovementFeel`):
  - **The first problem:** in Peaceful the body faces where it moves, but the movement spring ran a reversal through zero. The facing then spun the body about 180° in a fraction of a second, all but standing still ("rotates in place instead of turning around naturally").
  - **The heading turns instead:** the way the body moves turns at a limited rate: 480°/s nearly still, 360°/s at a walk and 270°/s at a run. Its speed eases separately. The body faces its heading, turning no faster than 720°/s, which only shows after it faced elsewhere.
  - **Braking into sharp turns:** a turn of 30° or less keeps all its speed. With 90° or more still to go the body slows to 20%, braking at a 0.05 s smooth time while more than 60° remains, as a person plants a foot to turn. The owner found the first arcs too wide: 0.46 m at a walk, then "two tiles" at a run.
  - **Expected arcs** (an offline replay of `StepTurning`; not measured in the game): 0.10 m at a walk and 0.32 m at a run, a 180 taking 0.40–0.47 s.
  - **Setting off behind itself,** a body starts the way it faces and turns into the step.
  - **Where it applies:** `HumanoidLivingController` in Peaceful when not dragging, and the viewer's driver when not strafing. A combat stance's strafe, a dragged body and a ghost keep the vector spring (`MovementInertia.Step`), so a strafe reversal does not swing round in front.
- **The feet in turns and zig-zags** (procedural body):
  - **Aiming at where the body will be:** each landing used to be aimed along a straight line from the root's current velocity, so on a zig-zag the body had moved on, and on a circle the foot landed outside the curve. `GaitGenerator.PredictTravel` now aims at where the root will be when the foot lands, and leads the step by how it will be moving then.
  - **On the owner,** that follows where the input means to go (`HumanoidController.IntendedVelocity`, through `ProceduralBodyState`), eased over `GaitSettings.IntentResponse` (0.15 s). The intent is cut by the share of the movement the floor let through, so a body walking into a wall means to stand.
  - **Elsewhere,** observers and dummies have no intent (it is not replicated), so the prediction carries on round the root's own curve (`GaitInput.VelocityTurnRate`). A walk's first step picks its leading foot by the intended direction.
  - **Spider-like legs in quick turns:** the viewer's walk course logged a 180 in which the body turned 178° in 0.4 s over a foot that stayed planted throughout, pivoting up to 50° from the body. Turning faster than 90°/s (fully at 300°/s), a foot now keeps within `GaitSettings.TurningFootTwist` (20°) of the body, the limit easing in. A planted foot wound to that limit steps round as soon as the other is down (`GaitGenerator.WoundFoot`), and a swinging foot's knee leads it, halfway toward the facing it lands with.
- **Letting go** (`HumanoidHandRelease`, which `Hands.OnStartClient` adds on every client; `Human.prefab` is unchanged):
  - **When it plays:** when a hand's item leaves it (the hand's container change), so it shows when the item actually goes: the drop hotkey, a throw's release, a put-down's contact.
  - **A host heard that change twice** (as the server and again as a client a frame or two later) until RE-SS3D/SS3D#1536. The second call restarted the gesture mid-swing (a flicker), so a second start within 0.25 s still counts as the same release.
  - **The fingers** go 85% of the way to the avatar's open rest hand within 0.09 s, hold, and ease back by 0.55 s.
  - **The arm tosses out to the side,** "like someone throwing trash out": the upper arm (22°, 1.6 Hz), then the forearm (38°, 30 ms later), then the wrist (35°, 70 ms later), swinging back and settling by 0.85 s. Each toss is 0.8–1.25 times as big and leans a random amount forward of straight out. It turns about the body's own axes; an earlier version used the elbow's hinge read from the bones, which flipped as the arm straightened.
  - **Order and build-up:** it runs at order 30, after the Animator, the procedural body and the reach, so it works over either body. A bone nothing posed again since its last write (a ragdoll) moves from its pose before, so the gesture never builds up.
  - **The item:** the drop hotkey tosses it out to the hand's side on the server (`Hand.TossDropped`): 40–100° out from the body's facing, 0.7–1.4 m/s and 0.3–0.8 m/s up, tumbling. An item that does not fall (floating in space) is only let go.
- **`Ragdoll` was over its size entry** after the first look: 1326 lines against 1324. The stand-up clearance call moved into `StandUpClearance.ClearRoot`.
- **Checked:**
  - **After the first turning version:** EditMode 5783 of 5785 (the ratchet fails on the three procedural classes only), and in PlayMode `InteractionAnimationScenarios` 9/9 (the drop on both bodies: the fingers 207° from the open hand while holding, 31° at the most open, 207° after), `ProceduralBodyScenarios` 5/5 (a foot down in 97% of walking frames with the turning reversal), `EnvironmentScenarios` 16/16 and `TaserScenarios` 5/5.
  - **Since then,** the sharp-turn braking, the feet's prediction, the turning twist limit and the toss were only compiled, at the owner's request (the owner tests them in game). `MovementFeelTests`' bounds were moved to the new tuning without running, and the gait suite's turnaround cases now go through the twist limit and the wound-foot steps.
  - **The owner's verdict:** better, but "still a bit rough", about 70% of the way. Next is research toward a GTA V / motion matching quality.

**Research, and the owner's direction (2026-11-29).** A research report (in git at `ef24bce0c`, `reports/` and `research_notes/`; its findings are summarized here) compared motion matching, Rockstar's authored-transition locomotion, Paragon/Lyra warping, Daniel Holden's spring controllers and inertialization, and the locomotion data an open-source game may use. Its main findings:
- **Spider-like turns come from timing, not poses.** A braked reversal turns the body about 180° inside one step at the slow cadence, while people and AAA systems put rotation at footsteps.
- **Motion matching helps only with captured turn data,** and no shareable dataset supplies it.
- **Licensing:** the repo's raw Mixamo FBX files conflict with Adobe's published guidance against distributing raw files, from a community FAQ that only Adobe can confirm.

The owner ruled out mocap kits and motion matching: the game is cartoony, and the goal is smooth turns, not realism. So only the smallest pieces were taken, built the same day and only compiled (the Editor was unreachable; an offline compile of `SS3D.Systems` with the Editor's compiler passed):
- **The turn eases in and out:** `MovementInertia.StepTurning` turns the heading through a spring (`MovementFeel.TurnSmoothTime`, 0.08 s), capped at the turn rate, instead of starting and stopping a turn at full rate.
- **Quicker steps while turning:** turning while moving, the stride quickens so no single step carries more than `GaitSettings.StepTurnBudget` (70°) of the turn, up to `MaxTurnStrideFrequency` (2.2 strides/s). Before, a reversal's slow cadence left one planted foot spinning under the whole turn.
- **The upper body leads the turn:** the chest, neck and head look into it ahead of the hips, by up to `ProceduralBodySettings.MaxTurnLead` (45°), with shares 0.25 / 0.3 / 0.35. On the owner it looks toward where the input means to go; elsewhere toward where the body will face 0.2 s ahead. There is none in a combat stance.

**The owner's next look (2026-11-30):** "way better". But the legs should respect natural limits (they "sometimes look like they are trampling each other"), and the chest and spine did not move ahead enough ("it's all moving in one go"). Built the same day and compiled in the Editor, not tested:
- **No trampling:**
  - **Passing the other foot:** a swing that lands on its own side of the other foot also passes it on its own side, at least `GaitSettings.SwingClearance` (0.16 m) across. The push fades in and out with the swing, so the foot leaves and lands where it planned (`GaitGenerator.KeepSwingClear`).
  - **Crossed feet:** while moving, a planted foot more than `CrossedTolerance` (3 cm) across on the other foot's side steps back to its own side as soon as the other foot is down (`CrossedFoot`, through the catch-up step).
- **Natural hip rotation:** the knee turns out at most 40° and in at most 20° from the way the pelvis faces (`ProceduralBodySettings.HipExternalRotation`, `HipInternalRotation`). The pelvis facing is read from the thighs, so a bladed stance counts.
- **A twist through the torso:**
  - **Hips trail:** the hips turn halfway toward where the feet face, up to 25° (`PelvisFollowFeet`, `MaxPelvisFollowFeet`), so in a turn they trail behind the planted feet. The chest's existing counter-rotation then carries it ahead of them.
  - **A bigger lead:** the turn lead grew to 60°, shared up the body: spine 0.2, chest 0.35, neck 0.15, head 0.4. The turn now runs from the hips up to the head instead of turning the body as one piece.
- **The next look ("much much better"):** a little trampling remained, and the upper body was too still while moving. Retuned the same day and compiled in the Editor, not tested:
  - **Feet:** they land further apart (`MinFootGap` 0.14 m, from 0.11; `WalkHalfWidth` 0.07, from 0.06) and pass at 0.2 m (`SwingClearance`), over a wider fore-and-aft window.
  - **Crossing in quick turns:** turning fast, a landing is pulled back to its own side by up to 0.4 m (`TurningSideStepPull`) before it crosses over, since the body's frame turns under the feet.
  - **Knees:** they turn in at most 10° (`HipInternalRotation`).
  - **Upper body while walking:** more hip stride rotation (22°/m, at most 12°), which the chest's counter-rotation follows, and more shoulder girdle with the arms (`ShoulderSwingShare` 0.35). Also larger arm swing (42°/m, at most 27°), bob (1.8 cm), sway (3.2 cm), pelvis roll (6.5°) and torso follow (at most 9°).

**On by default, and the review's fixes (built 2026-11-30).** The owner decided the procedural body is on by default and replaces the Animator's: no player toggle off (supersedes the "default off" of decisions 3 and 50; the `procedural` console command stays for comparison until the Animator is removed). The code was then reviewed (`reports/Procedural animation review.md` at `ef24bce0c`) and its fixes built, the choices taken on the owner's behalf and accepted on 2026-11-30:

- **Honest checks:** the in-game scenarios switch the procedural body off before measuring the Animator (it is on by default, so the earlier "Animator" baselines were procedural), and the EditMode `ProceduralLocomotionMetricsTests` measure feet, knees, turns and stops over a flat floor (`ProceduralBodyProbe`). The drop hotkey no longer predicts a release the server refuses (`Hand.CanDropHeldItem`).
- **Aim:** the torso and a pistol's hand turn from the muzzle line's point level with the pivot (`BarrelAnchor`), not the muzzle, and a point nearer than `MinAimDistance` (0.8 m) is read from further back: 0.0–0.2° off for either hand, floor spots included. This fixes the left-handed taser.
- **Feet:** cadence eases (rising fast, falling slowly), a stretched planted leg steps early (`GaitInput.LeftStretched`), a hurried swing finishes continuously, and the leg chains rescale with the body's height (they did not: a short body's legs were the wrong length). A foot is down in every walking frame at 30–60 fps and at body scales 0.88–1.12.
- **Turns:** `UpperBodyTurn` turns the spine, chest and head ahead of the hips each with its own smoothing and rate limit; the head leads the hips by about 90 ms and the chest–pelvis twist stays within 36° plus the stance's. This replaces the lead shares tuned on 2026-11-30.
- **Strafing:** side steps are pulled toward the foot's own side by state (strafe, turning, stumble), and a planted foot never pivots past `MaxFootTwist`.
- **Cost:** a body posed every frame with fingers only when driven or large on screen; others at 30, 20 or 10 Hz, a dedicated server at 12 Hz without fingers (`ProceduralDetail`). The owner chose 12 Hz over the tick rate on 2026-12-01 to meet the server's cost target: its hit tests see limbs up to 83 ms old on a body that is where it is now. Bridge and hold poses run only in the frames a body poses (a knockdown at once), and bodies at one rate pose in different frames, counted from the clock. No managed allocations per frame.
- **Stops:** the stride lands at the predicted standing spot, so the feet settle within a second.
- **Observers:** the owner's movement intent replicates (`MovementIntentCode`, protocol 74), so remote bodies place their feet as soundly as the owner's.
- **Structure:** the animator and the gait are split into plain classes that each own a layer's state (`LegPoser`, `StanceMixer`, `AimLayer`, `ActionPlayer`, `FloorTimeline` and others) sharing a `ProceduralFrame`; the split posed 9192 recorded frames identically. The earlier `Code:` notes name the former partial files (`ProceduralHumanoidAnimator.Combat.cs`, `.Actions.cs`, `.Floor.cs` and the rest), whose layers are now those classes. The viewer's partials (`ProceduralAnimationViewer.*.cs`) are likewise now `Viewer*` classes, one concern each (`ViewerSwings`, `ViewerThrows`, `ViewerTwinRagdoll`, `ViewerPanel` and others; `ReloadMarks` moved to `ViewerGuns`). The settings asset now holds the gait and body tunables.

**Cost in a player build** (2026-12-01, development player, Ryzen 7 5700G and RTX 3070, [Testing/performance](../../Testing/performance/README.md)): at 60 bodies a server tick takes 1.8–2.0 ms (the review's target is 2 ms) and a client frame 2.7–3.4 ms (target 3 ms), so the client's target is not reliably met; one run on a slowed machine read 2.4 and 4.2 ms. Most of the cost is posing.

Not done: removing the Animator path (the review's phase 8, Phase 6 here) waits for the owner's playtest. Managed memory also grows about 0.5 MB with each crowd of 40 spawned and removed, with the procedural body or the Animator alone (the server's procedural crowds grow somewhat more); the cause is not traced.

**Pickups, throws and hits (the owner, 2026-11-30, built in code):**

- **Pickups** barely stuck the arm out: the reach lost the chest's share of its bend (the avatar has no chest bone). It now folds the torso over (about 85° to the floor) while the legs only give a little (`ReachLunge`: a small dip and lean, no step), and the item flies the last bit into the hand (`HeldItemFlyIn`). Contact is at 0.7 of the clip's time (floor 0.28 s). The owner turned down a deeper crouch, and then a cartoony draw back, overshoot and bounce: keep it quick and calm.
- **Throws** are posed in code (`ThrowMotion`), replacing the captured take: underhand up to 3.5 m (a crouch, a long backswing, up from below), overhand beyond (wound up behind the head, over the top, down across the body), with the hips driving, the opposite foot stepping in on a standing body, the torso twisting back and through, and the other arm countering. Release is at 0.21 s (0.8 of the take's time): a short wind-up, one follow-through and back to rest; underhand releases from 0.85 m up, 0.55 m ahead. The owner turned down large twists and a bounce.
- **Hits** read as a small bump: the flinch and stagger now shove the hips along the hit and sink them (the knees give), tip the torso further (14–40°, a stagger 55°), spin the struck shoulder back, whip the head, fling the arms, and stumble further; a strong flinch stumbles too. This supersedes decision 20's 30 cm stumble cap.

Checked by side pictures in a hosted session; no tests were run (the owner's instruction). The four tests that expected the previous motion, such as the 30 cm stumble cap, were updated afterwards and pass; the full suites have not run since.

**Head look-ahead (the owner, 2026-11-30).** The head looked tied to the torso: its top turn rate (430°/s) barely beat the body's own (360–480°/s), so on a walking 90° turn it led by 4°, less than the shoulders. `HeadTurnRate` is now 650 and `HeadTurnSeconds` 0.05, so it leads by about 28° on a 90° turn and 40° on an about-turn, and settles with the body. This replaces the "about 90 ms" above. The torso's turn is unchanged, and so are gentle curves, where the lead is only the small angle between the input and the facing. Checked by old against new frames of the procedural body in edit mode; not played.

**Running reach and sudden crossings (the owner, 2026-11-30).**

- **Reach:** running, a planted leg trailed up to 48 cm behind and straightened out. It now lifts once it is `RunMaxTrail` (0.34 m) behind; the running cadence rises about 5%.
- **Crossings:** the legs crossed in an instant while turning, from two causes. The clearance that holds a swinging foot to its side of the other could add up to 46 cm and drop it within a frame; it is now capped at `SwingClearance` and eased at `SwingClearanceRate`. A snap turn (a throw's or pickup's `HoldFacing`) left the planted feet where they were; a turn over `SnapTurnDegrees` in one tick now takes the feet and hips round with the body.
- **Measured** by driving the body through scripted runs and turns in edit mode, at 60 fps: running straight, planted-leg frames over 97% of its length fell from 10.5% to 4.6%. Sudden crossings in 40 s fell from 25 to 16 in running turns, 85 to 9 in a running circle and 8 to 3 in walking turns, and standing snap turns no longer cross.
- **Still open:** a sustained running circle now crosses slowly more often (17% to 25% of frames, shins within 7 cm 0.6% to 5%), and a fast standing combat spin crosses at 30 fps (8% of frames, none at 60 or 144).

**Throw aiming (the owner, 2026-11-30):** "no aim assist UI, remove that. the character should rotate naturally to the throw direction, and things should be juicy as always."

- **The ready** (`ThrowReady`, posed by `ThrowMotion`): in throw mode the body holds a ready pose of its own, from above (elbow back and down, forearm up beside the head) or from below (the arm straight back), further back for a further cursor, the free hand pointing at the aim, with a slow sway and the opposite foot stepped in. Weight and aim follow springs.
- **The turn:** the head follows the cursor fastest, the torso next, and the root last, eased over 0.17 s at up to 600°/s (`HumanoidController.FaceThrow`). Meanwhile movement strafes at the combat stance's speeds, a choice made without the owner.
- **The throw** starts from the held pose, coils to its wind-up (a little more turned and dipped) and goes through the same keys; the release time is unchanged. A click turns the body the rest of the way instead of snapping it (replaces the snap turn for throws).
- **Arm shapes (the owner's playtest, 2026-11-30: "the arm is a bit weird, angles are weird"):** the first poses held the upper arm straight out sideways with the hand cramped at the shoulder, a bent elbow jutting out on the swing back, and the free arm folded into a wing. Elbow poles now point down or back, the ready poses are their own keys rather than a blend toward the wind-up, and the free arm swings down by the side through the release. Compared in edit-mode frames from four angles with the real wrench; not yet played.
- **Checked** on a copy of the project with simulated input: turns, strafing, both ready poses, both throws, Escape and a combat stance, and `ThrowScenarios` passed. A second client's view and the owner's playtest are open.

**A running foot catches up round the other leg (the owner, 2026-12-08):** on hard stops and 180s while running, "instead of catching up from an outer-arc it is linearly catching up and that makes it go through the other leg."

- **Cause:** at a running reversal the body spins about 360°/s, and a foot lands crossed far out to the other side (0.38 m across, 0.24 m ahead). The other foot then lifts behind it and swings straight to its landing, sweeping its leg through the planted one: the shins came within 2 cm. The feet never came closer than 15 cm, so a check on the feet alone missed it.
- **The bow round the leg:** a swing whose straight path would cross the other leg, measured on the floor from under its hip out to its foot, bows along that leg round the end of it, `GaitSettings.SwingPassClearance` (0.15 m) beyond the other foot (`FootLanding.BulgeRoundLeg`, chosen over the crossing bulge by `GaitGenerator.Bulge`). The bow holds until the straight path is that clearance past the leg. Letting go sooner slides the foot back along the leg, close beside it.
- **Measured** by driving the body in edit mode at 60 fps through 12 s of running reversals every 1.5 s. The closest the legs came while a foot swung went from 2.0 to 4.1 cm, and frames under 8 cm from 15 to 7. A hard stop from a run stays at 19 cm. Not played.
- **Still open:** the remaining close pass is another shape. Mid-spin, a foot crossed behind a planted leg that stands straight under its hip swings forward past it on the wrong side. The bow skips a leg that stands straight, and the crossing bulge bows in the landing's frame, which the spin has turned about 60° from the body's.

**Harm keeps the Peaceful pose (the owner, 2026-12-08):** "can you make the harm intent not have a stance change?" The owner chose the pose only: without a gun, Harm still faces the cursor and swings, but the body no longer raises its fists or the held weapon. `HumanoidCombatModeExtensions.ShownStance` shows Melee as Peaceful to the procedural body (`ProceduralGameBody.BuildCombat`); the combat mode itself, which facing, interaction facing and dragging read, is unchanged. `HumanoidHoldPoses` lets go of a hold by the procedural body's `CombatBlend` where that body covers the Animator, since the Animator's Upper Body layer still takes the melee stance, so a held item stays in its carry hold. A gun is still raised in Ranged. The Animator body (the `procedural` command's comparison) still shows the melee stance. Compiled in the Editor, not played.
- **The torso and head follow the mouse (the owner, same day):** "can we have the head and torso following the mouse more heavily when in the harm intent", and "when I start moving the head starts moving towards the movement not the mouse in harm". Without the melee stance, nothing aimed the torso or head, and the upper body's turn lead, which only a combat stance held back, turned them into the walk. `ProceduralCombatState.FollowsAim` (Harm without a gun) now runs `AimLayer`'s torso aim and head look without the guard, and more heavily than a stance's: the torso takes `HarmPitchShare` (0.7, the guard 0.4) of the pitch and the head `HarmHeadLookWeight` (0.9, a stance 0.65). The turn lead and the head's steer into the walk give way to the aim's blend as well as the stance's. Compiled offline with the Editor's compiler (the owner was in Play), not played.
- **Not done:** the viewer's Item holds mode still shows Harm with a melee item in the melee stance and edits its combat grip, which the game no longer shows (against the entities doc's Pitfall that the viewer holds an item as the game does). Moving it to Peaceful needs its loadout and SWING reworked: they rest on the Melee stance, and the carry hold would show a second copy of the item.

**Punches from the hand-keyed take (the owner, 2026-12-08):** "make the punching use this animation here instead ... it is one-armed only so we need to mirror it" (`Probably Not/HumanActionSetDEF.fbx`). An empty hand swung the baton's three captured sword swings. Its `Punch` take, a right jab that cocks back by frame 5 and is out at 7 (the fist 0.43 m ahead of the shoulder, 0.45 at most on frames 8 to 10), is now baked into `HumanActions.asset` as the upper-body `Punch` action (`HumanoidKeyPoseBaker.BakePunch`): a key per frame, a Strike mark at frame 7 and the blend out from frame 20, where the arm is back at the side (`MeleeSwingAnimation.Punch`, `PunchRestFrame`). `ActionPlayer` plays it for every swing of an empty hand (`ArmHold` Default), whatever the variant. Like every action it is mirrored for the left hand, which the game asks for whenever the left hand is selected. A held item keeps its swings. The fists' windup sets how fast it is drawn back to the strike (see the next entry). The take moves only the punching arm: the other arm and the spine hold its rest pose while it plays. Checked in edit mode that an empty right hand plays `Punch`, an empty left hand plays it mirrored, and a held weapon plays its swing; not played. The Animator body (the comparison) still plays the swings.

**Faster punches (the owner, 2026-12-08):** "speed the punching up". The fists' windup went from 0.25 s to 0.15 s and their recovery from 0.55 s to 0.45 s (`MeleeWeaponProfile.Fists`), so a punch takes 0.6 s, not 0.8: a balance change as well as a look. The take's strike comes at 0.233 s, so the windup now plays at about 1.6× (`ActionClock.WindupRate`, inside its 0.6 to 2.5 bounds). After the strike every action had played at its own speed. `ActionClock.Advance` now takes a follow-through rate, and `ActionPlayer` passes `ProceduralBodySettings.PunchFollowThroughRate` (1.6) for the Punch and 1 for everything else, so the arm snaps back as fast as it went out. No rebake: the rate is applied as it plays. A light camera shake on a landed punch was tried and taken out at the owner's word the same day ("remove the camera shake"). Compiled offline (the Editor was in Play); not played.

### Later phases (planned, not grilled)

- **Phase 6 — remove the Animator path state by state,** after the owner's playtest of Phase 5 (decision 52). What still depends on the Animator (read from the code, 2026-11-30):
  - **States with no procedural pose,** shown from the Animator (`ProceduralGameBody.IsCovered`, `UncoveredStates`): floating, sitting, the jump and quarter turns (not bound to input), the stab, downward and kick swings (nothing calls them), Sit and Stand Up, and the emote while not limping. Dragging is drawn procedurally, with `HumanoidDragHold`'s grip on top (2026-11-30).
  - **Floor timing in `Ragdoll`:** the fall is picked from the Animator's Speed, travels by its root motion (`OnAnimatorMove`), and ends on its state's time; get-ups end on theirs, and `RagdollPoseBlend` switches the Animator off and on.
  - **Game events:** `AnimationOrchestrator` drives the Animator's layers and triggers, and its one-shot events feed the procedural body.
  - **Aim and state reads:** `HumanoidIkController` poses the look-at in `OnAnimatorIK` and reads upper-body states (reload, swings).
  - **The "can I pose" signal:** the reach, the turn lean and the IK controller treat `Animator.enabled` as "the body is posed, not ragdolled".

## Out of scope

- Any change to `Human.prefab` or `HumanCharacterAnimator.controller` (Decision 3). A round's behaviour changes only through Phase 5's toggle (on by default), the hit yaw and the movement intent (decisions 50, 51).
- Ragdoll physics changes; the procedural animator hands off to and from the existing `Ragdoll`.
- Facial animation and fingers beyond key-pose hand shapes.

## Open questions for the owner

- The swings' strike frames: at the strike mark the baton is out to the side or behind the head, nowhere near the target (melee findings, Phase 3). Either the procedural swing gets its own contact mark where the baton actually passes in front, still landing on the server's hit time, or the clips or `MeleeSwingAnimation`'s strike frames change in the game.
- Throws from a combat stance go out to the side (throw findings, Phase 3): the clip rides on the fighting stance's turned hips, so in Melee the hand lets go 0.65 m to the right and only 0.11 m ahead, 56–74 cm from where the game launches the item, and the game's twist does not help because the body already faces the target. The procedural twist could measure from the hips' facing instead of the root's, so a throw goes at its target from any stance (a deviation from the twin), or the game's twist could change the same way. The owner deferred this on 2026-11-28.
- The stagger's stumbling foot when both feet are down: decision 20 says "the hit side's". The procedural body steps with the foot on the side the push goes toward (a hit from the left pushes right, and the right foot steps), so the legs never cross; the foot on the side the hit came from would have to cross over. Which the owner meant (hit reaction findings, Phase 3).
- The flinch's look: the game's flinch clips double the body forward whichever way the hit came, for up to 3.2 s in Peaceful, while the procedural flinch pushes the torso away from the hit for about a second (decision 20). The flinch sizes (5–24°, a stagger 30°) were set by eye against the twin and are for the owner's look.
- The standing Peaceful idle: the twin's idle clip turns the hips 7.2° to the left of the procedural body's, which moves every upper-body action 3–8 cm in root space (throw, melee and interaction findings) and puts the right-handed locker reaches past the reach's 30 cm limit. Whether the procedural Peaceful stance should take the clip's turn. (Measured on the Mixamo idle; develop's hand-keyed idle now puts Peaceful throws 17 cm apart, and the Peaceful look comes up again with decision 46.)
- The art index (`Documents/art-asset-index.*`) predates this import and about 125 other in-game assets since 2026-11-14, among them uncommitted UI icons. It was not regenerated here, so `HumanStancesDef.fbx` still shows as available for import.
