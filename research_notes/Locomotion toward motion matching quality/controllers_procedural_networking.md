# Controllers, procedural gait and locomotion networking (toward motion-matching-quality turns)

Scope: (a) how input becomes weighted motion and how a predicted trajectory feeds animation, (b) procedural gait / foot placement that reads well in turns, pivots, starts/stops and zig-zags, (c) how animated locomotion is replicated to remote clients. Target: SS3D (Unity 6 URP, FishNet, client-authoritative NetworkTransform, walk 1.5 m/s, run 4 m/s, 20-60 humanoids, procedural gait with stride clock, per-foot swing windows, intent-predicted landing spots, 360 deg/s walk heading rate, brake to 20% speed in sharp turns; remote observers do not get the owner's intent).

Source quality note: Holden's article text and his open-source Motion-Matching demo code (controller.cpp) were read directly and are the strongest sources here. Rosen's GDC 2014 talk is video-only; I could not retrieve slides or a transcript, so its details are secondhand. Hase & Stein (1999) full text and PubMed were blocked (403 / cookie wall); its claims come from the search-engine abstract summary. Unreal and FishNet facts come from the official docs pages.

## Q1. Holden's controller model, trajectory prediction and half-lives; separating the simulation capsule from the animated body

### Takeaway
Holden's recommended controller springs the whole 2D velocity vector toward the stick's desired velocity, and separately springs the facing rotation toward the desired direction. Both use the same exact critically damped spring with a 0.27 s half-life in his demo. The trajectory is the closed-form spring evaluated at +1/3, +2/3 and +1 s. The visible body is a separate entity, reconciled to the capsule with damped, velocity-limited adjustment (0.1 s position and 0.2 s rotation half-lives, correction capped at 0.5 x speed) plus a hard clamp (0.15 m, 90 deg). Feet use foot locking with an unlock radius of 0.2 m.

### Cited Findings
**Spring maths (Spring-It-On)**
- Half-life to damping: `damping = 4*ln2 / (halflife + 1e-5)`. Holden calls the factor of 4 "a bit of a fudge factor". Critical damping: `stiffness = damping^2 / 4` — [Holden, Spring-It-On](https://theorangeduck.com/page/spring-roll-call)
- Exact critically damped update (y = d/2, goal g, goal velocity q): `c = g + 4q/d`, `j0 = x - c`, `j1 = v + y*j0`, `e = exp(-y*dt)`, `x' = c + e*(j0 + j1*dt)`, `v' = e*(v - y*dt*j1)`. He recommends the exact update over Euler, which goes unstable at large dt or stiffness. A fast `exp` approximation uses a cubic denominator with coefficients 0.48 and 0.235 — [Holden, Spring-It-On](https://theorangeduck.com/page/spring-roll-call)
- **Spring character controller:** the stick gives the goal velocity. The spring's "position" is the character's velocity and its "velocity" is the acceleration. Update: `j0 = v - v_goal`, `j1 = a + y*j0`, `v' = v_goal + e*(j0 + j1*dt)`, `a' = e*(a - y*dt*j1)`. Position uses the closed-form integral of the velocity curve, not an Euler step — [Holden, Spring-It-On](https://theorangeduck.com/page/spring-roll-call)
- **Trajectory prediction:** copy the current state, then evaluate the same closed-form update at time offset `i*dt` from that one starting state, so samples are not chained. This assumes the input stays fixed — [Holden, Spring-It-On](https://theorangeduck.com/page/spring-roll-call)
- **Quaternion spring:** the rotation difference is converted to scaled axis-angle (an angular velocity) so the same equations apply — [Holden, Spring-It-On](https://theorangeduck.com/page/spring-roll-call)
- **Inertialization via springs:** on a transition, store offset = (source + existing offset) - destination for both position and velocity, then decay it to zero with the spring each frame. There is no fixed blend duration, and Holden says this is how animations are switched in his Learned Motion Matching work — [Holden, Spring-It-On](https://theorangeduck.com/page/spring-roll-call)
- **Timed spring lag:** `lag = halflife / ln2`, the time a spring trails a target moving at constant velocity. The timed spring compensates by aiming ahead by speed x lag — [Holden, Spring-It-On](https://theorangeduck.com/page/spring-roll-call)
- The Spring-It-On article gives no numeric half-lives. The numbers below come from his demo code.

**Concrete values from Holden's Motion-Matching demo ([controller.cpp](https://raw.githubusercontent.com/orangeduck/Motion-Matching/main/controller.cpp))**
- `simulation_velocity_halflife = 0.27f`, `simulation_rotation_halflife = 0.27f`; gait (walk/run) blend `gait_change_halflife = 0.1f`; fixed `dt = 1/60`.
- Speeds: run forward/side/back = 4.0 / 3.0 / 2.5 m/s; walk = 1.75 / 1.5 / 1.25 m/s. The article text gives about 2 m/s for running backward, a small discrepancy with the code's 2.5.
- **Trajectory:** 4 samples at 0, 20, 40, 60 frames (0, 1/3, 2/3, 1.0 s). The matching query uses samples 1-3. Feature weights: foot position 0.75, foot velocity 1.0, hip velocity 1.0, trajectory positions 1.0, trajectory directions 1.5.
- **Prediction order:** desired rotations, then trajectory rotations (spring-damped from the current rotation, each sample from the current state over its own elapsed time), then desired velocities (re-expressed per sample using the predicted facing and camera), then positions (spring rolled forward toward each sample's desired velocity, with obstacle collision at each step).
- **Desired facing:** with strafe off and the stick pushed, the character faces its desired velocity direction (`atan2(dir.x, dir.z)`). With strafe on, it faces the right stick or camera forward. With no input, the last desired rotation is kept.
- **Reconciliation:** `adjustment_position_halflife = 0.1f`, `adjustment_rotation_halflife = 0.2f`, `adjustment_position_max_ratio = 0.5`, rotation max ratio 0.5, `adjustment_by_velocity_enabled = true` (`max_length = ratio * |character_velocity| * dt`), `clamping_max_distance = 0.15f` m, `clamping_max_angle = 0.5*PI` (90 deg), `inertialize_blending_halflife = 0.1f`.
- **Search:** every `search_time = 0.1f` s, or forced when the desired velocity or rotation change rate crosses a threshold of 50.0.
- **Foot IK / locking:** `ik_foot_height = 0.02`, `ik_toe_length = 0.15`, unlock radius 0.2 m, `ik_blending_halflife = 0.1`, `ik_max_length_buffer = 0.015`. Synchronization is off by default (`synchronization_data_factor = 1.0` when on).

**Simulation vs character (Code vs Data Driven Displacement)**
- The simulation object (capsule or circle) gets desired velocity from input, smoothed by a critically damped spring, and handles collision. The character entity moves with the animation. Unreconciled, the result is floating and foot sliding. Desired velocity and desired rotation responsiveness should be separate controls. Setting rotation responsiveness too high "makes the character spin on the spot without improving positioning" — [Holden, Code vs Data Driven Displacement](https://theorangeduck.com/page/code-vs-data-driven-displacement)
- Holden lists nine reconciliation options with their trade-offs:
  - Do nothing: the matcher catches up. This drifts and clips walls.
  - Sync the character to the sim: foot sliding and spinning.
  - Sync the sim to the character: weighty but sluggish.
  - Blend the two.
  - Damped adjustment: the difference x (1 - 2^(-dt/halflife)), with rotation slower than position.
  - Velocity-limited adjustment: cap = 0.5 x speed x dt, so corrections happen only while moving or turning.
  - Clamping (max distance and angle). Holden says bounded deviation "helps networking and collision".
  - Foot locking: pin the toe at contact with two-bone IK and release past an unlock radius. Holden calls it a last resort and hard to make look good.
  - Hiding the feet with the camera.
  — [Holden, Code vs Data Driven Displacement](https://theorangeduck.com/page/code-vs-data-driven-displacement)
- Holden's design tactics: speed up mocap by about 10% and mirror it, add a procedural look-at that turns the head toward the travel direction early (it "increases perceived responsiveness"), and label animation regions with their desired displacement behaviour instead of hard-coding modes — [Holden, Code vs Data Driven Displacement](https://theorangeduck.com/page/code-vs-data-driven-displacement)
- Holden's article does not discuss GTA specifically — [Holden, Code vs Data Driven Displacement](https://theorangeduck.com/page/code-vs-data-driven-displacement)

### Inferences
- **Spring the velocity vector, not speed and heading separately.** SS3D turns its heading at a fixed rate (360 deg/s) and adds a special brake rule. Holden's model springs the full 2D velocity vector, so a sharp reversal passes through low speed on its own: for a 180 deg flip the vector shrinks along the old direction, crosses zero, then grows the new way. Gentle direction changes produce curved paths. No separate "brake to 20%" rule is needed, and the deceleration profile is smooth and predictable, which is what the footstep planner needs to forecast.
- **Worked numbers for the 0.27 s half-life** (my calculation from the formulas above; y = 2*ln2/0.27 = 5.13 /s, critically damped step response from rest):
  - Reaches 50% of a step change at about 0.33 s and 90% at about 0.76 s.
  - Peak rate is Delta x y / e at t = 0.195 s. For a 180 deg facing change that is about 5.9 rad/s, or roughly 340 deg/s; for 90 deg, about 170 deg/s.
  - So Holden's facing spring reaches about the same peak as SS3D's 360 deg/s cap. The difference is the profile: ease-in and ease-out instead of a linear ramp with a hard start and stop.
- **Where the pivot foot belongs.** For a 180 deg stick reversal at 1.75 m/s with the 0.27 s velocity spring, velocity crosses zero at about 0.33 s, after the body has drifted about 0.32 m forward (my integration of the closed form). That is roughly half a walking step past the current position, and it is the natural place for the pivot or plant foot. The planner can compute this point exactly from the closed form instead of guessing.
- **Spring-predicted landing spots.** SS3D's planner should sample the closed-form spring at each pending touchdown time, not a fixed 1/3, 2/3, 1 s grid. The foothold is the predicted root position at touchdown plus half the step width, rotated by the predicted facing (or velocity direction) at touchdown. Foot yaw at landing is the predicted heading at that time. This makes the feet "land already pointing the right way" (see Q2), and the prediction stays self-consistent because the owner's body actually follows that spring.
- **Reconcile like Holden.** SS3D already separates a capsule (NetworkTransform / CharacterController) from the procedural body. Holden's adjustment and clamp parameters (0.1 s / 0.2 s half-lives, ratio 0.5, 0.15 m / 90 deg) are a ready starting point for letting the body's pelvis lag or lead the capsule a little during pivots, instead of welding the pelvis to the capsule. Correction should happen only while moving (the velocity-limited form), which hides sliding during plant-and-turn.
- **Head-first turning.** Driving the head and chest from the predicted facing a little in the future (see Q2: head yaw leads by roughly 150-270 ms in humans) is cheap and matches Holden's tip that an early look-at raises perceived responsiveness.

### Gaps
- No public technical source was found on how GTA V / GTA Online separates the ped capsule from the animated body, or on Rockstar's reconciliation parameters. Rockstar's RAGE "MoVE" animation network and NaturalMotion Euphoria are widely mentioned, but I found nothing citable on locomotion reconciliation.
- Holden's articles give no recommended facing-spring half-life separate from velocity. Only the demo default (0.27 s for both) was found.
- Simon Clavet's GDC 2016 talk "Motion Matching and the Road to Next-Gen Animation" ([GDC Vault listing](https://www.gdcvault.com/play/1022985/Motion-Matching-and-The-Road)) is the origin of spring-predicted desired trajectories in For Honor, but the Vault page was login-gated and no text summary with its parameters was retrieved.

## Q2. Procedural gait that looks good: Rosen/Overgrowth, other systems, pivots and 180 deg turns, knees and hips, avoiding spider legs, upper body leading

### Takeaway
Shipped procedural systems get natural locomotion from a very small pose set: Overgrowth's run reportedly uses only two keyframes with bicubic, not linear, interpolation. They lean on timing, anticipation and foot placement rather than more poses. Human turning data gives the rules a procedural body should copy:
- Turns are sequenced head, then trunk, then pelvis, with the head yaw leading by about 150-270 ms.
- The preferred strategy is the "step turn": stepping out with the inside foot onto a wide base. The narrow-base crossover "spin turn" is less stable.
- A turn strategy is committed within one step and completed by about 500-600 ms.
- Pelvis yaw comes from hip internal and external rotation of the stance legs, so the knee follows the foot.

### Cited Findings
**Rosen / Overgrowth (GDC 2014 Animation Bootcamp)**
- The talk "An Indie Approach to Procedural Animation" explains "simple procedural techniques to achieve interactive and fluid animations using very few key frames", with examples from Overgrowth, Receiver and Black Shades. Wolfire released the recording free — [Game Developer](https://www.gamedeveloper.com/design/video-an-indie-approach-to-procedural-animation); [Wolfire blog](https://www.wolfire.com/blog/2014/05/GDC-2014-Procedural-Animation-Video/); [gameanim.com](https://www.gameanim.com/2018/03/04/indie-approach-procedural-animation/)
- Secondhand: a project page describing the talk's slides says Overgrowth's run used only two keyframes, and compares linear with bicubic interpolation between them. Other write-ups cite about 13 keyframes for the whole character. The page (gabrielrassoul.com) was offline when fetched, so this comes from search-result text — [search-indexed summary of gabrielrassoul.com](https://gabrielrassoul.com/proceduralAnimation.html)
- An Overgrowth-emulation project keyframes pass and reach poses for walk and run, mirrors them so arms and legs alternate, alternates pass and reach along a curve, blends walk and run by velocity, and returns to a standing pose at zero velocity — [wellwhy/anim_proc_gen README](https://github.com/wellwhy/anim_proc_gen/blob/master/README.md)
- A Unity community implementation blends four blocking poses bicubically in a custom animation job, because Unity's Animator lacks bicubic blending. It notes an overshoot when switching from run to walk — [Unity Discussions, "Bicubic procedural animation"](https://forum.unity.com/threads/bicubic-procedural-animation.665662/)

**Human turning (biomechanics)**
- Hase & Stein identified two strategies:
  - **Step turn:** the body turns away from the stance limb by stepping out. It is more stable because of the wider base of support.
  - **Spin turn:** pivoting over the stance foot toward its side, which narrows the base. It is less stable and more costly.

  Swing-foot placement and stance-leg trunk rotation change within one step of the cue, and the full strategy is evident by 500-600 ms. These definitions come from the abstract-level search summary; full text was blocked — [Hase & Stein 1999, J Neurophysiol](https://journals.physiology.org/doi/full/10.1152/jn.1999.81.6.2914) / [PubMed](https://pubmed.ncbi.nlm.nih.gov/10368408/); spin turn as less stable: [Temporospatial analysis of turning gait](https://www.researchgate.net/publication/275313586_Temporospatial_analysis_Gait_characteristics_of_young_adults_and_the_elderly_in_turning_while_walking)
- Efficient turns follow a cranio-caudal order: head first, then trunk, then pelvis — [Cranio-caudal signature of a turn (PMC5572419)](https://www.ncbi.nlm.nih.gov/pmc/articles/PMC5572419/). The head finishing its rotation before the trunk reflects head stabilisation — [Head and trunk rotation during walking turns in Parkinson's disease](https://www.researchgate.net/publication/229614113_Head_and_trunk_rotation_during_walking_turns_in_Parkinson's_disease)
- Head yaw is the most reliable upper-body predictor of a walking turn, signalling it about 200 ms ahead. Reported head-to-trunk lead times range from about 149 to 271 ms. Head-based detection flags turns about 100 ms sooner than pelvis-only measurement — [Systematic review: walking turn prediction from upper body kinematics](https://www.researchgate.net/publication/330583588_Walking_Turn_Prediction_from_Upper_Body_Kinematics_A_Systematic_Review_with_Implications_for_Human-Robot_Interaction)
- Larger turn amplitudes increase head and pelvis onset latency and the peak head-pelvis separation — [Turning kinematics at different amplitudes (Appl. Sci. 2022)](https://doi.org/10.3390/app12115474)
- In circular turning, pelvis rotation into the turn comes mainly from internal hip and foot rotation of the inner (stance) leg and external rotation of the outer leg. Swing-leg hip flexors and abductors may also contribute — [Individual muscle contributions to circular turning mechanics (J Biomech 2015)](https://www.sciencedirect.com/science/article/abs/pii/S0021929015000421)

**Industry and hobby procedural systems**
- **Anguelov (GDC 2012):** animation-driven locomotion converts a path into a plan containing "a start, a turn, a stop and several steps", turning on the pivot before the turn clip. Only search-snippet text was available; the PDF could not be text-extracted — [Anguelov, Animation-Driven Locomotion for Smoother Navigation (slides)](https://media.gdcvault.com/gdc2012/slides/Summit_AI/Anguelov_Bobby_AnimationDrivenLocomotion.pdf)
- **three-procedural-locomotion (open-source Three.js, hobby-grade):** when turning, it "slows down according to the turn still to be made", tightens the curve, and has the head and chest anticipate the new heading. The feet "land already pointing the right way", or the character pivots on the toes. When the target is behind, it "brakes and turns towards it in 2-3 steps". Walk tops out at about 1.7 m/s, then blends to a jog (3-5 m/s). Cadence, stride and heel-to-toe roll are checked against CMU mocap. Cost is about 0.1-0.2 ms per character per frame — [PabloMesquida/three-procedural-locomotion](https://github.com/PabloMesquida/three-procedural-locomotion)
- **Hobby basketball project:**
  - A standing turn over about 55 deg is treated as a whole-body pivot.
  - The swinging knee splayed outward in its tests; keeping the knee folded fixed it, at the cost of the foot missing its target slightly sideways.
  - Two-bone IK knee angle comes from hip-to-foot distance, and a bend-direction vector perpendicular to the hip-foot line sets which way the knee points.
  - Other projects drop the hips when a foot would be out of reach, and spread twist along twist bones.

  Hobby-grade, from search snippets — [rBrown1405/Basketball-game PR #2](https://github.com/rBrown1405/Basketball-game/pull/2); [search summary of hobby repos](https://moonjump.com/game-dev-mechanics-procedural-locomotion-how-it-works/)

### Inferences
- **Fewer, better poses plus timing.** Rosen's lesson, as reported, is that two to four well-chosen poses (contact/reach and pass, mirrored) with smooth, non-linear interpolation beat many poses blended linearly. SS3D already has captured key poses; quality will come from the turn logic below, not from more poses. Bicubic or Catmull-Rom interpolation through the pose cycle avoids the "robotic" linear-blend look.
- **Pivot and 180 deg plan (synthesis from Hase & Stein plus the hobby systems):**
  - **Detect** a large heading change (for example, desired-versus-current over about 90-120 deg; the threshold is a tuning choice, and the hobby project used 55 deg for standing pivots). Commit the strategy at the next touchdown: humans commit within one step.
  - **Pick the foot by phase.** If the foot about to swing is the inside foot (it can step toward the new direction), use a **step turn**: an open step, landing that foot rotated toward the new heading, beside or slightly behind the body, onto a wide base. If the inside foot is the stance foot, either pivot on it while the outside foot crosses over (a **spin turn**, narrow base, used sparingly), or insert a short braking step with the outside foot first and then the open step. A catch-up step from SS3D's existing mechanism can serve as that braking step.
  - **For a full 180 deg,** use a brake step, then a pivot step whose foot lands rotated about 90 deg, then a push-off step in the new direction. That is 2-3 steps, matching the three.js library's "2-3 steps". Place the pivot foot at the spring-predicted zero-velocity point (about 0.32 m ahead at walk, from Q1).
  - **Timing:** shorten the swing duration of the turning steps instead of keeping the stride clock fixed, so the whole turn completes in about 0.5-0.6 s (Hase & Stein).
- **Hips, knees and anti-spider rules:**
  - **Pelvis follows the feet; torso and head follow intent.** Set pelvis yaw from the stance foot (or the average yaw of the planted feet), within the hip's rotation range. The chest leads toward the desired facing and the head leads further, about 150-270 ms ahead. This is the cranio-caudal order inverted for implementation: head target is facing at t+0.2 s, chest is part-way, pelvis is from the feet.
  - **Knee pole** belongs in the plane containing the hip-to-foot line and the foot's forward axis (SS3D already uses the foot's facing). Blend it slightly toward pelvis forward when foot-versus-pelvis yaw grows.
  - **Clamp foot-versus-pelvis yaw** instead of letting feet rotate freely. SS3D's twist limit is the right idea; the clamp should drive the pelvis rotation, not just the foot. When a planted foot would exceed the clamp, rotate the pelvis toward it (hip internal and external rotation, per the J Biomech finding) or trigger a re-plant step. Never let the knee point sideways because the foot is twisted.
  - **Pivot on the toe** (heel lifts and rotates about the ball of the foot) for small corrections, rather than sliding the whole foot.
  - **Spider legs** usually come from three things: feet planted far from under the hips laterally, knee poles not tied to the foot axis, and too much body rotation while both feet stay planted. Limit lateral foot offset to roughly the step width, re-plant early, and drop the hips slightly when reach is exceeded.
- **The upper body leads the turn.** Hold head yaw toward the predicted heading at about +0.2 s and the chest at about 50% of that offset, damped with a short spring (0.1-0.15 s half-life; a tuning guess). This also tells observers where the character is about to go, which matters for remote clients without intent (Q4).

### Gaps
- Rosen's specific methods could not be verified from text: how the cycle phase is tied to distance travelled (often described as a "wheel"), the lean/tilt spring, and his turning and foot-placement handling. The talk video is the primary source (linked from the [Wolfire blog](https://www.wolfire.com/blog/2014/05/GDC-2014-Procedural-Animation-Video/)).
- Ubisoft's IK Rig (GDC 2016, Alexander Bereznyak) and Spore's procedural animation were not researched within the tool budget.
- Unreal's Animation Warping docs page (Orientation Warping, Stride Warping, Distance Matching) returned no text. These are strong references for "lower body aligns to velocity, upper body to facing" and stride scaling but are unverified here; check [the Animation Warping page](https://dev.epicgames.com/documentation/en-us/unreal-engine/animation-warping-in-unreal-engine) manually.
- No published numeric human hip internal and external rotation limits were collected. The commonly quoted range of about 30-45 deg is general knowledge, not verified this session.
- Hase & Stein's details (which stance phase triggers which strategy, step-length changes before the turn) were not accessible.

## Q3. What makes rapid direction changes (zig-zags, circling) look right

### Takeaway
Few sources give explicit procedural rules for zig-zags. The consistent themes:
- Slow down in proportion to the remaining turn rather than turning at a fixed rate.
- Land each foot already rotated toward the new heading.
- Let the head and chest anticipate.
- Plan footholds from the predicted trajectory, not the current velocity.
- Keep heading-change rates physically plausible. SS3D's 360 deg/s at 1.5 m/s implies a 0.24 m turn radius, which is a pivot on every step.

### Cited Findings
- The three.js locomotion system slows according to the turn still to be made, tightens the curve, has the head and chest anticipate, and lands feet pre-rotated or pivots on the toes — [three-procedural-locomotion](https://github.com/PabloMesquida/three-procedural-locomotion)
- Holden's demo runs the motion-matching search every 0.1 s and forces a search when the desired velocity or rotation change rate crosses a threshold (50.0), so rapid input changes trigger an immediate re-plan. The trajectory uses the spring's response to the new input, not a straight extrapolation — [Holden, controller.cpp](https://raw.githubusercontent.com/orangeduck/Motion-Matching/main/controller.cpp)
- Holden: too-high rotation responsiveness makes the character spin on the spot without improving positioning, so tune desired velocity and rotation responsiveness separately — [Holden, Code vs Data Driven Displacement](https://theorangeduck.com/page/code-vs-data-driven-displacement)
- Holden: velocity-limited adjustment corrects only while moving or turning fast, hiding sliding. Clamping bounds deviation but can feel "dragged" — [Holden, Code vs Data Driven Displacement](https://theorangeduck.com/page/code-vs-data-driven-displacement)
- Humans commit to a turn within one step and complete it by about 500-600 ms. The step turn (wide base) is preferred over the crossover spin turn (narrow base, less stable) — [Hase & Stein 1999](https://journals.physiology.org/doi/full/10.1152/jn.1999.81.6.2914)
- Larger turn amplitudes produce larger head-pelvis separation and later onset — [Appl. Sci. 2022](https://doi.org/10.3390/app12115474)

### Inferences
- **Turn radius check.** Path curvature is r = v / omega. At 1.5 m/s and 360 deg/s (6.28 rad/s), r = 0.24 m, shorter than one step, with a centripetal demand of v*omega = 9.4 m/s^2 (about 0.96 g, which would need a 44 deg lean). The 20% brake is a workaround for this.
  - Better: let the velocity-vector spring (Q1) set curvature, and cap lateral acceleration at a plausible value instead of capping heading rate.
  - Real walking turns of 90 deg finish in about 0.5-0.6 s (Hase & Stein), an average of about 150-180 deg/s. The spring's peak of about 170 deg/s for 90 deg (Q1) sits in that range.
- **Stride and frequency.** In a zig-zag, shorten the step length of the steps around each direction change and raise the cadence (shorter swing windows) rather than keeping the stride clock fixed. Slowing by the remaining turn (three.js) has the same effect.
  - A simple rule: step length scales with predicted speed at touchdown; swing duration = clamp(baseSwing x (1 - k x |turn angle| / 180 deg), min, base). The constants are tuning guesses.
  - Speed comes from the velocity spring, which already dips during sharp reversals.
- **Lean.** Tilt the body into the turn by atan(a_lat / g), using the spring's lateral acceleration (Holden's controller exposes acceleration a directly), scaled by about 0.3-0.6 for walking because humans also redirect via foot placement (a tuning guess). Add a forward and back pitch from longitudinal acceleration for starts and stops. Example: walking 1.5 m/s on a 1 m radius gives a_lat = 2.25 m/s^2, a full-physics lean of about 13 deg.
- **Crossover rule for zig-zags.** On each direction flip, prefer the open step with whichever foot is free on the new inside. If the next swing foot would have to cross the stance foot's line (the crossover case), either shorten that step and accept a small crossover, as in circling, or insert a quick re-plant.
  - In continuous circling, the outside foot naturally lands slightly crossed toward the circle centre and the inside foot shortens. This follows from planting at the predicted trajectory point plus or minus half the step width, rotated by the predicted heading, and does not need a special case.
- **Predictive footholds from the desired trajectory.** Sample the closed-form spring at each pending touchdown time. Re-plan the swing foot's target only while that swing is in its first part (for example, the first 60%), then lock it, to avoid late swerving.
  - Replan on a forced trigger when the input change rate is high (Holden's forced search, applied to footstep planning).

### Gaps
- No primary game-industry source with numeric stride-shortening or cadence rules for zig-zags was found. The rules above are synthesis.
- Biomechanics numbers for stride shortening before a turn (from Hase & Stein or similar) were not accessible.
- No source on circling foot-crossover geometry was retrieved.

## Q4. Multiplayer: replicating animated locomotion to remote clients

### Takeaway
- **Unreal's CMC:** the owner predicts locally and sends compact saved moves (acceleration and flags) to the server via unreliable RPCs. Simulated proxies receive only replicated movement (position, rotation, velocity, movement mode), run simplified simulation, and smooth toward it locally. The proxy animation is driven locally from that replicated velocity and movement state.
- **FishNet:** NetworkTransform offers an interpolation buffer, extrapolation (Pro), packing levels, tick send intervals and per-property change-only sending. Custom SyncTypes send only changed fields of a struct.
- **What SS3D should do:** replicate a tiny intent token plus a tick stamp alongside the transform, so remote bodies can run the same spring predictor and footstep planner as the owner.

### Cited Findings
**Unreal Character Movement Component (official docs)**
- **Roles:** Autonomous Proxy (the owning client, predicts and sends moves), Authority (the server, replays and verifies moves), Simulated Proxy (other clients, follow server data) — [Unreal: Understanding Networked Movement in the CMC](https://dev.epicgames.com/documentation/en-us/unreal-engine/understanding-networked-movement-in-the-character-movement-component-for-unreal-engine)
- **Saved moves:** each tick the client stores an `FSavedMove_Character`, combines similar moves to save bandwidth, and sends via unreliable RPC (the saved-move buffer resends lost movement). `CallServerMovePacked` packs multiple moves into `FCharacterNetworkMoveDataContainer`. The server simulates each move as it arrives, uses server timestamps to stop speed hacks, and corrects with `ClientAdjustPosition`, rate-limited by `ClientErrorUpdateRateLimit` and `MAXPOSITIONERRORSQUARED` — [same](https://dev.epicgames.com/documentation/en-us/unreal-engine/understanding-networked-movement-in-the-character-movement-component-for-unreal-engine)
- **Simulated proxies:** transforms are not replicated directly; `ReplicatedMovement` (`FRepMovement`) is used. `SimulatedTick` calls `SimulateMovement` then `SmoothClientPosition`. Simulated-move logic updates movement mode, landing state and velocity, which "ensures that the character can update its animation correctly". `ENetworkSmoothingMode` selects interpolation that hides the gap between render rate and network rate (example: a 240 Hz display with 30 Hz replication) — [same](https://dev.epicgames.com/documentation/en-us/unreal-engine/understanding-networked-movement-in-the-character-movement-component-for-unreal-engine)

**FishNet (official docs)**
- **NetworkTransform settings:**
  - Interpolation is the buffer length; larger values reduce jitter but show the object further in the past.
  - Extrapolation (Pro) predicts when data is late; low interpolation plus extrapolation gives responsive movement.
  - Packing is Unpacked, Packed Less or Packed (precision versus bandwidth).
  - Send Interval is in ticks: 1 means every tick if changed, 5 means at most every 5 ticks.
  - Teleport Threshold is a per-update distance that snaps instead of smoothing.
  - Client Authoritative lets the owner move it locally and sends to server and clients.
  - Synchronize position, rotation and scale individually; "only changed values will send". Axis snapping is optional.
  - Multiple NetworkTransforms can sit on child objects.

  — [FishNet docs: NetworkTransform](https://fish-networking.gitbook.io/docs/fishnet-building-blocks/components/network-transform)
- Adaptive interpolation grows the buffer with latency. Flat interpolation keeps it fixed and is "often used in competitive or reaction based games" and is needed for accurate collider rollback — [FishNet docs: NetworkTransform (manual)](https://fish-networking.gitbook.io/docs/manual/components/network-transform)
- **Custom SyncType:** for a container with many fields, a custom SyncType (extend `SyncBase`, implement `ICustomSync`) sends only changed parts instead of the whole value as a SyncVar would. Examples ship in the package's CustomSyncType demo — [FishNet docs: Custom SyncType](https://fish-networking.gitbook.io/docs/guides/features/network-communication/synchronizing/custom-synctype)
- FishNet has tick-smoother components (NetworkTickSmoother) for smoothing graphical objects; only the page's existence was confirmed, not its contents — [FishNet docs: NetworkTickSmoother](https://fish-networking.gitbook.io/docs/fishnet-building-blocks/components/utilities/tick-smoothers/networkticksmoother)

**Reconciliation and networking (Holden)**
- Clamping the animated character to within a max distance and angle of the simulation object bounds deviation, which "helps networking and collision detection". Demo values: 0.15 m, 90 deg — [Holden, Code vs Data Driven Displacement](https://theorangeduck.com/page/code-vs-data-driven-displacement); [controller.cpp](https://raw.githubusercontent.com/orangeduck/Motion-Matching/main/controller.cpp)

### Inferences
- **Remote bodies need intent, not just positions.** SS3D's planner predicts landing spots from the owner's intent, but remote observers only get interpolated transforms, so they must guess from the path curve. That guess always lags at direction changes, which is exactly where turns look rough. Unreal-style games drive proxy animation from replicated velocity and acceleration, so remote animation reacts to acceleration onset rather than to position change.
- **A compact intent token.** SS3D uses keyboard movement, so intent is discrete: 8 directions plus none (4 bits), walk/run/sneak (2 bits) and an optional facing or aim yaw (8 bits, 1.4 deg steps).
  - That is 1-2 bytes, changing only on key events.
  - Send it from the owner in the same tick stream as NetworkTransform (a ServerRpc that sets a SyncVar or a field of a small custom SyncType struct) with the owner's tick number.
  - Remote clients apply it at the matching tick of the interpolated timeline. Otherwise intent arrives "early", since transforms are displayed in the past by the interpolation buffer.
- **Run the same predictor remotely.** Remote clients run the identical spring predictor (Q1) seeded from the interpolated transform's velocity and acceleration plus the replicated intent. They then get the same predicted trajectory and footholds the owner sees, without replicating any foot data.
  - Small divergence is absorbed by Holden-style velocity-limited adjustment and clamping of the remote body to the replicated capsule (0.15 m / 90 deg starting values).
- **Use the interpolation buffer as a free short-horizon future.** A remote client rendering N ticks in the past already holds the next N ticks of real positions. The footstep planner can use those as ground truth for the start of the horizon and the intent-driven spring beyond it. With typical buffers (2-3 ticks at 20-60 Hz, about 50-150 ms) this covers only part of a step (about 0.5 s at walk), so intent is still needed.
- **What not to replicate:** per-foot targets, stride phase or pose weights. These are deterministic from (transform, intent, spring state) and would cost bandwidth across 20-60 characters.
  - If stride-phase drift between owner and observers matters, for example footstep sounds that must agree, send a 6-8 bit stride-phase sample occasionally (say, on each touchdown) to re-sync.
- **Bandwidth.** NetworkTransform with Packed position and yaw-only rotation at a send interval of 1-2 ticks, plus about 2 bytes of intent on change, is negligible next to the transform itself.

### Gaps
- No public technical write-ups were found for GTA Online, Fortnite or For Honor locomotion replication. For Honor is often described as using deterministic peer-to-peer simulation, but this was not verified here.
- Unverified recollection, worth checking in source: Unreal's CMC simulated-proxy smoothing defaults (`NetworkSimulatedSmoothLocationTime` about 0.1 s, `NetworkSimulatedSmoothRotationTime` about 0.05 s, `NetworkMaxSmoothUpdateDistance` and `NetworkNoSmoothUpdateDistance`). The docs page does not list them.
- Unverified recollection: Epic's Lyra sample replicates a quantised acceleration (`FLyraReplicatedAcceleration`: XY direction and magnitude as bytes plus Z) to simulated proxies specifically to drive locomotion animation, because stock `FRepMovement` lacks acceleration. Check `LyraCharacter.h`; if confirmed, it is a direct precedent for SS3D sending intent or acceleration compactly.
- FishNet-specific guidance on replicating animation state (NetworkAnimator details, recommended SyncVar packing for animation parameters) was not found in the docs fetched.
- FishNet's default NetworkTransform interpolation value and tick rate were not confirmed.
