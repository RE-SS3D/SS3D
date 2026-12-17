using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>What the clip editor's gizmo moves or turns on the selected key.</summary>
    internal enum ViewerClipPart
    {
        /// <summary>The hand: MOVE puts the wrist somewhere (the arm is solved onto it), TURN turns the hand at the wrist.</summary>
        Hand,
        /// <summary>
        /// The elbow: MOVE puts it where the upper arm lets it (the hand staying as near as the forearm then lets it), TURN bends
        /// the arm there (the wrist goes with the forearm).
        /// </summary>
        Elbow,
        /// <summary>The shoulder girdle's turn.</summary>
        Shoulder,
        /// <summary>One joint of one finger.</summary>
        Finger,
        /// <summary>The spine's turn (the acting arm's keys hold the torso).</summary>
        Spine,
        /// <summary>The chest's turn.</summary>
        Chest,
        /// <summary>The neck's turn.</summary>
        Neck,
        /// <summary>The head's turn.</summary>
        Head,
    }

    /// <summary>
    /// The Actions mode's clip editing: turns the selected action's take into an <see cref="ActionClip"/> (CONVERT), and edits its
    /// tracks' keys. The picked part picks the track (<see cref="Channel"/>); its key under the held playhead is the selected one.
    /// The gizmo in the view moves or turns the hand, swings or bends the elbow, or turns the shoulder, a finger joint or the torso
    /// (the toolbar's MOVE / TURN and LOCAL / WORLD axes, shared with the hold editor), keying the edited tracks at the playhead when
    /// they have no key there (<see cref="Pose"/>); the hand's and the elbow's sit where the keys put them (<see cref="Points"/>), not
    /// on the body's arm, which the reach can bend off them. With the playhead on a key picked (<see cref="Path"/>), the hand's or
    /// the elbow's MOVE moves every picked key of that track with it. A click on a joint's dot picks that bone
    /// (<see cref="ViewerClipParts"/>). Keys are added at the playhead, deleted, and moved on the timeline. The edited arm's wrist
    /// path over the whole clip is drawn, a cross at each of its keys, and the arm at the track's keys either side of the playhead
    /// faintly. <see cref="Tools"/> has the key presets and clipboard, <see cref="Timing"/> the clip's timing,
    /// <see cref="Edits"/> the working clips, their undo and SAVE: every edit goes through it.
    /// </summary>
    internal sealed class ViewerClipEditor
    {
        private static readonly Color GhostBefore = new(0.45f, 0.7f, 1f);
        private static readonly Color GhostAfter = new(1f, 0.55f, 0.45f);
        private static readonly Color ClipArmColor = new(1f, 1f, 1f, 0.55f);
        private static readonly Color SwingColor = new(0.45f, 0.9f, 1f, 0.6f);

        private readonly ProceduralAnimationViewer _viewer;
        private readonly ViewerHoldSetup _setup;
        private readonly ViewerGizmo _gizmo = new();
        private readonly ViewerGizmo.Frame _frame = new();

        private PreparedClip _path;
        private ViewerClipPose _pose;
        // The gizmo drag's edit (0: none yet).
        private int _gestureEdit;
        private int _armIndex;
        // Where the elbow and the wrist were when a MOVE drag started (the anchor's frame at rest size): the elbow's takes them from there.
        private Vector3 _elbowStart;
        private Vector3 _wristStart;
        // A whole clip copied (COPY CLIP), and the label of the action it was copied from; kept across actions.
        private ActionClip _clipCopy;
        private string _clipCopyFrom;

        internal ViewerClipEditor(ViewerHoldSetup setup)
        {
            _setup = setup;
            _viewer = setup.Viewer;
            Edits = new ViewerClipEdits(this);
            Tools = new ViewerClipKeyTools(this);
            Timing = new ViewerClipTiming(this);
            Selection = new ViewerKeySelection(this);
            Parts = new ViewerClipParts(this);
            Points = new ViewerClipArmPoints(this);
            Path = new ViewerClipPath(this);
        }

        /// <summary>The working clips: every edit, undo, SAVE and REVERT.</summary>
        internal ViewerClipEdits Edits { get; }

        /// <summary>The wrist's path and the keys' crosses in the view, picked to move them with the gizmo.</summary>
        internal ViewerClipPath Path { get; }

        /// <summary>The bones that can be picked, and their dots in the view.</summary>
        internal ViewerClipParts Parts { get; }

        /// <summary>The arm as its keys put it (the body's can be bent off it by the reach): where the gizmo and the crosses sit.</summary>
        internal ViewerClipArmPoints Points { get; }

        internal ViewerActionStage Stage => _setup.Actions;

        internal ViewerHoldSetup Setup => _setup;

        /// <summary>Presets, easing and the clipboard for the selected key.</summary>
        internal ViewerClipKeyTools Tools { get; }

        /// <summary>The clip's length, marks, blends, and a stretch of keys sped up or slowed down.</summary>
        internal ViewerClipTiming Timing { get; }

        /// <summary>The keys picked on the timeline: moved, scaled, deleted and given a timing curve together.</summary>
        internal ViewerKeySelection Selection { get; }

        internal ViewerClipPart Part { get; set; } = ViewerClipPart.Hand;

        /// <summary>The finger the Finger part turns: 0 thumb to 4 pinky (<see cref="ViewerHandPose.Fingers"/>).</summary>
        internal int Finger { get; set; } = 1;

        /// <summary>The finger's joint, 1 at the knuckle.</summary>
        internal int Joint { get; set; } = 1;

        /// <summary>What the gizmo does to the picked part: the toolbar's choice on the hand and the elbow, else a turn.</summary>
        internal ViewerGizmo.Tool Tool => ToolLocked ? ViewerGizmo.Tool.Rotate : _setup.Gizmos.Tool;

        /// <summary>The part only turns: the toolbar's MOVE / TURN has no say.</summary>
        internal bool ToolLocked => Part is not (ViewerClipPart.Hand or ViewerClipPart.Elbow);

        /// <summary>The track the picked part keys: the hand's PATH when moved, HAND when turned.</summary>
        internal ActionClipChannel Channel => Part switch
        {
            ViewerClipPart.Hand => Tool == ViewerGizmo.Tool.Move ? ActionClipChannel.Path : ActionClipChannel.Hand,
            ViewerClipPart.Elbow => ActionClipChannel.Elbow,
            ViewerClipPart.Shoulder => ActionClipChannel.Shoulder,
            ViewerClipPart.Finger => ActionClipChannel.Fingers,
            ViewerClipPart.Neck or ViewerClipPart.Head => ActionClipChannel.Head,
            _ => ActionClipChannel.Torso,
        };

        /// <summary>Picks the part that keys <paramref name="channel"/> (a click on its timeline row): PATH and HAND set the gizmo's tool.</summary>
        internal void SelectChannel(ActionClipChannel channel)
        {
            switch (channel)
            {
                case ActionClipChannel.Path:
                case ActionClipChannel.Hand:
                    Select(ViewerClipPart.Hand);
                    _setup.Gizmos.Tool = channel == ActionClipChannel.Path ? ViewerGizmo.Tool.Move : ViewerGizmo.Tool.Rotate;
                    break;
                case ActionClipChannel.Elbow:
                    Select(ViewerClipPart.Elbow);
                    break;
                case ActionClipChannel.Shoulder:
                    Select(ViewerClipPart.Shoulder);
                    break;
                case ActionClipChannel.Fingers:
                    Select(ViewerClipPart.Finger);
                    break;
                case ActionClipChannel.Head:
                    Select(Part == ViewerClipPart.Neck ? ViewerClipPart.Neck : ViewerClipPart.Head);
                    break;
                default:
                    Select(Part == ViewerClipPart.Spine ? ViewerClipPart.Spine : ViewerClipPart.Chest);
                    break;
            }
        }

        internal void Select(ViewerClipPart part, int finger = -1, int joint = -1)
        {
            // The elbow comes up with MOVE, whatever the hand was last doing: it is a place first.
            if (part == ViewerClipPart.Elbow && Part != part)
            {
                _setup.Gizmos.Tool = ViewerGizmo.Tool.Move;
            }

            Part = part;
            if (OnActingArm(part))
            {
                ArmIndex = 0;
            }

            if (finger >= 0)
            {
                Finger = finger;
            }

            if (joint >= 1)
            {
                Joint = joint;
            }
        }

        // The torso's and head's keys are on the acting arm.
        private static bool OnActingArm(ViewerClipPart part) =>
            part is ViewerClipPart.Spine or ViewerClipPart.Chest or ViewerClipPart.Neck or ViewerClipPart.Head;

        internal bool IsSelected(ViewerClipPart part, int finger, int joint) =>
            Part == part && (part != ViewerClipPart.Finger || (Finger == finger && Joint == joint));

        /// <summary>The arm edited: 0 the acting one, 1 the other hand's when the clip has it.</summary>
        internal int ArmIndex
        {
            get
            {
                ActionClip clip = Clip;
                return clip != null ? Mathf.Clamp(_armIndex, 0, clip.Arms.Count - 1) : 0;
            }
            set
            {
                if (_armIndex != Mathf.Max(0, value))
                {
                    Selection.Clear();
                }

                _armIndex = Mathf.Max(0, value);
                if (_armIndex > 0 && OnActingArm(Part))
                {
                    Part = ViewerClipPart.Hand;
                }
            }
        }

        /// <summary>Something is held, edited or not yet (a gizmo handle pressed short of a drag): only Esc acts.</summary>
        internal bool Busy => Edits.Open || _gizmo.Dragging;

        internal ProceduralHumanoidAnimator Body => _viewer.ProceduralAnimator;

        /// <summary>The selected action's clip, or null while it plays its take.</summary>
        internal ActionClip Clip
        {
            get
            {
                ActionClip clip = Edits.Document?.Working;
                return clip != null && clip.Arm != null && clip.Arm.Playable ? clip : null;
            }
        }

        /// <summary>The arm edited, or null without a clip.</summary>
        internal ActionClipArm EditArm
        {
            get
            {
                ActionClip clip = Clip;
                return clip != null && clip.Arms.Count > 0 ? clip.Arms[ArmIndex] : null;
            }
        }

        /// <summary>How near the playhead a key is to be the one there.</summary>
        internal static float KeyTolerance => ViewerActionStage.FrameSeconds * 0.25f;

        /// <summary>The edited arm's track for the picked part, or null (TORSO on the other hand's arm).</summary>
        internal ActionClipTrack EditTrack => EditArm?.Track(Channel);

        /// <summary>The index of the picked track's key under the held playhead, or -1.</summary>
        internal int SelectedKey
        {
            get
            {
                ActionClipTrack track = EditTrack;
                return track == null || Stage.Playing ? -1 : track.KeyAt(Stage.Time, KeyTolerance);
            }
        }

        /// <summary>The selected key, or null.</summary>
        internal ActionClipKey SelectedKeyData
        {
            get
            {
                int key = SelectedKey;
                return key >= 0 ? EditTrack.Keys[key] : null;
            }
        }

        /// <summary>
        /// The edited arm's pose at the held playhead, to read and write (writing keys the written track there); null while the
        /// action plays or without a clip. Read again after every edit.
        /// </summary>
        internal ViewerClipPose Pose
        {
            get
            {
                ActionClip clip = Clip;
                if (clip == null || Stage.Playing || !TryPath(out PreparedClip path))
                {
                    return null;
                }

                if (_pose == null || _pose.Arm != EditArm || _pose.Version != clip.Version || Mathf.Abs(_pose.Time - Stage.Time) > 1e-6f)
                {
                    _pose = new ViewerClipPose(clip, ArmIndex, path, Stage.Time, KeyTolerance);
                }

                return _pose;
            }
        }

        // Clip and keys -----------------------------------------------------------------------------------------------------

        /// <summary>Makes the selected action's clip from its take (the body's rig plays the take to read it).</summary>
        internal void Convert()
        {
            HumanoidAction take = Stage.Take;
            if (take == null || Body == null || Body.Rig == null || Edits.Document == null)
            {
                _setup.Say("No take to convert.", ViewerStatusKind.Error);
                return;
            }

            bool made = Stage.Selected.MadeFromHold;
            ActionClip clip = made ? ViewerItemClips.Build(Body.Rig, take, Stage.Item, Stage.Selected)
                : ActionClipConversion.Convert(Body.Rig, take, name: Stage.Selected.ClipName);
            if (clip == null)
            {
                _setup.Say("No held item to make the clip from.", ViewerStatusKind.Error);
                return;
            }

            Edits.Change("convert", () =>
            {
                Edits.Document.Use(clip);
                _armIndex = 0;
            });
            Stage.Reload();
            _setup.Say($"{(made ? "Made" : "Converted")} {take.Name}: {clip.Arm.Track(ActionClipChannel.Path).Keys.Count} keys a track.",
                ViewerStatusKind.Ok);
        }

        /// <summary>Drops the clip: the take's arms play again.</summary>
        internal void UseTake()
        {
            if (Clip == null)
            {
                return;
            }

            Edits.Change("use the take", () => Edits.Document.Use(null));
            Selection.Clear();
            Stage.Reload();
            _setup.Say("Back to the take.", ViewerStatusKind.Info);
        }

        /// <summary>Adds the other hand's arm from the take (a two-handed action), or drops it.</summary>
        internal void ToggleOtherArm()
        {
            ActionClip clip = Clip;
            HumanoidAction take = Stage.Take;
            if (clip == null || take == null || Body == null || Body.Rig == null)
            {
                return;
            }

            bool drop = clip.Arms.Count > 1;
            Edits.Change(drop ? "drop the other arm" : "add the other arm", () =>
            {
                if (drop)
                {
                    clip.RemoveArm(1);
                    _armIndex = 0;
                    _setup.Say("Dropped the other arm: the take moves it.", ViewerStatusKind.Info);
                    return;
                }

                ActionClipArm other = ActionClipConversion.ConvertArm(Body.Rig, take, !clip.Arm.Left, false);
                foreach (ActionClipTrack track in other.Tracks)
                {
                    foreach (ActionClipKey key in track.Keys)
                    {
                        key.Time = clip.ClipTime(key.Time);
                    }
                }

                clip.AddArm(other);
                ArmIndex = 1;
                _setup.Say($"Added the other arm: {other.Track(ActionClipChannel.Path).Keys.Count} keys a track.", ViewerStatusKind.Ok);
            });
            Stage.Reload();
        }

        /// <summary>The action a whole clip was copied from (its label), or null with none copied.</summary>
        internal string ClipCopyFrom => _clipCopy != null ? _clipCopyFrom : null;

        /// <summary>Copies the whole clip, to paste onto another action (<see cref="PasteClip"/>).</summary>
        internal void CopyClip()
        {
            ActionClip clip = Clip;
            if (clip == null)
            {
                return;
            }

            _clipCopy = clip.Clone();
            _clipCopyFrom = Stage.Selected.Label;
            _setup.Say($"Copied the {_clipCopyFrom} clip: pick an action and paste it.", ViewerStatusKind.Ok);
        }

        /// <summary>
        /// The copied clip becomes this action's (replacing its clip, or its take's arms): the arms, length, blends and speed, on this
        /// action's marks and take (<see cref="ActionClip.CopyFor"/>). One undo step.
        /// </summary>
        internal void PasteClip()
        {
            HumanoidAction take = Stage.Take;
            if (_clipCopy == null || take == null || Edits.Document == null)
            {
                return;
            }

            ActionClip pasted = _clipCopy.CopyFor(Stage.Selected.ClipName, take);
            Edits.Change("paste the clip", () =>
            {
                Edits.Document.Use(pasted);
                _armIndex = 0;
            });
            Selection.Clear();
            Stage.Reload();
            _setup.Say($"Pasted the {_clipCopyFrom} clip onto {Stage.Selected.Label}.", ViewerStatusKind.Ok);
        }

        /// <summary>A key on the picked track at the playhead, where the clip already is there: it changes nothing until it is edited.</summary>
        internal void AddKey()
        {
            ViewerClipPose pose = Pose;
            if (pose == null || SelectedKey >= 0)
            {
                return;
            }

            Edits.Change("add a key", () =>
            {
                Transform bone = Channel is ActionClipChannel.Path or ActionClipChannel.Elbow ? null : Parts.BoneOf(Part, Finger, Joint);
                if (bone != null)
                {
                    pose.Hold(bone, Body.KeyedRotation(bone));
                }

                ActionClipTrack track = EditTrack;
                if (track != null)
                {
                    pose.KeyFor(track);
                }
            });
        }

        /// <summary>Holds at the picked track's next key after the playhead (<paramref name="direction"/> 1) or the one before (-1).</summary>
        internal void StepKey(int direction)
        {
            ActionClipTrack track = EditTrack;
            if (track == null)
            {
                return;
            }

            float now = Stage.Time;
            List<ActionClipKey> keys = track.Keys;
            for (int i = 0; i < keys.Count; i++)
            {
                int k = direction > 0 ? i : keys.Count - 1 - i;
                if (direction > 0 ? keys[k].Time > now + KeyTolerance : keys[k].Time < now - KeyTolerance)
                {
                    Stage.Hold(keys[k].Time);
                    return;
                }
            }
        }

        /// <summary>Deletes the keys picked on the timeline, else the picked track's key at the playhead.</summary>
        internal void DeleteKey()
        {
            if (Selection.Any)
            {
                Selection.Delete();
                return;
            }

            ActionClip clip = Clip;
            ActionClipTrack track = EditTrack;
            int key = SelectedKey;
            if (clip == null || key < 0)
            {
                return;
            }

            bool removed = false;
            Edits.Change("delete a key", () => removed = clip.RemoveKey(track, key));
            if (!removed)
            {
                _setup.Say("A track keeps one key at least.", ViewerStatusKind.Error);
            }
        }

        // The view -----------------------------------------------------------------------------------------------------------

        /// <summary>What the editor shows now: the playhead, the arm, the picked part and the stretch; kept with each undo step.</summary>
        internal ViewerClipView View => new()
        {
            Time = Stage.Time,
            Arm = ArmIndex,
            Part = Part,
            Finger = Finger,
            Joint = Joint,
            Selected = Selection.Snapshot(),
        };

        /// <summary>Shows <paramref name="view"/> again, held at its time.</summary>
        internal void Show(ViewerClipView view)
        {
            _armIndex = view.Arm;
            Select(view.Part, view.Finger, view.Joint);
            Selection.Set(view.Selected);
            Stage.Hold(view.Time);
            Stage.Reload();
        }

        /// <summary>Lets go of the gizmo's and the path's drags, whatever they held.</summary>
        internal void DropDrags()
        {
            _gizmo.Cancel();
            _gestureEdit = 0;
            Path.Cancel();
        }

        /// <summary>The action changed or the mode was left: an open edit is dropped; each action keeps its own clip and steps.</summary>
        internal void Forget()
        {
            Edits.Cancel();
            DropDrags();
            _armIndex = 0;
            Selection.Clear();
        }

        // The gizmo ----------------------------------------------------------------------------------------------------------

        /// <summary>Every frame: drags the gizmo on the selected key's part; a drag from press to release is one undo step.</summary>
        internal void Tick()
        {
            ViewerGizmo.Pointer pointer = ViewerHoldGizmos.ReadPointer();
            if (Edits.Open && !pointer.Held)
            {
                // Every edit here is a drag of the left button: let go anywhere (off the panel too) closes it.
                _gizmo.Cancel();
                _gestureEdit = 0;
                Edits.End();
            }

            Camera camera = _viewer.View.Camera;
            if (camera == null || !_setup.Gizmos.Shown)
            {
                _gizmo.Cancel();
                Path.Cancel();
                CloseGesture();
                return;
            }

            if (pointer.Cancel && CancelDrag())
            {
                return;
            }

            if (Stage.Playing || !TryBuildFrame(out Transform bone))
            {
                _gizmo.Cancel();
                CloseGesture();
                PickOffGizmo(camera, pointer);
                return;
            }

            // A handle takes a drag even over a cross (an elbow's bunch round the gizmo); a press that never dragged is a click.
            bool pressed = _gizmo.Dragging && !_gizmo.Moving;
            if (_gizmo.Tick(camera, _frame, pointer, out Vector3 move, out Quaternion turn))
            {
                if (_gestureEdit == 0)
                {
                    _gestureEdit = Edits.Begin(Tool == ViewerGizmo.Tool.Move ? "a move" : "a turn");
                    if (Points.TryNow(out _, out Vector3 elbow, out Vector3 wrist) && Points.TryFrame(out Transform anchor, out float scale, out _))
                    {
                        _elbowStart = ViewerClipArmPoints.Local(anchor, scale, elbow);
                        _wristStart = ViewerClipArmPoints.Local(anchor, scale, wrist);
                    }

                    if (MovesPicked)
                    {
                        Path.BeginMove();
                    }
                }

                Apply(bone, move, turn);
            }

            if (!_gizmo.Dragging)
            {
                CloseGesture();
                if (pressed && !pointer.Held)
                {
                    Path.Press(camera, pointer.Screen);
                }

                PickOffGizmo(camera, pointer);
            }
        }

        /// <summary>
        /// Lets go of whatever is held (Esc, or the right button in the view): a gizmo handle, a key's cross, a timeline key, mark
        /// or speed point, the open-ness slider. What it moved is put back and leaves no undo step. False when nothing was held.
        /// </summary>
        internal bool CancelDrag()
        {
            if (!_gizmo.Dragging && !Edits.Open)
            {
                return false;
            }

            bool moved = Edits.Open;
            // The edit first: the drags see their token gone and stop without closing it.
            Edits.Cancel();
            DropDrags();
            _setup.Say(moved ? "Cancelled the drag: put back." : "Let go.", ViewerStatusKind.Info);
            return true;
        }

        /// <summary>Off the gizmo: a key's cross takes the pointer first, then a joint's dot picks that bone.</summary>
        private void PickOffGizmo(Camera camera, ViewerGizmo.Pointer pointer)
        {
            if (_gizmo.Hover >= 0 || Clip == null || PlaysMirrored())
            {
                Path.Cancel();
                return;
            }

            if (!Path.Tick(camera, pointer) && pointer.Down && !pointer.Blocked)
            {
                Parts.Pick(camera, pointer.Screen);
            }
        }

        /// <summary>The gizmo was let go (or lost its key): its drag's edit closes, one undo step if it moved anything.</summary>
        private void CloseGesture()
        {
            if (Edits.Owns(_gestureEdit))
            {
                Edits.End();
            }

            _gestureEdit = 0;
            Path.EndMove();
        }

        /// <summary>The edited arm's side on the body: its chain, shoulder and the bone its wrist and elbow are kept in.</summary>
        internal bool TryGetSide(out TwoBoneChain chain, out Transform shoulder, out Transform anchor)
        {
            ProceduralRig rig = Body != null ? Body.Rig : null;
            ActionClipArm arm = EditArm;
            chain = default;
            shoulder = null;
            anchor = null;
            if (rig == null || arm == null)
            {
                return false;
            }

            chain = arm.Left ? rig.ArmLeft : rig.ArmRight;
            shoulder = arm.Left ? rig.ShoulderLeft : rig.ShoulderRight;
            anchor = (shoulder != null ? shoulder : chain.Upper).parent;
            return true;
        }

        /// <summary>The selected part's bone, and the gizmo on it (the body's axes); false when nothing can be edited.</summary>
        private bool TryBuildFrame(out Transform bone)
        {
            bone = null;
            ProceduralRig rig = Body != null ? Body.Rig : null;
            if (rig == null || Clip == null || PlaysMirrored() || !TryGetSide(out _, out _, out _))
            {
                return false;
            }

            bone = Parts.BoneOf(Part, Finger, Joint);
            if (bone == null || !Parts.Available(Part, Finger, Joint))
            {
                return false;
            }

            // LOCAL: the bone's own axes (the elbow's: X its hinge, so the red ring bends it); WORLD: the world's. The hand and the
            // elbow sit where the keys put them, on the crosses: the reach can bend the body's arm off them.
            Quaternion axes = _setup.Gizmos.Local ? bone.rotation : Quaternion.identity;
            Vector3 at = bone.position;
            if (Part == ViewerClipPart.Hand && Points.TryNow(out _, out _, out Vector3 wrist))
            {
                at = wrist;
            }
            else if (Part == ViewerClipPart.Elbow && Points.TryElbowAxes(out Vector3 elbow, out _, out Vector3 bend, out Vector3 forearm))
            {
                at = elbow;
                axes = _setup.Gizmos.Local ? Quaternion.LookRotation(forearm, bend) : axes;
            }

            _frame.Anchor = at;
            _frame.Axes[0] = axes * Vector3.right;
            _frame.Axes[1] = axes * Vector3.up;
            _frame.Axes[2] = axes * Vector3.forward;
            _frame.Tool = Tool;
            _frame.FollowDrag = Tool == ViewerGizmo.Tool.Move;
            return true;
        }

        /// <summary>
        /// A drag at the playhead, on the edited tracks' keys there (made when they have none): a move of the wrist (in the chest's
        /// frame); the elbow put toward the pointer (<see cref="ViewerClipArmPoints.TryReach"/>), or the arm bent at it (the forearm turned about the elbow, the wrist with
        /// it: PATH and ELBOW keyed); or a turn of a bone (in its own frame).
        /// </summary>
        private void Apply(Transform bone, Vector3 move, Quaternion turn)
        {
            ViewerClipPose pose = Pose;
            if (pose == null || !Points.TryFrame(out Transform anchor, out float scale, out TwoBoneChain chain))
            {
                return;
            }

            Quaternion toLocal = Quaternion.Inverse(anchor.rotation);
            if (Path.Moving)
            {
                Path.MoveBy(toLocal * _gizmo.DraggedMove / scale);
                return;
            }

            switch (Part)
            {
                case ViewerClipPart.Hand when Tool == ViewerGizmo.Tool.Move:
                    pose.Hand += toLocal * move / scale;
                    break;
                case ViewerClipPart.Elbow when Tool == ViewerGizmo.Tool.Move:
                    if (Points.TryReach(_elbowStart + (toLocal * _gizmo.DraggedMove / scale), _wristStart, out Vector3 to, out Vector3 reach))
                    {
                        // A swing leaves the wrist where it is, and PATH without a key. The wrist first: the side is off its line.
                        if ((pose.Hand - reach).sqrMagnitude > 1e-6f)
                        {
                            pose.Hand = reach;
                        }

                        pose.Elbow = to;
                    }

                    break;
                case ViewerClipPart.Elbow:
                    if (Points.TryNow(out _, out Vector3 elbow, out Vector3 wrist))
                    {
                        // From where the hand can be: a wrist keyed past the arm's reach turns as if the arm were straight to it.
                        Vector3 reached = elbow + ((wrist - elbow).normalized * chain.LowerLength);
                        pose.Hand = ViewerClipArmPoints.Local(anchor, scale, elbow + (turn * (reached - elbow)));
                        pose.Elbow = ViewerClipArmPoints.Local(anchor, scale, elbow);
                    }

                    break;
                default:
                    pose.Hold(bone, Body.KeyedRotation(bone));
                    if (pose.TryGetRotation(bone.name, out Quaternion rotation))
                    {
                        pose.SetRotation(bone.name, rotation * (Quaternion.Inverse(bone.rotation) * turn * bone.rotation));
                    }

                    break;
            }
        }

        /// <summary>MOVE on the hand or the elbow with the playhead on a picked key: the drag moves every picked key of that track.</summary>
        private bool MovesPicked => Tool == ViewerGizmo.Tool.Move && (Part is ViewerClipPart.Hand or ViewerClipPart.Elbow)
            && Path.PickedAt(Stage.Time);

        internal bool PlaysMirrored() => Body != null && Body.PlayingActionMirrored;

        // Drawing ------------------------------------------------------------------------------------------------------------

        /// <summary>The wrist's path and keys (<see cref="Path"/>), the arm at the keys either side, the joints' dots and the gizmo.</summary>
        internal void Draw()
        {
            ActionClip clip = Clip;
            Camera camera = _viewer.View.Camera;
            if (clip == null || camera == null || Body == null || Body.Rig == null || PlaysMirrored()
                || !TryGetSide(out _, out _, out Transform anchor))
            {
                return;
            }

            Path.Draw(camera);
            DrawGhosts(EditArm, anchor, Body.Rig.BodyScale);
            DrawClipArm();
            if (!_setup.Gizmos.Shown)
            {
                return;
            }

            Parts.Draw(camera);
            if (!Stage.Playing && TryBuildFrame(out _))
            {
                _gizmo.Draw(camera, _frame);
            }
        }

        /// <summary>
        /// The arm the keys make at the held playhead, faint (the body's can be bent off it by the reach), and with the elbow picked
        /// the ring it can swing round, the shoulder and the wrist where they are.
        /// </summary>
        private void DrawClipArm()
        {
            if (Stage.Playing || !Points.TryNow(out Vector3 shoulder, out Vector3 elbow, out Vector3 wrist))
            {
                return;
            }

            ProceduralDebugLines.Add(shoulder, elbow, ClipArmColor);
            ProceduralDebugLines.Add(elbow, wrist, ClipArmColor);
            Vector3 limb = wrist - shoulder;
            if (Part != ViewerClipPart.Elbow || limb.sqrMagnitude < 1e-8f)
            {
                return;
            }

            Vector3 axis = limb.normalized;
            Vector3 centre = shoulder + Vector3.Project(elbow - shoulder, axis);
            ProceduralDebugLines.Circle(centre, axis, Vector3.Distance(elbow, centre), SwingColor, 40);
        }

        /// <summary>Faint arms (shoulder, elbow, wrist) at the picked track's keys just before and just after the playhead.</summary>
        private void DrawGhosts(ActionClipArm arm, Transform anchor, float scale)
        {
            ActionClipTrack track = EditTrack;
            if (track == null || !TryPath(out PreparedClip path))
            {
                return;
            }

            float now = Stage.Time;
            float before = float.NaN;
            float after = float.NaN;
            foreach (ActionClipKey key in track.Keys)
            {
                if (key.Time < now - KeyTolerance)
                {
                    before = key.Time;
                }
                else if (key.Time > now + KeyTolerance && float.IsNaN(after))
                {
                    after = key.Time;
                }
            }

            DrawGhost(path, arm, before, anchor, scale, GhostBefore);
            DrawGhost(path, arm, after, anchor, scale, GhostAfter);
        }

        private void DrawGhost(PreparedClip path, ActionClipArm arm, float time, Transform anchor, float scale, Color color)
        {
            if (float.IsNaN(time))
            {
                return;
            }

            path.Sample(ArmIndex, time, out Vector3 hand, out Vector3 elbowPoint);
            Vector3 Point(Vector3 local) => anchor.position + (anchor.rotation * (local * scale));
            Vector3 shoulder = Point(arm.Pivot);
            Vector3 elbow = Point(elbowPoint);
            Vector3 wrist = Point(hand);
            ProceduralDebugLines.Add(shoulder, elbow, color);
            ProceduralDebugLines.Add(elbow, wrist, color);
            ProceduralDebugLines.Cross(wrist, 0.025f, color);
        }

        /// <summary>The clip on the body unmirrored, for its path and for sampling (made again after each edit).</summary>
        internal bool TryPath(out PreparedClip path)
        {
            ActionClip clip = Clip;
            if (clip == null || Body == null || Body.Rig == null)
            {
                path = null;
                return false;
            }

            if (_path == null || _path.Source != clip || _path.Version != clip.Version)
            {
                _path = PreparedClip.Prepare(Body.Rig, Array.Empty<Transform>(), clip, false);
            }

            path = _path;
            return path != null;
        }
    }
}
