using System;
using System.Collections.Generic;
using Coimbra;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.Inventory.Items;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The workbench's Floor mode: how an item lies when it is dropped or placed. The item picked lies on the floor in front of the
    /// body, resting on its lowest point; the rings, the panel's numbers and its step buttons turn it, and SAVE writes the rotation
    /// (and whether the item stands up on purpose) into its prefab, where the game reads it (<see cref="Item.WorldRestRotation"/>).
    /// The panel says when a pose would fail the check that items lie flat. The inventory icon follows this pose unless the Icon
    /// Baker gave it one of its own.
    /// </summary>
    internal sealed class ViewerFloorEdit : ViewerEditMode, IViewerUndoable, IViewerDocument, IViewerItemPicker
    {
        /// <summary>How far in front of the body the item lies, metres.</summary>
        private const float Distance = 0.7f;

        private readonly Dictionary<GameObject, ViewerFloorPose> _drafts = new();
        private readonly ViewerUndo<ViewerFloorSnapshot> _history = new();
        private readonly ViewerGizmo _gizmo = new();
        private readonly ViewerGizmo.Frame _frame = new() { Tool = ViewerGizmo.Tool.Rotate };
        private readonly ViewerScrubEdit _scrub;
        private readonly ViewerDragStep<ViewerFloorSnapshot> _drag;

        private ViewerFloorPanel _panel;
        private GameObject _picked;
        private Transform _copy;
        private Bounds _bounds;
        private bool _hasBounds;

        internal ViewerFloorEdit(ViewerWorkbench bench)
            : base(bench)
        {
            _drag = new ViewerDragStep<ViewerFloorSnapshot>(_history, Capture);
            bench.Tools.DragDropped += StopEdits;
            _scrub = ViewerScrubEdit.Steps(_history.Hold, _history.Release);
        }

        public GameObject PickedItem => _picked;

        public string Title => "floor poses";

        public bool CanUndo => _history.CanUndo;

        public bool CanRedo => _history.CanRedo;

        internal override ViewerMode Kind => ViewerMode.Floor;

        internal override string Label => "FLOOR";

        internal override string Hue => "ih-hue-objects";

        internal override string Hint =>
            "DRAG A RING TO TURN THE ITEM: IT STAYS ON THE FLOOR  ·  X AXES  ·  UP DOWN STEPS THE LIST  ·  CTRL+Z UNDO  CTRL+S SAVE";

        internal override ViewerScrubEdit ScrubEdit => _scrub;

        internal override bool Dragging => _gizmo.Dragging;

        /// <summary>The pose shown: the item's draft, or what its prefab has.</summary>
        internal ViewerFloorPose Current => PoseOf(_picked);

        /// <summary>The ring drag under way, as an undo step.</summary>
        internal ViewerDragStep<ViewerFloorSnapshot> Drag => _drag;

        internal bool CurrentDirty => IsDirty(_picked);

        /// <summary>Why the pose shown would fail the check that items lie flat, or null when it passes.</summary>
        internal string Problem => _hasBounds && !Current.Upright ? ItemRestPoseAudit.Problem(_bounds.size) : null;

        public bool IsDirty(GameObject prefab) =>
            prefab != null && _drafts.TryGetValue(prefab, out ViewerFloorPose draft) && !draft.Same(SavedPoseOf(prefab));

        // Editing -------------------------------------------------------------------------------------------------------------

        public void Select(GameObject prefab)
        {
            if (prefab == null)
            {
                return;
            }

            StopEdits();
            _picked = prefab;
            Bench.Catalog.LastPicked = prefab;
            if (Active)
            {
                BuildCopy();
            }

            _panel?.ScrollToSelection();
        }

        internal void SetRotation(Quaternion rotation) => Record("floor rotation", pose => pose.WithRotation(rotation), true);

        /// <summary>Turns the item about one of the world's axes.</summary>
        internal void Turn(Vector3 axis, float degrees) =>
            Record("turn", pose => pose.WithRotation(ItemPoseEdit.Turn(pose.Rotation, axis, degrees)));

        internal void SetUpright(bool upright) => Record("stands upright", pose => pose.WithUpright(upright));

        internal void Revert()
        {
            if (_picked == null)
            {
                return;
            }

            Record("revert", _ => SavedPoseOf(_picked));
            Say($"Reverted {_picked.name}'s floor pose to what is saved.", ViewerStatusKind.Info);
        }

        public void Undo()
        {
            StopEdits();
            Bench.Step(_history, Restore, true);
        }

        public void Redo()
        {
            StopEdits();
            Bench.Step(_history, Restore, false);
        }

        // Saving --------------------------------------------------------------------------------------------------------------

        internal void SaveCurrent()
        {
            if (_picked == null)
            {
                return;
            }

            if (!CurrentDirty)
            {
                Say($"{_picked.name}'s floor pose has nothing unsaved.", ViewerStatusKind.Info);
                return;
            }

            if (!TrySave(_picked, out string error))
            {
                Say($"Not saved: {error}", ViewerStatusKind.Error);
                return;
            }

            Say($"Saved {_picked.name}'s floor pose. Items already placed in saved maps keep the rotation they were saved with.", ViewerStatusKind.Ok);
        }

        public void SaveAll(List<string> failed)
        {
            foreach (GameObject prefab in new List<GameObject>(_drafts.Keys))
            {
                if (IsDirty(prefab) && !TrySave(prefab, out string error))
                {
                    failed.Add($"{prefab.name}'s floor pose: {error}");
                }
            }
        }

        public int DirtyCount()
        {
            int count = 0;
            foreach (GameObject prefab in _drafts.Keys)
            {
                count += IsDirty(prefab) ? 1 : 0;
            }

            return count;
        }

        /// <summary>The drafts are the mode's own: no prefab has them until they are saved.</summary>
        public void Close()
        {
        }

        private bool TrySave(GameObject prefab, out string error)
        {
            if (!ItemPoseEdit.EditPrefab(AssetDatabase.GetAssetPath(prefab), _drafts[prefab].WriteTo, out error))
            {
                return false;
            }

            _drafts.Remove(prefab);
            return true;
        }

        // The mode ------------------------------------------------------------------------------------------------------------

        internal override void Enter()
        {
            GameObject last = Bench.Catalog.LastPicked != null ? Bench.Catalog.LastPicked : _picked;
            Select(last != null ? last : Bench.Catalog.Next(null, 0));
            Bench.Pause.Settle();
            Bench.Framing.Frame();
        }

        internal override void Leave()
        {
            StopEdits();
            DisposeCopy();
        }

        /// <summary>Lets go of a ring held: how far it turned the item is a step of its own.</summary>
        internal override void StopEdits()
        {
            _gizmo.Cancel();
            _drag.End();
        }

        internal override void Tick()
        {
            Bench.TickPanel();
            Bench.Guard(TickGizmo, "The gizmo");
            Bench.Guard(Bench.Framing.Tick, "The camera");
            ProceduralHumanoidAnimator body = Viewer.ProceduralAnimator;
            Bench.Pause.Tick(body == null || ViewerPause.AtRest(body, 0f, false));
        }

        /// <summary>Nothing: the body only stands by for scale.</summary>
        internal override void Pose()
        {
        }

        internal override void Draw()
        {
            if (_copy != null && Viewer.View.Camera != null && Bench.Tools.Shown)
            {
                _gizmo.Draw(Viewer.View.Camera, _frame);
            }
        }

        internal override void HandleKeys(Keyboard keyboard)
        {
            if (!Bench.IsTyping && ViewerSharedKeys.ListStep(keyboard) is int step and not 0)
            {
                Select(Bench.Catalog.Next(_picked, step));
            }

            ViewerSharedKeys.Edit(keyboard, Bench, this, SaveCurrent);
        }

        internal override IViewerModePanel CreatePanel(ViewerWidgets ui) => _panel = new ViewerFloorPanel(this, ui);

        internal override int FocusKey(ViewerFocus focus) => _picked != null ? _picked.GetHashCode() : 0;

        internal override bool TryFocusPoint(out Vector3 point) => TryFocusItem(out point);

        internal override bool TryFocusItem(out Vector3 centre)
        {
            centre = _hasBounds ? _bounds.center : _copy != null ? _copy.position : default;
            return _copy != null;
        }

        // Where the item lies -------------------------------------------------------------------------------------------------

        private void BuildCopy()
        {
            DisposeCopy();
            GameObject holder = new("On the floor: " + _picked.name);
            holder.transform.SetParent(Viewer.transform, false);
            _copy = ViewerHeldItem.CopyLying(_picked, holder.transform);
            Place();
        }

        private void DisposeCopy()
        {
            if (_copy != null)
            {
                _copy.parent.gameObject.Dispose(true);
            }

            _copy = null;
            _hasBounds = false;
        }

        /// <summary>Puts the copy in its pose in front of the body, its lowest point on the floor.</summary>
        private void Place()
        {
            Transform body = Viewer.Procedural != null ? Viewer.Procedural.transform : null;
            if (_copy == null || body == null)
            {
                return;
            }

            Vector3 ahead = Vector3.ProjectOnPlane(body.forward, Vector3.up).normalized;
            Vector3 spot = body.position + (ahead * Distance);
            _copy.SetPositionAndRotation(spot, Current.Rotation);
            _hasBounds = ItemRestPoseAudit.TryBounds(_copy, out _bounds);
            if (_hasBounds)
            {
                Vector3 onto = spot - new Vector3(_bounds.center.x, _bounds.min.y, _bounds.center.z);
                _copy.position += onto;
                _bounds.center += onto;
            }
        }

        private void TickGizmo()
        {
            if (_picked == null || _copy == null)
            {
                return;
            }

            Place();
            Camera camera = Viewer.View.Camera;
            if (camera == null || !Bench.Tools.Shown)
            {
                StopEdits();
                return;
            }

            SetFrame();
            ViewerGizmo.Pointer pointer = ViewerTools.ReadPointer();
            if (pointer.Down && !_gizmo.Dragging)
            {
                _drag.Press();
            }

            if (_gizmo.Tick(camera, _frame, pointer, out Vector3 _, out Quaternion turn))
            {
                DragTo(turn);
                Place();
            }

            _drag.Track(_gizmo.Dragging);
        }

        /// <summary>A ring's turn since the last frame: straight into the draft, one step when the drag ends.</summary>
        internal void DragTo(Quaternion turn)
        {
            ViewerFloorPose pose = Current;
            _drafts[_picked] = pose.WithRotation((turn * pose.Rotation).normalized);
        }

        /// <summary>The rings, on the middle of the item. They hold still through a drag: the middle rises and falls as the item turns.</summary>
        private void SetFrame()
        {
            Quaternion axes = Bench.Tools.Local ? _copy.rotation : Quaternion.identity;
            _frame.Axes[0] = axes * Vector3.right;
            _frame.Axes[1] = axes * Vector3.up;
            _frame.Axes[2] = axes * Vector3.forward;
            if (!_gizmo.Dragging)
            {
                _frame.Anchor = _hasBounds ? _bounds.center : _copy.position;
            }
        }

        // The drafts ----------------------------------------------------------------------------------------------------------

        private ViewerFloorPose PoseOf(GameObject prefab) =>
            prefab == null ? new ViewerFloorPose(Quaternion.identity, false)
            : _drafts.TryGetValue(prefab, out ViewerFloorPose draft) ? draft : SavedPoseOf(prefab);

        private static ViewerFloorPose SavedPoseOf(GameObject prefab) => ViewerFloorPose.Of(prefab.GetComponent<Item>());

        private ViewerFloorSnapshot Capture() => new(_picked, Current);

        private void Record(string label, Func<ViewerFloorPose, ViewerFloorPose> change, bool join = false)
        {
            if (_picked == null)
            {
                return;
            }

            ViewerFloorSnapshot before = Capture();
            _drafts[_picked] = change(before.Pose);
            _history.Push(label, before, Capture(), Time.unscaledTime, join);
        }

        private void Restore(ViewerFloorSnapshot snapshot)
        {
            _drafts[snapshot.Prefab] = snapshot.Pose;
            if (_picked != snapshot.Prefab)
            {
                Select(snapshot.Prefab);
            }
        }
    }
}
