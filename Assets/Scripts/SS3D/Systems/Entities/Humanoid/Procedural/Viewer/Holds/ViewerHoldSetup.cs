using System;
using System.Collections.Generic;
using Coimbra;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The viewer's Item holds mode: the procedural body stands in its base pose with the chosen item in its hands, held
    /// the way the game holds it out of combat (Eiko's hold guide poses the arms and the hand's grip socket for the item's
    /// hold style, and the item hangs from the socket by its <c>AttachmentPoint</c>, <c>HumanoidHoldPoses</c> and
    /// <c>ContainerItemDisplay</c> in the game). Any item prefab in the game can be picked; its grips and hold style are
    /// edited live (the panel and the gizmo in the view) and saved into the prefab, and so is the hand pose the hold style
    /// gives (<see cref="ViewerHandPose"/>), saved into the hold guide.
    /// <para>
    /// This holds the item being set up and the undo history, and runs the mode's part of the frame. What is edited is decided in one
    /// place (<see cref="Target"/>), and every edit is a <see cref="Record"/> step. The rest is in parts of its own: the stance
    /// and the viewer's settings (<see cref="ViewerHoldStage"/>), the arms posed into the hold
    /// (<see cref="ViewerHoldPosing"/>), the grips (<see cref="ViewerHoldGrips"/>), the arm that follows them
    /// (<see cref="ViewerHoldArm"/>), the hand pose (<see cref="ViewerHoldPoseEditor"/>), the gizmo in the view
    /// (<see cref="ViewerHoldGizmos"/>), saving (<see cref="ViewerHoldSaving"/>), and copy and paste
    /// (<see cref="ViewerHoldClipboard"/>). What every mode shares is the workbench's (<see cref="ViewerWorkbench"/>).
    /// </para>
    /// </summary>
    public sealed class ViewerHoldSetup : ViewerEditMode, IViewerUndoable, IViewerItemPicker
    {
        private readonly ProceduralAnimationViewer _viewer;
        private readonly Dictionary<GameObject, ViewerHoldEdit> _edits = new();
        private readonly ViewerUndo<ViewerHoldSnapshot> _history = new();
        private readonly ViewerHoldTarget _target = new();
        private readonly ViewerScrubEdit _scrub;

        private ViewerHoldPanels _panels;
        private ViewerHoldEdit _edit;
        private HoldStyle _style = HoldStyle.None;
        private ViewerHands _handsShown = ViewerHands.Both;
        private bool _targetStale = true;
        private int _targetFrame = -1;

        internal ViewerHoldSetup(ViewerWorkbench bench)
            : base(bench)
        {
            _viewer = bench.Viewer;
            Gizmos = new ViewerHoldGizmos(this);
            Stage = new ViewerHoldStage(this);
            Posing = new ViewerHoldPosing(this);
            Grips = new ViewerHoldGrips(this);
            Arm = new ViewerHoldArm(this);
            Poses = new ViewerHoldPoseEditor(this);
            Saving = new ViewerHoldSaving(this);
            Clipboard = new ViewerHoldClipboard(this);
            _scrub = ViewerScrubEdit.Steps(_history.Hold, _history.Release, () =>
            {
                bool held = _history.TryCancelHold(out ViewerHoldSnapshot before);
                if (before != null)
                {
                    Restore(before);
                }

                return held;
            });
        }

        /// <summary>The item being set up, or null.</summary>
        public ViewerHoldEdit Edit => _edit;

        GameObject IViewerItemPicker.PickedItem => _edit?.Prefab;

        /// <summary>The hold the arms are posed in: the item's own, else the table's, else by size.</summary>
        public HoldStyle Style => _style;

        internal override ViewerMode Kind => ViewerMode.ItemHolds;

        internal override string Label => "ITEMS";

        internal override string Hint => !Target.Editing
            ? "NOTHING TO DRAG IN THIS STATE: THE NOTE ON THE RIGHT SAYS WHY  ·  CTRL+Z UNDOES  ·  PAUSE FREEZES TIME  ·  H HIDES THE PANELS"
            : Tab == ViewerHoldTab.Grip
            ? Target.MovesWeaponHand
                ? "DRAG AN ARROW OR RING TO MOVE OR TURN THE WEAPON: ITS HAND FOLLOWS, THE ARM TURNS LAND IN THE AIM HAND POSE  ·  W MOVE  E TURN  X AXES  ·  CTRL+Z UNDO"
            : Target.Context == ViewerHoldContext.Combat && Target.EditsWeapon
                ? "DRAG AN ARROW OR RING TO MOVE OR TURN THE WEAPON: BOTH HANDS FOLLOW THEIR GRIPS  ·  W MOVE  E TURN  X AXES  ·  CTRL+Z UNDO  CTRL+Y REDO"
                : Target.Context == ViewerHoldContext.Combat && (Target.EditsSecondary || Target.Placed)
                    ? "DRAG AN ARROW OR RING TO MOVE OR TURN WHERE THIS HAND SNAPS ON THE WEAPON  ·  CTRL+Z UNDO  CTRL+Y REDO"
                    : "DRAG AN ARROW OR RING TO MOVE OR TURN THE ITEM IN THE HAND  ·  W MOVE  E TURN  X AXES  1 2 3 HANDS  ·  CTRL+Z UNDO  CTRL+Y REDO"
            : Poses.SelectedPart.IsGrip
                ? "DRAG AN ARROW TO MOVE THE GRIP POINT   ·   CLICK A DOT TO PICK ANOTHER PART"
                : "DRAG A RING TO TURN THE PART   ·   CLICK A DOT TO PICK ANOTHER PART";

        internal override ViewerScrubEdit ScrubEdit => _scrub;

        internal override bool Dragging => Gizmos.Dragging;

        internal override ViewerHands HandsFramed => _handsShown;

        /// <summary>The hand whose grip is being edited is the left.</summary>
        public bool EditLeft
        {
            get => Target.EditLeft;
            set
            {
                Target.PickHand(value);
                PicksChanged();
            }
        }

        /// <summary>Which hands hold the item on screen. One hand alone leaves the other arm free, so a single grip can be read.</summary>
        public ViewerHands Hands
        {
            get => _handsShown;
            set
            {
                if (_handsShown == value)
                {
                    return;
                }

                _handsShown = value;
                PicksChanged();
                Target.HandsShown(value);
                Stage.Apply();
                AlignEditHand();
                Bench.Pause.Settle();
                Bench.Framing.Frame();
            }
        }

        internal ViewerHoldStage Stage { get; }

        internal ViewerHoldPosing Posing { get; }

        internal ViewerHoldGrips Grips { get; }

        internal ViewerHoldArm Arm { get; }

        internal ViewerHoldPoseEditor Poses { get; }

        internal ViewerHoldGizmos Gizmos { get; }

        internal ViewerHoldSaving Saving { get; }

        internal ViewerHoldClipboard Clipboard { get; }

        /// <summary>Every item edited since the mode started.</summary>
        internal IEnumerable<ViewerHoldEdit> Edits => _edits.Values;

        // What is edited ------------------------------------------------------------------------------------------------------

        /// <summary>
        /// What is edited now (<see cref="ViewerHoldTarget"/>): resolved from the scene once a frame and after every change of a
        /// pick or a fact, and kept as it is while the gizmo is dragged.
        /// </summary>
        internal ViewerHoldTarget Target
        {
            get
            {
                if ((_targetStale || _targetFrame != Time.frameCount) && !Gizmos.Dragging)
                {
                    _targetStale = false;
                    _targetFrame = Time.frameCount;
                    _target.Resolve(ReadFacts());
                }

                return _target;
            }
        }

        /// <summary>What the panel edits: this item's grip in the hold shown, or that hold's hand pose.</summary>
        internal ViewerHoldTab Tab
        {
            get => _target.Tab;
            set
            {
                if (_target.Tab != value)
                {
                    _target.Tab = value;
                    PicksChanged();
                }
            }
        }

        /// <summary>What the carry hold's gizmo and numbers move.</summary>
        internal ViewerCarryTarget CarryTarget
        {
            get => _target.CarryTarget;
            set
            {
                if (_target.CarryTarget != value)
                {
                    _target.CarryTarget = value;
                    PicksChanged();
                }
            }
        }

        /// <summary>Whether the carry hold's Hand pose tab edits this item's own bones or the hold style's preset.</summary>
        internal ViewerPoseTarget PoseTarget
        {
            get => _target.PoseTarget;
            set
            {
                if (_target.PoseTarget != value)
                {
                    _target.PoseTarget = value;
                    PicksChanged();
                }
            }
        }

        /// <summary>A fact what is edited depends on changed (a mode, the stance, the style, an edit): it is resolved again on its next use.</summary>
        internal void TargetChanged() => _targetStale = true;

        /// <summary>A pick changed: a drag of the old one ends, and what is edited is resolved again.</summary>
        internal void PicksChanged()
        {
            Gizmos.Cancel();
            _targetStale = true;
        }

        /// <summary>The hand the gizmo edits follows the hold (see <see cref="ViewerHoldTarget.AlignToHold"/>).</summary>
        internal void AlignEditHand() => Target.AlignToHold();

        internal bool ShowsHand(bool left) => Target.ShowsHand(left);

        /// <summary>The hand the gizmo and the hand pose editing work on.</summary>
        internal ViewerHoldHand EditedHand => Bench.HandOf(Target.EditLeft);

        /// <summary>The item a hand holds on screen: the hand's copy while carrying, else the one the combat stance holds (in the weapon hand).</summary>
        internal Transform ItemRootOf(ViewerHoldHand hand)
        {
            return Stage.Carrying ? hand.ItemRoot : hand.Left == Target.WeaponLeft ? _viewer.HeldPlacement.HeldItemRoot : null;
        }

        private ViewerHoldFacts ReadFacts()
        {
            ViewerLoadout loadout = _viewer.Loadout;
            ViewerHeldPlacement positioning = _viewer.HeldPlacement;
            HeldItemPose combat = _edit?.CombatPose;
            bool hasEdit = _edit != null;
            return new ViewerHoldFacts
            {
                Active = Active,
                HasEdit = hasEdit,
                Mode = Stage.Mode,
                Carrying = Stage.Carrying,
                WeaponLeft = loadout.WeaponInLeftHand,
                Hands = _handsShown,
                Compare = Stage.Compare,
                HasCombatPose = combat != null,
                CombatAnchor = combat != null ? combat.Anchor : HeldItemAnchor.PrimaryHand,
                CombatHasSecondary = combat != null && combat.HasSecondary,
                OneHandedAim = _viewer.OneHandedAim,
                OneHandedHold = hasEdit && _edit.OneHanded,
                OffHandGuards = _viewer.Stance == ViewerStance.Melee && loadout.Weapon != null && loadout.ArmHold != ArmHoldPose.Weapon,
                IsGun = hasEdit && ViewerHoldModes.CanAim(_edit.Kind),
                AimedTool = hasEdit && _edit.IsAimedTool,
                DualCustom = hasEdit && _edit.DualCustom,
                HeldOnScreen = positioning.HeldItemRoot != null && positioning.PrimaryHand != null,
                CanCarryHandInAim = Arm.CanCarryHandInAim(loadout.WeaponInLeftHand),
                CanMoveRight = Arm.CanMoveHand(Bench.HandOf(false)),
                CanMoveLeft = Arm.CanMoveHand(Bench.HandOf(true)),
                HasPreset = Bench.HandPoses.PoseOf(_style) != null,
            };
        }

        // The item ----------------------------------------------------------------------------------------------------------

        /// <summary>Picks the next (or, with -1, the previous) item among those that match the search, wrapping at the ends.</summary>
        internal void Step(int direction)
        {
            Select(Bench.Catalog.Next(_edit?.Prefab, direction));
        }

        /// <summary>Puts <paramref name="prefab"/> in both hands, with the edits it already has here.</summary>
        public void Select(GameObject prefab)
        {
            if (prefab == null)
            {
                return;
            }

            if (!_edits.TryGetValue(prefab, out ViewerHoldEdit edit))
            {
                edit = new ViewerHoldEdit(prefab, _viewer.HeldItemPoses);
                _edits[prefab] = edit;
            }

            _edit = edit;
            Bench.Catalog.LastPicked = prefab;
            PicksChanged();
            RefreshStyle();
            BuildCopies();
            Stage.ModeChanged();
            _panels?.ScrollToSelection();
        }

        /// <summary>Sets the item's own hold style (Auto lets the table and size pick) and poses the arms in it.</summary>
        internal void SetStyle(HoldStyle style)
        {
            if (_edit == null)
            {
                return;
            }

            Record("hold style", () =>
            {
                _edit.OwnStyle = style;
                RefreshStyle();
            });
        }

        /// <summary>Drops every unsaved edit of the item being set up: its carry grips and style, its throw and point grips and its combat grips.</summary>
        public void Revert()
        {
            if (_edit == null)
            {
                return;
            }

            Record("revert", () =>
            {
                _edit.Revert(_viewer.PoseStore?.Asset);
                WakeBody();
                RefreshStyle();
            });
            Say($"Reverted {_edit.Name} to what is saved.", ViewerStatusKind.Info);
        }

        /// <summary>The panel's REVERT: the item on the Grip tab, the hand pose shown on the Hand pose tab.</summary>
        internal void RevertCurrent()
        {
            if (Tab == ViewerHoldTab.Grip)
            {
                Revert();
            }
            else
            {
                Poses.RevertPose();
            }
        }

        /// <summary>Writes one item's grips and hold style into its prefab, and its holds into the held item poses asset.</summary>
        public bool Save(ViewerHoldEdit edit) => Saving.Save(edit);

        /// <summary>The item has edits that are not saved.</summary>
        public bool IsDirty(GameObject prefab) => _edits.TryGetValue(prefab, out ViewerHoldEdit edit) && edit.Dirty;

        /// <summary>How many items are held in <paramref name="style"/> (counting an edited item by its edited hold).</summary>
        internal int ItemsUsing(HoldStyle style)
        {
            int count = 0;
            foreach (ViewerItemCatalog.Entry entry in Bench.Catalog.All)
            {
                HoldStyle held = _edits.TryGetValue(entry.Prefab, out ViewerHoldEdit edit) ? edit.ResolvedStyle : entry.Style;
                if (held == style)
                {
                    count++;
                }
            }

            return count;
        }

        internal void RefreshStyle()
        {
            _style = _edit != null ? _edit.ResolvedStyle : HoldStyle.None;
            ViewerItemCatalog.Entry entry = _edit != null ? Bench.Catalog.Find(_edit.Prefab) : null;
            if (entry != null)
            {
                entry.Style = _style;
            }

            TargetChanged();
        }

        /// <summary>
        /// Marks the combat grips as the user's own (the twin's capture no longer overwrites them), hangs the weapon by them at once
        /// (the viewer places it before the edits of a frame, so the body would aim it by the grips it had), and lets the body pose them.
        /// </summary>
        internal void TouchCombat(HeldItemPose pose)
        {
            pose.CapturedFromAnimation = true;
            _viewer.HeldPlacement.Apply();
            WakeBody();
        }

        // The frame ---------------------------------------------------------------------------------------------------------

        /// <summary>
        /// The viewer is set as the hold needs it, the combat hold is read, the panel follows the state, the gizmo is picked and
        /// dragged, the arm follows, and the camera, the point and the pause follow.
        /// </summary>
        internal override void Tick()
        {
            Bench.Guard(Stage.Apply, "Setting the stance");
            Bench.Guard(SyncCombatPose, "Reading the combat hold");
            Bench.TickPanel();
            Bench.Guard(Gizmos.Update, "The gizmo");
            Bench.Guard(Arm.Tick, "The arm's follow");
            Bench.Guard(Bench.Framing.Tick, "The camera");
            Bench.Guard(Stage.Tick, "The point or the pause");
        }

        /// <summary>The arms in the hold (<see cref="ViewerHoldPosing"/>).</summary>
        internal override void Pose()
        {
            if (_edit != null)
            {
                Posing.Pose();
            }
        }

        /// <summary>The item's outline and the hand axes at each shown hand, the gizmo, and the joints of the hand pose, unless hidden.</summary>
        internal override void Draw()
        {
            if (_edit != null && Bench.Tools.Shown)
            {
                Gizmos.Draw();
            }
        }

        internal override void HandleKeys(Keyboard keyboard) => ViewerHoldKeys.Handle(keyboard, this);

        /// <summary>The drag and the arm's follow stop.</summary>
        internal override void StopEdits()
        {
            Gizmos.Cancel();
            Arm.StopTracking();
        }

        internal override IViewerModePanel CreatePanel(ViewerWidgets ui) => _panels = new ViewerHoldPanels(this, ui);

        // What the camera looks at --------------------------------------------------------------------------------------------

        internal override int FocusKey(ViewerFocus focus)
        {
            ViewerHoldTarget target = Target;
            return HashCode.Combine(_edit != null ? _edit.Prefab : null, (int)target.Tab, target.EditLeft, Poses.SelectedPart, (int)_handsShown,
                (int)target.Context, target.Context == ViewerHoldContext.Combat ? (int)target.CombatTarget : -1);
        }

        /// <summary>Where the gizmo sits (the edited hand's grip point, a bone, the weapon), or the edited hand when there is no gizmo.</summary>
        internal override bool TryFocusPoint(out Vector3 point)
        {
            point = default;
            if (_edit == null)
            {
                return false;
            }

            if (Gizmos.TryPlace(out point))
            {
                return true;
            }

            ViewerHoldHand hand = EditedHand;
            if (hand.Socket == null || !ShowsHand(hand.Left))
            {
                return false;
            }

            point = hand.Socket.position;
            return true;
        }

        /// <summary>The middle of the item in each hand shown (the item a combat stance holds is the viewer's own).</summary>
        internal override bool TryFocusItem(out Vector3 centre)
        {
            Vector3 sum = Vector3.zero;
            int count = 0;
            foreach (ViewerHoldHand hand in Bench.HandSlots)
            {
                Transform root = ShowsHand(hand.Left) ? ItemRootOf(hand) : null;
                if (root == null)
                {
                    continue;
                }

                sum += ViewerItemOutline.Centre(root);
                count++;
            }

            centre = count > 0 ? sum / count : default;
            return count > 0;
        }

        // The combat hold -----------------------------------------------------------------------------------------------------

        /// <summary>Keeps the item's combat entry (the poses copy's, which the stance reads live) with its edit, and its first look as the baseline.</summary>
        private void SyncCombatPose()
        {
            ViewerHeldPlacement positioning = _viewer.HeldPlacement;
            if (_edit == null || positioning.HeldPose == null || positioning.HeldItemPrefab != _edit.Prefab)
            {
                return;
            }

            if (_edit.CombatPose != positioning.HeldPose)
            {
                _edit.CombatPose = positioning.HeldPose;
                TargetChanged();
            }

            if (!_edit.HasCombatBaseline)
            {
                _edit.RememberCombat();
            }
        }

        // Undo and redo -----------------------------------------------------------------------------------------------------

        /// <summary>There is an edit to undo.</summary>
        public bool CanUndo => _history.CanUndo;

        /// <summary>There is an undone edit to redo.</summary>
        public bool CanRedo => _history.CanRedo;

        /// <summary>Ctrl+Z: puts back the state before the last edit (switching to its item when it was on another).</summary>
        public void Undo() => Bench.Step(_history, Restore, true);

        /// <summary>Ctrl+Y or Ctrl+Shift+Z: does the last undone edit again.</summary>
        public void Redo() => Bench.Step(_history, Restore, false);

        /// <summary>Copies what an edit can change: the item's grips and style and the held style's hand pose.</summary>
        internal ViewerHoldSnapshot Capture()
        {
            return _edit == null ? null : new ViewerHoldSnapshot(_edit, _edit.Capture(), _style, Bench.HandPoses.Snapshot(_style));
        }

        /// <summary>
        /// The one way an edit is made: does <paramref name="change"/> and keeps it as an undo step; <paramref name="join"/> lets a
        /// run of the same kind be one step. A gizmo drag is one step from the button going down to it coming up
        /// (<see cref="PushDrag"/>).
        /// </summary>
        internal void Record(string label, Action change, bool join = false)
        {
            if (_edit == null)
            {
                change();
                return;
            }

            ViewerHoldSnapshot before = Capture();
            change();
            _history.Push(label, before, Capture(), Time.unscaledTime, join);
            TargetChanged();
        }

        /// <summary>
        /// What the arm's follow wrote since the last undo step was kept goes into that step when it is the grip edit (or the drag)
        /// that started the follow, so an undo puts the arm back with the grip. Not during a drag: the drag's step is kept when it
        /// ends, with the follow in it.
        /// </summary>
        internal void AmendLast()
        {
            if (_edit != null && !Gizmos.Dragging)
            {
                _history.Amend(Capture(), "grip", "drag");
            }
        }

        /// <summary>A drag ended: it is one undo step, from <paramref name="before"/> (when the button went down) to now.</summary>
        internal void PushDrag(ViewerHoldSnapshot before)
        {
            if (before != null && _edit != null)
            {
                _history.Push("drag", before, Capture(), Time.unscaledTime, false);
                TargetChanged();
            }
        }

        internal void Restore(ViewerHoldSnapshot snapshot)
        {
            if (_edit != snapshot.Edit)
            {
                Select(snapshot.Edit.Prefab);
            }

            snapshot.Edit.Restore(snapshot.State);
            Bench.HandPoses.Restore(snapshot.PoseStyle, snapshot.Pose);
            if (snapshot.Edit.CombatPose != null)
            {
                TouchCombat(snapshot.Edit.CombatPose);
            }

            RefreshStyle();
            PicksChanged();

            // The fingers an undo or a redo changed show once the body poses again.
            WakeBody();

            // The arm's follow joins its edit's step, so the arm put back is where it settled: following again would move it off.
            Arm.StopTracking();

            // An undo or a redo changes the hold, not where the camera looks.
            Bench.Framing.KeepFocus();
        }

        // Entering and leaving ----------------------------------------------------------------------------------------------

        /// <summary>The point gesture goes by this mode: its wrist turn, and the hand that shows the item keeps its grip while the arm points.</summary>
        internal override void BodyReady(HumanoidPointGesture point)
        {
            // A point's wrist turn goes on inside the gesture, after it has turned the arm.
            point.ArmTurned += Posing.PointArmTurned;

            // The viewer's body has no hands component to ask.
            point.HoldsItemOverride = side => Active && _edit != null && Stage.Carrying && ShowsHand(side == HandSide.Left);
        }

        internal override void Enter()
        {
            TargetChanged();
            Stage.Enter();
            GameObject last = Bench.Catalog.LastPicked != null ? Bench.Catalog.LastPicked : _edit?.Prefab;
            GameObject wanted = last != null ? last : Bench.Catalog.Next(null, 0);
            if (wanted != null && wanted != _edit?.Prefab)
            {
                Select(wanted);
            }
            else
            {
                BuildCopies();
            }

            Stage.ModeChanged();
            Bench.Framing.Frame();
        }

        internal override void Leave()
        {
            Gizmos.Cancel();
            DisposeCopies();
            Stage.Leave();
            TargetChanged();
        }

        private void BuildCopies()
        {
            DisposeCopies();
            if (_edit == null)
            {
                return;
            }

            foreach (ViewerHoldHand hand in Bench.HandSlots)
            {
                if (hand.Socket != null)
                {
                    hand.Pivot = ViewerHeldItem.Attach(_edit.Prefab, hand.Socket, hand.Left, out _, out Transform itemRoot);
                    hand.ItemRoot = itemRoot;
                    hand.Pivot.SetActive(Stage.Carrying && ShowsHand(hand.Left));
                }
            }
        }

        private void DisposeCopies()
        {
            Posing.DisposeTwinGun();
            foreach (ViewerHoldHand hand in Bench.HandSlots)
            {
                if (hand.Pivot != null)
                {
                    hand.Pivot.Dispose(true);
                }

                hand.Pivot = null;
                hand.ItemRoot = null;
            }
        }
    }
}
