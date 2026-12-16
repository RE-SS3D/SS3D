---
name: Action clip editor
overview: Keyframed hand-and-item actions (punch, shove, soda opening, extinguisher spray) edited in the procedural viewer, tied to the item that plays them
todos:
  - id: layout
    content: "Viewer window on a fixed grid: top bar, browser | view | inspector, bottom dock; nothing overlaps"
    status: completed
  - id: actions-mode
    content: "ACTIONS mode beside ITEMS and OBJECTS: the bare-hand actions (Punch, Shove) in the browser"
    status: completed
  - id: timeline
    content: "Timeline dock: keys and marks per track, scrub, play, loop, speed, a target to strike; read-only over the baked actions"
    status: completed
  - id: clip-format
    content: "ActionClip: per arm, wrist and elbow keys (IK) with the shoulder's, hand's and fingers' turns; played by the procedural body over its take"
    status: completed
  - id: convert
    content: "CONVERT in the viewer turns a take into a clip (the punch: 16 keys, the reach: 7), the marks kept as keys"
    status: completed
  - id: key-editing
    content: "Edit keys in the viewer: add, move, delete, gizmo on the wrist, elbow, hand, shoulder or a finger joint, undo, save"
    status: completed
  - id: open-hand-shove
    content: "Shove and pickup each their own clip: InteractionAnimation.Shove (the reach's take and timing, its own clip name), the palm stopping short of the target"
    status: completed
  - id: clip-timing
    content: "The clip's own length, marks and blends (today the take's); the item and body tracks"
    status: pending
  - id: item-actions
    content: "Actions per item: its hold plus named clips (soda open and drink, extinguisher spray), picked under the item"
    status: pending
  - id: checks
    content: "EditMode tests: clip evaluation, conversion within tolerance of the take, strike mark timing unchanged (ActionClipTests)"
    status: completed
isProject: false
---

# Action clip editor

Actions the hands do (a punch, a shove, opening a can, spraying an extinguisher) become **keyframed clips** that the owner edits in the procedural viewer, as the item holds already are. Today a punch is a baked full-body take (`Punch` in `HumanActions.asset`) with code laid on top (`StrikePull`, `PunchVariation`), a shove borrows the generic reach (`HumanoidReachIk`), and nothing can be seen frame by frame or changed without re-keying an FBX. Map: [entities-procedural-poses](../architecture/systems/entities-procedural-poses.md).

## Decisions

