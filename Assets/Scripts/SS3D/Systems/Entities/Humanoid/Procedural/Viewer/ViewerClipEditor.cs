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
        /// <summary>Which way the elbow bends (moves only).</summary>
        Elbow,
        /// <summary>The shoulder girdle's turn.</summary>
        Shoulder,
        /// <summary>One joint of one finger.</summary>
        Finger,
        /// <summary>The spine's turn (the acting arm's keys hold the torso).</summary>
        Spine,
        /// <summary>The chest's turn.</summary>
        Chest,
    }

    /// <summary>
    /// The Actions mode's clip editing: turns the selected action's take into an <see cref="ActionClip"/> (CONVERT), and edits its
    /// keys. The key under the held playhead is the selected one; the gizmo in the view moves its hand or elbow, or turns its
    /// hand, shoulder, a finger joint or the torso (the toolbar's MOVE / TURN and LOCAL / WORLD axes, shared with the hold editor),
    /// each drag one undo step; a click on a joint's dot picks that bone (<see cref="ViewerClipParts"/>). Keys are added at the playhead, deleted, and moved on
    /// the timeline. The edited arm's wrist path over the whole clip is drawn, a cross at each key, and the arm at the keys either
    /// side of the playhead faintly. <see cref="Tools"/> has the key presets and clipboard, <see cref="Timing"/> the clip's timing.
    /// SAVE writes the action library; until then the edits live on the loaded asset (as the hold editor's do).
    /// </summary>
    internal sealed class ViewerClipEditor
    {
        private const int MaxUndo = 64;
        private static readonly Color GhostBefore = new(0.45f, 0.7f, 1f);
        private static readonly Color GhostAfter = new(1f, 0.55f, 0.45f);

        private readonly ProceduralAnimationViewer _viewer;
        private readonly ViewerHoldSetup _setup;
        private readonly ViewerGizmo _gizmo = new();
        private readonly ViewerGizmo.Frame _frame = new();
        private readonly List<ActionClip> _undo = new();
        private readonly List<ActionClip> _redo = new();

        private PreparedClip _path;
        private ActionClip _gestureBefore;
        private bool _gestureOpen;
        private bool _gestureHadClip;
        private int _armIndex;
        // A whole clip copied (COPY CLIP), and the label of the action it was copied from; kept across actions.
        private ActionClip _clipCopy;
        private string _clipCopyFrom;

        internal ViewerClipEditor(ViewerHoldSetup setup)
        {
            _setup = setup;
            _viewer = setup.Viewer;
            Tools = new ViewerClipKeyTools(this);
            Timing = new ViewerClipTiming(this);
            Parts = new ViewerClipParts(this);
            Path = new ViewerClipPath(this);
        }

        /// <summary>The wrist's path and the keys' crosses in the view, dragged to edit the motion.</summary>
        internal ViewerClipPath Path { get; }

        /// <summary>The bones that can be picked, and their dots in the view.</summary>
        internal ViewerClipParts Parts { get; }

        internal ViewerActionStage Stage => _setup.Actions;

        internal ViewerHoldSetup Setup => _setup;

        /// <summary>Presets, easing and the clipboard for the selected key.</summary>
        internal ViewerClipKeyTools Tools { get; }

        /// <summary>The clip's length, marks, blends, and a stretch of keys sped up or slowed down.</summary>
        internal ViewerClipTiming Timing { get; }

        internal ViewerClipPart Part { get; set; } = ViewerClipPart.Hand;

        /// <summary>The finger the Finger part turns: 0 thumb to 4 pinky (<see cref="ViewerHandPose.Fingers"/>).</summary>
        internal int Finger { get; set; } = 1;

        /// <summary>The finger's joint, 1 at the knuckle.</summary>
        internal int Joint { get; set; } = 1;

        /// <summary>What the gizmo does to the picked part: the toolbar's choice on the hand, else the only thing the part does.</summary>
        internal ViewerGizmo.Tool Tool => Part switch
        {
            ViewerClipPart.Hand => _setup.Gizmos.Tool,
            ViewerClipPart.Elbow => ViewerGizmo.Tool.Move,
            _ => ViewerGizmo.Tool.Rotate,
        };

        /// <summary>The part only moves or only turns: the toolbar's MOVE / TURN has no say.</summary>
        internal bool ToolLocked => Part != ViewerClipPart.Hand;

        internal void Select(ViewerClipPart part, int finger = -1, int joint = -1)
        {
            Part = part;
            if (finger >= 0)
            {
                Finger = finger;
            }

            if (joint >= 1)
            {
                Joint = joint;
            }
        }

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
            set => _armIndex = Mathf.Max(0, value);
        }

        /// <summary>There are edits SAVE has not written.</summary>
        internal bool Dirty { get; private set; }

        internal bool CanUndo => _undo.Count > 0;

        internal bool CanRedo => _redo.Count > 0;

        internal ProceduralHumanoidAnimator Body => _viewer.ProceduralAnimator;

        private HumanoidActionLibrary Library => Body != null ? Body.ActionLibrary : null;

        /// <summary>The selected action's clip, or null while it plays its take.</summary>
        internal ActionClip Clip => Library != null && Library.TryGetClip(Stage.Selected.ClipName, out ActionClip clip) ? clip : null;

        /// <summary>The arm edited, or null without a clip.</summary>
        internal ActionClipArm EditArm
        {
            get
            {
                ActionClip clip = Clip;
                return clip != null && clip.Arms.Count > 0 ? clip.Arms[ArmIndex] : null;
            }
        }

        /// <summary>The index of the edited arm's key under the held playhead, or -1.</summary>
        internal int SelectedKey
        {
            get
            {
                ActionClipArm arm = EditArm;
                return arm == null || Stage.Playing ? -1 : arm.KeyAt(Stage.Time, ViewerActionStage.FrameSeconds * 0.25f);
            }
        }

        /// <summary>The selected key, or null.</summary>
        internal ActionClipKey SelectedKeyData
        {
            get
            {
                int key = SelectedKey;
                return key >= 0 ? EditArm.Keys[key] : null;
            }
        }

        // Clip and keys -----------------------------------------------------------------------------------------------------

        /// <summary>Makes the selected action's clip from its take (the body's rig plays the take to read it).</summary>
        internal void Convert()
        {
            HumanoidAction take = Stage.Take;
            if (take == null || Body == null || Body.Rig == null || Library == null)
            {
                _setup.Say("No take to convert.", ViewerStatusKind.Error);
                return;
            }

            PushUndo();
            ActionClip clip = ActionClipConversion.Convert(Body.Rig, take, name: Stage.Selected.ClipName);
            Library.SetClip(clip);
            _armIndex = 0;
            Edited();
            Stage.Reload();
            _setup.Say($"Converted {take.Name}: {clip.Arm.Keys.Count} keys.", ViewerStatusKind.Ok);
        }

        /// <summary>Drops the clip: the take's arms play again.</summary>
        internal void UseTake()
        {
            if (Clip == null)
            {
                return;
            }

            PushUndo();
            Library.RemoveClip(Stage.Selected.ClipName);
            Timing.ClearRange();
            Edited();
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

            PushUndo();
            if (clip.Arms.Count > 1)
            {
                clip.RemoveArm(1);
                _armIndex = 0;
                _setup.Say("Dropped the other arm: the take moves it.", ViewerStatusKind.Info);
            }
            else
            {
                ActionClipArm other = ActionClipConversion.ConvertArm(Body.Rig, take, !clip.Arm.Left, false);
                foreach (ActionClipKey key in other.Keys)
                {
                    key.Time = clip.ClipTime(key.Time);
                }

                clip.AddArm(other);
                _armIndex = 1;
                _setup.Say($"Added the other arm: {other.Keys.Count} keys.", ViewerStatusKind.Ok);
            }

            Edited();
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
            if (_clipCopy == null || take == null || Library == null)
            {
                return;
            }

            PushUndo();
            ActionClip pasted = _clipCopy.CopyFor(Stage.Selected.ClipName, take);
            ActionClip clip = Clip;
            if (clip != null)
            {
                clip.CopyFrom(pasted);
            }
            else
            {
                Library.SetClip(pasted);
            }

            _armIndex = 0;
            Timing.ClearRange();
            Edited();
            Stage.Reload();
            _setup.Say($"Pasted the {_clipCopyFrom} clip onto {Stage.Selected.Label}: {pasted.Arm.Keys.Count} keys.", ViewerStatusKind.Ok);
        }

        internal void Save()
        {
            _viewer.ClipCapture.SaveActionLibrary();
            Dirty = false;
            _setup.Say("Saved the action library.", ViewerStatusKind.Ok);
        }

        /// <summary>A key at the playhead, where the clip already is there: adding it changes nothing until it is edited.</summary>
        internal void AddKey()
        {
            ActionClip clip = Clip;
            if (clip == null || SelectedKey >= 0 || !TryPath(out PreparedClip path))
            {
                return;
            }

            PushUndo();
            clip.InsertKey(EditArm, SampleKey(path, Stage.Time));
            Edited();
        }

        /// <summary>Holds at the edited arm's next key after the playhead (<paramref name="direction"/> 1) or the one before (-1).</summary>
        internal void StepKey(int direction)
        {
            ActionClipArm arm = EditArm;
            if (arm == null)
            {
                return;
            }

            float now = Stage.Time;
            float near = ViewerActionStage.FrameSeconds * 0.25f;
            List<ActionClipKey> keys = arm.Keys;
            for (int i = 0; i < keys.Count; i++)
            {
                int k = direction > 0 ? i : keys.Count - 1 - i;
                if (direction > 0 ? keys[k].Time > now + near : keys[k].Time < now - near)
                {
                    Stage.Hold(keys[k].Time);
                    return;
                }
            }
        }

        /// <summary>The edited arm as the clip has it at <paramref name="time"/>, as a key.</summary>
        internal ActionClipKey SampleKey(PreparedClip path, float time)
        {
            int arm = ArmIndex;
            path.Sample(arm, time, out Vector3 hand, out Vector3 elbow);
            Quaternion[] rotations = (Quaternion[])path.Arms[arm].Scratch.Clone();
            return new ActionClipKey { Time = time, Hand = hand, Elbow = elbow, Rotations = rotations };
        }

        internal void DeleteKey()
        {
            ActionClip clip = Clip;
            int key = SelectedKey;
            if (clip == null || key < 0)
            {
                return;
            }

            PushUndo();
            if (!clip.RemoveKey(EditArm, key))
            {
                _undo.RemoveAt(_undo.Count - 1);
                _setup.Say("A clip keeps two keys at least.", ViewerStatusKind.Error);
                return;
            }

            Edited();
        }

        /// <summary>The timeline grabbed a key: the drag is one undo step.</summary>
        internal void BeginKeyDrag() => PushUndo();

        /// <summary>Moves key <paramref name="index"/> to <paramref name="time"/> (a frame clear of its neighbours) and holds there.</summary>
        internal void MoveKey(int index, float time)
        {
            ActionClip clip = Clip;
            ActionClipArm arm = EditArm;
            if (clip == null || index < 0 || index >= arm.Keys.Count)
            {
                return;
            }

            float moved = clip.MoveKey(arm, index, time, ViewerActionStage.FrameSeconds);
            Edited();
            Stage.Hold(moved);
        }

        // Undo ---------------------------------------------------------------------------------------------------------------

        internal void Undo() => Step(_undo, _redo, "Undid");

        internal void Redo() => Step(_redo, _undo, "Redid");

        /// <summary>The clip as it is now (null: none), before an edit.</summary>
        internal void PushUndo()
        {
            _undo.Add(Clip?.Clone());
            if (_undo.Count > MaxUndo)
            {
                _undo.RemoveAt(0);
            }

            _redo.Clear();
        }

        /// <summary>The last undo step was taken for an edit that did not happen.</summary>
        internal void DropUndo()
        {
            if (_undo.Count > 0)
            {
                _undo.RemoveAt(_undo.Count - 1);
            }
        }

        private void Step(List<ActionClip> from, List<ActionClip> to, string verb)
        {
            if (from.Count == 0)
            {
                _setup.Say("Nothing to " + (verb == "Undid" ? "undo." : "redo."), ViewerStatusKind.Info);
                return;
            }

            ActionClip restore = from[from.Count - 1];
            from.RemoveAt(from.Count - 1);
            to.Add(Clip?.Clone());
            Restore(restore);
            _setup.Say($"{verb} a clip edit.", ViewerStatusKind.Info);
        }

        private void Restore(ActionClip state)
        {
            if (Library == null)
            {
                return;
            }

            ActionClip clip = Clip;
            if (state == null)
            {
                Library.RemoveClip(Stage.Selected.ClipName);
            }
            else if (clip != null)
            {
                clip.CopyFrom(state);
            }
            else
            {
                Library.SetClip(state.Clone());
            }

            Edited();
            Stage.Reload();
        }

        /// <summary>The action changed: the undo steps and the range were the last one's.</summary>
        internal void Forget()
        {
            _undo.Clear();
            _redo.Clear();
            _gizmo.Cancel();
            _gestureOpen = false;
            _armIndex = 0;
            Path.Cancel();
            Timing.ClearRange();
        }

        internal void Edited()
        {
            Dirty = true;
        }

        // The gizmo ----------------------------------------------------------------------------------------------------------

        /// <summary>Every frame: drags the gizmo on the selected key's part; a drag from press to release is one undo step.</summary>
        internal void Tick()
        {
            ViewerGizmo.Pointer pointer = ViewerHoldGizmos.ReadPointer();
            Camera camera = _viewer.View.Camera;
            int key = SelectedKey;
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

            // A key's cross being dragged keeps the pointer until it is let go.
            if (Path.Dragging)
            {
                Path.Tick(camera, pointer);
                return;
            }

            if (key < 0 || !TryBuildFrame(out Transform bone))
            {
                _gizmo.Cancel();
                CloseGesture();
                PickOffGizmo(camera, pointer);
                return;
            }

            if (pointer.Down && !_gizmo.Dragging)
            {
                _gestureBefore = Clip?.Clone();
                _gestureHadClip = true;
            }

            if (_gizmo.Tick(camera, _frame, pointer, out Vector3 move, out Quaternion turn))
            {
                if (!_gestureOpen && _gestureHadClip)
                {
                    _undo.Add(_gestureBefore);
                    _redo.Clear();
                    _gestureOpen = true;
                }

                Apply(Clip, key, bone, move, turn);
            }

            if (!_gizmo.Dragging)
            {
                CloseGesture();
                PickOffGizmo(camera, pointer);
            }
        }

        /// <summary>
        /// Lets go of a held gizmo handle or key cross (Esc, the right button) and puts back what the drag moved, its undo step
        /// with it. False when nothing was held.
        /// </summary>
        internal bool CancelDrag()
        {
            if (!_gizmo.Dragging && !Path.Dragging)
            {
                return false;
            }

            bool restore = _gestureOpen || Path.Moved;
            _gizmo.Cancel();
            // A cross that moved nothing drops its undo step here; one that moved keeps it for the undo below.
            Path.Cancel();
            CloseGesture();
            if (restore)
            {
                Undo();
                _redo.Clear();
            }

            _setup.Say(restore ? "Cancelled the drag: put back." : "Let go.", ViewerStatusKind.Info);
            return true;
        }

        /// <summary>Off the gizmo: a key's cross or the path takes the pointer first, then a joint's dot picks that bone.</summary>
        private void PickOffGizmo(Camera camera, ViewerGizmo.Pointer pointer)
        {
            if (_gizmo.Hover >= 0 || Clip == null || PlaysMirrored())
            {
                return;
            }

            if (!Path.Tick(camera, pointer) && pointer.Down && !pointer.Blocked)
            {
                Parts.Pick(camera, pointer.Screen);
            }
        }

        private void CloseGesture()
        {
            _gestureOpen = false;
            _gestureHadClip = false;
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

            // LOCAL: the bone's own axes; WORLD: the world's.
            Quaternion axes = _setup.Gizmos.Local ? bone.rotation : Quaternion.identity;
            _frame.Anchor = bone.position;
            _frame.Axes[0] = axes * Vector3.right;
            _frame.Axes[1] = axes * Vector3.up;
            _frame.Axes[2] = axes * Vector3.forward;
            _frame.Tool = Tool;
            _frame.FollowDrag = false;
            return true;
        }

        /// <summary>A drag on the key: a move of the wrist or elbow (in the chest's frame), or a turn of a bone (in its own frame).</summary>
        private void Apply(ActionClip clip, int index, Transform bone, Vector3 move, Quaternion turn)
        {
            ProceduralRig rig = Body.Rig;
            ActionClipArm arm = EditArm;
            ActionClipKey key = arm.Keys[index];
            TryGetSide(out _, out _, out Transform anchor);
            Vector3 local = Quaternion.Inverse(anchor.rotation) * move / Mathf.Max(0.01f, rig.BodyScale);
            switch (Part)
            {
                case ViewerClipPart.Hand when Tool == ViewerGizmo.Tool.Move:
                    key.Hand += local;
                    break;
                case ViewerClipPart.Elbow:
                    key.Elbow += local;
                    break;
                default:
                    int b = arm.IndexOf(bone.name);
                    if (b < 0 || b >= key.Rotations.Length)
                    {
                        return;
                    }

                    key.Rotations[b] = key.Rotations[b] * (Quaternion.Inverse(bone.rotation) * turn * bone.rotation);
                    break;
            }

            clip.Touch();
            Edited();
        }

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
            int selected = SelectedKey;
            if (!_setup.Gizmos.Shown)
            {
                return;
            }

            Parts.Draw(camera);
            if (selected >= 0 && TryBuildFrame(out _))
            {
                _gizmo.Draw(camera, _frame);
            }
        }

        /// <summary>Faint arms (shoulder, elbow, wrist) at the keys just before and just after the playhead.</summary>
        private void DrawGhosts(ActionClipArm arm, Transform anchor, float scale)
        {
            float now = Stage.Time;
            float near = ViewerActionStage.FrameSeconds * 0.25f;
            ActionClipKey before = null;
            ActionClipKey after = null;
            foreach (ActionClipKey key in arm.Keys)
            {
                if (key.Time < now - near)
                {
                    before = key;
                }
                else if (key.Time > now + near && after == null)
                {
                    after = key;
                }
            }

            DrawGhost(arm, before, anchor, scale, GhostBefore);
            DrawGhost(arm, after, anchor, scale, GhostAfter);
        }

        private static void DrawGhost(ActionClipArm arm, ActionClipKey key, Transform anchor, float scale, Color color)
        {
            if (key == null)
            {
                return;
            }

            Vector3 Point(Vector3 local) => anchor.position + (anchor.rotation * (local * scale));
            Vector3 shoulder = Point(arm.Pivot);
            Vector3 elbow = Point(key.Elbow);
            Vector3 wrist = Point(key.Hand);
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
