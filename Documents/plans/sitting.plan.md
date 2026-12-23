---
name: Sitting
overview: "Sit on chairs (catalog U23): a Sit interaction on every seat, a full-body seat pose authored in the pose viewer's new Objects tab, office chairs you can roll around in while seated, and a seated body that flops with the chair's motion."
todos:
  - id: seat-data
    content: "SeatPoseLibrary asset (pose per seat kind, keyed by id) + SeatAnchor gains PoseId, Rolls, occupant SyncVar; SeatAnchor offers Sit / Stand up as an IInteractionTarget"
    status: completed
  - id: sit-rules
    content: "Server sit/stand rules as a pure SeatRules class (reach, occupancy, state, exit tile); CmdTrySit starts an animated sit-down instead of the 0.5 m facing test, CmdTryStand an animated get-up; the body replicates which seat it is in; move keys turn a fixed chair, holding Space stands you up"
    status: completed
  - id: sit-transitions
    content: "Animated sit-down (walk to the front of the seat, turn, lower into the seat pose) and get-up (lean forward, push up, step off): procedural timed transitions, no snapping, replicated as body events; the server moves the body along the same timing"
    status: completed
  - id: seated-layer
    content: "ProceduralGameBody: a seated layer applies the seat pose at the anchor (feet planted by leg IK), keeps aim, hands and head look; drop Sit from the Animator-covered states"
    status: completed
  - id: objects-tab
    content: "Pose viewer: Objects tab beside Item holds; lists seat prefabs, sits the body in one, edits the whole-body pose (bone gizmo, hips offset, mirror, seed from the Animator Sit clip), saves to SeatPoseLibrary with undo and dirty marks"
    status: completed
  - id: rolling-seat
    content: "Office chairs: seated movement at scoot speed with swivel; the chair follows the body on every peer while occupied; dragging an occupied seat drags its sitter through the body drag path"
    status: completed
  - id: flop
    content: "Seated flop: spine, neck, head lean against the seat's acceleration and spin on underdamped springs, arms swing loose, feet lift while rolling; tunables in ProceduralBodySettings, a Roll preview in the Objects tab"
    status: completed
  - id: shove-seat
    content: "Shove (F) an occupied office chair: it rolls off on the shove's slide with the sitter in it, flopping; BodyShove stops refusing seated bodies in rolling seats"
    status: completed
  - id: prefabs
    content: "Tier-B recipe adds SeatAnchor + sit point to office, plastic chairs and the booth (one anchor per place); registered on the furniture Run All aggregator"
    status: in_progress
  - id: tests
    content: "EditMode: SeatRules, pose library round trip; PlayMode scenario sit / stand / scoot / drag-while-seated; mppm scenario watching a remote sitter roll"
    status: pending
  - id: docs
    content: "Design: seats section (new furniture design doc), U23 row; maps: entities-procedural-poses (Objects tab, seated layer), furniture, dragging; update-system-docs"
    status: pending
---

# Sitting

> Status: in-progress

**Progress:** first slice built on `feature/sitting` (2026-12-15): Sit and Stand up on office and plastic chairs, animated sit-down and get-up, a procedural seated pose, move keys turn the chair, holding Space stands up, knocked down falls out. The Objects tab, rolling office chairs, the flop with its Roll preview and the extinguisher's push on a rolling seat followed the same day (see below). Not yet: the booth, the PlayMode and mppm scenarios, docs.

