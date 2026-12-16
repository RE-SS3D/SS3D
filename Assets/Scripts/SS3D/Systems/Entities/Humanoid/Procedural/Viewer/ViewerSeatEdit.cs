using System;
using System.Collections.Generic;
using Coimbra;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The Item holds panel's Objects tab (catalog U23): the body sits on a seat prefab (a copy of its meshes put under the body)
    /// and its whole-body pose on that seat is edited: a ring turns the bone picked (click a dot, or its chip in the panel),
    /// arrows move the hips, and the panel types angles. The pose belongs to the seat's pose id, shared by every seat with that
    /// id, and SAVE writes it into the seat pose library (<see cref="SeatPoseLibrary"/>), which the game's seated body reads
    /// (<see cref="SeatLayer"/>). A pose id with nothing saved starts from the standing pose with the legs bent over the seat.
    /// The tab keeps its own undo steps.
    /// </summary>
    internal sealed class ViewerSeatEdit
    {
        /// <summary>The bones a seat pose sets, in the panel's order; the hips are placed rather than turned only.</summary>
        internal static readonly string[] Bones =
        {
            HipsBone, "spine", "chest", "neck", "head",
            "shoulder_l", "upper_arm_l", "forearm_l", "hand_l",
            "shoulder_r", "upper_arm_r", "forearm_r", "hand_r",
            "thigh_l", "lower_leg_l", "foot_l", "toes_l",
            "thigh_r", "lower_leg_r", "foot_r", "toes_r",
        };

        internal const string HipsBone = "hips";

        private const string ContentRoot = "Assets/Content";
        private const float JoinSeconds = 0.6f;
        /// <summary>The Roll preview's longest step, seconds: a hitch doesn't throw the seat across the room.</summary>
        private const float LongestRollStep = 0.05f;
        private const float JointPickPixels = 14f;
        private static readonly Color JointColor = new(0.92f, 0.92f, 0.9f, 0.75f);
        private static readonly Color PickedColor = new(1f, 0.74f, 0.25f);

        private readonly ViewerHoldSetup _setup;
        private readonly List<Seat> _seats = new();
        private readonly Dictionary<string, ViewerSeatPose> _drafts = new();
        private readonly Dictionary<string, ViewerSeatPose> _saved = new();
        private readonly Dictionary<string, ViewerSeatPose> _fresh = new();
        private readonly List<Step> _undo = new();
        private readonly List<Step> _redo = new();
        private readonly ViewerGizmo _gizmo = new();
        // Steps held as one (a number's scrub): the undo list's length when the hold began; -1, none.
        private int _held = -1;
        private readonly ViewerGizmo.Frame _frame = new();

        private bool _scanned;
        private bool _shown;
        private Seat _selected;
        private Transform _copy;
        private int _bone;
        private ViewerSeatPose _dragBefore;
        private bool _dragOpen;

        // The Roll preview: the loop, the flop on top, and where the body stood when it started.
        private readonly ViewerSeatRoll _roll = new();
        private readonly SeatFlop _flop = new();
        private bool _rolling;
        private Vector3 _rollHome;
        private Quaternion _rollHomeRotation;
        private ProceduralAnimationSettings _settings;

        internal ViewerSeatEdit(ViewerHoldSetup setup)
        {
            _setup = setup;
        }

        internal IReadOnlyList<Seat> Seats => _seats;

        internal Seat Selected => _selected;

        internal int SelectedBone => _bone;

        internal bool Scanned => _scanned;

        /// <summary>The pose shown: the selected seat's pose id's draft, or null with no seat.</summary>
        internal ViewerSeatPose Current => _selected != null && _drafts.TryGetValue(_selected.PoseId, out ViewerSeatPose pose) ? pose : null;

        /// <summary>The selected seat's pose id has a saved pose (the game sits in it, not in the procedural pose).</summary>
        internal bool HasSaved => _selected != null && _saved.ContainsKey(_selected.PoseId);

        /// <summary>The selected seat's pose has edits not saved yet.</summary>
        internal bool CurrentDirty => _selected != null && IsDirty(_selected.PoseId);

        internal bool CanUndo => _undo.Count > 0;

        internal bool CanRedo => _redo.Count > 0;

        /// <summary>Turning a bone of an arm or a leg turns the other side's the same way, mirrored across the body.</summary>
        internal bool Mirror { get; set; }

        /// <summary>The Roll preview is driving the seat round its loop, the body flopping in it.</summary>
        internal bool Rolling => _rolling;

        /// <summary>Starts or stops the Roll preview; stopping puts the body back where it stood.</summary>
        internal void SetRolling(bool on)
        {
            ProceduralRig rig = Rig;
            if (on == _rolling || (on && (rig == null || _selected == null)))
            {
                return;
            }

            if (on)
            {
                _rollHome = rig.Root.position;
                _rollHomeRotation = rig.Root.rotation;
                _roll.Reset();
                _flop.Reset();
            }
            else if (rig != null)
            {
                rig.Root.SetPositionAndRotation(_rollHome, _rollHomeRotation);
            }

            _rolling = on;
            _setup.WakeBody();
        }

        private ProceduralRig Rig => _setup.Viewer.ProceduralAnimator != null ? _setup.Viewer.ProceduralAnimator.Rig : null;

        private ProceduralAnimationSettings Settings
        {
            get
            {
                if (_settings == null)
                {
                    _settings = ScriptableSettings.GetOrFind<ProceduralAnimationSettings>();
                }

                return _settings;
            }
        }

        private SeatPoseLibrary Library => Settings != null ? Settings.SeatPoses : null;

        /// <summary>How many seats share <paramref name="poseId"/> (an edit changes all of them).</summary>
        internal int SeatsUsing(string poseId)
        {
            int count = 0;
            foreach (Seat seat in _seats)
            {
                count += seat.PoseId == poseId ? 1 : 0;
            }

            return count;
        }

        internal bool IsDirty(string poseId)
        {
            if (!_drafts.TryGetValue(poseId, out ViewerSeatPose draft))
            {
                return false;
            }

            ViewerSeatPose baseline = _saved.TryGetValue(poseId, out ViewerSeatPose saved) ? saved : _fresh[poseId];
            return !draft.Same(baseline);
        }

        /// <summary>How many pose ids have unsaved edits, for SAVE ALL.</summary>
        internal int DirtyCount()
        {
            int count = 0;
            foreach (string poseId in _drafts.Keys)
            {
                count += IsDirty(poseId) ? 1 : 0;
            }

            return count;
        }

        // Showing the tab ---------------------------------------------------------------------------------------------------

        /// <summary>The Objects tab opened: finds the seats (once), and sits the body on the one picked last, or the first.</summary>
        internal void Show()
        {
            if (!_scanned)
            {
                Scan();
            }

            _shown = true;
            Select(_selected ?? (_seats.Count > 0 ? _seats[0] : null));
        }

        /// <summary>The tab closed or the mode left: the seat goes and the body stands again.</summary>
        internal void Hide()
        {
            SetRolling(false);
            _shown = false;
            _gizmo.Cancel();
            _dragOpen = false;
            DisposeCopy();
            _setup.WakeBody();
        }

        internal void Select(Seat seat)
        {
            SetRolling(false);
            _selected = seat;
            DisposeCopy();
            if (seat == null || !_shown)
            {
                return;
            }

            GameObject holder = new("Seat " + seat.Name);
            holder.transform.SetParent(_setup.Viewer.transform, false);
            _copy = ViewerHeldItem.CopyVisual(seat.Prefab.transform, holder.transform);
            PlaceCopy();
            EnsureDraft(seat);
            _setup.WakeBody();
        }

        internal void SelectBone(int bone)
        {
            _bone = Mathf.Clamp(bone, 0, Bones.Length - 1);
            _gizmo.Cancel();
        }

        private void Scan()
        {
            _scanned = true;
            _seats.Clear();
#if UNITY_EDITOR
            foreach (string guid in UnityEditor.AssetDatabase.FindAssets("t:Prefab", new[] { ContentRoot }))
            {
                string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
                GameObject prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
                ISeat seat = prefab != null ? prefab.GetComponentInChildren<ISeat>(true) : null;
                if (seat != null && seat.SitTransform != null)
                {
                    _seats.Add(new Seat(prefab, seat));
                }
            }
#endif
            _seats.Sort((a, b) => string.CompareOrdinal(a.PoseId + a.Name, b.PoseId + b.Name));
        }

        private void DisposeCopy()
        {
            if (_copy != null)
            {
                _copy.parent.gameObject.Dispose(true);
            }

            _copy = null;
        }

        // Where the seat and the pose go -------------------------------------------------------------------------------------

        /// <summary>Puts the seat under the body: its spot where the body stands, facing the way the body faces.</summary>
        private void PlaceCopy()
        {
            ProceduralRig rig = Rig;
            if (_copy == null || rig == null)
            {
                return;
            }

            Quaternion rotation = Facing(rig) * Quaternion.Inverse(_selected.SpotYaw);
            Vector3 spot = _selected.SpotPosition;
            _copy.SetPositionAndRotation(rig.Root.position - (rotation * new Vector3(spot.x, 0f, spot.z)), rotation);
        }

        private static Quaternion Facing(ProceduralRig rig)
        {
            Vector3 forward = Vector3.ProjectOnPlane(rig.Root.forward, Vector3.up);
            return forward.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(forward, Vector3.up) : Quaternion.identity;
        }

        /// <summary>The seat's spot (world) and the way the sitter faces: what the game reads from the seat's sit point.</summary>
        private bool TrySpot(out Vector3 spot, out Quaternion facing)
        {
            ProceduralRig rig = Rig;
            spot = default;
            facing = Quaternion.identity;
            if (_copy == null || rig == null)
            {
                return false;
            }

            facing = Facing(rig);
            spot = _copy.TransformPoint(_selected.SpotPosition);
            return true;
        }

        /// <summary>
        /// After the body poses (the order the game's held poses run): writes the pose shown, as the game's seated body does it
        /// (<see cref="SeatLayer"/>): each bone's rotation, and the hips from the spot. It writes whole rotations, so a paused body
        /// shows each edit without adding it up.
        /// </summary>
        internal void Pose()
        {
            ViewerSeatPose pose = Current;
            ProceduralRig rig = Rig;
            if (!_shown || pose == null || rig == null)
            {
                return;
            }

            // The Roll preview runs on real time: the stage's pause and slow motion stop the body, not the preview.
            float rollStep = Mathf.Min(Time.unscaledDeltaTime, LongestRollStep);
            if (_rolling)
            {
                // Each frame from where the body stood: the viewer may put the root back between frames.
                _roll.Step(rollStep, _selected.Rolls, _selected.Spins, out Vector3 offset, out float yaw);
                rig.Root.SetPositionAndRotation(_rollHome + (_rollHomeRotation * offset), _rollHomeRotation * Quaternion.Euler(0f, yaw, 0f));
            }

            PlaceCopy();
            foreach (ViewerHoldHand hand in _setup.HandSlots)
            {
                if (hand.Pivot != null)
                {
                    hand.Pivot.SetActive(false);
                }
            }

            for (int i = 0; i < pose.BoneNames.Length; i++)
            {
                Transform bone = rig.FindBone(pose.BoneNames[i]);
                if (bone != null)
                {
                    bone.localRotation = pose.Rotations[i];
                }
            }

            if (TrySpot(out Vector3 spot, out Quaternion facing))
            {
                rig.Hips.SetPositionAndRotation(spot + (facing * (pose.HipsPosition * rig.BodyScale)), facing * pose.HipsRotation);
                if (_rolling && Settings != null)
                {
                    _flop.Apply(rig, rig.Root, Settings.Body, facing, true, rollStep, false, 1f);
                }
            }
        }

        private void EnsureDraft(Seat seat)
        {
            if (_drafts.ContainsKey(seat.PoseId) || Rig == null)
            {
                return;
            }

            ViewerSeatPose fresh = DefaultPose(seat);
            _fresh[seat.PoseId] = fresh;
            SeatPoseLibrary library = Library;
            if (library != null && library.TryGet(seat.PoseId, out HumanoidKeyPose saved))
            {
                _saved[seat.PoseId] = ViewerSeatPose.From(saved, fresh);
            }

            _drafts[seat.PoseId] = (_saved.TryGetValue(seat.PoseId, out ViewerSeatPose start) ? start : fresh).Clone();
        }

        /// <summary>
        /// Where a pose id with nothing saved starts: the standing pose with the thighs turned forward and the shins down, the hips
        /// where the seat puts them.
        /// </summary>
        private ViewerSeatPose DefaultPose(Seat seat)
        {
            ProceduralRig rig = Rig;
            ProceduralAnimationSettings settings = Settings;
            if (settings != null && settings.KeyPoses != null && settings.KeyPoses.TryGet(HumanoidKeyPoseLibrary.IdlePose, out HumanoidKeyPose idle))
            {
                rig.ApplyPose(idle);
            }

            Quaternion facing = Facing(rig);
            Vector3 right = facing * Vector3.right;
            foreach (string side in new[] { "_l", "_r" })
            {
                Transform thigh = rig.FindBone("thigh" + side);
                Transform shin = rig.FindBone("lower_leg" + side);
                if (thigh != null && shin != null)
                {
                    thigh.rotation = Quaternion.AngleAxis(-90f, right) * thigh.rotation;
                    shin.rotation = Quaternion.AngleAxis(90f, right) * shin.rotation;
                }
            }

            List<string> names = new();
            List<Quaternion> rotations = new();
            for (int i = 1; i < Bones.Length; i++)
            {
                Transform bone = rig.FindBone(Bones[i]);
                if (bone != null)
                {
                    names.Add(Bones[i]);
                    rotations.Add(bone.localRotation);
                }
            }

            Quaternion hips = Quaternion.Inverse(facing) * rig.Hips.rotation;
            return new ViewerSeatPose(names.ToArray(), rotations.ToArray(), seat.HipsFromSpot / Mathf.Max(rig.BodyScale, 0.01f), hips);
        }

        // Editing --------------------------------------------------------------------------------------------------------------

        /// <summary>The picked bone's rotation as the panel types it: the hips relative to the seat's facing, others local.</summary>
        internal bool TryGetRotation(out Quaternion rotation)
        {
            ViewerSeatPose pose = Current;
            rotation = Quaternion.identity;
            if (pose == null)
            {
                return false;
            }

            if (_bone == 0)
            {
                rotation = pose.HipsRotation;
                return true;
            }

            int index = pose.IndexOf(Bones[_bone]);
            if (index < 0)
            {
                return false;
            }

            rotation = pose.Rotations[index];
            return true;
        }

        internal void SetRotation(Quaternion rotation)
        {
            Record("bone rotation", pose =>
            {
                if (_bone == 0)
                {
                    pose.HipsRotation = rotation;
                }
                else if (pose.IndexOf(Bones[_bone]) is int index and >= 0)
                {
                    Transform bone = Rig != null ? Rig.FindBone(Bones[_bone]) : null;
                    if (bone != null && bone.parent != null)
                    {
                        // The same change as a turn in the world, for the other side.
                        Quaternion parent = bone.parent.rotation;
                        MirrorTurn(pose, parent * rotation * Quaternion.Inverse(pose.Rotations[index]) * Quaternion.Inverse(parent));
                    }

                    pose.Rotations[index] = rotation;
                }
            }, true);
        }

        /// <summary>
        /// With <see cref="Mirror"/> on and an arm or leg bone picked: the other side's bone takes <paramref name="worldTurn"/>
        /// reflected across the body's middle (in the seat's axes: right flips, up and forward stay), so a symmetric pose stays
        /// symmetric whatever the rig's bone axes are.
        /// </summary>
        private void MirrorTurn(ViewerSeatPose pose, Quaternion worldTurn)
        {
            ProceduralRig rig = Rig;
            string other = Mirror && rig != null ? OtherSide(Bones[_bone]) : null;
            int index = other != null ? pose.IndexOf(other) : -1;
            Transform bone = index >= 0 ? rig.FindBone(other) : null;
            if (bone == null || bone.parent == null)
            {
                return;
            }

            Quaternion facing = Facing(rig);
            Quaternion local = Quaternion.Inverse(facing) * worldTurn * facing;
            Quaternion mirrored = facing * new Quaternion(local.x, -local.y, -local.z, local.w) * Quaternion.Inverse(facing);
            pose.Rotations[index] = ViewerHoldMath.TurnInParent(bone.parent.rotation, mirrored, pose.Rotations[index]);
        }

        /// <summary>"upper_arm_l" for "upper_arm_r" and the other way; null for a bone in the middle.</summary>
        private static string OtherSide(string bone) =>
            bone.EndsWith("_l", StringComparison.Ordinal) ? bone.Substring(0, bone.Length - 2) + "_r"
            : bone.EndsWith("_r", StringComparison.Ordinal) ? bone.Substring(0, bone.Length - 2) + "_l"
            : null;

        internal Vector3 HipsPosition => Current != null ? Current.HipsPosition : Vector3.zero;

        internal void SetHipsPosition(Vector3 position) => Record("hips position", pose => pose.HipsPosition = position, true);

        /// <summary>The picked bone back to what is saved (or to the starting pose when nothing is).</summary>
        internal void ResetBone()
        {
            ViewerSeatPose baseline = Baseline();
            if (baseline == null)
            {
                return;
            }

            Record("reset bone", pose =>
            {
                if (_bone == 0)
                {
                    pose.HipsPosition = baseline.HipsPosition;
                    pose.HipsRotation = baseline.HipsRotation;
                }
                else if (pose.IndexOf(Bones[_bone]) is int index and >= 0 && baseline.IndexOf(Bones[_bone]) is int from and >= 0)
                {
                    pose.Rotations[index] = baseline.Rotations[from];
                }
            });
        }

        /// <summary>The whole pose back to the starting pose: the standing one with the legs bent over the seat.</summary>
        internal void ResetToStart()
        {
            if (_selected == null || !_fresh.TryGetValue(_selected.PoseId, out ViewerSeatPose fresh))
            {
                return;
            }

            Replace("start pose", fresh);
            _setup.Say($"{_selected.PoseId}: back to the starting pose (not saved).", ViewerStatusKind.Info);
        }

        /// <summary>REVERT: the pose back to what is saved.</summary>
        internal void Revert()
        {
            ViewerSeatPose baseline = Baseline();
            if (baseline == null)
            {
                return;
            }

            Replace("revert", baseline);
            _setup.Say($"Reverted the {_selected.PoseId} seat pose to what is saved.", ViewerStatusKind.Info);
        }

        private ViewerSeatPose Baseline()
        {
            if (_selected == null)
            {
                return null;
            }

            return _saved.TryGetValue(_selected.PoseId, out ViewerSeatPose saved) ? saved : _fresh.TryGetValue(_selected.PoseId, out ViewerSeatPose fresh) ? fresh : null;
        }

        private void Replace(string label, ViewerSeatPose with)
        {
            ViewerSeatPose before = Current;
            if (before == null)
            {
                return;
            }

            _drafts[_selected.PoseId] = with.Clone();
            Push(label, _selected.PoseId, before.Clone(), with.Clone(), false);
        }

        /// <summary>The one way an edit is made: does <paramref name="change"/> on the pose shown and keeps it as an undo step.</summary>
        private void Record(string label, Action<ViewerSeatPose> change, bool join = false)
        {
            ViewerSeatPose pose = Current;
            if (pose == null)
            {
                return;
            }

            ViewerSeatPose before = pose.Clone();
            change(pose);
            Push(label, _selected.PoseId, before, pose.Clone(), join);
        }

        private void Push(string label, string poseId, ViewerSeatPose before, ViewerSeatPose after, bool join)
        {
            if (before.Same(after))
            {
                return;
            }

            float now = Time.unscaledTime;
            Step last = _undo.Count > 0 ? _undo[^1] : null;
            if ((_held >= 0 && _undo.Count > _held) || (join && _held < 0 && last != null && last.Label == label && last.PoseId == poseId && now - last.Time < JoinSeconds))
            {
                last.After = after;
                last.Time = now;
            }
            else
            {
                _undo.Add(new Step { Label = label, PoseId = poseId, Before = before, After = after, Time = now });
            }

            _redo.Clear();
        }

        /// <summary>Every step from now until <see cref="ReleaseSteps"/> is one (a number's scrub), whatever its kind or pace.</summary>
        internal void HoldSteps() => _held = _undo.Count;

        /// <summary>The held steps are done: one step, dropped when it ends where it began (a scrub put back with Esc).</summary>
        internal void ReleaseSteps()
        {
            if (_held >= 0 && _undo.Count > _held && _undo[^1].Before.Same(_undo[^1].After))
            {
                _undo.RemoveAt(_undo.Count - 1);
            }

            _held = -1;
        }

        internal void Undo() => Travel(_undo, _redo, true);

        internal void Redo() => Travel(_redo, _undo, false);

        private void Travel(List<Step> from, List<Step> to, bool undo)
        {
            if (from.Count == 0)
            {
                _setup.Say(undo ? "Nothing to undo." : "Nothing to redo.", ViewerStatusKind.Info);
                return;
            }

            Step step = from[^1];
            from.RemoveAt(from.Count - 1);
            to.Add(step);
            _drafts[step.PoseId] = (undo ? step.Before : step.After).Clone();
            if (_selected == null || _selected.PoseId != step.PoseId)
            {
                Select(_seats.Find(seat => seat.PoseId == step.PoseId));
            }

            _setup.Say($"{(undo ? "Undid" : "Redid")} {step.Label}.", ViewerStatusKind.Info);
        }

        // Saving -----------------------------------------------------------------------------------------------------------------

        /// <summary>SAVE and Ctrl+S: the selected seat's pose into the seat pose library.</summary>
        internal bool SaveCurrent() => _selected != null && Save(_selected.PoseId);

        /// <summary>SAVE ALL: every pose id with unsaved edits; false when one could not be saved.</summary>
        internal bool SaveAll()
        {
            foreach (string poseId in new List<string>(_drafts.Keys))
            {
                if (IsDirty(poseId) && !Save(poseId))
                {
                    return false;
                }
            }

            return true;
        }

        private bool Save(string poseId)
        {
#if UNITY_EDITOR
            SeatPoseLibrary library = Library;
            if (library == null)
            {
                _setup.Say("Not saved: ProceduralAnimationSettings has no Seat Poses library.", ViewerStatusKind.Error);
                return false;
            }

            ViewerSeatPose draft = _drafts[poseId];
            library.SetPose(draft.ToKeyPose(poseId));
            UnityEditor.EditorUtility.SetDirty(library);
            UnityEditor.AssetDatabase.SaveAssetIfDirty(library);
            _saved[poseId] = draft.Clone();
            _setup.Say($"Saved the {poseId} seat pose ({SeatsUsing(poseId)} seat(s) sit in it).", ViewerStatusKind.Ok);
            return true;
#else
            _setup.Say("Not saved: saving needs the Editor.", ViewerStatusKind.Error);
            return false;
#endif
        }

        // The gizmo and the joints ----------------------------------------------------------------------------------------------

        /// <summary>Every frame on the Objects tab: the seat follows the body, the gizmo drags, a click picks a joint.</summary>
        internal void Tick()
        {
            if (!_shown || Current == null)
            {
                return;
            }

            PlaceCopy();
            Camera camera = _setup.Viewer.View != null ? _setup.Viewer.View.Camera : null;
            if (camera == null || !_setup.Gizmos.Shown || !TryBuildFrame(out Transform bone))
            {
                _gizmo.Cancel();
                return;
            }

            ViewerGizmo.Pointer pointer = ViewerHoldGizmos.ReadPointer();
            if (pointer.Down && !_gizmo.Dragging)
            {
                _dragBefore = Current.Clone();
            }

            if (_gizmo.Tick(camera, _frame, pointer, out Vector3 move, out Quaternion turn))
            {
                Drag(bone, move, turn);
            }

            if (_gizmo.Dragging)
            {
                _dragOpen = true;
            }
            else if (_dragOpen)
            {
                _dragOpen = false;
                if (_dragBefore != null)
                {
                    Push("drag", _selected.PoseId, _dragBefore, Current.Clone(), false);
                }
            }

            if (pointer.Down && !pointer.Blocked && !_gizmo.Dragging && _gizmo.Hover < 0)
            {
                PickBone(camera, pointer.Screen);
            }
        }

        internal void Draw()
        {
            Camera camera = _setup.Viewer.View != null ? _setup.Viewer.View.Camera : null;
            ProceduralRig rig = Rig;
            if (!_shown || camera == null || rig == null || Current == null || !_setup.Gizmos.Shown)
            {
                return;
            }

            for (int i = 0; i < Bones.Length; i++)
            {
                Transform bone = i == 0 ? rig.Hips : rig.FindBone(Bones[i]);
                if (bone != null)
                {
                    DrawJoint(camera, bone.position, i == _bone);
                }
            }

            if (TryBuildFrame(out _))
            {
                _gizmo.Draw(camera, _frame);
            }
        }

        private static void DrawJoint(Camera camera, Vector3 centre, bool picked)
        {
            float size = ProceduralDebugLines.WorldPerPixel(camera, centre) * (picked ? 5f : 3.5f);
            Vector3 right = camera.transform.right * size;
            Vector3 up = camera.transform.up * size;
            ProceduralDebugLines.Quad(centre - up, centre + right, centre + up, centre - right, picked ? PickedColor : JointColor);
        }

        /// <summary>The gizmo on the picked bone: rings in its own axes; on the hips, the TOOL picks arrows (in the seat's axes) or rings.</summary>
        private bool TryBuildFrame(out Transform bone)
        {
            ProceduralRig rig = Rig;
            bone = rig == null ? null : _bone == 0 ? rig.Hips : rig.FindBone(Bones[_bone]);
            if (bone == null)
            {
                return false;
            }

            bool move = _bone == 0 && _setup.Gizmos.Tool == ViewerGizmo.Tool.Move;
            Quaternion axes = move ? Facing(rig) : bone.rotation;
            _frame.Anchor = bone.position;
            _frame.Axes[0] = axes * Vector3.right;
            _frame.Axes[1] = axes * Vector3.up;
            _frame.Axes[2] = axes * Vector3.forward;
            _frame.Tool = move ? ViewerGizmo.Tool.Move : ViewerGizmo.Tool.Rotate;
            _frame.FollowDrag = false;
            return true;
        }

        /// <summary>A drag's step: written straight to the pose; the drag is one undo step when it ends.</summary>
        private void Drag(Transform bone, Vector3 move, Quaternion turn)
        {
            ViewerSeatPose pose = Current;
            ProceduralRig rig = Rig;
            Quaternion facing = Facing(rig);
            if (_bone == 0)
            {
                pose.HipsPosition += Quaternion.Inverse(facing) * move / Mathf.Max(rig.BodyScale, 0.01f);
                pose.HipsRotation = Quaternion.Inverse(facing) * turn * facing * pose.HipsRotation;
                return;
            }

            int index = pose.IndexOf(Bones[_bone]);
            if (index >= 0 && bone.parent != null)
            {
                pose.Rotations[index] = ViewerHoldMath.TurnInParent(bone.parent.rotation, turn, pose.Rotations[index]);
                MirrorTurn(pose, turn);
            }
        }

        private void PickBone(Camera camera, Vector2 screen)
        {
            ProceduralRig rig = Rig;
            int best = -1;
            float bestDistance = JointPickPixels;
            for (int i = 0; i < Bones.Length; i++)
            {
                Transform bone = i == 0 ? rig.Hips : rig.FindBone(Bones[i]);
                if (bone == null)
                {
                    continue;
                }

                float distance = Vector2.Distance(screen, ViewerGizmo.ToScreen(camera, bone.position));
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = i;
                }
            }

            if (best >= 0)
            {
                SelectBone(best);
            }
        }

        /// <summary>A seat prefab: its spot and where its hips go, in the prefab root's space.</summary>
        internal sealed class Seat
        {
            internal Seat(GameObject prefab, ISeat seat)
            {
                Transform root = prefab.transform;
                Transform spot = seat.SitTransform;
                Prefab = prefab;
                Name = prefab.name;
                PoseId = string.IsNullOrEmpty(seat.PoseId) ? prefab.name : seat.PoseId;
                SpotPosition = root.InverseTransformPoint(spot.position);
                Quaternion spotRotation = Quaternion.Inverse(root.rotation) * spot.rotation;
                Vector3 forward = Vector3.ProjectOnPlane(spotRotation * Vector3.forward, Vector3.up);
                SpotYaw = forward.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(forward, Vector3.up) : Quaternion.identity;
                Vector3 hips = root.InverseTransformPoint(seat.HipsPosition) - SpotPosition;
                HipsFromSpot = Quaternion.Inverse(SpotYaw) * hips;
                Rolls = seat.Rolls;
                Spins = seat.Spins;
            }

            /// <summary>The seat turns under its sitter; a booth holds still.</summary>
            internal bool Spins { get; }

            /// <summary>The seat rolls on wheels (the Roll preview moves it about; one that doesn't only spins).</summary>
            internal bool Rolls { get; }

            internal GameObject Prefab { get; }

            internal string Name { get; }

            internal string PoseId { get; }

            internal Vector3 SpotPosition { get; }

            internal Quaternion SpotYaw { get; }

            internal Vector3 HipsFromSpot { get; }
        }

        private sealed class Step
        {
            internal string Label;
            internal string PoseId;
            internal ViewerSeatPose Before;
            internal ViewerSeatPose After;
            internal float Time;
        }
    }
}
