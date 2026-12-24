> Parent map: [entities.md](entities.md)
> Code paths: Assets/Scripts/SS3D/Systems/Entities/Humanoid/Procedural/, Assets/Content/WorldObjects/Entities/Humanoids/Human/
> Entry points: ProceduralAnimationSettings, ProceduralAnimationViewer
> Status: partial
> Verified: 10db04bb3 — 2026-12-23

# Procedural body poses

## Overview

The procedural body (`ProceduralHumanoidAnimator`, the owner's Pose-Assisted Procedural Animation, PAPA; [effort](../2026-11_procedural-humanoid-animation.md)) plays no clip at runtime. Code makes the motion (gait, foot plants, leg IK, pelvis, posture, arm swing, springs, aim) over poses baked from clips beforehand. This page says where each baked pose comes from and where to tune what.

Three libraries next to `Human.prefab` hold the baked data, referenced from `Assets/Settings/ProceduralAnimationSettings.asset`:

- `HumanKeyPoses.asset` (`HumanoidKeyPoseLibrary`): stance poses. An armed or injured stance has a standing pose, and a walking and a running pose for each of eight directions (`.Moving…`, `.Running…`), each averaged over a cycle.
- `HumanActions.asset` (`HumanoidActionLibrary`): one-shots and loops as timed keys, picked to stay within 2 cm of the clip.
- `HeldItemPoses.asset` (`HeldItemPoseLibrary`): how each gun and weapon sits in the hands in a combat stance, with both hands' grips and finger shapes, a gun's own grip for one hand, and how it is held beside a second gun; and any item's own grip when thrown or pointed with, and its own hand poses per `HeldItemSituation`. Those hand poses are sparse right-hand bones: carry's are absolute over the hold style's pose (the preset), the others turns on top of what the body shows ([entities](entities.md) Pitfalls).

Most of it is captured from the **twin**: the Animator body (`HumanCharacterAnimator.controller`) playing the game's clips in `ProceduralAnimationViewer.unity`. Clip paths are under `Assets/Art/Animations/`; the clip tables named in the last column are the source of truth.

| Baked pose or action | Source | Taken by |
|---|---|---|
| `Idle` (Peaceful) | SS3D-Art's `HumanStancesDef.fbx` (`Characters/Humanoid/Stances/`), hand-keyed single frames | `HumanoidKeyPoseBaker.BakeStances` |
| `Melee` (the unarmed fists guard; not shown in the game since 2026-12-08) | the same FBX | the same |
| `Crawl`, `Crouched`, `Prone`, `Rifle`, `SpineBend` | the same FBX; baked, not played | the same |
| `Walk Cycle` (in `HumanActions.asset`) | the hand-keyed `WalkNorth` take of `Probably Not/Locomotion/HumanWalkingSetDef.fbx`, a key per frame, the planted feet centred on the root | `HumanoidKeyPoseBaker.BakeWalkCycle` |
| `Run Cycle` (in `HumanActions.asset`) | the hand-keyed `RunNorth` take of `Probably Not/Locomotion/HumanRunningSetDef.fbx`, the same way | `HumanoidKeyPoseBaker.BakeRunCycle` |
| `MeleeWeapon*` (not shown in the game since 2026-12-08) | `Pro Melee Axe Pack` walk and run (legs and hips; run strafes from `Pro Sword and Shield Pack`) under the Upper Body layer's Hold Weapon (`HumanHoldWeapon.anim`) | twin (`HumanoidLocomotionBlendSetup.MeleeClips`) |
| `RifleAim*` | `Basic Shooter Pack/rifle aiming idle`, `Pro Rifle Pack` walk and run in eight directions | twin (`RangedClips`) |
| `PistolAim*` | `Pistol/` (Pistol_Handgun Locomotion Pack) | twin (`HumanoidLocomotionBlendSetup.Pistol.cs`) |
| `Injured*`, `Injured Stumble`, `Injured Wave`, `Injured Hurting Overlay` | `Male Injured Pack` | twin (`InjuredClips`) |
| `Attack Swing`, `Attack Swing Downward`, `Attack Swing Backhand` | `Pro Sword and Shield Pack`: slash horizontal, chop overhead, slash backhand; a held item's swings, on the swinging arm alone (2026-12-08), following through as fast as the weapon's windup played (`ActionClock`) | twin (`MeleeSwingAnimation`) |
| `Punch` (the swing of an empty hand and, for now, of a gun that is not aimed, 2026-12-08) | the hand-keyed `Punch` take of `Probably Not/HumanActionSetDEF.fbx`, a right jab, a key per frame, the strike at frame 7 and the blend out from frame 20 (`MeleeSwingAnimation.Punch`, `PunchRestFrame`); mirrored for the left hand; after the strike it plays at `ProceduralBodySettings.PunchFollowThroughRate` (1.6); the path the fist is carried along onto what it strikes, each punch eased differently (`PunchVariation`) | `HumanoidKeyPoseBaker.BakePunch`; the speed after the strike, `PunchFollowThroughRate`; the reach, `MaxPunchLean`, `MaxPunchCrouch`, `SwingTargetReach`; the variety, `PunchVariety` |
| `Throw`, `Throw Grenade` | both the hand-keyed `ThrowItem` take of `Probably Not/HumanActionSetDEF.fbx` | twin (`ThrowAnimation`) |
| `Interact Door Reach`, `Interact Locker Open` / `Close` / `Tap`, `Interact Light Switch` | `Interact/`: `X Bot@Attempting To Open A Door`, `X Bot@Opening`, `X Bot@Pulling Lever` | twin (`InteractionAnimation`) |
| `Interact Kneel`, `Interact Wall Work` | `Interact/`: `X Bot@Man Working On Device`, `X Bot@Searching The Top Drawer Of A File Cabinet` | the same |
| `Interact Reach`, `Interact Floor Pickup` / `Put Down` | `Interact/` door, `X Bot@Picking Up`, `X Bot@Putting Down An Object`; baked, but the game reaches with `HumanoidReachIk` (`InteractionAnimation.UsesReachIk`) | the same |
| `Reload Rifle` | `Basic Shooter Pack/reloading` | twin |
| `Downed Still`, `Downed Crawl` | `Downed/`: the end of `X Bot@Dying`, `@Zombie Crawl` (no fall clips: a standing body ragdolls into Downed, 2026-12-15) | twin (`DownedAnimation`) |
| Carry holds (Briefcase, Soda, Shoulder, …) | Eiko's hand-keyed `Hand Keyed/Holds/HoldGuidePoses.json`; the preset each item starts from | read as is (`HoldGuide`) |
| Aim grips | the twin holding each item, then tuned by hand | `ViewerItemPositioning.CaptureFromTwin`, Item holds |

Harm keeps the Peaceful pose unless a gun is aimed (`ShownStance`, `HarmStance`, the owner, 2026-12-08): the melee stances above show only in the viewer, whose Item holds mode still shows Harm with a melee item in them. A swing, the punch included, plays on the swinging arm alone (`PreparedAction.ArmChannels`): the torso stays on the aim and the other arm keeps its walking swing. It strikes what the aim ray from the head meets within `SwingTargetReach` (`SwingTarget`): `StrikePull` pulls a weapon's end toward it, at most `MaxStrikePull`, and puts a punch's fist on it, the torso bowing and the legs bending for what the arm cannot reach. Walking and running in Peaceful are code (the gait and arm swing) over `Idle`, with the baked `Walk Cycle` and `Run Cycle` mixed under it moving forward (a trial, 2026-12-08). `LocomotionCycle` plays each on the gait's stride clock, the middle of its left step on the gait's. `StanceMixer` gives the walk `WalkCycleWeight` of the walking share and the run `RunCycleWeight` of the running share, less as the heading turns sideways and none backward or in combat. The gait still places the feet, so a cycle shows in the hips, spine, arms and head. Where it shows, the procedural arm swing, hang, elbow bend, flare, spread and cross, the hip bob, sway and roll, the posture lean and the square-up give way to it by `CycleTakesOver`. Flinches, staggers and recoil are springs, with no clip. States the body has no pose for (floating, sitting, the emote) still show the Animator's clip (`ProceduralGameBody.IsCovered`).

## Start here

- `Assets/Settings/ProceduralAnimationSettings.asset` — the three libraries, `OnByDefault`, and the tunables: **Gait** (`GaitSettings`) and **Body** (`ProceduralBodySettings`); also under Project Settings → SS3D/Entities → Procedural Animation
- `Assets/Content/Scenes/ProceduralAnimationViewer.unity` — the procedural body beside the twin, the capture buttons and Item holds mode (H opens the panel)
- `Assets/Scripts/SS3D/Editor/HumanoidLocomotionBlendSetup.cs` (`.Pistol.cs`, `.Downed.cs`) — which clip each Animator stance plays
- `Assets/Scripts/SS3D/Systems/Entities/Humanoid/Body/` `MeleeSwingAnimation`, `ThrowAnimation`, `InteractionAnimation`, `DownedAnimation`, `GetUpAnimation` — the action clips and their timing marks, which are also the server's timing
- `Assets/Scripts/SS3D/Systems/Entities/Editor/HumanoidKeyPoseBaker.cs` — bakes `HumanStancesDef.fbx` (`BakeStances`) and the walk and run cycles (`BakeWalkCycle`, `BakeRunCycle`); static, no menu
- `Assets/Scripts/SS3D/Systems/Entities/Humanoid/Procedural/Viewer/` `ViewerStanceCapture`, `ViewerInjuryCapture`, `ViewerItemPositioning` and the clip captures — what each capture button runs

## Extension points

- **Pose jumps while playing in the Editor** are always logged: `ProceduralGameBody` adds a `PoseJumpRecorder` to every body (Editor only, not in batch mode). A jump adds one line to the day's `Logs/PoseJumps/<date>.jsonl` (not in git; `PoseJumpRecord`): the points that jumped, what the body was doing before and at it, and the 18 frames round it. **SS3D → Animation → Summarize Pose Jumps** groups the last day's. The limits are `PoseJumpDetector.Points`, in one place for the recorder and `PoseJumpScenarioTests`; a logged jump that gets fixed becomes a scenario there.
- **An action's parts:** `ActionPlayer` picks and starts actions, `ActionPlayback` runs the clock, the marks and the blend weights, and `ActionPoseWriter` writes the bones and keeps the poses an action blends in from.
- **The motion's feel** (stride, posture, arm swing, hands, springs, aim limits): the settings asset's Gait and Body fields, live in Play Mode, such as `WalkStrideFrequency`, `WalkDutyFactor`, `WalkPosture` and `RunPosture`, `WalkArmSpread`, `WalkElbowFlare`, `RunCrossBody`, `WalkWristDroop`, `RunFingerCurl`, `ArmSwingSpring` and `PistolArmFreedom`. Edit the asset, not the C# defaults ([entities](entities.md) Pitfalls). Judge against the twin in the viewer.
- **How an item sits in the hands:** the viewer's Item holds mode, per item and situation (Carry, Aim, Throw high, Throw low, Point): the grip, the hand pose and arm turns. Carry saves into the item's prefab, the other situations into `HeldItemPoses.asset`, the hold style presets into `HoldGuidePoses.json` ([entities](entities.md) Extension points, Hold positions).
- **An arm action's shape** (punch, shove, pickup, opening or drinking from a container): the viewer's Actions mode edits its `ActionClip` on a timeline, played over the baked take ([action clip editor](../../plans/action-clip-editor.plan.md)). An item uses its own clip once the library holds one, else its kind's (`ItemActionClips`).
- **A stance's or whole-body action's shape:** stances have no key editor (the viewer previews them). Change the clip the twin plays (the `mixamo` skill finds clips; **SS3D → Animation → Rebuild Combat Stance Blend Trees** rebuilds the Animator), then run that group's capture in the viewer's panel: "Capture the armed stances and grips from the twin", "Capture the Injured stance, wave and hurting overlay from the twin", "Capture the swings / throws / interactions / reload from the twin", or "Capture lying and crawl from the twin". For `Idle` and the fists guard, edit `HumanStancesDef.fbx` and run `HumanoidKeyPoseBaker.BakeStances`.
- **Getting up:** no clip (`GetUpPoser`). Body → **Get Up** in the settings asset: `FromBelly` and `FromBack` are the trunk's keys (time, hips height, travel, pitches). `GetUpPlan` picks the leading foot, the pushing hand and the floor spots from how the body lies, and holds how far ahead it stands. When each hand and foot moves is in `GetUpPoser.PoseArm` and `PoseLeg`. Control comes back on `GetUpAnimation`'s clock, whose clips now play only on the Animator underneath.
- **The baked walk's and run's share:** Body → Walk and run cycles in the settings asset, live in Play Mode. `WalkCycleWeight` and `RunCycleWeight` are how much of the Peaceful walk and run come from the clip (0 is the procedural motion alone, 1 is the clip's upper body and hips); `CycleTakesOver` is how much the procedural arms, bob, sway and lean give way where a cycle shows; `WalkCycleAction` and `RunCycleAction` name the actions. The walk's share is 0.35 (2026-12-08): at 0.5 and 0.4, an observer's view of a 90° walking turn brought the shins together in 1.05% of frames, over the locomotion metrics' 1% (0.95% at 0.35). Lower shares lift the Spin's trailing foot past its 3 cm (3.0 cm at 0.3; 2.97 at 0.35), so both metrics sit at their limits. The run stays at 0.5: its share doesn't move the running reversal or the strafe run. To change a cycle itself, edit the take and run `HumanoidKeyPoseBaker.BakeWalkCycle` or `BakeRunCycle` (each replaces only its action).
- **Placing and picking up on the move** (2026-12-24, from the owner's pose jump log): a floor bend asked of a walking, floating or crawling body plays the standing reach instead (`ProceduralGameBody.PlayReachClip`, `InteractionAnimation.ResolvePlayback`), timed to when the server lands the bend (`ActionWindup`). Before, the bend started and was cut off at once. From contact on the reach's spot goes with the body (`ReachSolver`), so walking on does not pull the arm back after it. A standing reach's lean comes in by the reach's weight.
- **A held item's own arm pose** eases out with its hold (`HumanoidHoldPoses`, 0.2 s): dropped with the item, a rifle's hand snapped 33 cm.
- **How softly a pose changes** (2026-12-24): the aim comes and goes over 1 / `AimBlendRate` (eased at both ends), the head's lead over `HeadTurnSeconds`, both in the settings asset. Softer values (5 and 0.1 s) were tried on 2026-12-24 and left out: the owner saw little difference. Actions and held loops blend out eased over their clip's blend-out, and a reach blends in eased (`ActionClock.ReachBlendIn`), done before its contact. `MinSwingDuration` stays at 0.16 s: at 0.17 a walking reversal drags a foot 3.3 cm (the metrics' limit is 3) and spins a planted one 62° (60), and at 0.2 a tight zigzag twists the knees off the feet in 12% of samples (5%).
- **Timing** (strike, release, contact, the reload's marks): the clip tables. The server times hits, throws and interactions from them, so a change there changes gameplay.

## Pitfalls

- **Re-capturing the armed stances overwrites tuned Aim grips:** "Capture the armed stances and grips from the twin" also holds every viewer item and re-captures its Aim grip from the twin (`ViewerItemPositioning.CaptureFromTwin`: the anchor back to the hand, placement, both hands, finger bases), then saves the whole poses library (`SaveAllHeldItemPoses`). Grips tuned in Item holds and chest- or body-placed guns go back to the twin's. Commit `HeldItemPoses.asset` first and read its diff after.

- **A foot that climbs onto a table, chair seat or low machine:** the feet's ground probe (`FootGroundProbe`, called from `ProceduralHumanoidAnimator.ProbeGround`) fires from `Body.FootStepUp` (0.3 m) above the body's floor, not from above the foot spot, and the ground mask accepts any collider that is not on an excluded layer (furniture is on Default). Probed from higher up, a foot spot over a table (0.75 m top) or a chair seat (about 0.45 m) planted the foot on it, since the gait plans spots up to `MaxStepReach` ahead of a body the furniture stops. Now a surface taller than a step has the ray start inside it, which a raycast skips. A ramp or kerb steeper than `FootStepUp` over one foot spot is skipped the same way: raise the field for a taller step. `FloorPoser.ProbeFloor` (lying bodies, the prone hand's floor) still probes from 0.6 m above the body, so a lying body beside a chair seat can still catch it.

- **The walking and running sets' models have no avatar:** their humanoid takes pose the bones only through an Animator with the Human's avatar (`Human.fbx`), which `BakeCycle` adds. A sample without it stays in the bind pose and bakes a still cycle.
- **Seated, the body is posed in two steps** (`SeatLayer`): `Pose` sits it first, before the aim, throw, swing and look layers, so those solve from the seated shoulders; `Carry` runs last and eases the whole finished pose in and out of the seat, so a sit-down or get-up never snaps. A whole-body action (a floor bend, a kneel, wall work), a held loop and the strike crouch don't play seated, since the legs belong to the seat: a seated floor pick-up shows no reach, and the item just appears in the hand. `ActionPlayer`, `StrikePull` and `TorsoPoser` read `frame.State.Seated` and the animator reads `SeatLayer.Active`, so the two disagree for the length of the get-up ease.

- **A pose that jumps in one frame:** a layer that follows something which can be set outright has to cross over to it itself. The hips' bob and sway do when a catch-up step moves the stride clock (`PelvisPoser`, `JumpFade`), the aim when its target passes behind the body (`TurnSide`), a stance change that interrupts another starts from the mix shown (`StanceMixer.FadeFromShown`), and an action that replaces one it does not blend in from fades it out (`ActionHandOver`). An arm that eases into an IK target solves the whole way and blends the joints (`TwoBoneChain.Solve` with a weight): solved for a target part of the way there, the elbow goes to its pole at once. A punch's bow and crouch are likewise solved for the target and eased in over the windup (`StrikePull.LungeToward`), not solved for where the fist is each frame.

## Tests

- `FloatPoseTests` (EditMode): a floating body's legs hang still, no step lands, and it walks again on the deck.
- `PoseJumpScenarioTests` (EditMode): no jump in walking, turning, aiming, reaching, punching, shoving, floating off and landing, far reaches, placing in stride, walking out of a floor bend, and interrupted actions, at 30, 60 and 144 fps.
- `Assets/Scripts/Tests/EditMode/ProceduralAnimation/` reads the real libraries: `ProceduralActionTests` checks the captured actions against their tables' timing marks, and the combat, injury, Downed, ragdoll and rig suites load them too. A re-capture that breaks a timing mark fails there. `FootGroundProbeTests` checks that a foot spot over a table, chair seat or low machine stays on the floor while a kerb within a step, a raised deck and a drop are still found.

## Depends on / Used by

- **Depends on:** the Animator twin for every capture. Removing the Animator (the effort's Phase 6) needs another way to sample a clip.
- **Used by:** `ProceduralHumanoidAnimator`, `ProceduralGameBody` (its `GameBodyHeldItem`, `GameBodyHandPoses` and `GameBodyOffHandGun`), `HumanoidHoldPoses`.

## Related docs

- [Procedural humanoid animation](../2026-11_procedural-humanoid-animation.md) — the effort: decisions, layers and what each pass measured
- [Humanoid animation pass](../2026-11_humanoid-animation-pass.md) — how the pistol, throw, get-up and interaction clips were imported
- [entities](entities.md) — the parent map