**Built differently from the design below (first slice):**
- The seat's state (sitter, phase, turn) is three SyncVars on `SeatAnchor` (`Systems/Furniture/Seats/`), not body-timeline events: it is the seat's state, and analyzer SS3D0006 keeps SyncVars out of body code. The body reaches the seat only through `ISeat` and `SeatRegistry` (Entities), so Entities doesn't depend on Furniture.
- The sit-down doesn't walk to the seat with the gait. The server puts the root on the seat at once (reach 1.5 m); every peer's `SeatLayer` eases from the pose it showed into the seated one over the sit-down, the torso leaning over the knees on the way, and restarts from what it shows if the root's jump reaches it after the seat's change. The get-up runs the same way to the exit spot.
- The Objects tab (Item holds panel, third tab) edits a whole-body pose per seat **pose id** (`SeatAnchor._poseId`: Chair, OfficeChair), not per prefab, so variants and same-shaped seats share one. It sits the viewer body on a mesh copy of the seat picked from every `ISeat` prefab under Assets/Content; rings turn the picked bone (click a dot or a chip), arrows move the hips (TOOL MOVE), the panel types angles and the hips' place; START POSE, RESET BONE, REVERT, SAVE and its own Ctrl+Z steps. SAVE writes `HumanSeatPoses.asset` (`SeatPoseLibrary`, on `ProceduralAnimationSettings.SeatPoses`); the game's `SeatLayer` puts a seat with a saved pose in it (hips from the seat's spot; in a combat stance the upper body keeps the aim), and one without in the procedural pose below. A pose id with nothing saved starts from the idle pose with the legs bent over the seat.
- Without a saved pose the seated pose is procedural: hips on the seat (`SeatAnchor._hipsOffset`), legs bent by IK to the floor, free hands on the thighs; tunables under Body → Seated (`SeatHipsTilt`, `SeatFootForward`, `SeatFootSpread`, `SeatHand*`, `SeatTransitionLean`). The Objects tab will author a whole-body pose over it.
- Rolling (office chair, `SeatAnchor._rolls`) rides the body's own predicted walk rather than moving the chair on the server: seated in a rolling seat the body may move and turn (`BodyCapabilities.RollingSeat`), at `SeatRules.RollSpeedFactor` (0.6) of the walk, never running (the run key still stands up), and the chair follows the drawn root on every peer in `SeatAnchor.LateUpdate` (spot under the root, facing the body's way; the server's place is what its network transform sends and where the chair stays). So the owner rolls without a round trip, the controller's capsule takes the walls, and no root is teleported per tick. The chair rolls where the keys point, and its facing spins like a fixed seat's (`SeatSpinYaw`: toward the key held, the aim or the cursor, coasting when let go). Its seat swivels on the base (`SeatAnchor._swivel`, the `OfficeChair` top, with the sit point on it): the seat turns with the sitter at once, the wheeled base chases it at `_baseTurnRate` (90°/s) until the seat sits square again, so a spin turns the seat further than the wheels.
- A fixed seat spins (owner, 2026-12-15, replacing the 45° steps): a held move key, or holding the look (right mouse) toward the cursor, spins the seat toward that direction and settles on it; let go part way and the spin coasts on and dies away (`SeatRules.Spin`: 540°/s top, 1080°/s² toward a held direction, 180°/s² friction), so a flick spins you round. It is the body's own predicted step (`SpinStep`, the spin rate reconciled as `BodyMoveState.SeatSpin`), and the chair follows the body's yaw on every peer like a rolling one. Seated in any seat, the look turns the body to the cursor itself, not only past the torso's reach. Where the sitter leaves a seat without a network transform of its own (a plastic chair) is kept in three SyncVars on `SeatAnchor` (position, yaw, set), written when the sitter starts getting up or is dropped out, and put on every client, late joiners too; the office chair's network transform already sends its place.
> Catalog: [U23 Buckle to a chair or bed](../milestones/expected-content.md) (expected), slice B1 of [bodies-and-senses.md](../milestones/bodies-and-senses.md)
> /tg/: `code/game/objects/buckling.dm` `buckle_mob`, `code/game/objects/structures/beds_chairs/chair.dm` `/obj/structure/chair`, `/obj/structure/chair/office`

## What's there today

- `SitInteraction`, `SeatAnchor` and `BodyState.Seated` exist, but **no prefab has a `SeatAnchor` and nothing offers Sit**: `SeatAnchor` is not an `IInteractionTarget`, so the interaction is never listed.
- `HumanoidBodyStateMachine.CmdTrySit` needs the body within 0.5 m of the anchor and facing within 45° of it, then teleports it. `CmdTryStand` teleports it to the first free spot round the seat. A destroyed seat stands you up.
- `Seated` capabilities: no moving, no turning, hands and interactions allowed.
- The procedural body has no seated pose: `ProceduralGameBody.IsCovered` hands seated bodies back to the Animator's `Sit` clip.
- Office chairs (`OfficeChair*.prefab`) carry `Draggable` (server-moved on `RopeDrag`'s sweep, synced by `NetworkTransform`). Plastic chairs and `DinnerBooth.prefab` are the other seats.
- The pose viewer's Item holds panel has two tabs, ITEM GRIP and HAND POSE, and edits only hands and arms. There is no whole-body key-pose editor ([entities-procedural-poses](../architecture/systems/entities-procedural-poses.md) Extension points).

## What /tg/ does, and where this departs

- Any chair buckles you: drag your sprite onto it, or someone drags you onto it. Unbuckle by clicking the chair or Resist.
- Turning while buckled turns the chair (`handle_rotation`).
- Buckled, the move keys don't move you: "can't move while buckled!" (`/atom/proc/relaymove`). An office chair is unanchored, so **someone else** pulls or pushes it with you on it.
- **Departure (owner, 2026-12-15):** in an office chair the sitter rolls it themself, slowly. 3D has no "pull your own chair" alternative that reads as well, and it is the fun of an office chair. Fixed chairs keep /tg/'s rule.

## Design

### Sitting down and getting up

- Every seat offers **Sit** in the radial menu when you can reach it (the usual interaction reach, not 0.5 m), it is free and you are standing. The server checks the same rules (`SeatRules`, pure, EditMode-tested) and the body **sits down, animated** (below); it never snaps.
- **Getting up** (owner, 2026-12-15): the seat's **Stand up** petal, or **holding Space** (the run key) for a moment, on any seat. A tap doesn't count, so a stray run press while seated doesn't stand you up. The get-up is animated too.
- **Move keys on a fixed chair turn the chair** in place toward the pressed direction (owner, 2026-12-15; /tg/'s `handle_rotation`: the chair turns with the sitter), at a turn rate, the body turning with it. The chair's rotation is server-applied and synced; it stays turned after you stand up, as in /tg/. On an office chair the move keys roll it instead (below).

### Sitting down and getting up, animated (owner, 2026-12-15: no snapping)

Both are procedural transitions over the seat pose, like the get-ups and crawl start, with no clip:

- **Sit down** (~0.8 s): from wherever you clicked, the body walks to the spot in front of the seat (the gait, a short path; the seat must be reachable or Sit isn't offered), turns its back to the seat while stepping, then lowers: hips travel back and down on an eased curve into the seat pose's hips, the torso leans forward and comes back upright as it lands, feet slide into the pose's feet. A small settle on landing (a spring on the hips, no bounce past the seat).
- **Get up** (~0.7 s): lean forward over the knees, hands push on the thighs (or armrests later), hips rise forward onto the feet, one step off toward the exit spot (`FindSeatExitPosition`'s pick), back to standing.
- On an office chair the chair turns to meet you as you sit (a swivel toward the body) and rolls back a little as you stand.
- Tunables (lengths, curves, lean) in `ProceduralBodySettings` → **Seated**; the Objects tab's **Sit / Stand** buttons replay both on the picked seat.
- **Networking:** the server starts each transition as a body event on its timeline (as drags are), so every peer and a late joiner plays it from the same start; the server moves the body along the same timing through `BodyMover` (the owner's step and reconcile carry it, as with `SnapToSeat` now, but over time). The body is `Seated` only once the sit-down lands; interrupting it (hit, ragdoll, the seat taken or destroyed) plays the rest as a get-up from where it is.
- One sitter per anchor; the booth gets one anchor per place.
- Hands, aiming and interactions stay as now (`CanUseHands`). The legs stay put on the seat; the torso and head turn toward the aim within the upper-body turn limit.

### Office chairs: rolling

- A `SeatAnchor` with **Rolls** set keeps `CanMove` and `CanRotate` while seated, at a scoot speed (start at ~0.45 × walk, no running). Turning swivels the chair with you, like `handle_rotation`.
- **The body stays the authority** for position: the owner predicts and reconciles it through `BodyMover`, as for walking. While occupied, the chair's `NetworkTransform` stands down and every peer places the chair under the body's seat point each frame, so the owner never sees the chair lag. On standing up, the server writes the chair's last place and its `NetworkTransform` takes over again; its tile registration follows the drag rules (`DraggedFurniture`).
- The body's controller grows to the chair's footprint radius while seated in a rolling seat, so the chair's base stops at walls and doors.
- **Dragging an occupied seat drags its sitter**: the Drag petal on an occupied chair starts a body drag (`BodyDraggable`) on the sitter, and the chair follows the body as above. One movement path for "chair with someone on it", whoever moves it. The sitter breaks free by standing up.

### Shoving an occupied office chair (owner, 2026-12-15)

- Shove (F) on someone sitting in a rolling seat sends the chair rolling away from the shover with them in it, on the furniture shove's slide (`FurnitureShove`, the same sweep), instead of the refused body shove (`BodyShove` refuses seated bodies today). The body rides the chair as in any roll, and the slide's sharp start and wall stops are what the flop shows best.
- **Changed (owner, 2026-12-15, later):** a shove always knocks the sitter out of the seat: F on the sitter knocks them down away from the shover in any seat (`BodyShove.ServerKnockOutOfSeat`); F on an occupied chair knocks them down and slides the chair off empty. Drag on an occupied chair drags the sitter; dragging someone in a seat that can't come along (a booth) stands them beside it first (`HumanoidBodyStateMachine.ServerGetOutOfSeat`). The glide below is gone.
- **Built (2026-12-15):** F on the sitter or on the chair (`BodyShove.ServerShoveSeated`; `FurnitureShove` passes an occupied seat's shove to its sitter) adds 2.2 m/s to the sitter's glide (`SeatRules.SitterShoveSpeed`, gliding on `GlideDecayRate`, about 1.8 m) and spins the seat (`ShoveSwivelSpin`, its way from `SpinFromPush`), with a light flinch; the seat follows, the body flops, and the move step's reconcile carries it. Not the furniture slide the plan named: the sitter's glide moves both, as the extinguisher does.
- A fixed chair's sitter still can't be shoved. /tg/: an unanchored chair with someone buckled to it is pushed like any movable.

### The flop

**Built (2026-12-15):** `SeatFlop`, laid on by `SeatLayer` after the seated pose. It measures the root's smoothed velocity, acceleration and spin; torso (pitch, roll, twist, split over spine and chest), head lag (neck and head) and free arms (peaceful only) each on an underdamped spring; feet lift and shins kick out above a roll speed. In a combat stance the torso gets 30% of the lean and the arms none. Tunables under **Seated flop** in `ProceduralBodySettings`, from code defaults (the asset holds no seat fields yet). **Roll preview:** the Objects tab's ROLL toggle (`ViewerSeatRoll`) drives the body's root, and the seat with it, round a ten-second loop on the game's rules (a roll forward and hard stop, a flick that coasts round on `SeatRules.Spin`, a roll home, two sprays' glide; a seat that doesn't roll only spins), and lays `SeatFlop` over the authored pose; stopping, picking another seat or leaving the tab puts the body back.

**Extinguisher (owner, 2026-12-15):** a spray pushes a sitter in a rolling seat back (`FireExtinguisher.ServerPushBack`, as it coasts a floating body): an added shove, 3.5 m/s a spray up to 6 m/s (`SeatRules.SprayPush`, `MaxGlide`; raised for a punchier kick, owner 2026-12-15), that glides off at 1.2 per second and kicks the seat's spin (`SpraySpin` 320°/s, its way from `SeatRules.SpinFromPush`); an empty office chair shoved with F spins as it slides, the base at 260°/s and the seat on it 380°/s more (`SeatAnchor.ServerShoved`, the swivel's spin sent to every peer, its rest kept for late joiners).

**Chairs hitting chairs (owner, 2026-12-15):** a moving seat (shoved, glided or rolled by its sitter) that runs into another trades momentum with it along the line between them, as equal masses with 0.7 bounce (`SeatRules.Bump`, run on the server by `SeatBump` from `SeatAnchor`): the one hit slides off and spins (empty, through `Draggable.ServerPushSlide`, a second slide beside the shove's that glides on wheels; occupied and rolling, through its sitter's glide and spin), the one that hit is stopped short and turns. An occupied fixed seat holds. Not rigid bodies: the seats' own slides and spins. Since: the bump reaches the slide box's corner (a shoved chair stops there), bumps scatter (kick up to 25° off line, strength and spin varied, one spin in four reversed; `SeatRules.Bump*`), and loose chairs settle slower (`LooseGlideDecayRate`, `LooseSpinFriction`). A chair shoved with F starts at 2.6 m/s and slows at 2.2 a second (`SeatRules.ShoveSpeed`, `ShoveDecayRate`; about 1.2 m), not a body's 5 m/s.

**Plastic chair and booth (owner, 2026-12-15):** the plastic chair's top swivels on legs that never turn (`_swivel` = its `PlasticChair` top, `_baseTurnRate` 0), and a fixed seat no longer slides its base after the sitter (only a rolling seat goes where the sitter goes). The dinner booth is a seat: a `SitPoint` on every booth piece's cushion (0, 0.5, -0.05), which its `DirectionalAdjacencyConnector` turns with the piece; `SeatAnchor._spins` off, so the booth never turns or moves, the sitter keeps facing out (no spin, no look turn), bumps treat it as a wall, and the Roll preview only flops. Pose id `Booth`, procedural until authored. in a rolling seat (`GlideDecayRate`) instead of a standing shove's 5. It rides the move step's shove, so the reconcile carries it.

The seated body reads the seat's world motion every frame, on every peer (it is already synced: no new network data):

- **Spine, neck and head** lean against the seat's acceleration and outward from its spin, each link on an underdamped spring (`SecondOrderDynamics`, damping ~0.35) so it overshoots and wobbles back. The head lags the chest.
- **Arms** hang loose: each hand trails like a pendulum from its shoulder when the hand is empty and not aiming (reuse the trailing idea in `LooseLimbs`).
- **Feet** lift off the floor and dangle while the chair rolls faster than a threshold, and plant again when it stops.
- Cartoony and smooth, not physical: no ragdoll joints. Tunables (lean per m/s², max lean, spring shape, arm looseness, foot lift speed) go in `ProceduralBodySettings` → **Seated**, live in Play Mode, written to `ProceduralAnimationSettings.asset`.

### Where the seat pose lives

- `SeatPoseLibrary` (ScriptableObject next to the other libraries, referenced from `ProceduralAnimationSettings`): entries by id (`Chair`, `OfficeChair`, `Stool`, `Booth`…), each a `HumanoidKeyPose` with the hips relative to the seat anchor, an editable **hips offset** (`Vector3`, the anchor-to-hips nudge for a given chair), and **plant feet** (leg IK to the floor, so one pose fits several seat heights).
- `SeatAnchor` names its pose id; the six chair prefabs share two poses. Built to take other "object" poses later (lying on a bed, U23's other half) without a new library: an entry has a kind (`Sit`, later `Lie`).

### The Objects tab

**Since (owner, 2026-12-15):** Objects is its own viewer mode (Mode: Animation tests, Item holds, Objects), no longer a tab of Item holds: the same stage and seat editor, without the item list, item header, tabs, clipboard, hands or situation bar, with TESTS / HOLDS / OBJECTS switches on both panels. A **MIRROR L/R** toggle turns the other side's arm or leg bone the same way, mirrored across the body (the change, reflected in the seat's axes, so any rig's bone axes work). The Roll preview runs on real time, not the stage's paused or slowed clock.

A third tab in the pose viewer panel, beside Item holds (H opens the panel):

- A list of every prefab with a `SeatAnchor`, from the map editor's furniture category (as `ViewerHoldCatalog` lists items). Picking one spawns it in the viewer and sits the body in it.
- **Pose editing:** click a bone (or pick it from a list) and turn it with the rotation gizmo or typed angles; move the hips with a position gizmo relative to the seat; **Mirror** copies one side to the other; **Seed from clip** captures the twin playing the Animator's `Sit` state as a starting pose. Undo, the dirty mark on the tab and Save/Revert work as in Item holds (same `ViewerPoseStore` patterns). Changes show live on the body.
- **Roll preview:** with a rolling seat picked, a toggle drives the chair round a loop with starts, stops and spins, so the flop can be tuned live against the settings asset.
- Built on the hand-pose editor's bone gizmo (`ViewerHoldPoseEditor`, `ViewerHoldGizmos`) widened to every bone, in new `ViewerObject*` classes, not by growing the hold classes (several are near the 900-line class-size limit).

### Networking

- The body replicates which seat it is in (a `NetworkObject` reference on its state, sent with late-join spawn), so remote peers place it and pick the pose. Old clients can't read it: **Protocol-Bump: yes**.
- `SeatAnchor` replicates its occupant; the server bounds the sit request (seat exists, in reach, free, standing) and the seated scoot speed in movement validation.
- Ragdoll states (knocked down, Critical, dead) unseat the body and drop it beside the chair (owner, 2026-12-15): the ragdoll starts from the seated pose, so it falls out of the chair rather than snapping off it.

## Steps

1. **seat-data, sit-rules**: library type, `SeatAnchor` as an interaction target, `SeatRules` with EditMode tests, instant sit/stand behind the new rules, replicated seat. Sitting works with a placeholder pose (seeded from the `Sit` clip).
2. **seated-layer**: the procedural seated pose; drop `Sit` from `IsCovered`.
3. **sit-transitions**: animated sit-down and get-up replace the instant ones from step 1.
4. **prefabs**: recipe on the furniture aggregator; office, plastic chairs, booth.
5. **objects-tab**: list, sit, bone editing, save. The owner authors `Chair` and `OfficeChair`.
6. **rolling-seat**: scoot, swivel, chair follows body, occupied-chair drag; then shoving an occupied office chair.
7. **flop**: springs, loose arms, feet lift, Roll preview; tune with the owner.
8. **tests, docs**: PlayMode and mppm scenarios, design doc, maps.

Steps 1–4 are one playable slice (sit on any chair, animated, nice pose); 5 can start alongside 2 once the library type exists. One branch, `feature/sitting`, from `develop`, ending with `Version-Bump: minor`.

## Validation

`Testing/ui/validate.sh --steps compile,editmode`, and the new PlayMode scenario. `visual` for the seated pose. No nightly or weekly.

**mppm:seat (2026-12-15, removed 2026-12-19):** a remote client watches the host sit in an office chair, roll 2 m in it, get shoved out and get up, each on its own copies of the body and the chair, then rejoins and finds the host seated from the spawn copies (`SeatAutomation`, `Testing/multiplayer/mppm/seat-*.txt`). It passed between two built Windows players: the chair moved over 107 frames and rested where the server's did, the body 0.00 m from the sit point after the rejoin, and no error in either log.

## Owner decisions (2026-12-15)

1. Knocked down or dying while seated, you fall out of the chair.
2. Shoving an occupied office chair (F) is in this plan.
3. Sitting someone else down (drag a body onto a chair, /tg/'s buckle-other) is a follow-up.
4. Sitting and getting up are animated, never snapped.
5. Move keys turn a fixed chair in place; you get up with the Stand up petal or by holding Space (the run key), on any seat.
