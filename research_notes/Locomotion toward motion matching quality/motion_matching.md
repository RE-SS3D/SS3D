# Motion matching for humanoid locomotion (Unity 6 adoption brief)

Scope: how motion matching (MM) works, what makes it look good or bad, data needs, runtime cost, procedural layers on top, multiplayer, and the concrete Unity options as of late 2026. Target context: Unity 6000.3 URP, FishNet, open-source SS13-like game, walk 1.5 m/s and run 4 m/s, 20-60 humanoids on screen, an existing procedural gait system (footstep planner, two-bone IK, critically damped springs) over Mixamo blend trees.

Source quality note: the original GDC talks (Clavet 2016, Zadziuk 2016, Bollo 2018, Naughty Dog 2021) are behind GDC Vault or slide downloads I could not open. Their content below comes from secondary recaps (Game Developer, DualShockers) and is labelled as such. Daniel Holden's blog, the Ubisoft La Forge post, the Unreal docs, the GitHub repos and the 2025 Ponton et al. paper were read directly.

## 1. How classic motion matching works (features, search, transitions)

### Takeaway
MM replaces a hand-built state machine/blend tree with a nearest-neighbour search: every few frames, a small feature vector (foot positions and velocities, hip velocity, and 3 future trajectory positions and directions) built from the current pose and the desired future path is compared against the same features precomputed for every frame of a mocap database. The lowest-cost frame becomes the new playback point, and the jump is hidden with inertialization (decay the pose offset to zero) plus foot locking/IK.