| Decision | By |
|---|---|
| Keyframed: the keys of a punch or a shove are seen and adjusted on a timeline | owner, 2026-12-15 |
| Built for reuse: item actions (soda opened with one hand while the other holds it, the extinguisher) are clips of the same kind | owner, 2026-12-15 |
| A clip belongs to an item: picking the soda shows its hold with no action, and its actions (open, drink) can be picked to play or edit. Bare-hand actions (punch, shove) sit under ACTIONS | owner, 2026-12-15 |
| A key says where the item sits, where each hand is (the other hand on the item when it holds it) and each finger and arm turn, as the weapon hand-arm poses do; the arm is mostly IK, as the holding and aiming poses are | owner, 2026-12-15 |
| The viewer's modes are ITEMS, ACTIONS and OBJECTS (and the animation TESTS). OBJECTS is chairs, doors, lockers, lights; later item combinations (lighter and cigar) | owner, 2026-12-15 |
| The existing punch and reach are converted to the new clips rather than kept beside them | owner, 2026-12-15: "if you can convert the existing animations to our new model it would be better" |
| An edited clip is what the game plays, its Strike mark included (which is the server's hit timing); checked later | owner, 2026-12-15 |
| The window moves from free-floating plates to a fixed grid, so panels never overlap | owner, 2026-12-15: "that UI is a bit janky and not well connected, things can overlap" |
| The Actions mode shows the game's stance: Harm keeps the Peaceful pose with the torso on the aim (IDLE); the old fists guard stays a choice (GUARD) | owner, 2026-12-15: "add a way to select the idle standing pose" |
| The target is another person (a still copy of the body in the Idle pose), the strike's point on its surface | owner, 2026-12-15: "use another player as the target dummy" |
| Clips live in the `HumanoidActionLibrary` beside the takes, by the take's name: the body and the viewer already load it, so no new asset or reference | Claude, 2026-12-15 |
| A clip keeps the take's timing (length, marks, blends) and the rest of the body; it replaces the arm only. Its own timing comes with item actions | Claude, 2026-12-15 |
| Between keys the wrist and elbow swing about the shoulder (direction and distance), not straight across | Claude, 2026-12-15 |
| Conversion holds the wrist within 3 cm and the turns within 10° (fingers 25°): the take is a 30 fps bake, and 1 cm kept nearly every frame | Claude, 2026-12-15 |

## Phase 1: the window and a read-only timeline

- **Grid.** `ViewerHoldView` lays its plates in rows: the tools bar on top; the browser, an empty middle the view shows through, and the inspector across the middle; a dock at the bottom with the situation bar, the timeline (in ACTIONS) and the hint. Each plate keeps its width; the middle takes what is left. The plates stop being `position: absolute`.
- **ACTIONS mode** (`ViewerMode.Actions`): the setup's stage with no item, like OBJECTS. The browser lists the bare-hand actions; picking one shows it on the timeline and plays it once.
- **Timeline** (`ViewerActionTimeline`): rows for the marks (Strike, Contact), the keys (the baked take's, every bone in each) and the blends in and out. Dragging on it holds the body at that take frame (`ProceduralHumanoidAnimator.ActionHeldTime`); PLAY, LOOP, frame steps and speed (0.1 to 1). The target dummy stands in front of the body at a distance and zone to set, and a cross marks where the fist or hand goes. Phase 2 splits the keys into a row per hand and one for the body.
- **Inspector** (`ViewerActionPanels`): the take's marks and blends, the punch's tunables from the settings asset (follow-through speed, variety, reach, lean, crouch), live.

## Phase 2: the clip and its editing

- **`ActionClip`** (in the `HumanoidActionLibrary` beside the takes, by the take's name): length, blend in and out, marks, and tracks.
  - **Hand track** (right, left; either can be absent, leaving that arm to the stance): keys of the hand's target, position and rotation in the chest's frame or the item's (the off hand on the can); the elbow's turn about the shoulder-to-hand line; the fingers as the hand pose tab's sparse bones; a per-key ease. The arm is solved by the rig's `TwoBoneChain`, then turned by the key's arm turns.
  - **Item track**: where the item sits in the hand holding it, per key (the can tipped to drink).
  - **Body track**: the spine's and chest's lean, the hips' drop.
  - **Strike reach**: which key the hand is pulled onto the target from, and how far (today's `StrikePull` for the fist, `MaxPunchLean`, `MaxPunchCrouch`); the per-punch variety stays a clip setting.
- **Conversion**: the `Punch` take is sampled at its keys on the rig into hand targets and finger poses in the chest's frame; the strike and blend-out marks carry over. A test holds the converted fist within 2 cm of the take's.
- **Editing**: the timeline adds, moves and deletes keys; the inspector shows the selected key with the hand pose tab's finger and arm tools; the viewer's gizmo moves the hand target. Undo goes through `ViewerHoldHistory`. SAVE writes the library.

### Where phase 2 stands

- **Format**: `ActionClip` → `ActionClipArm` (side, bone names, pivot, reach) → `ActionClipKey` (time, wrist, elbow, local turns). `PreparedClip` makes it ready per body and hand (mirrored for the left), `ActionClipConversion` makes one from a take.
- **Playback**: `ActionPlayer` looks the clip up by the take's name when an action starts, writes the take, then the clip's arm over it with the same blends. `StrikePull` and `ReachSolver` predict from the clip's arm.
- **Viewer**: `ViewerClipEditor`. The inspector's CLIP section has CONVERT TAKE, USE TAKE, SAVE, ADD KEY, DELETE KEY, TARGET PULL, and the part the gizmo edits. The timeline's keys are pressed to select and dragged to move. The wrist's path is drawn. Ctrl+Z undoes, K adds a key, Del deletes one.
- **Shove and pickup** (the owner, 2026-12-15: "one for shoving one for picking up"): a standing shove is `InteractionAnimation.Shove`, outside `All` so no Animator state, playing the reach's take and timing under its own clip name ("Interact Shove"). The pickup keeps the reach's ("Interact Reach", shared with a table drop and placing what is dragged). In the game both still reach with `HumanoidReachIk` until a clip is saved: then `HumanoidReachIk.ReachFor` hands the reach to the procedural body, which plays the clip and pulls the hand onto the point. A shove's hand stops `ShoveStandoff` (7 cm) short of the point, so the palm lands on the surface. The viewer's PICKUP reaches for a table-height point with no person.

## Phase 3: actions on items

Each item lists its actions: **Hold** (its carry pose, no clip) and named clips. The extinguisher's spray (the other hand holding the horn out front) and the soda's open and drink are the first. The game picks the clip by the item and the action's name.
