using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>What the clip editor's gizmo moves or turns on the selected key.</summary>
    internal enum ViewerClipPart
    {
        /// <summary>Where the wrist goes (the arm is solved onto it).</summary>
        Wrist,
        /// <summary>Which way the elbow bends.</summary>
        Elbow,
        /// <summary>The hand's turn at the wrist.</summary>
        Hand,
        /// <summary>The shoulder girdle's turn.</summary>
        Shoulder,
        /// <summary>One joint of one finger.</summary>
        Finger,
    }

    /// <summary>
    /// The Actions mode's clip editing: turns the selected action's take into an <see cref="ActionClip"/> (CONVERT), and edits its
    /// keys. The key under the held playhead is the selected one; the gizmo in the view moves its wrist or elbow, or turns its
    /// hand, shoulder or a finger joint, each drag one undo step. Keys are added at the playhead, deleted, and moved on the
    /// timeline. The wrist's path over the whole clip is drawn, a dot at each key. SAVE writes the action library; until then
    /// the edits live on the loaded asset (as the hold editor's do).
    /// </summary>
    internal sealed class ViewerClipEditor
    {
        private const int MaxUndo = 64;
        private const int PathSamples = 48;

        private static readonly Color PathColor = new(1f, 0.74f, 0.25f);
        private static readonly Color KeyColor = new(1f, 0.9f, 0.4f);
        private static readonly Color SelectedColor = new(1f, 1f, 1f);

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

        internal ViewerClipEditor(ViewerHoldSetup setup)
        {
            _setup = setup;
            _viewer = setup.Viewer;
        }

        private ViewerActionStage Stage => _setup.Actions;

        internal ViewerClipPart Part { get; set; } = ViewerClipPart.Wrist;

        /// <summary>The finger the Finger part turns: 0 thumb, 1 index, 2 middle, 3 ring (<see cref="HumanoidBoneNames.GripFingers"/>).</summary>
        internal int Finger { get; set; } = 1;

        /// <summary>The finger's joint, 1 at the knuckle.</summary>
        internal int Joint { get; set; } = 1;

        /// <summary>There are edits SAVE has not written.</summary>
        internal bool Dirty { get; private set; }

        internal bool CanUndo => _undo.Count > 0;

        internal bool CanRedo => _redo.Count > 0;

        private ProceduralHumanoidAnimator Body => _viewer.ProceduralAnimator;

        private HumanoidActionLibrary Library => Body != null ? Body.ActionLibrary : null;

        /// <summary>The selected action's clip, or null while it plays its take.</summary>
        internal ActionClip Clip => Library != null && Library.TryGetClip(Stage.Selected.ClipName, out ActionClip clip) ? clip : null;

        /// <summary>The index of the clip key under the held playhead, or -1.</summary>
        internal int SelectedKey
        {
            get
            {
                ActionClip clip = Clip;
                if (clip == null || Stage.Playing)
                {
                    return -1;
                }

                List<ActionClipKey> keys = clip.Arm.Keys;
                for (int i = 0; i < keys.Count; i++)
                {
                    if (Mathf.Abs(keys[i].Time - Stage.Time) < ViewerActionStage.FrameSeconds * 0.25f)
                    {
                        return i;
                    }
                }

                return -1;
            }
        }

        // Clip and keys -----------------------------------------------------------------------------------------------------

        /// <summary>Makes the selected action's clip from its take (the body's rig plays the take to read it).</summary>
        internal void Convert()
        {
            HumanoidAction take = Stage.Source;
            if (take == null || Body == null || Body.Rig == null || Library == null)
            {
                _setup.Say("No take to convert.", ViewerStatusKind.Error);
                return;
            }

            PushUndo();
            ActionClip clip = ActionClipConversion.Convert(Body.Rig, take, name: Stage.Selected.ClipName);
            Library.SetClip(clip);
            Dirty = true;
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
            Dirty = true;
            Stage.Reload();
            _setup.Say("Back to the take.", ViewerStatusKind.Info);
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
            float time = Stage.Time;
            path.Sample(0, time, out Vector3 hand, out Vector3 elbow);
            Quaternion[] rotations = (Quaternion[])path.Arms[0].Scratch.Clone();
            clip.InsertKey(clip.Arm, new ActionClipKey { Time = time, Hand = hand, Elbow = elbow, Rotations = rotations });
            Edited();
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
            if (!clip.RemoveKey(clip.Arm, key))
            {
                _undo.RemoveAt(_undo.Count - 1);
                _setup.Say("A clip keeps two keys at least.", ViewerStatusKind.Error);
                return;
            }

            Edited();
        }

        /// <summary>The timeline grabbed key <paramref name="index"/>: the drag is one undo step.</summary>
        internal void BeginKeyDrag() => PushUndo();

        /// <summary>Moves key <paramref name="index"/> to <paramref name="time"/> (a frame clear of its neighbours) and holds there.</summary>
        internal void MoveKey(int index, float time)
        {
            ActionClip clip = Clip;
            if (clip == null || index < 0 || index >= clip.Arm.Keys.Count)
            {
                return;
            }

            float moved = clip.MoveKey(clip.Arm, index, time, ViewerActionStage.FrameSeconds);
            Edited();
            Stage.Hold(moved);
        }

        // Undo ---------------------------------------------------------------------------------------------------------------

        internal void Undo() => Step(_undo, _redo, "Undid");

        internal void Redo() => Step(_redo, _undo, "Redid");

        /// <summary>The clip as it is now (null: none), before an edit.</summary>
        private void PushUndo()
        {
            _undo.Add(Clip?.Clone());
            if (_undo.Count > MaxUndo)
            {
                _undo.RemoveAt(0);
            }

            _redo.Clear();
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

            Dirty = true;
            Stage.Reload();
        }

        /// <summary>The action changed: the undo steps were the last one's.</summary>
        internal void Forget()
        {
            _undo.Clear();
            _redo.Clear();
            _gizmo.Cancel();
            _gestureOpen = false;
        }

        private void Edited()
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
            if (camera == null || key < 0 || !TryBuildFrame(out Transform bone))
            {
                _gizmo.Cancel();
                CloseGesture();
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
            }
        }

        private void CloseGesture()
        {
            _gestureOpen = false;
            _gestureHadClip = false;
        }

        /// <summary>The selected part's bone, and the gizmo on it (the body's axes); false when nothing can be edited.</summary>
        private bool TryBuildFrame(out Transform bone)
        {
            bone = null;
            ProceduralRig rig = Body != null ? Body.Rig : null;
            if (rig == null || Clip == null || PlaysMirrored())
            {
                return false;
            }

            TwoBoneChain arm = rig.ArmRight;
            bone = Part switch
            {
                ViewerClipPart.Wrist or ViewerClipPart.Hand => arm.End,
                ViewerClipPart.Elbow => arm.Lower,
                ViewerClipPart.Shoulder => rig.ShoulderRight,
                _ => rig.FindBone(HumanoidBoneNames.FingerJoint(HumanoidBoneNames.GripFingers[Mathf.Clamp(Finger, 0, 3)], Mathf.Clamp(Joint, 1, 3), false)),
            };
            if (bone == null)
            {
                return false;
            }

            Transform root = Body.transform;
            _frame.Anchor = bone.position;
            _frame.Axes[0] = root.right;
            _frame.Axes[1] = root.up;
            _frame.Axes[2] = root.forward;
            _frame.Tool = Part is ViewerClipPart.Wrist or ViewerClipPart.Elbow ? ViewerGizmo.Tool.Move : ViewerGizmo.Tool.Rotate;
            _frame.FollowDrag = false;
            return true;
        }

        /// <summary>A drag on the key: a move of the wrist or elbow (in the chest's frame), or a turn of a bone (in its own frame).</summary>
        private void Apply(ActionClip clip, int index, Transform bone, Vector3 move, Quaternion turn)
        {
            ProceduralRig rig = Body.Rig;
            ActionClipKey key = clip.Arm.Keys[index];
            Transform anchor = (rig.ShoulderRight != null ? rig.ShoulderRight : rig.ArmRight.Upper).parent;
            Vector3 local = Quaternion.Inverse(anchor.rotation) * move / Mathf.Max(0.01f, rig.BodyScale);
            switch (Part)
            {
                case ViewerClipPart.Wrist:
                    key.Hand += local;
                    break;
                case ViewerClipPart.Elbow:
                    key.Elbow += local;
                    break;
                default:
                    int b = clip.Arm.IndexOf(bone.name);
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

        private bool PlaysMirrored() => Body != null && Body.PlayingActionMirrored;

        // Drawing ------------------------------------------------------------------------------------------------------------

        /// <summary>The wrist's path over the clip, a dot at each key (the selected one white), and the gizmo.</summary>
        internal void Draw()
        {
            ActionClip clip = Clip;
            Camera camera = _viewer.View.Camera;
            if (clip == null || camera == null || Body == null || Body.Rig == null || PlaysMirrored() || !TryPath(out PreparedClip path))
            {
                return;
            }

            ProceduralRig rig = Body.Rig;
            Transform anchor = (rig.ShoulderRight != null ? rig.ShoulderRight : rig.ArmRight.Upper).parent;
            float scale = rig.BodyScale;
            List<ActionClipKey> keys = clip.Arm.Keys;
            float start = keys[0].Time;
            float end = keys[keys.Count - 1].Time;
            Vector3 previous = default;
            for (int i = 0; i <= PathSamples; i++)
            {
                path.Sample(0, Mathf.Lerp(start, end, i / (float)PathSamples), out Vector3 hand, out _);
                Vector3 point = anchor.position + (anchor.rotation * (hand * scale));
                if (i > 0)
                {
                    ProceduralDebugLines.Add(previous, point, PathColor);
                }

                previous = point;
            }

            int selected = SelectedKey;
            for (int k = 0; k < keys.Count; k++)
            {
                Vector3 point = anchor.position + (anchor.rotation * (keys[k].Hand * scale));
                float size = ProceduralDebugLines.WorldPerPixel(camera, point) * (k == selected ? 9f : 6f);
                ProceduralDebugLines.Cross(point, size, k == selected ? SelectedColor : KeyColor);
            }

            if (selected >= 0 && TryBuildFrame(out _))
            {
                _gizmo.Draw(camera, _frame);
            }
        }

        /// <summary>The clip on the body unmirrored, for its path and for sampling (made again after each edit).</summary>
        private bool TryPath(out PreparedClip path)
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
