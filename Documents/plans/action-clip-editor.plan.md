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
  - id: edit-core
    content: "Editor rework 1: every edit through one history (begin, commit, cancel), the view kept with each step, key ids, a working copy that SAVE and REVERT write"
    status: completed
  - id: clip-tracks
    content: "Editor rework 2: each arm's keys split into tracks (path, elbow, hand turn, fingers, shoulder, torso); the path edited and keyed alone in the view; auto-key"
    status: completed
  - id: timeline-curves
    content: "Editor rework 3: a row per track, selection, box select, move, stretch by the box's edges, delete; each segment's timing curve drawn under the rows with presets and handles"
    status: completed
  - id: unity-fields
    content: "Editor rework 4: number fields scrubbed by dragging their label, one undo step a scrub"
    status: completed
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
- **Keyframe tools** (the owner, 2026-12-15: "lets do all", with a speed control over a few keys):
  - **Timing**: a converted clip owns its length, marks and blends (`ActionClip.Timing.cs`), with a warp from clip time to the take's time. `ActionPlayer` plays `clip.Timed(take)`, the take retimed onto the clip's clock, so the body underneath keeps step. The inspector types LENGTH and the blends; the timeline drags the marks.
  - **Stretch**: dragging across the timeline's SPEED row picks the keys inside (two at least). The head's STRETCH TIME choices (×0.4 to ×2, or typed) scale that stretch's time and push everything after it; `ActionClip.Retime` moves the keys of every arm, the marks, the blend-out and the warp together.
  - **Per key**: a hand preset (OPEN, FLAT, FIST, GRIP), an ease onto the next key (SMOOTH, EASE, SPEED UP, SLOW DOWN, HOLD), COPY and PASTE (Ctrl+C, Ctrl+V), RESET to the take at that moment, SNAP the wrist onto the target.
  - **Torso**: converted keys hold the spine and chest, turned with the gizmo like the shoulder.
  - **Other arm**: ADD OTHER ARM converts the off arm's take into a second arm; ACTING ARM / OTHER ARM picks which one the timeline and gizmo edit.
  - **Ghosts**: the arm at the keys before (blue) and after (orange) the selected one.
  - **Speed curve** (`ActionClip.Speed.cs`): the timeline's SPEED row, 0.25× to 4× over the clip's time; `ActionPlayer` runs the action's clock at that rate, so keys and marks keep their clip times. CLIP shows how long it plays and FLAT clears it.
  - **Motion in the view** (`ViewerClipPath`): the wrist's yellow path and a cross per key; a cross drags straight in the view (holding the timeline on that key), a press on the path holds the timeline there.
  - **Tools like the hold editor's** (the owner, 2026-12-15): a top bar (`ViewerActionBar`: ARM 1 2, MOVE / TURN W E, LOCAL / WORLD X, keys [ ] K Del, GIZMOS Q, undo, redo, save); the gizmo's axes are the bone's or the world's; HAND moves or turns, the elbow only moves, the rest only turn. The inspector has KEY, CLIP and ACTION tabs; the part picker is a grid in the dots' colours (`ViewerClipParts`), with BEND - + per finger.
  - **Whole clips** (the owner, 2026-12-15): LENGTH plays the whole clip in the new time (`ActionClip.Rescale`: keys, marks, blends and speed scale; it used to stop at the last key, so it never shortened). COPY CLIP and PASTE (Ctrl+Shift+C, Ctrl+Shift+V) put one action's clip on another (`ActionClip.CopyFor`): the arms and timing come along, the target keeps its own marks with its impact mark where the source's was, and its take's body is timed to land there.
  - **No stumbles** (the owner, 2026-12-16): a press on a gizmo handle or a key's cross only takes it; nothing moves until the pointer has gone `ViewerGizmo.DragPixels` (7 px), then it follows from the press, so a click is never an edit or an undo step (the item hold editor shares the gizmo). Esc or the right button mid-drag puts back what the drag moved (`ViewerClipEditor.CancelDrag`).
  - **Hand**: an open-ness slider, FIST to OPEN (`ViewerOpenSlider`, `ViewerClipKeyTools.SetOpenness`: every finger between the two presets' curls, a slide one undo step, the key's own open-ness shown between slides), and COPY HAND / PASTE HAND for the fingers alone (the wrist's turn stays), mirrored onto the other arm through `ProceduralRig.MirrorLocalRotation`.
  - **Left out**: mirroring a key to the other side, since the left hand already plays the clip mirrored. An item track waits for phase 3, since ACTIONS holds no item.

## Editor rework (the owner, 2026-12-16)

"The editor is very flaky. Undos can break things and UI interactions are not clear and don't match Unity". A review found the causes: about 35 undo calls spread over seven files, each saving the clip before it knew whether anything would change and patching that up after (which emptied the redo list on a mere click); undo putting the clip back but not the playhead, the arm or the stretch; drags holding keys by their place in the list; and edits made straight on the loaded library, which a capture's save then wrote out. A key holds the whole arm (wrist, elbow, every bone's turn, one ease), so the path cannot be edited or keyed on its own. Four steps, each its own commit:

