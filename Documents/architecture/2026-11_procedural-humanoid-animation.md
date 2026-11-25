> Implements: owner request, 2026-11-24 (no design doc covers body animation). Keeps the gameplay timing contracts of [2026-11_humanoid-animation-pass.md](2026-11_humanoid-animation-pass.md) (strike, release and contact times).
> Touches systems: entities, core-subsystems (the `StandaloneSceneMarker` opt-out)
> Status: in-progress

**Progress:** Decisions 1–4 settled with the owner on 2026-11-24. Phase 1 (viewer and procedural locomotion) was built on 2026-11-25. The owner's first look check found it stiff, with the legs flickering and twisting in the walk course's turnaround; a second pass the same day added secondary motion and fixed the turnaround, a third gave walking and running their own posture, a fourth took the arms off the body's sides, and a fifth loosened the hands and brought the running forearms across the body. The owner accepted the look the same day, and Phase 1 closed after a check of every viewer program fixed strafing (findings below). Phase 2 is next and still to be grilled.

# Procedural humanoid animation (Nov 2026)

The Human plays about 90 Mixamo clip slots through `HumanCharacterAnimator.controller`. The owner wants to try replacing them with a procedural animator: code generates the motion from the replicated body state, the floor under the feet and the targets of each action. The SS3D-Art repo cannot replace the clips one for one. It has about 27 takes, all forward-only, so a clip swap would leave most states without motion.

This effort builds the procedural animator in an offline viewer scene first, side by side with today's Animator-driven Human. Nothing changes in a round until the procedural version looks better there.

## Starting state (2026-11-24, `49b0c9702`)

**Already usable:**

- **Input:** `BodyAnimationSnapshot` replicates everything a procedural animator reads. That covers body-local gait velocity, aim yaw and pitch, stance, hold pose, active hand, injuries, triggers with variant and windup, and the kneel, work, float, crawl and seat flags. A procedural animator can read it next to `AnimationOrchestrator`, with no protocol change.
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

1. **Base:** the stance key pose (Decision 1) on every bone it covers; the rest keep the rig's rest pose.
2. **Gait:** foot plants and swings, stride phase (Decision 7).
3. **Pelvis:** height from the base pose minus a stride bob, kept low enough that both legs reach their planted feet; lateral sway toward the stance foot; yaw and roll with the swinging leg; lean into acceleration and turns. Smoothed with critically damped springs.
4. **Legs:** two-bone IK onto the foot targets (Decision 8); feet aligned to the ground normal, with toe-off and heel strike pitch during a swing.
5. **Spine and arms:** the chest counter-rotates the pelvis; arms swing opposite the legs, elbows bend more with speed. While moving, a posture replaces the stance's: the trunk pitches forward from the hips and lower back, the hips and shoulders square up to the direction of travel, and both arms swing about the same hang. The hands hang relaxed at the wrist, trail the swing through a spring, and curl their fingers toward a loose fist with speed.
6. **Head:** stabilised toward the facing direction.

Later phases add an aim layer (the existing spine and chest correction), action layers (hand-target curves timed by the existing contact tables) and spring reactions for hits.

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

### Later phases (planned, not grilled)

- **Phase 2 — stances and aim:** Melee and Rifle stance poses, pistol hold, the existing aim correction as a layer, combat strafing.
- **Phase 3 — actions:** swings, throw, reaches and the kneel as hand-target curves timed by the existing tables; spring hit reactions in place of flinch clips.
- **Phase 4 — floor states:** Downed crawl and falls, get-up from the ragdoll, sitting.
- **Phase 5 — game integration:** read `BodyAnimationSnapshot`, run on observers, a per-body toggle, then remove the Animator path state by state.

## Out of scope

- Any change to `Human.prefab`, `HumanCharacterAnimator.controller` or a round's behaviour (Decision 3).
- Ragdoll physics changes; the procedural animator hands off to and from the existing `Ragdoll`.
- Facial animation and fingers beyond key-pose hand shapes.

## Open questions for the owner

- Whether the server needs the procedural pose (hit detection on bone colliders) or only clients do. To check before Phase 5.
- The art index (`Documents/art-asset-index.*`) predates this import and about 125 other in-game assets since 2026-11-14, among them uncommitted UI icons. It was not regenerated here, so `HumanStancesDef.fbx` still shows as available for import.