### Cited Findings
**Origin and motivation**
- Game Developer's 2016 recap names Michael Büttner's 2015 talk as the first reference to MM in a AAA game. It covers Simon Clavet's (Ubisoft Montreal) For Honor talk, "Motion Matching For Realistic Animation in For Honor" (nucl.ai 2016, slides on GDC Vault). — [Game Developer: Most inspiring game animation tech talks of 2016](https://gamedeveloper.com/programming/most-inspiring-game-animation-tech-talks-of-2016)
- Clavet's GDC 2016 session is listed on GDC Vault as "Motion Matching and The Road to Next-Gen Animation". — [GDC Vault 1022985](https://www.gdcvault.com/play/1022985/Motion-Matching-and-The-Road)
- The problems MM was meant to solve: state machines get hard to edit, blend arrays need look-alike clips ("Brangelina" problem), and clips must be cut into arbitrary start and loop segments ("It's sad to ask an animator where the start animation ends and where the loop begins"). — [Game Developer recap](https://gamedeveloper.com/programming/most-inspiring-game-animation-tech-talks-of-2016)
- MM descends from motion graphs (fixed branch points that get denser as responsiveness demands more) and motion fields (any frame can connect to any frame). — [Game Developer recap](https://gamedeveloper.com/programming/most-inspiring-game-animation-tech-talks-of-2016)

**Clavet / For Honor (via the Game Developer recap)**
- Three matching terms: pose (current pose vs. the candidate frame's pose), velocity, and trajectory (predicted future path vs. where the clip would take the character from that frame). — [Game Developer recap](https://gamedeveloper.com/programming/most-inspiring-game-animation-tech-talks-of-2016)
- "Trick 1": pose-match only a few bones, mostly foot positions and velocities. For Honor also matched the weapon position. — [Game Developer recap](https://gamedeveloper.com/programming/most-inspiring-game-animation-tech-talks-of-2016)
- "Trick 2": always keep an array of desired future positions. World biases such as walls or narrow winding paths are fed into that prediction, so MM picks planted turns around walls. — [Game Developer recap](https://gamedeveloper.com/programming/most-inspiring-game-animation-tech-talks-of-2016)
- The cost has three weighted goals: responsiveness (follow the desired trajectory), fluidity (match current velocity) and smoothness (match current pose). More trajectory weight makes it more responsive. More pose/velocity weight gives smoother blends. Designers tune these with a few numbers. — [Game Developer recap](https://gamedeveloper.com/programming/most-inspiring-game-animation-tech-talks-of-2016)
- "Trick 3": a kd-tree speeds up the search, turning the cost into a distance function. "Trick 4": GPU selection was considered but not done because the GPU was saturated. — [Game Developer recap](https://gamedeveloper.com/programming/most-inspiring-game-animation-tech-talks-of-2016)
- Clavet's closing vision was to mark up mocap directly with the controller inputs that should trigger the moves. — [Game Developer recap](https://gamedeveloper.com/programming/most-inspiring-game-animation-tech-talks-of-2016)

**Holden / Ubisoft La Forge canonical feature set**
- The basic MM features are feet positions and velocities, hip velocity, and a few future trajectory position and direction samples. Every frame's feature vector is stacked into one matrix, the "matching features database". The search runs "every few frames" and compares the query against every entry. A clip switch causes a pose discontinuity, which is smoothed by a short cross-fade or inertialization and then polished by foot locking and IK. — [Ubisoft La Forge: Introducing Learned Motion Matching](https://www.ubisoft.com/en-us/studio/laforge/news/6xXL85Q3bF2vEj76xmnmIu/introducing-learned-motion-matching)
- In Learned MM, transitions happen "roughly 5 times per second". — [Ubisoft La Forge](https://www.ubisoft.com/en-us/studio/laforge/news/6xXL85Q3bF2vEj76xmnmIu/introducing-learned-motion-matching)
- A concrete version of that set (Ponton et al. 2025, Unity) has 27 dimensions: feet and hip linear velocities (9), feet positions (6), and 2D future positions (6) and directions (6) at 20, 40 and 60 frames ahead (60 Hz, so 0.33/0.67/1.0 s). The search runs every 10 frames at 60 Hz. Every pose change is inertialized. — [Ponton et al., Environment-aware Motion Matching (arXiv 2510.22632)](https://arxiv.org/html/2510.22632v1)
- Holden's demo uses the simulation object's future trajectory, expressed relative to the character's current position and rotation, so the search picks animation that "brings us back in sync with the simulation object's movement." — [Holden: Code vs Data Driven Displacement](https://theorangeduck.com/page/code-vs-data-driven-displacement)

**O3DE implementation (a well-documented engine-level reference)**
- Features are joint positions, joint velocities and root trajectory (history plus future), all stored relative to the root so matching does not depend on world position or heading. Example trajectory: 4 past samples over 0.7 s and 6 future samples over 1.2 s. Past samples encode acceleration/deceleration, turning and strafing. The suggested starting schema is root trajectory plus left/right foot positions and velocities. The default schema has 59 features. — [O3DE: Motion Matching blog](https://docs.o3de.org/blog/posts/blog-motionmatching/)
- The current clip advances on most ticks. The search runs "a few times per second" (about 5/s as an example). A KD-tree broad phase returns candidates, and a narrow phase sums the per-feature costs. A transition starts only if the best match is not already close to the current playback frame. — [O3DE blog](https://docs.o3de.org/blog/posts/blog-motionmatching/)

**Unreal Pose Search knobs (generalizable concepts)**
- Channels: trajectory (positive offsets = future, negative = past), pose (for example `foot_l`/`foot_r` position, velocity, rotation, phase) and heading. Each channel adds query cost. Example weights: trajectory 3.0 vs. pose 1.0. Weights are auto-normalized unless the preprocessor is None. — [UE docs: Motion Matching](https://dev.epicgames.com/documentation/en-us/unreal-engine/motion-matching-in-unreal-engine)
- Anti-jitter and stickiness controls: Search Throttle Time (how often to search), Continuing Pose Cost Bias (negative values keep the current segment playing longer), Looping Cost Bias, Pose Jump Threshold Time (block jumps to nearby times in the same clip), and Pose Reselect History (block recently picked poses). — [UE docs](https://dev.epicgames.com/documentation/en-us/unreal-engine/motion-matching-in-unreal-engine)

**Inertialization (transition handling)**
- David Bollo's GDC 2018 talk "Inertialization: High-Performance Animation Transitions in Gears of War" covers the math for vectors and quaternions. — [GDC Vault 1025165](https://gdcvault.com/play/1025165/Inertialization-High-Performance-Animation-Transitions)
- Per Bollo's SIGGRAPH 2017 talk, a traditional blended transition costs about 30 µs (20 µs evaluating the source animation plus 10 µs for the blend), and the new method cut total cost by 60%. Gears of War 4 dropped blended transitions and handled them as an animation post-process. (Read through a search-result summary of the PDF.) — [Bollo, High Performance Animation in Gears of War 4 (SIGGRAPH 2017)](https://history.siggraph.org/wp-content/uploads/2022/09/2017-Talks-Bollo_High-Performance-Animation-in-Gears-of-War-4.pdf)
- Holden's spring-based inertialization: at the switch, record an offset (current value + existing offset − new animation's value) for position and velocity, then decay it each frame with the decay-only exact critically damped spring. Output = incoming animation + decayed offset. Only one animation is evaluated, so it is cheaper than a cross-fade. A spring has no fixed blend time and can overshoot, unlike Bollo's polynomial with a fixed blend time. — [Holden: Spring-It-On (spring roll call)](https://theorangeduck.com/page/spring-roll-call)
- Exact spring formulas: y = 2·ln2/halflife, e = exp(−y·dt), x' = c + e·(j0 + j1·dt). They are stable for any dt and halflife and branch-free. When many springs share a halflife and dt, y and e can be precomputed. — [Holden: Spring-It-On](https://theorangeduck.com/page/spring-roll-call)

**The Last of Us Part II**
- Naughty Dog presented "Motion Matching in The Last of Us Part II" at GDC 2021 (Michal Mach, Lead Animator, and Maksym Zhuravlov, Principal Gameplay Animator). They describe adopting the then-experimental MM as "a leap of faith". Slides are downloadable from their blog. — [Naughty Dog at GDC 2021](https://naughtydog.com/blog/naughty_dog_at_gdc_2021); [GDC Vault 1027118](https://gdcvault.com/play/1027118/Motion-Matching-in-The-Last)
- Co-director Anthony Newman named MM a key new addition and an "incredible next-gen leap". — [GamingBolt](https://gamingbolt.com/the-last-of-us-part-2s-new-motion-mapping-technique-provides-incredible-next-gen-leap-in-animations); [GameSpot](https://www.gamespot.com/articles/the-last-of-us-part-2-has-a-cool-improvement-you-might-/1100-6470118/)

### Inferences
- A minimal production-proven query is about 27 floats: 2 feet × (pos+vel), hip vel, and 3 future samples × (2D pos + 2D dir). This is small enough that a brute-force or BVH/KD search over tens of thousands of frames is cheap (see Q6).
- Search frequency of 5-10 Hz (every 6-12 frames at 60 Hz) appears in every reference (La Forge "every few frames", O3DE ~5/s, Ponton every 10 frames). Searching every frame is not the norm and invites pose flicker without a continuing-pose bias.
- The project already uses critically damped springs, so Holden's exact-spring inertialization and trajectory prediction (Q5) would drop in naturally.

### Gaps
- I could not open Clavet's slides, the Zadziuk talk or the TLOU2 slides. TLOU2's feature set, search rate, data volume and NPC usage are unverified. For Honor's exact search frequency and KD-tree dimensionality are not in the recap.
- The search results conflicted on talk attribution. Some coverage credits Kristjan Zadziuk (Ubisoft Toronto) with a GDC 2016 MM panel, while GDC Vault 1022985 is Clavet's. They appear to be separate 2016 talks. The exact Zadziuk title the assignment cites was not verified.

## 2. Data needs: how much and what kind of locomotion data

### Takeaway
MM is only as good as its coverage. Every motion the controller can ask for (start, stop, plant-and-turn, 90/180 pivot, circle, zig-zag, strafe, speed change) must exist as continuous mocap containing the transitions themselves, usually captured with structured "dance cards". Working setups range from a few minutes (hobby/MxM minimum) to about 28-50 minutes (Ponton research DB) and hundreds of MB to GB in AAA. A Mixamo-style pack of short, separately cut loops/starts/stops lacks the transitions MM needs. It would mostly give inertialized switching between loops, with pivots and zig-zags still left to procedural warping.

### Cited Findings
- **Dance cards:** Zadziuk's first test was a free-form session with "10-15 minutes worth of untouched data" in one file. The team then split dance cards into phases: starts and stops, turns, accelerations, decelerations, speed transitions, and "snaking". — [DualShockers: Ubisoft introduces Motion Matching](https://www.dualshockers.com/ubisoft-introduces-motion-matching-the-first-step-to-next-gen-animation/)
- Dance cards (Zadziuk et al., GDC 2016) define actor paths so a session captures the full range of motion while limiting redundancy. O3DE recommends covering slow and fast walks and runs, narrow and wide turns, and acceleration/deceleration. — [O3DE blog](https://docs.o3de.org/blog/posts/blog-motionmatching/)
- **Holden's demo data:** a long walking take and a long running take (dance-card style) from the Ubisoft La Forge dataset. He sped the mocap up about 10% and mirrored it to widen coverage. Measured data speeds: run forward just over 4 m/s, strafe just under 3 m/s, backward about 2 m/s; walk forward about 1.75 m/s, sideways about 1.5 m/s, backward about 1.25 m/s. — [Holden: Code vs Data Driven Displacement](https://theorangeduck.com/page/code-vs-data-driven-displacement)
- Holden's procedural simulation bone (spine projected to the ground, Savitzky-Golay smoothed, yaw from hip forward) "will often not produce good results if you apply it to looping animations". It works best on long takes that start and end standing. — [Holden: Code vs Data Driven Displacement](https://theorangeduck.com/page/code-vs-data-driven-displacement)
- **LAFAN1 license:** the animation database is "Creative Commons Attribution-NonCommercial-NoDerivatives 4.0", unlike the MIT code. — [orangeduck/Motion-Matching](https://github.com/orangeduck/Motion-Matching)
- **Research-scale DB (Unity):** the released databases total 184,553 poses (about 50 min). The stress-test DB has 101,026 poses (about 28 min at 60 Hz). One actor in an Xsens Awinda suit. Building a new DB takes about two hours including capture and import. Memory is about 50 MB uncompressed (poses + features). — [Ponton et al. 2025](https://arxiv.org/html/2510.22632v1)
- **AAA scale:** a AAA production can reach "many hundreds of megabytes, possibly gigabytes" of MM data. The La Forge large experiment (47 added joints, about 30 added locomotion styles) was about 590 MB. — [Ubisoft La Forge](https://www.ubisoft.com/en-us/studio/laforge/news/6xXL85Q3bF2vEj76xmnmIu/introducing-learned-motion-matching)
- **Unreal's sample:** the Game Animation Sample shipped with over 500 AAA-quality animations, and UE 5.7 added 400 more. — [Rookies / Epic GASP coverage](https://www.therookies.co/blog/headlines/unreal-engines-game-animation-sample-project); [Creative Bloq](https://www.creativebloq.com/3d/video-game-design/animate-like-gears-of-war-e-day-with-these-500-free-unreal-engine-character-animations)
- **MxM community-fork guidance:** minimum 10-15 clips (about 30 s of unique motion); recommended 30-50 clips (2-5 min of mocap); "professional" 100+ clips (10+ min); "10 high-quality, varied clips beat 50 similar ones." These docs were rewritten by the fork maintainers, so treat the numbers as rough guidance. — [MxM docs FAQ (Frost-Blade fork)](https://motion-matching-for-unity.readthedocs.io/en/latest/faq/)
- Unreal requires root motion in MM locomotion clips. It supports a Mirror Data Table for mirroring and notify states (Exclude From Database, Block Transition, Motion Matched Branch In) to curate data. — [UE docs: Motion Matching](https://dev.epicgames.com/documentation/en-us/unreal-engine/motion-matching-in-unreal-engine)
- Weights cannot fix data mismatches: "if the character moves at 5 m/s but the clips average 4 m/s, weights alone may not produce good selections." — [UE docs](https://dev.epicgames.com/documentation/en-us/unreal-engine/motion-matching-in-unreal-engine)
- Data gaps show up as high match cost, and visual glitches line up with high-cost frames. The fix is to re-record or add clips. Over-represented motion types cause ambiguity. Feature histograms and PCA scatter plots reveal coverage holes. — [O3DE blog](https://docs.o3de.org/blog/posts/blog-motionmatching/)
- **Mixamo:** a practitioner (anecdotal) argues Mixamo is a poor fit because MM needs continuous mocap. They stitched clips scraped from mocap sites into one continuous animation. — [Roblox DevForum: Motion Matching?](https://devforum.roblox.com/t/motion-matching/3077791)
- A vendor blog reports Adobe's terms have prohibited using Mixamo content for machine learning since June 2021, and says Mixamo motions have artifacts such as ground penetration, floating feet and missing contacts. Plain MM is a lookup, not ML, but Learned MM would be training. — [Kinetix blog](https://kinetix.tech/blog/motion-retargeting-building-better-training-data)

### Inferences
- The project's speeds (walk 1.5 m/s, run 4 m/s) fall inside LAFAN-like mocap ranges (Holden: walk ~1.75, run ~4 m/s), so typical locomotion mocap would need little retiming.
- What a Mixamo pack can do under MM: steady-state loops at a few speeds and angles plus discrete starts and stops give a database where MM mostly chooses which loop to be in and inertializes between them. That improves on cross-fades but does not create plant-and-turn pivots, 180s or zig-zag weight shifts, which are exactly what the owner finds rough. Those would still come from procedural layers (orientation warping, foot locking, lean). Mixamo also offers an "in place" option per clip; MM wants the root-motion versions (inference from UE's root-motion requirement).
- A minimal good locomotion DB for this game is probably 5-15 minutes of continuous dance-card mocap per gait set (walk, run, possibly a carry/injured variant). It should be mirrored and cover: idle to start in 8 directions, stops from walk and run, 45/90/135/180 plant turns, circles of 2-3 radii both ways, zig-zags, speed ramps, and strafes if the camera mode needs them. The figure is synthesized from the Zadziuk categories, the MxM tiers and Ponton's 28-50 min; it is not a sourced number.
- Licensing is a real blocker for an open-source repo. LAFAN1 is NC-ND, which bars shipping derivatives such as retargeted or trimmed clips, so it suits prototyping only. The game would need self-captured mocap (Ponton shows a cheap inertial suit is enough for a research-grade DB) or permissively licensed data.

### Gaps
- No verified list of permissively licensed (CC0/CC-BY) locomotion mocap suitable for MM. CMU mocap, 100STYLE and the Bandai Namco dataset are candidates to check, but their licenses were not verified here.
- I did not verify whether Mixamo's terms allow redistributing raw animation files in a public repository. This matters for an open-source game whether or not MM is adopted.
- Published minimum-data numbers from AAA studios (minutes per gait) were not found.

## 3. Unreal Engine 5 Motion Matching / Pose Search and the Game Animation Sample (GASP)

### Takeaway
UE5 productized MM as Pose Search: schemas define feature channels, databases hold clips, choosers pick which databases to search by gameplay state, and a blend stack with inertial blending handles transitions. GASP shows the full stack needed for AAA feel. Raw MM is never shown alone; it sits under orientation warping, steering toward predicted facing, an "offset root" that lets the mesh deviate from the capsule, leg IK, and an additive lean driven by acceleration. Multiplayer is its weak spot, with community reports of remote jitter.

### Cited Findings
- **Assets:** Pose Search Schema (channels, sample rate, normalization: None / Normalize / Normalize Only by Deviation, permutations) and Pose Search Database (sequences, composites, blendspaces). Normalization Sets let walk and run databases be compared and swapped at runtime. — [UE docs: Motion Matching](https://dev.epicgames.com/documentation/en-us/unreal-engine/motion-matching-in-unreal-engine)
- **Search acceleration:** brute force; PCAKDTree (projects to the top N principal components, builds a KD-tree, prunes near-duplicate poses, and fully evaluates KNN candidates; results are approximate); VPTree (experimental, not recommended for production). — [UE docs](https://dev.epicgames.com/documentation/en-us/unreal-engine/motion-matching-in-unreal-engine)
- **Blending:** blend time/profile, "Use Inertial Blend", and a blend stack with Max Active Blends. If Store Blended Pose is disabled, overflow blends are discarded and can pop. "Animation Warping can be layered on top to cover gaps in animation coverage." — [UE docs](https://dev.epicgames.com/documentation/en-us/unreal-engine/motion-matching-in-unreal-engine)
- **Trajectory:** the trajectory channel reads a Character Trajectory component. A Pose History node (Generate Trajectory enabled) feeds the MM node. — [UE docs](https://dev.epicgames.com/documentation/en-us/unreal-engine/motion-matching-in-unreal-engine)
- **GASP structure:** a chooser table (`CHT_PoseSearchDatabases`) passes an array of databases to the MM node, so walk databases are searched only while walk input is active. Interrupt mode forces a blend into the new database on core state changes; otherwise MM "can stick in idle or in a cycle". Blend time varies by previous/current state (`Get_MMBlendTime`). Pivot databases force `IsStarting` false so starts cannot interrupt pivots. — [UE docs: Game Animation Sample Project](https://dev.epicgames.com/documentation/unreal-engine/game-animation-sample-project-in-unreal-engine?lang=en-US)
- **GASP gameplay logic:** strafe pivots trigger at a 45-degree threshold. Turn-in-place triggers at more than 50 degrees of root/capsule difference while aiming. Steering is enabled only while moving or airborne, so idle poses do not slide, and it targets the predicted facing (`GetDesiredFacing`) rather than actor rotation so the character does not lag. Lean is an additive blendspace driven by relative acceleration normalized to −1..1 against the movement component's max braking/acceleration. Orientation warping and steering run in the blend stack. Simple Leg IK pins feet to IK foot bones after warping. — [UE docs: GASP](https://dev.epicgames.com/documentation/unreal-engine/game-animation-sample-project-in-unreal-engine?lang=en-US)
- **Offset root (experimental):** keeps "the mesh more planted when capsule movement and animation data do not match". The root may deviate within a fixed radius, with a faster halflife when stopped and a smoother one when moving. In rotation Accumulate mode, root motion and steering control rotation. Known issue: "Translation offset has no collision checks, so it can clip into geometry." — [UE docs: GASP](https://dev.epicgames.com/documentation/unreal-engine/game-animation-sample-project-in-unreal-engine?lang=en-US)
- GASP exposes a "Database LOD" control to compare dense and sparse data. — [UE docs: GASP](https://dev.epicgames.com/documentation/unreal-engine/game-animation-sample-project-in-unreal-engine?lang=en-US)
- **Versions:** UE 5.7 refreshed the sample with the Mover plugin, which supports rollback networking via the Network Prediction Plugin or Chaos Networked Physics. Epic intends Mover to eventually replace the Character Movement Component. UE 5.8 extends pose search across multiple skeletal meshes via Pose Search Interaction Assets. — [Rookies: GASP updated for 5.8](https://www.therookies.co/blog/headlines/unreal-engines-game-animation-sample-project); [Epic tech blog 5.7 (search summary, page 403'd)](https://www.unrealengine.com/tech-blog/explore-the-updates-to-the-game-animation-sample-project-in-ue-5-7)
- **Pose warping nodes:** Orientation Warping rotates the leg IK bones to align with the locomotion direction from root motion. A distributed alpha splits rotation between body and IK feet, and a flip threshold (default 90°) inverts direction past that angle. Stride Warping scales foot spacing to match speed (Stride Scale; minimum speed threshold), can clamp IK using FK limits to avoid over-extension, can compensate with thigh rotation to keep leg shape, and pulls the pelvis down during extension. Both use a "Graph" mode needing root-motion sequences. — [UE docs: Pose Warping](https://dev.epicgames.com/documentation/unreal-engine/pose-warping-in-unreal-engine); [FAnimNode_StrideWarping API](https://dev.epicgames.com/documentation/unreal-engine/API/Plugins/AnimationWarpingRuntime/FAnimNode_StrideWarping)
- Earlier precedent: Laurent Delayen's Paragon talk (nucl.ai 2016) covered sync markers, reverse root motion, and stride and slope warping. — [Game Developer recap](https://gamedeveloper.com/programming/most-inspiring-game-animation-tech-talks-of-2016)

### Inferences
- Lessons that transfer to Unity:
  1. Partition the DB by gameplay state and search only the relevant subset (chooser), rather than one global DB with tags only.
  2. Force a re-search or interrupt on state changes.
  3. Use cost biases against flicker (continuing-pose bias, reselect history, same-clip jump threshold).
  4. Layer orientation warping, steering to predicted facing, a bounded root offset, leg IK and acceleration-driven lean on top. Raw MM is not the final pose in Epic's own showcase.
- "Animation Warping can be layered on top to cover gaps in animation coverage" is the official admission that procedural correction remains necessary even with 500-900 clips.

### Gaps
- Epic's docs don't give GASP's trajectory horizon, sample counts, blend times, offset-root radius or performance numbers. The 5.7 blog returned HTTP 403.
- No official Epic guidance on replicating MM characters was found (see Q7).

## 4. Unity options as of late 2026 (status, license, Unity 6, Burst/Jobs, humanoid)

### Takeaway
Two realistic open-source routes exist. (a) MxM (Kenneth Claassen), formerly a paid Asset Store product, now free and MIT-licensed in a community fork tested on Unity 6. It is feature-rich, uses Burst/Jobs, and supports Humanoid and Generic rigs, but the original author has stopped updating it. (b) JLPM22/MotionMatching (José Luis Pontón), MIT, Unity 6+, research-grade and actively developed through 2025 (SIGGRAPH Asia 2025), Burst-based, but labelled work-in-progress. Unity's own Kinematica is dead (last release 0.8.0-preview, July 2020). Building a minimal in-house MM on Burst is also tractable given the small feature vectors.

### Cited Findings
**MxM (Motion Matching for Unity)**
- Kenneth Claassen (Vault Break Studios) created MxM and made it free: "As I have decided to leave the game industry entirely I am making MxM free." He also states "no support can be provided and I will likely not be updating the package further." — [Frost-Blade-Studios/Motion-Matching-for-Unity](https://github.com/Frost-Blade-Studios/Motion-Matching-for-Unity)
- The maintained fork, Frost-Blade-Studios/Motion-Matching-for-Unity, is MIT-licensed ("free to use in personal and commercial projects") and forked from Animation-Uprising/Motion-Matching-for-Unity. It lists Unity 2020.3 LTS minimum (2022.3 recommended), a "Unity 2022+" badge, and Unity 6 as tested. At the time of the fetch it had 82 commits, 68 stars, 1 open issue and 2 PRs. It installs via git URL. — [Frost-Blade fork](https://github.com/Frost-Blade-Studios/Motion-Matching-for-Unity); [MxM docs](https://motion-matching-for-unity.readthedocs.io)
- MxM requires Burst and the Jobs system (parallel pose search). It supports Humanoid and Generic rigs; Humanoid eases retargeting and some IK features require it. It runs alongside an Animator ("MxM will override Animator playback"), and an Animator or Timeline can take over by toggling the MxMAnimator. Root motion must be baked in clips. Physics movers (CharacterController/Rigidbody) can cause sliding. IK is applied via `OnAnimatorIK()` after MxM. There is no built-in LOD and no networking guidance. — [MxM FAQ](https://motion-matching-for-unity.readthedocs.io/en/latest/faq/)
- The original MxM bug tracker was github.com/Avindr/MxM-IssueTracking. — [MxM user manual (search result)](https://motion-matching-for-unity.readthedocs.io/en/latest/user-manual/)
- An Xsens customer case describes Claassen's tools as among the few public MM tools. — [Xsens case study](https://www.xsens.com/resources/cases/transforming-game-characters-with-motion-matching-for-unity)

**JLPM22/MotionMatching**
- An open-source Unity MM package from Pontón's master's thesis (UPC, 2022), described as "work-in-progress". MIT license. Unity 6 or later ("other versions untested"); samples use URP. Installs via git URL. Features: trajectory generation through a character controller that also limits drift between simulated and animated character, plus inertialization blending and foot locking toggled on the MotionMatchingController. Mocap is stored as BVH-derived `.txt` files. Databases (MMData) are generated into StreamingAssets. Stats: 614 stars, 57 forks, 239 commits. — [GitHub JLPM22/MotionMatching](https://github.com/JLPM22/MotionMatching)
- Docs (dated 2025-10-26) include sections on Unity Animator integration, tags, custom trajectory features, environment features, custom search, and samples (third person, path, splines, Unity animation blending). — [MotionMatching docs](https://joseluisponton.com/motionmatching-docs/)
- The associated paper, "Environment-aware Motion Matching" (SIGGRAPH Asia 2025 / ACM TOG), is implemented in Unity with data-oriented design and Burst, and uses a BVH for query-only search. — [Ponton et al. 2025](https://arxiv.org/html/2510.22632v1)
- Downstream work includes an IEEE VR 2024 paper on collision feedback in crowds. — [GitHub JLPM22/MotionMatching](https://github.com/JLPM22/MotionMatching)

**Kinematica (Unity)**
- Announced at Unite Berlin 2018 as an experimental Unity Labs package "built around the concept of Motion Matching". It only ever had preview versions (0.4-0.8), with warnings that they "might not be safe to use in production". — [Unity blog](https://blog.unity.com/es/technology/announcing-kinematica-animation-meets-machine-learning); [Kinematica 0.8 docs](https://docs.unity3d.com/Packages/com.unity.kinematica@0.8/manual/Overview.html)
- Last changelog entry: 0.8.0-preview, July 31, 2020. — [needle-mirror Kinematica CHANGELOG](https://github.com/needle-mirror/com.unity.kinematica/blob/master/CHANGELOG.md)
- A Unity representative said there was no update because the team was focusing on DOTS Animation (from a search summary of the Unite Now thread). A 2021 community thread "What happened to Kinematica?" contains no official statement. — [Unite Now Kinematica thread](https://discussions.unity.com/t/unite-now-kinematica-democratizing-motion-matching-for-character-animation/788112); [What happened to Kinematica?](https://discussions.unity.com/t/what-happened-to-kinematica/862682)
- Third-party sources describe it as deprecated or archived and usable only in Unity 2021.x and earlier. The KinematicaX fork was archived on Dec 29, 2023. — [Mocap Online guide](https://mocaponline.com/blogs/mocap-news/motion-matching-games-guide); [nixon-voxell/UnityKinematicaX](https://github.com/nixon-voxell/UnityKinematicaX/blob/master/package.json)

**Others found (not evaluated)**
- Other Unity MM repositories: unitycoder/MotionMatchingUnity, unitycoder/MotionMatchingByDreaw, mcsantiago/Unity_MotionMatching, learnMoreCode/MotionMatching. — [search results: unitycoder](https://github.com/unitycoder/MotionMatchingUnity); [mcsantiago](https://github.com/mcsantiago/Unity_MotionMatching)
- Holden's reference C++ implementation (raylib) of MM and Learned MM is MIT-licensed code with NC-ND data. It is a clean algorithm reference to port. — [orangeduck/Motion-Matching](https://github.com/orangeduck/Motion-Matching)

### Inferences
- **Licensing for an open-source game:** MxM (Frost-Blade fork, MIT), JLPM22 (MIT) and Holden's code (MIT) are all compatible. The data is the licensing problem, not the code.
- **MxM fit:** most "product-like" (trajectory generator, Animator coexistence, Humanoid, Burst/Jobs). The risks are an abandoned original author, a small fork community, and Animator-override semantics that may fight the project's existing Animator layers and IK. Its fork docs look recently regenerated, so verify claims in code.
- **JLPM22 fit:** cleanest modern codebase on Unity 6 + Burst with active research use, a character-controller-driven trajectory with drift limiting, inertialization and foot locking. The risk is WIP status; its BVH-centric pipeline needs verification against Humanoid/FBX clips.
- **In-house option:** the core (feature extraction, normalized brute-force or AABB/BVH search in Burst, spring trajectory prediction, inertialization over a Playables or Animation Jobs graph) is a few thousand lines. Holden's MIT code is the reference. It would integrate with the project's existing springs and two-bone IK and avoid a large third-party dependency.
- Kinematica should be ruled out.

### Gaps
- Not verified: the exact license text of the original Animation-Uprising MxM repo and its NOTICE.md; whether MxM uses Playables internally; MxM's last commit date.
- Not verified: whether JLPM22 imports Unity Humanoid FBX clips (Mixamo) or needs BVH, and whether it supports retargeting to Humanoid avatars. Its docs mention "Unity Animator integration" but the detail page was not read.
- Kinematica's own license and whether it still resolves in the Unity 6 package registry were not checked.
- No 2025-2026 commercial Unity MM asset was identified (none surfaced in searches).

## 5. Responsiveness vs. quality: desired trajectory, simulation vs. root motion

### Takeaway
Standard practice keeps a code-driven simulation object (capsule) that responds instantly to input via a critically damped spring on velocity. Its closed-form future positions and facings are the "desired trajectory" fed to MM. The animated character is then reconciled to the simulation, not snapped to it, via velocity-limited adjustment plus hard clamping of position and angle deviation (Holden), or Unreal's bounded "offset root". The leftover error is hidden with warping and foot IK, not by time-scaling clips.

### Cited Findings
- **Spring character controller:** desired velocity from input is the spring's goal, the spring state is the character's velocity, and the spring's velocity is acceleration. Future positions come from a closed-form integral, so samples at i·dt need no stepping, assuming desired velocity is constant over the horizon. Rotation uses a quaternion spring. — [Holden: Spring-It-On](https://theorangeduck.com/page/spring-roll-call)
- Input maps to a desired world-space velocity with separate forward, sideways and backward speeds. Desired velocity and desired rotation have separate responsiveness controls. Setting rotation responsiveness too high makes the character "spin on the spot". — [Holden: Code vs Data Driven Displacement](https://theorangeduck.com/page/code-vs-data-driven-displacement)
- **Reconciliation options:** do nothing (drift, wall clipping); synchronization (snap one to the other: foot sliding/floatiness, or sluggish feel if sim follows animation); adjustment (damp character toward sim with a halflife: foot sliding when standing or plant-turning); velocity-limited adjustment (cap correction at a ratio of speed×dt, example ratio 0.5); clamping (hard max distance and max angle: predictable bounds but can feel "dragged along"). The demo combines velocity-limited adjustment with clamping. Rotation is usually adjusted more slowly than position. Clamping's bounded deviation matters "for networking and collision". — [Holden: Code vs Data Driven Displacement](https://theorangeduck.com/page/code-vs-data-driven-displacement)
- Clavet: when the selected clip misses the requested position or orientation, warp the trajectory over time. Stay "far away from time-scaling animations since this rarely looks good"; instead slide the character across the error, optionally with foot IK. — [Game Developer recap](https://gamedeveloper.com/programming/most-inspiring-game-animation-tech-talks-of-2016)
- O3DE's trajectory: an exponential curve starting at the character's position along its facing, bending toward the joystick target. — [O3DE blog](https://docs.o3de.org/blog/posts/blog-motionmatching/)
- GASP steers toward predicted facing and gates steering to moving or airborne states. It uses offset root to let the mesh deviate within a radius from the capsule, with no collision checks. — [UE docs: GASP](https://dev.epicgames.com/documentation/unreal-engine/game-animation-sample-project-in-unreal-engine?lang=en-US)
- JLPM22's character controller generates the trajectory and limits how far the simulated character can drift from the animated one. — [GitHub JLPM22/MotionMatching](https://github.com/JLPM22/MotionMatching)
- MxM bakes root motion into clips and warns that physics-driven movement can cause sliding. — [MxM FAQ](https://motion-matching-for-unity.readthedocs.io/en/latest/faq/)
- Unreal Pose Search requires root-motion clips. — [UE docs](https://dev.epicgames.com/documentation/en-us/unreal-engine/motion-matching-in-unreal-engine)
- To make the simulation match the data, Holden checked that the controller's trajectory, velocity, acceleration and angular-velocity distributions largely overlap the data's. He also suggests editing data to suit the sim and labelling data regions with the desired displacement behaviour. — [Holden: Code vs Data Driven Displacement](https://theorangeduck.com/page/code-vs-data-driven-displacement)

### Inferences
- The project's existing architecture (code-driven movement with critically damped springs) is exactly the simulation-driven half of Holden's model. MM would add a predicted trajectory from those springs (3 samples at 0.33/0.67/1.0 s) and a reconciliation step (velocity-limited adjustment + clamp) between the networked capsule and the visual root. Gameplay movement stays authoritative and unaffected, which suits FishNet's server-authoritative movement.
- Tuning the spring halflives so the sim's acceleration and turn rates fall within the mocap's ranges is as important as the MM search itself. Holden's distribution check is a cheap, concrete validation step.

### Gaps
- No published halflife values or prediction horizons from shipped games were found. Holden gives none; Ponton uses 20/40/60 frames.

## 6. Runtime cost per character, many characters, LOD

### Takeaway
A basic MM search with a 27-D feature vector over about 100k poses costs about 0.22 ms per search on one thread with Burst and a BVH (Ponton 2025). At one search every 10 frames, search costs about 0.02 ms/frame/character amortized, before pose sampling, inertialization and IK. 20-60 characters is feasible in Unity if searches are staggered across frames, run in Burst jobs, and scaled down with distance (lower search rate, smaller DB, or fallback to a blend tree). Memory scales linearly with data (about 50 MB for 50 min in Ponton's Unity DB). Learned MM trades that for constant CPU and about 17 MB.

### Cited Findings
- **Ponton 2025 (Unity, Burst, single thread, i7-12700K):** standard MM baseline 0.22 ± 0.05 ms per search with searches every 10 frames at 60 Hz, on a 101,026-pose DB. Their environment-aware method costs 0.80 ms. A linear-search variant of their method costs 9.50 ms. Cost grows with poses and obstacles, scales linearly with agent count, and variance grows with DB size ("can threaten the frame budget"). Time-budgeted search is proposed as future work. — [Ponton et al. 2025](https://arxiv.org/html/2510.22632v1)
- Their search uses coarse-to-fine strides (minimum 8 frames), early rejection once a partial cost exceeds the best, contiguous arrays for SIMD, and a BVH for query-only search, which "scales logarithmically" with DB size. — [Ponton et al. 2025](https://arxiv.org/html/2510.22632v1)
- **Memory:** O3DE's 1 hour at 30 Hz = 108,000 frames is about 6.4M feature values, about 24.3 MB with the 59-feature schema. — [O3DE blog](https://docs.o3de.org/blog/posts/blog-motionmatching/)
- Ponton's databases are about 50 MB uncompressed (poses + features). — [Ponton et al. 2025](https://arxiv.org/html/2510.22632v1)
- **Learned MM:** constant per-frame CPU cost (the search cost grows with data otherwise). Memory is about 590 MB for MM vs. about 17 MB of weights (about 8.5 MB at 16-bit) in the large experiment. — [Ubisoft La Forge](https://www.ubisoft.com/en-us/studio/laforge/news/6xXL85Q3bF2vEj76xmnmIu/introducing-learned-motion-matching)
- **Unreal:** each channel adds memory and runtime cost, so use as few channels and samples as necessary. PCA+KD-tree gives approximate search with tunable component count and leaf size. — [UE docs](https://dev.epicgames.com/documentation/en-us/unreal-engine/motion-matching-in-unreal-engine)
- GASP has a Database LOD toggle (dense vs. sparse data). — [UE docs: GASP](https://dev.epicgames.com/documentation/unreal-engine/game-animation-sample-project-in-unreal-engine?lang=en-US)
- **MxM fork FAQ:** estimates 0.5-2 ms per character per frame on desktop and console. Cost rises with DB size, joint count, search frequency and character count. Characters can share one Anim Data asset but each needs its own MxMAnimator and Trajectory Generator. There is no built-in LOD; the only suggestion is disabling MxM for distant characters. These numbers are unverified and look generic. — [MxM FAQ](https://motion-matching-for-unity.readthedocs.io/en/latest/faq/)
- **Inertialization cost:** about 60% cheaper than a traditional blended transition in Gears of War 4 (30 µs baseline), because only one animation is evaluated. — [Bollo SIGGRAPH 2017](https://history.siggraph.org/wp-content/uploads/2022/09/2017-Talks-Bollo_High-Performance-Animation-in-Gears-of-War-4.pdf)
- A 2023 paper on scalable MM reports about 8.5x lower CPU cost than other implementations "for large character counts". This comes from a truncated search snippet and was not verified. — [DOI 10.1145/3623264.3624442 via Unpaywall](https://unpaywall.org/10.1145%2F3623264.3624442)

### Inferences
- Budget sketch (inference, not measured): 60 characters × 6-10 searches/s ≈ 360-600 searches/s ≈ 6-10 searches per 60 Hz frame × 0.22 ms ≈ 1.3-2.2 ms/frame single-threaded. That is about 0.2-0.4 ms wall time spread over 6-8 worker threads in Burst jobs. Per-frame pose sampling and inertialization are cheaper than a blend tree evaluating multiple clips. Foot IK cost is already paid today.
- LOD ladder for an SS13-like crowd:
  1. Near or on-screen: full MM at 10 Hz plus foot locking and IK.
  2. Mid-distance: MM at 3-5 Hz with a reduced DB (no strafes or rare turns), no foot locking.
  3. Far or off-screen: skip MM and drive a cheap blend tree or a looping clip, or freeze. Unity's Animator culling modes handle the off-screen case.
- Staggering searches round-robin across characters avoids frame spikes when many characters change direction at once.
- A dedicated server never needs to run MM if gameplay movement is capsule-driven. MM is purely cosmetic and client-side (see Q7).

### Gaps
- No per-character crowd timings for MM in shipped games were found. Ponton's crowd results are qualitative.
- Unreal publishes no performance numbers for Pose Search.
- MxM per-character numbers are unverified.

## 7. Multiplayer: replicating motion-matched characters

### Takeaway
No authoritative published account of For Honor's or TLOU2's MM networking was found. The practical pattern, from Unreal community experience and Holden's design, is to replicate the movement simulation (position, velocity, facing, and optionally input intent or desired velocity) rather than the pose. Each client then runs MM locally from a locally reconstructed trajectory. The key failure is a remote trajectory built from jittery, bursty snapshots. Bounded root deviation (clamping) keeps the cosmetic pose close to the authoritative capsule.

### Cited Findings
- A GASP 5.5 user reports jitter and snapping on clients once latency emulation is enabled (LAN and split-screen are fine) and concludes "true online multiplayer" needs "some way to replicate the trajectory for Motion Matching compatibility". Listen-server hosts also see other characters' movement as jittery by default. — [UE forum: GASP 5.5 client jitter](https://forums.unrealengine.com/t/updated-game-animation-sample-project-5-5-client-jitter-on-multiplayer-latency/2127597)
- A Marketplace plugin extends Unreal's Character Trajectory Component to sync across the server and is presented as needed for replicated MM. A forum thread attributes broken remote poses to the trajectory component not replicating. — [Replicated Character Trajectory Component](https://docs.unrealengine.com/marketplace/ja/product/replicated-character-trajectory-component); [UE forum: Problem with motion matching replication](https://forums.unrealengine.com/t/problem-with-motion-matching-replication/1849715)
- Community advice conflicts. One user recommends in-place animation for networked play with root motion and MM kept local. Another replies that MM does not inherently need root motion and that many implementations use precomputed root-motion data with the default movement component. Simulated proxies that sit still and then jump per server update cause jitter unless motion is simulated between updates. — [UE forum: How can I replicate the movements from Motion Matching Sample?](https://forums.unrealengine.com/t/how-can-i-replicate-the-movements-from-motion-matching-sample/1910546); [UE forum: replicated movement jitter](https://forums.unrealengine.com/t/how-do-i-properly-handle-replicated-character-movement-and-animation-without-causing-jitter-for-remote-clients/2523999)
- Epic's Mover plugin (featured in GASP 5.7) supports rollback networking through Network Prediction or Chaos Networked Physics. — [Rookies: GASP 5.8](https://www.therookies.co/blog/headlines/unreal-engines-game-animation-sample-project)
- Holden notes that clamping gives reliable maximum deviation between character and simulation, which matters for networking and collision. — [Holden: Code vs Data Driven Displacement](https://theorangeduck.com/page/code-vs-data-driven-displacement)
- MxM's docs give no multiplayer guidance. — [MxM FAQ](https://motion-matching-for-unity.readthedocs.io/en/latest/faq/)
- Ubisoft's 2020 For Honor note discusses attack timing under 100 ms latency, not MM replication. — [For Honor Testing Grounds](https://www.ubisoft.com/en-au/game/for-honor/news-updates/9OPowoU28h2YRO8zSvw5z/testing-grounds-how-attacks-are-changing)

### Inferences
- Recommended pattern for FishNet:
  1. Keep the server-authoritative capsule (existing CSP/NetworkTransform) as the only replicated movement state. Optionally add a compact desired-velocity or intent field so remote clients can predict the future trajectory instead of extrapolating noisy snapshots.
  2. On each client, build the MM query trajectory from (a) the interpolated past of the remote capsule and (b) a spring-predicted future from the replicated velocity or desired velocity, with the same spring as the owner.
  3. Run MM locally, never replicate poses, and accept that the poses on two clients may differ, since MM is cosmetic.
  4. Clamp visual root deviation from the interpolated capsule.
  5. The server skips MM entirely; hit detection uses capsules or hitboxes.
- Determinism is not needed under this pattern. Because the cosmetic result depends on the interpolated trajectory, smoothing remote snapshots (FishNet interpolation buffer) before feeding MM matters more than anything MM-specific. Foot-locking and continuing-pose biases also hide small trajectory noise.

### Gaps
- No primary source on For Honor's, TLOU2's or any other shipped game's MM replication was found.
- No Unity/FishNet-specific MM networking write-ups were found.

## 8. Failure modes and the procedural fixes used on top

### Takeaway
MM's characteristic failures are: (1) foot sliding from sim/animation reconciliation and from inertialization offsets; (2) pose flicker or jitter from switching too often between near-equal candidates; (3) wrong or "floaty" picks where data coverage is missing (shown by high match cost); (4) wall clipping or drift when the animation root wanders from the capsule. The standard fixes are foot locking with two-bone IK (with an unlock radius), continuing-pose and reselect biases plus throttled search, more or targeted data, bounded root offset with clamping, and orientation and stride warping. Time-scaling clips is explicitly discouraged.

### Cited Findings
- **Foot locking (Holden):** inputs are toe world position and velocity plus a contact flag. On contact start, lock to the projected ground point and inertialize to a zero-velocity target. On contact end, release and blend back. Unlock if the locked point drifts beyond an unlock radius from the animated foot. A two-joint IK pins the heel, with extra fixes for ground penetration and toe bending. He calls it "over-simplified for a full game" and says "A little bit of foot sliding can often look much less weird than breaking the posing of the character badly." — [Holden: Code vs Data Driven Displacement](https://theorangeduck.com/page/code-vs-data-driven-displacement)
- **Foot locking (Clavet):** no preprocessing. Heuristics (foot velocity and proximity to ground) lock the toe when it barely moves in the clip. Don't lock a foot that has drifted too far, because that breaks the silhouette; sliding is often better. — [Game Developer recap](https://gamedeveloper.com/programming/most-inspiring-game-animation-tech-talks-of-2016)
- **Reconciliation artifacts:** synchronization causes foot sliding or floatiness. Adjustment slides when standing or plant-turning. Velocity-limited adjustment reduces visible slide. Clamping can feel "dragged along". Other fixes include over-the-shoulder cameras that hide feet, procedural look-at toward the travel direction, and a larger dataset when MM lacks exact velocity or turn control. — [Holden: Code vs Data Driven Displacement](https://theorangeduck.com/page/code-vs-data-driven-displacement)
- **Flicker controls:** Continuing Pose Cost Bias, Pose Jump Threshold Time, Pose Reselect History, Search Throttle Time; the blend stack can pop if overflow blends are discarded. — [UE docs](https://dev.epicgames.com/documentation/en-us/unreal-engine/motion-matching-in-unreal-engine)
- O3DE transitions only if the best match isn't already near the current frame. — [O3DE blog](https://docs.o3de.org/blog/posts/blog-motionmatching/)
- **Coverage failures:** high feature cost marks a struggling search, and glitches coincide with high-cost frames. Gaps are the usual cause, and over-representation causes ambiguity. — [O3DE blog](https://docs.o3de.org/blog/posts/blog-motionmatching/)
- Weights cannot fix speed mismatches between controller and data. — [UE docs](https://dev.epicgames.com/documentation/en-us/unreal-engine/motion-matching-in-unreal-engine)
- **Warping:** orientation warping rotates leg IK and body to match locomotion direction (flip threshold 90°). Stride warping scales foot spacing to speed with FK-limit clamping and pelvis pull-down. — [UE docs: Pose Warping](https://dev.epicgames.com/documentation/unreal-engine/pose-warping-in-unreal-engine)
- GASP adds steering to predicted facing, leg IK after warping, acceleration-driven additive lean, and an offset root with known geometry clipping. — [UE docs: GASP](https://dev.epicgames.com/documentation/unreal-engine/game-animation-sample-project-in-unreal-engine?lang=en-US)
- Paragon used stride and slope warping as early as 2016. — [Game Developer recap](https://gamedeveloper.com/programming/most-inspiring-game-animation-tech-talks-of-2016)
- No time-scaling of clips ("rarely looks good"). — [Game Developer recap](https://gamedeveloper.com/programming/most-inspiring-game-animation-tech-talks-of-2016)
- Ponton's environment-aware variant notes that using a separate target position can cause foot sliding requiring foot locking. Collision avoidance can pull the character off the input path, with trajectory error of 0.14 m vs. 0.09 m for baseline. — [Ponton et al. 2025](https://arxiv.org/html/2510.22632v1)

### Inferences
- The project's existing procedural pieces map directly onto MM's standard post-process stack:
  - Two-bone leg IK becomes foot locking with an unlock radius.
  - Critically damped springs become trajectory prediction and inertialization.
  - The gait generator's footstep planning would be retired for locomotion (MM supplies the steps), or kept only as a fallback for low LOD.
- What MM fixes for the owner's complaints (turns, pivots, zig-zags) only arrives if the database contains real pivots, plant-turns and zig-zag weight shifts. Without such data, MM over Mixamo clips gives roughly the current quality with better transitions. The data plan matters more than the algorithm choice.
- A low-risk path:
  1. Prototype with JLPM22 or Holden's MIT code on LAFAN1 locally (not committed, due to NC-ND) to judge the quality ceiling at the game's camera distance.
  2. If it clears the bar, capture or license redistributable dance-card mocap.
  3. Keep the existing IK and springs as the post-process layer.

### Gaps
- No quantitative comparison of foot-slide metrics between MM and procedural/blend-tree locomotion was found.
- Whether a top-down or third-person SS13-style camera hides enough foot detail to make a smaller DB acceptable is a judgement call; no source addresses it.