1. **One history** (`ViewerClipEdits`: `Change`, and `Begin` / `End` / `Cancel` for a drag, over `ViewerClipHistory`). Each edit, a click or a whole drag, is one step only if the clip changed (compared as JSON); a step keeps the playhead, the arm, the part and the stretch with the clip (`ViewerClipEditor.View`), and undo puts them back. A drag holds its edit's token and stops when the edit is gone. While a drag is held, only Esc acts (it cancels the drag, putting back what it moved); undo, the other keys and SAVE wait. Keys get ids (`ActionClipKey.Id`, given on load) so a drag holds a key, not a place in the list. The viewer edits a working copy per action (`ViewerClipDocument`, shown through `HumanoidActionLibrary.Preview`, which is never saved, and the body plays it). SAVE writes every changed clip into the asset, REVERT goes back to the saved one (undo brings the edits back), and closing the viewer drops unsaved edits, named in the console. A capture's save no longer writes unsaved edits. K and ADD wait while the action plays.
2. **Tracks.** Each arm's keys split by what they hold, one track per part the gizmo edits: PATH (the wrist), ELBOW, HAND (the hand's turn and the forearm's twist), FINGERS, SHOULDER and TORSO (the spine and chest, on the acting arm only). A key belongs to one track and holds its id, time, ease, and either its point (PATH, ELBOW) or its bones' turns (`ActionClipTrack`, `ActionClipKey`). A track keeps one key at least. Old clips' whole-arm keys (`ActionClipPose`) are read into tracks on load, one key per track at each old key's time with its ease. They play exactly as before, since each bone already had its own curve. The picked part picks the track (the hand with MOVE is PATH, with TURN it is HAND), and a click on a track's row on the timeline picks it too. Editing works like Unity's record mode: a gizmo drag, a hand preset, the open-ness slider, a bend or SNAP keys the edited track at the playhead when it has no key there, and leaves the other tracks alone (`ViewerClipPose`). K adds a key on the picked track, Del deletes its key at the playhead, and [ ] step through its keys. COPY takes the whole pose at the playhead; PASTE and RESET write it onto the tracks keyed there, or onto every track when none is. The crosses in the view are PATH's keys. Pressing the path holds there; dragging from it adds a path key and moves it; Del deletes the held one. The timeline gets a KEYS row (every key's moment; dragging one moves the keys of every track there) and a row per track the arm has, thinner and in the track's colour, the picked one lit (`ViewerActionKeyRows`). The player prepares a curve per track, each eased by its own keys (`PreparedClip`). A key nearer its neighbour than a frame (a converted take's) may stay or move away when dragged, never jump. Built: `ActionClipTests` shows tracks read from whole-arm keys play as the old single curve did, and an old clip's JSON reads into tracks; Punch and Interact Shove in `HumanActions.asset` read into six tracks of 12 keys each. The asset keeps the old form until the next save.
3. **Timeline and curves.** A row per track and a summary row; a click selects (the playhead stays), drag on empty space box-selects, Shift adds, a drag moves the selection, the box's edges stretch its time (the STRETCH row goes), Del deletes. Under the rows, the selected keys' timing curves: each segment a cubic Bezier of progress over time, as CSS's `cubic-bezier`. The presets are fixed handles, beside the selection and on the right button: linear (1/3, 1/3, 2/3, 2/3), smooth, ease (1/3, 0, 2/3, 1, today's EASE exactly), in (1/3, 0, 2/3, 1/3, today's SPEED UP, u²), out (1/3, 2/3, 2/3, 1, today's SLOW DOWN), hold; dragging a handle makes it free. The inspector's ease buttons go. The speed curve stays a row with the same handles. Built: the picked keys are a set of key ids on the edited arm (`ViewerKeySelection`), kept with each undo step in place of the stretch. A click on a KEYS moment picks every track's key there. Moving, scaling and deleting the picked keys are `ActionClip.MoveKeys`, `ScaleKeys` and `RemoveKeys` (`ActionClip.KeySets.cs`), given each key's time from before the drag. Keys left out bound them a frame clear, as a single key's move does, so keys a frame apart (the start of Punch) cannot move into each other. The picked keys' frame stands a few pixels past its end keys, so a press on an end key picks the key and one just outside it takes a grip. Its grips scale only the picked keys and leave the clip's length alone, as Unity's box does. Speeding up or slowing down a stretch with everything after it following stays as STRETCH TIME in the timeline's head, shown when the picked keys are whole moments. Linear and smooth were the same curve (SMOOTH was already an even pace), so the presets are SMOOTH, EASE, EASE IN, EASE OUT and HOLD; CUSTOM is a key's own handles (`ActionClipKey.Handles`). A handle may go a quarter past 0 and 1 in progress, and dragging one onto a preset's handles gives that preset back. The presets are the CURVE group in the head and a right click on a key (`ViewerKeyMenu`, with DELETE); the CURVES lane under the rows draws each picked key's curve to its track's next key in the track's colour, with its handles (`ViewerActionCurveLane`). A press on a cross in the view picks that key. Each speed point has an ease and handles for the way to the next point (`ActionClipSpeedPoint`); the point last pressed shows its handles, and a right click on a point opens the same menu. No saved clip had speed points, so their old form is not read. `ActionClipTests` covers the presets as Bezier curves, a key's own curve playing as its preset, moving, scaling and deleting picked keys, and the speed curve's eases.
4. **Fields as Unity's.** Dragging a number field's label scrubs it, one undo step a scrub; Esc puts it back. Built: `ViewerScrub` drives every number box from `ViewerHoldWidgets.Number`. The letter is a plain label in the field's label's place, so the runtime's own dragger (a value a frame, no undo grouping, no Esc) never starts. A sideways drag starts after `ViewerGizmo.DragPixels`; then each pixel is one unit of the format's last digit, Shift four, Alt a quarter, as in Unity. A press with no drag changes nothing. The Actions inspector's settings have no letter, so their caption is the handle. A scrub's undo is a `ViewerScrubEdit`. The clip's LENGTH, BLEND IN, BLEND OUT FROM and BLEND OUT OVER hold one clip edit open (`ViewerClipEdits.Begin`); Esc cancels it, from the scrub or from the viewer's own Esc. Items and Seats hold their history's steps as one (`ViewerHoldHistory.Hold`/`Release`, `ViewerSeatEdit.HoldSteps`/`ReleaseSteps`), a step that ends where it began is dropped, and no time-join runs while held. On a hold, Esc restores the scrub's starting snapshot (`TryCancelHold` + `Restore`): ITEM + HAND moves the arm over frames, so setting the number back would not put the hold back. Seats set the number back. The stage's plain settings (punch tunables, target distance, stretch) have no undo, so Esc sets the number back.
5. **Points and the elbow** (the owner's follow-up the same day: "not enough control on the elbow", "the gizmo stays on the bone", "no way to rotate a motion point", "no way to combine keyframes"). The gizmo stood on the hand bone, which the reach solver and the strike's pull keep moving toward the target, 9 to 13 cm from the key's cross at Punch's strike. Built: the hand's and the elbow's gizmo stand on the clip's own points at the playhead, the arm the clip poses before any reach (`ViewerClipArmPoints`, `TwoBoneChain.JointFor`), drawn as a faint arm. A press on a cross picks its key and holds there without changing the tool, so TURN turns the hand at that moment. A cross beats the gizmo's arrows and rings, except at the gizmo's own middle. The elbow has its own path and crosses. MOVE swings it about the shoulder-to-wrist line (the swing circle shows where it can go), and TURN bends it, the wrist turning about the elbow's hinge, the gizmo's LOCAL X. A straight arm has no swing. MERGE (M, or a right click on two picked keys or more) makes each track's picked keys one key, the first of them. It stands at the playhead when that lies in their span, else in the middle. It takes the motion's value there; a lone picked key only moves there, and a track with a key left out at that moment is skipped (`ActionClip.MergeKeys`). The timeline spans the window's bottom with no edge, the mode's keys sit under the actions list, and buttons have a 1 px edge and less padding. `ActionClipTests` covers the merge and `TwoBoneChainTests` covers `JointFor`.

## Phase 3: actions on items

Each item lists its actions: **Hold** (its carry pose, no clip) and named clips. The extinguisher's spray (the other hand holding the horn out front) and the soda's open and drink are the first. The game picks the clip by the item and the action's name.
