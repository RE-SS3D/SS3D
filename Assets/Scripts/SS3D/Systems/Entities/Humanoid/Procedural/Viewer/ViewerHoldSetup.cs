using System;
using System.Collections.Generic;
using Coimbra;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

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
    /// This holds the item being set up, its hands and the undo history, and runs the frame. What is edited is decided in one
    /// place (<see cref="Target"/>), and every edit is a <see cref="Record"/> step. The rest is in parts of its own: the stance
    /// and the viewer's settings (<see cref="ViewerHoldStage"/>), the arms posed into the hold
    /// (<see cref="ViewerHoldPosing"/>), the grips (<see cref="ViewerHoldGrips"/>), the arm that follows them
    /// (<see cref="ViewerHoldArm"/>), the hand pose (<see cref="ViewerHoldPoseEditor"/>), the gizmo in the view
    /// (<see cref="ViewerHoldGizmos"/>), saving (<see cref="ViewerHoldSaving"/>), the camera (<see cref="ViewerHoldFraming"/>)
    /// and copy and paste (<see cref="ViewerHoldClipboard"/>).
    /// </para>
    /// </summary>
    public sealed class ViewerHoldSetup
    {
        private readonly ProceduralAnimationViewer _viewer;
        private readonly ViewerHoldCatalog _catalog = new();
        private readonly Dictionary<GameObject, ViewerHoldEdit> _edits = new();
        private readonly ViewerHandPose _handPose = new();
        private readonly ViewerHoldHand[] _hands = { new(false), new(true) };
        private readonly HashSet<string> _reportedFailures = new();
        private readonly ViewerHoldHistory _history = new();
        private readonly ViewerHoldTarget _target = new();

        private ViewerHoldView _view;
        private ViewerHoldEdit _edit;
        private HoldStyle _style = HoldStyle.None;
        private ViewerHands _handsShown = ViewerHands.Both;
        private bool _active;
        private bool _prepared;
        private bool _targetStale = true;
        private int _targetFrame = -1;

        internal ViewerHoldSetup(ProceduralAnimationViewer viewer)
        {
            _viewer = viewer;
            Gizmos = new ViewerHoldGizmos(this);
            Stage = new ViewerHoldStage(this);
            Posing = new ViewerHoldPosing(this);
            Grips = new ViewerHoldGrips(this);
            Arm = new ViewerHoldArm(this);
            Poses = new ViewerHoldPoseEditor(this);
            Saving = new ViewerHoldSaving(this);
            Framing = new ViewerHoldFraming(this);
            Clipboard = new ViewerHoldClipboard(this);
            Outfit = new ViewerHoldOutfit(viewer);
            Seats = new ViewerSeatEdit(this);
            Actions = new ViewerActionStage(this);
        }

        /// <summary>What the last save, scan or refusal said, for the panel.</summary>
        public string Status { get; private set; }

        /// <summary>How the last status line reads: a result, a refusal, or plain news.</summary>
        public ViewerStatusKind StatusKind { get; private set; }

        /// <summary>The item being set up, or null.</summary>
        public ViewerHoldEdit Edit => _edit;

        /// <summary>The hold the arms are posed in: the item's own, else the table's, else by size.</summary>
        public HoldStyle Style => _style;

        /// <summary>Item holds mode is on: the body stands holding the chosen item, and the hold is edited.</summary>
        public bool Active
        {
            get => _active;
            set
            {
                if (value && !_active)
                {
                    Enter();
                }
                else if (!value && _active)
                {
                    Leave();
                }
            }
        }

        // Which of this setup's modes runs (or ran last): Item holds, Actions or Objects.
        private ViewerMode _stageMode = ViewerMode.ItemHolds;

        /// <summary>The viewer's Objects mode: this setup's stage with only the seat editor, and no item to hold.</summary>
        internal bool ObjectsMode => _stageMode == ViewerMode.Objects;

        /// <summary>The viewer's Actions mode: the bare hands' actions on the timeline (<see cref="ViewerActionStage"/>), no item.</summary>
        internal bool ActionsMode => _stageMode == ViewerMode.Actions;

        /// <summary>The viewer's mode: Item holds, Actions or Objects (each runs this setup), or the animation tests (none).</summary>
        internal ViewerMode Mode => !_active ? ViewerMode.Animation : _stageMode;

        /// <summary>Switches the viewer's mode; between this setup's modes it leaves and comes back in the other.</summary>
        internal void SetMode(ViewerMode mode)
        {
            if (_active && mode != _stageMode)
            {
                Active = false;
            }

            _stageMode = mode == ViewerMode.Animation ? _stageMode : mode;
            Active = mode != ViewerMode.Animation;
        }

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
                Stage.Settle();
                Framing.Frame();
            }
        }

        internal ProceduralAnimationViewer Viewer => _viewer;

        internal ViewerHoldStage Stage { get; }

        internal ViewerHoldPosing Posing { get; }

        internal ViewerHoldGrips Grips { get; }

        internal ViewerHoldArm Arm { get; }

        internal ViewerHoldPoseEditor Poses { get; }

        internal ViewerHoldGizmos Gizmos { get; }

        internal ViewerHoldSaving Saving { get; }

        internal ViewerHoldFraming Framing { get; }

        internal ViewerHoldClipboard Clipboard { get; }

        /// <summary>What the body wears while the mode runs.</summary>
        internal ViewerHoldOutfit Outfit { get; }

        /// <summary>The Objects tab: the body's pose on a seat.</summary>
        internal ViewerSeatEdit Seats { get; }

        /// <summary>The Actions mode: the action picked, its timeline's playhead, the target it strikes.</summary>
        internal ViewerActionStage Actions { get; }

        internal ViewerHoldCatalog Catalog => _catalog;

        internal ViewerHandPose HandPose => _handPose;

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
                    bool seats = value == ViewerHoldTab.Objects;
                    if (seats || _target.Tab == ViewerHoldTab.Objects)
                    {
                        Gizmos.Cancel();
                        if (seats && _active)
                        {
                            Seats.Show();
                        }
                        else
                        {
                            Seats.Hide();
                        }
                    }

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

        internal ViewerHoldHand HandOf(bool left) => _hands[left ? 1 : 0];

        internal IReadOnlyList<ViewerHoldHand> HandSlots => _hands;

        /// <summary>The hand the gizmo and the hand pose editing work on.</summary>
        internal ViewerHoldHand EditedHand => HandOf(Target.EditLeft);

        /// <summary>The hand's hold socket on the procedural body (where the item's grip lands), or null.</summary>
        internal Transform SocketOf(bool left) => HandOf(left).Socket;

        /// <summary>The item a hand holds on screen: the hand's copy while carrying, else the one the combat stance holds (in the weapon hand).</summary>
        internal Transform ItemRootOf(ViewerHoldHand hand)
        {
            return Stage.Carrying ? hand.ItemRoot : hand.Left == Target.WeaponLeft ? _viewer.ItemPositioning.HeldItemRoot : null;
        }

        private ViewerHoldFacts ReadFacts()
        {
            ViewerLoadout loadout = _viewer.Loadout;
            ViewerItemPositioning positioning = _viewer.ItemPositioning;
            HeldItemPose combat = _edit?.CombatPose;
            bool hasEdit = _edit != null;
            return new ViewerHoldFacts
            {
                Active = _active,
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
                CanMoveRight = Arm.CanMoveHand(_hands[0]),
                CanMoveLeft = Arm.CanMoveHand(_hands[1]),
                HasPreset = _handPose.PoseOf(_style) != null,
            };
        }

        // The panel ---------------------------------------------------------------------------------------------------------

        /// <summary>Whether a text field of the panel has the keyboard: the viewer's keys wait while the search is typed in.</summary>
        internal bool IsTyping => _view != null && _view.IsTyping;

        /// <summary>A number box of the panel has the keyboard.</summary>
        internal bool IsTypingNumber => _view != null && _view.IsTypingNumber;

        /// <summary>Takes the keyboard back from the panel's text boxes (after which a key goes to the viewer).</summary>
        internal void Unfocus() => _view?.Unfocus();

        /// <summary>H: shows or hides the panel.</summary>
        internal void TogglePanel() => _view?.Toggle();

        /// <summary>The panel's own pointer test: the pointer is over a panel of the Item holds mode.</summary>
        internal bool IsOverPanel(Vector2 screen) => _view != null && _view.IsOver(screen);

        // The item ----------------------------------------------------------------------------------------------------------

        /// <summary>Picks the next (or, with -1, the previous) item among those that match the search, wrapping at the ends.</summary>
        internal void Step(int direction)
        {
            IReadOnlyList<ViewerHoldCatalog.Entry> shown = _catalog.Shown;
            if (shown.Count == 0)
            {
                return;
            }

            int current = _edit != null ? _catalog.IndexOfShown(_edit.Prefab) : -1;
            int next = current < 0 ? 0 : (current + direction + shown.Count) % shown.Count;
            Select(shown[next].Prefab);
        }

        /// <summary>Puts <paramref name="prefab"/> in both hands, with the edits it already has here.</summary>
        internal void Select(GameObject prefab)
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
            PicksChanged();
            RefreshStyle();
            BuildCopies();
            Stage.ModeChanged();
            _view?.ScrollToSelection();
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
            else if (Tab == ViewerHoldTab.Objects)
            {
                Seats.Revert();
            }
            else
            {
                Poses.RevertPose();
            }
        }

        /// <summary>Writes one item's grips and hold style into its prefab, and its holds into the held item poses asset.</summary>
        public bool Save(ViewerHoldEdit edit) => Saving.Save(edit);

        /// <summary>Saves every item with unsaved edits, and the hand pose when it has some.</summary>
        public void SaveAll() => Saving.SaveAll();

        /// <summary>How many items have edits that are not saved yet, and the hand pose when it has some.</summary>
        public int DirtyCount() => Saving.DirtyCount();

        /// <summary>The item has edits that are not saved.</summary>
        internal bool IsDirty(GameObject prefab) => _edits.TryGetValue(prefab, out ViewerHoldEdit edit) && edit.Dirty;

        /// <summary>How many items are held in <paramref name="style"/> (counting an edited item by its edited hold).</summary>
        internal int ItemsUsing(HoldStyle style)
        {
            int count = 0;
            foreach (ViewerHoldCatalog.Entry entry in _catalog.All)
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
            ViewerHoldCatalog.Entry entry = _edit != null ? _catalog.Find(_edit.Prefab) : null;
            if (entry != null)
            {
                entry.Style = _style;
            }

            TargetChanged();
        }

        /// <summary>
        /// A paused body does not pose, so an edit would not reach the hands (the arm reaches for the weapon in the body's pose, the
        /// fingers keep their last pose): lets one frame through for them to follow it.
        /// </summary>
        internal void WakeBody() => _viewer.Clock.StepFrame();

        /// <summary>
        /// Marks the combat grips as the user's own (the twin's capture no longer overwrites them), hangs the weapon by them at once
        /// (the viewer places it before the edits of a frame, so the body would aim it by the grips it had), and lets the body pose them.
        /// </summary>
        internal void TouchCombat(HeldItemPose pose)
        {
            pose.CapturedFromAnimation = true;
            _viewer.ItemPositioning.Apply();
            WakeBody();
        }

        // Status ------------------------------------------------------------------------------------------------------------

        internal void Say(string text, ViewerStatusKind kind)
        {
            Status = text;
            StatusKind = kind;
        }

        /// <summary>
        /// Something in the hold editor threw: the drag and the arm's follow stop (a half-applied edit must not go on), the
        /// panel's status says so, and the console gets the exception once (it would otherwise repeat every frame). The other
        /// parts of the frame still run.
        /// </summary>
        internal void ReportFailure(Exception exception, string where)
        {
            Gizmos.Cancel();
            Arm.StopTracking();
            Say($"{where} failed: {exception.Message} (the console has the details).", ViewerStatusKind.Error);
            if (_reportedFailures.Add($"{where}|{exception.GetType().Name}|{exception.Message}"))
            {
                UnityEngine.Debug.LogException(exception, _viewer);
            }
        }

        private void Guard(Action step, string where)
        {
            try
            {
                step();
            }
            catch (Exception exception)
            {
                ReportFailure(exception, where);
            }
        }

        // The frame ---------------------------------------------------------------------------------------------------------

        /// <summary>
        /// Every frame, before the camera moves: the viewer is set as the hold needs it, the combat hold is read, the panel follows
        /// the state, the gizmo is picked and dragged, the arm follows, and the camera, the point and the pause follow.
        /// </summary>
        internal void Tick()
        {
            if (!_active)
            {
                return;
            }

            if (ActionsMode)
            {
                Guard(Actions.Tick, "Playing the action");
                _view?.Tick();
                return;
            }

            Guard(Stage.Apply, "Setting the stance");
            Guard(SyncCombatPose, "Reading the combat hold");

            // The panel guards each of its parts itself.
            _view?.Tick();
            Guard(Tab == ViewerHoldTab.Objects ? Seats.Tick : Gizmos.Update, "The gizmo");
            Guard(Arm.Tick, "The arm's follow");
            Guard(Framing.Tick, "The camera");
            Guard(Stage.Tick, "The point or the pause");
        }

        /// <summary>
        /// After the procedural body has posed itself (at the order the game's <c>HumanoidHoldPoses</c> runs, before a gesture
        /// like the point goes on top): the arms in the hold (<see cref="ViewerHoldPosing"/>).
        /// </summary>
        internal void PoseHolds()
        {
            if (_active && ActionsMode)
            {
                Guard(Actions.PoseCarry, "Posing the carried item");
                return;
            }

            if (_active && Tab == ViewerHoldTab.Objects)
            {
                Guard(Seats.Pose, "Posing the seat");
            }
            else if (_active && _edit != null)
            {
                Guard(Posing.Pose, "Posing the hold");
            }
        }

        /// <summary>The item's outline and the hand axes at each shown hand, the gizmo, and the joints of the hand pose, unless hidden.</summary>
        internal void DrawGizmos()
        {
            if (_active && ActionsMode)
            {
                Guard(Actions.Draw, "Drawing the action's target");
                return;
            }

            if (_active && Tab == ViewerHoldTab.Objects)
            {
                Guard(Seats.Draw, "Drawing the seat gizmo");
            }
            else if (_active && _edit != null && Gizmos.Shown)
            {
                Guard(Gizmos.Draw, "Drawing the gizmo");
            }
        }

        /// <summary>Keeps the item's combat entry (the poses copy's, which the stance reads live) with its edit, and its first look as the baseline.</summary>
        private void SyncCombatPose()
        {
            ViewerItemPositioning positioning = _viewer.ItemPositioning;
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

        internal ViewerHoldHistory History => _history;

        /// <summary>There is an edit to undo.</summary>
        public bool CanUndo => Tab == ViewerHoldTab.Objects ? Seats.CanUndo : _history.CanUndo;

        /// <summary>There is an undone edit to redo.</summary>
        public bool CanRedo => Tab == ViewerHoldTab.Objects ? Seats.CanRedo : _history.CanRedo;

        /// <summary>Ctrl+Z: puts back the state before the last edit (switching to its item when it was on another).</summary>
        public void Undo()
        {
            if (Tab == ViewerHoldTab.Objects)
            {
                Seats.Undo();
            }
            else if (_history.TryUndo(out ViewerHoldSnapshot restore, out string label))
            {
                Restore(restore);
                Say($"Undid {label}.", ViewerStatusKind.Info);
            }
            else
            {
                Say("Nothing to undo.", ViewerStatusKind.Info);
            }
        }

        /// <summary>Ctrl+Y or Ctrl+Shift+Z: does the last undone edit again.</summary>
        public void Redo()
        {
            if (Tab == ViewerHoldTab.Objects)
            {
                Seats.Redo();
            }
            else if (_history.TryRedo(out ViewerHoldSnapshot restore, out string label))
            {
                Restore(restore);
                Say($"Redid {label}.", ViewerStatusKind.Info);
            }
            else
            {
                Say("Nothing to redo.", ViewerStatusKind.Info);
            }
        }

        /// <summary>Copies what an edit can change: the item's grips and style and the held style's hand pose.</summary>
        internal ViewerHoldSnapshot Capture()
        {
            return _edit == null ? null : new ViewerHoldSnapshot(_edit, _edit.Capture(), _style, _handPose.Snapshot(_style));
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
            _handPose.Restore(snapshot.PoseStyle, snapshot.Pose);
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
            Framing.KeepFocus();
        }

        // Entering and leaving ----------------------------------------------------------------------------------------------

        private bool Prepare()
        {
            if (_prepared)
            {
                return true;
            }

            ProceduralRig rig = _viewer.ProceduralAnimator != null ? _viewer.ProceduralAnimator.Rig : null;
            if (rig == null || rig.HoldRight == null || rig.HoldLeft == null)
            {
                Say("The procedural body has no hold sockets (hold.r, hold.l).", ViewerStatusKind.Error);
                return false;
            }

            HumanoidHoldPoses holds = _viewer.Procedural.GetComponent<HumanoidHoldPoses>();
            TextAsset guide = holds != null ? holds.Guide : null;
            if (guide == null)
            {
                Say("The Human prefab's HumanoidHoldPoses has no hold guide.", ViewerStatusKind.Error);
                return false;
            }

            string guidePath = string.Empty;
#if UNITY_EDITOR
            guidePath = UnityEditor.AssetDatabase.GetAssetPath(guide);
#endif
            _handPose.Load(guide.text, guidePath);
            _hands[0].Setup(rig.HoldRight, rig.ArmRight.Upper);
            _hands[1].Setup(rig.HoldLeft, rig.ArmLeft.Upper);
            AttachBodyParts();
            _prepared = true;
            return true;
        }

        /// <summary>Puts the hold poser (which runs the arms at the game's order) and the point gesture on the procedural body.</summary>
        private void AttachBodyParts()
        {
            GameObject body = _viewer.Procedural;
            if (body == null)
            {
                return;
            }

            if (!body.TryGetComponent(out ViewerHoldPoser poser))
            {
                poser = body.AddComponent<ViewerHoldPoser>();
            }

            poser.Bind(this);
            Stage.AttachPoint(body, Posing.PointArmTurned);
        }

        private void Enter()
        {
            if (!Prepare())
            {
                return;
            }

            _active = true;
            // Objects mode edits only seats; Item holds never shows the Objects tab.
            if (ObjectsMode)
            {
                _target.Tab = ViewerHoldTab.Objects;
            }
            else if (_target.Tab == ViewerHoldTab.Objects)
            {
                _target.Tab = ViewerHoldTab.Grip;
            }

            TargetChanged();
            Stage.Enter();
            if (_catalog.Total == 0)
            {
                _catalog.Reload(_viewer.HeldItems);
            }

            // Before the panel is built: it has a button per outfit.
            Outfit.Load();
            Outfit.Dress();
            _view ??= new ViewerHoldView(this, _viewer);
            _view.Show();
            if (ActionsMode)
            {
                DisposeCopies();
                Actions.Enter();
                return;
            }

            if (_edit == null && _catalog.Shown.Count > 0)
            {
                Select(_catalog.Shown[0].Prefab);
            }
            else
            {
                BuildCopies();
            }

            Stage.ModeChanged();
            Framing.Frame();
            if (Tab == ViewerHoldTab.Objects)
            {
                Seats.Show();
            }
        }

        private void Leave()
        {
            if (ActionsMode)
            {
                Actions.Leave();
            }

            _active = false;
            TargetChanged();
            Gizmos.Cancel();
            Seats.Hide();
            _view?.Hide();
            DisposeCopies();
            Outfit.Strip();
            Stage.Leave();
            foreach (ViewerHoldHand hand in _hands)
            {
                hand.Rest();
            }
        }

        private void BuildCopies()
        {
            DisposeCopies();
            if (_edit == null)
            {
                return;
            }

            foreach (ViewerHoldHand hand in _hands)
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
            foreach (ViewerHoldHand hand in _hands)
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
