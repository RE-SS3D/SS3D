using System.Collections.Generic;
using Coimbra;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>The viewer's two modes: the animation tests, and setting up how each item is held.</summary>
    public enum ViewerMode
    {
        /// <summary>Movement, stances, actions, floor states and the combat grips.</summary>
        Animation,
        /// <summary>Item holds: the body stands in its base pose holding one item at a time, in both hands.</summary>
        ItemHolds,
    }

    /// <summary>Which hands the Item holds mode shows holding the item.</summary>
    public enum ViewerHands
    {
        Both,
        Right,
        Left,
    }

    /// <summary>What the Item holds panel edits: the item's own grip and hold, or the hand pose its hold style gives every item.</summary>
    public enum ViewerHoldTab
    {
        /// <summary>This item: where each hand grips it, and which hold carries it.</summary>
        Grip,
        /// <summary>The hold style's hand pose (arm, wrist, fingers, grip point): shared by every item held that way.</summary>
        Pose,
    }

    /// <summary>What a status line says, for its colour.</summary>
    public enum ViewerStatusKind
    {
        Info,
        Ok,
        Error,
    }

    /// <summary>
    /// The viewer's Item holds mode: the procedural body stands in its base pose with the chosen item in its hands, held
    /// the way the game holds it out of combat (Eiko's hold guide poses the arms and the hand's grip socket for the item's
    /// hold style, and the item hangs from the socket by its <c>AttachmentPoint</c>, <c>HumanoidHoldPoses</c> and
    /// <c>ContainerItemDisplay</c> in the game). Any item prefab in the game can be picked; its grips and hold style are
    /// edited live (the panel, the gizmo in the view, the Inspector) and saved into the prefab, and so is the hand pose the
    /// hold style gives (<see cref="ViewerHandPose"/>), saved into the hold guide.
    /// </summary>
    public sealed partial class ViewerHoldSetup
    {
        private static readonly Color RightColor = new(1f, 0.74f, 0.25f);
        private static readonly Color LeftColor = new(0.34f, 0.7f, 1f);

        private readonly ProceduralAnimationViewer _viewer;
        private readonly ViewerHoldCatalog _catalog = new();
        private readonly Dictionary<GameObject, ViewerHoldEdit> _edits = new();
        private readonly ViewerHandPose _handPose = new();
        private readonly HandSlot[] _hands = { new(false), new(true) };

        private ViewerHoldView _view;
        private ViewerHoldEdit _edit;
        private HoldStyle _style = HoldStyle.None;
        private ViewerHands _handsShown = ViewerHands.Both;
        private bool _active;
        private bool _prepared;
        private bool _editLeft;
        private bool _showTwinBefore;
        private bool _debugDrawBefore;
        private float _distanceBefore = 6.5f;

        internal ViewerHoldSetup(ProceduralAnimationViewer viewer)
        {
            _viewer = viewer;
        }

        /// <summary>What the last save, scan or refusal said, for the panel.</summary>
        public string Status { get; private set; }

        /// <summary>How the last status line reads: a result, a refusal, or plain news.</summary>
        public ViewerStatusKind StatusKind { get; private set; }

        /// <summary>The item being set up, or null.</summary>
        public ViewerHoldEdit Edit => _edit;

        /// <summary>The hand whose grip is being edited is the left.</summary>
        public bool EditLeft
        {
            get => _editLeft;
            set
            {
                _combatWeapon = false;
                _editLeft = Context != ViewerHoldContext.Carry ? value : value && _handsShown != ViewerHands.Right || _handsShown == ViewerHands.Left;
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
                _editLeft = value == ViewerHands.Left || (value == ViewerHands.Both && _editLeft);
                _gizmo.Cancel();
                ApplyPresentation();
                AlignEditHand();
                Settle();
                Frame();
            }
        }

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

        /// <summary>The hand's hold socket on the procedural body (where the item's grip lands), or null.</summary>
        public Transform SocketOf(bool left) => _hands[left ? 1 : 0].Socket;

        /// <summary>The item copy held in a hand, or null.</summary>
        public Transform ItemOf(bool left) => _hands[left ? 1 : 0].ItemRoot;

        /// <summary>Whether a text field of the panel has the keyboard: the viewer's keys wait while the search is typed in.</summary>
        internal bool IsTyping => _view != null && _view.IsTyping;

        /// <summary>A number box of the panel has the keyboard.</summary>
        internal bool IsTypingNumber => _view != null && _view.IsTypingNumber;

        /// <summary>Takes the keyboard back from the panel's text boxes (after which a key goes to the viewer).</summary>
        internal void Unfocus() => _view?.Unfocus();

        internal ViewerHoldCatalog Catalog => _catalog;

        internal ViewerHandPose HandPose => _handPose;

        /// <summary>
        /// The hand shows holding the item: the HANDS switch's, except that a two-handed weapon in a combat hold has both
        /// hands whatever the switch shows (the other hand is part of the hold: its grip, its hand pose and its gizmos are
        /// edited like the first's, and the switch only says which side holds the weapon).
        /// </summary>
        internal bool ShowsHand(bool left)
        {
            if (_handsShown == ViewerHands.Both || (_handsShown == ViewerHands.Left) == left)
            {
                return true;
            }

            return OtherHandInHold;
        }

        /// <summary>Whether the item panel is on screen (H hides it; the gizmo stays).</summary>
        internal bool PanelVisible => _view != null && _view.Visible;

        /// <summary>H: shows or hides the panel.</summary>
        internal void TogglePanel()
        {
            _view?.Toggle();
        }

        /// <summary>The panel's own pointer test: the pointer is over a panel of the Item holds mode.</summary>
        internal bool IsOverPanel(Vector2 screen) => _view != null && _view.IsOver(screen);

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
            _gizmo.Cancel();
            RefreshStyle();
            BuildCopies();
            ModeChanged();
            _view?.ScrollToSelection();
        }

        /// <summary>Sets the item's own hold style (Auto lets the table and size pick) and poses the arms in it.</summary>
        public void SetStyle(HoldStyle style)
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
                _edit.Reload();
                _edit.RevertCombat();
                if (_edit.CombatPose != null)
                {
                    MarkLibraryDirty();
                }

                WakeBody();
                RefreshStyle();
            });
            Say($"Reverted {_edit.Name} to what is saved.", ViewerStatusKind.Info);
        }

        /// <summary>
        /// Moves the item in the edited hand's grip: turned by <paramref name="turn"/> about the grip point, then moved by
        /// <paramref name="move"/>, both in world terms (what a gizmo gives). The hand stays where it is.
        /// </summary>
        public void ShiftWorld(Vector3 move, Quaternion turn)
        {
            if (Context == ViewerHoldContext.Combat)
            {
                ShiftCombat(move, turn);
                return;
            }

            if (MovesHand)
            {
                MoveItemAndHand(move, turn);
                return;
            }

            Transform socket = SocketOf(_editLeft);
            if (socket == null)
            {
                return;
            }

            Quaternion toSocket = Quaternion.Inverse(socket.rotation);
            ShiftLocal(toSocket * move, toSocket * turn * socket.rotation);
        }

        /// <summary>As <see cref="ShiftWorld"/>, in the hand socket's own axes.</summary>
        internal void ShiftLocal(Vector3 move, Quaternion turn)
        {
            if (_edit == null)
            {
                return;
            }

            if (Context == ViewerHoldContext.Throw)
            {
                _edit.SetThrowGrip(_editLeft, _edit.ThrowGripOf(_editLeft).Shifted(_edit.Scale, move, turn));
                return;
            }

            if (Context == ViewerHoldContext.ThrowUnder)
            {
                _edit.SetThrowUnderGrip(_editLeft, _edit.ThrowUnderGripOf(_editLeft).Shifted(_edit.Scale, move, turn));
                return;
            }

            if (Context == ViewerHoldContext.Point)
            {
                _edit.SetPointGrip(_editLeft, _edit.PointGripOf(_editLeft).Shifted(_edit.Scale, move, turn));
                return;
            }

            _edit.SetGrip(_editLeft, _edit.GripOf(_editLeft).Shifted(_edit.Scale, move, turn));
        }

        /// <summary>Writes one item's grips and hold style into its prefab.</summary>
        public bool Save(ViewerHoldEdit edit)
        {
#if UNITY_EDITOR
            bool prefab = edit.PrefabDirty;
            bool library = edit.ThrowDirty || edit.ThrowUnderDirty || edit.PointDirty || edit.CombatDirty || edit.HandPosesDirty || edit.DualDirty;
            if (!prefab && !library)
            {
                Say($"{edit.Name} has nothing unsaved.", ViewerStatusKind.Info);
                return true;
            }

            if (library && !SaveLibrary(edit, out string libraryError))
            {
                Say($"Not saved: {libraryError}", ViewerStatusKind.Error);
                return false;
            }

            if (prefab)
            {
                ViewerHoldCatalog.Entry entry = _catalog.Find(edit.Prefab);
                string path = entry != null ? entry.Path : UnityEditor.AssetDatabase.GetAssetPath(edit.Prefab);
                if (!ViewerHoldPrefabs.Save(path, edit, out string error))
                {
                    Say($"Not saved: {error}", ViewerStatusKind.Error);
                    return false;
                }
            }

            edit.Reload();
            edit.RememberAllCombat();
            if (edit == _edit)
            {
                RefreshStyle();
            }

            Say(prefab
                ? $"Saved {edit.Name}. FishNet may also have rewritten its PrefabId: commit that too."
                : $"Saved {edit.Name}'s grips into the held item poses asset.", ViewerStatusKind.Ok);
            return true;
#else
            Say("Saving needs the Editor.", ViewerStatusKind.Error);
            return false;
#endif
        }

#if UNITY_EDITOR
        /// <summary>Writes the item's throw and point grips and its hand poses into the held item poses asset (its combat grips are the asset's own, already changed) and saves it.</summary>
        private bool SaveLibrary(ViewerHoldEdit edit, out string error)
        {
            error = null;
            HeldItemPoseLibrary library = _viewer.HeldItemPoses;
            if (library == null)
            {
                error = "the viewer has no held item poses asset";
                return false;
            }

            if (edit.ThrowDirty)
            {
                if (edit.HasThrow)
                {
                    ItemGrip grip = edit.ThrowGrip;
                    library.SetThrowGrip(edit.Prefab, new HandGrip { Position = grip.Position, Rotation = grip.Rotation.eulerAngles });
                }
                else
                {
                    library.RemoveThrowGrip(edit.Prefab);
                }
            }

            if (edit.ThrowUnderDirty)
            {
                if (edit.HasThrowUnder)
                {
                    ItemGrip grip = edit.ThrowUnderGrip;
                    library.SetThrowUnderGrip(edit.Prefab, new HandGrip { Position = grip.Position, Rotation = grip.Rotation.eulerAngles });
                }
                else
                {
                    library.RemoveThrowUnderGrip(edit.Prefab);
                }
            }

            if (edit.PointDirty)
            {
                if (edit.HasPoint)
                {
                    ItemGrip grip = edit.PointGrip;
                    library.SetPointGrip(edit.Prefab, new HandGrip { Position = grip.Position, Rotation = grip.Rotation.eulerAngles });
                }
                else
                {
                    library.RemovePointGrip(edit.Prefab);
                }
            }

            if (edit.DualDirty)
            {
                if (edit.DualIsDefault)
                {
                    library.RemoveDualWield(edit.Prefab);
                }
                else
                {
                    library.SetDualWield(edit.Prefab, edit.DualCustom, edit.DualOffset);
                }
            }

            for (int situation = 0; situation < ViewerHoldEdit.Situations; situation++)
            {
                for (int other = 0; other < 2; other++)
                {
                    HeldItemSituation held = (HeldItemSituation)situation;
                    if (!edit.HandPoseDirty(held, other == 1))
                    {
                        continue;
                    }

                    HoldGuide.Pose pose = edit.HandPoseOf(held, other == 1);
                    if (pose != null && pose.Bones.Length > 0)
                    {
                        library.SetHandPose(edit.Prefab, held, other == 1, pose);
                    }
                    else
                    {
                        library.RemoveHandPose(edit.Prefab, held, other == 1);
                    }
                }
            }

            _viewer.ItemPositioning.SaveHeldItemPoses();
            return true;
        }
#endif

        /// <summary>Saves every item with unsaved edits, and the hand pose when it has some.</summary>
        public void SaveAll()
        {
            int saved = 0;
            foreach (ViewerHoldEdit edit in _edits.Values)
            {
                if (edit.Dirty)
                {
                    if (!Save(edit))
                    {
                        return;
                    }

                    saved++;
                }
            }

            if (_handPose.AnyDirty)
            {
                if (!SavePose())
                {
                    return;
                }

                saved++;
            }

            Say($"Saved {saved} {(saved == 1 ? "change" : "changes")}.", ViewerStatusKind.Ok);
        }

        /// <summary>How many items have edits that are not saved yet, and the hand pose when it has some.</summary>
        public int DirtyCount()
        {
            int count = _handPose.AnyDirty ? 1 : 0;
            foreach (ViewerHoldEdit edit in _edits.Values)
            {
                if (edit.Dirty)
                {
                    count++;
                }
            }

            return count;
        }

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

        internal void Say(string text, ViewerStatusKind kind)
        {
            Status = text;
            StatusKind = kind;
        }

        /// <summary>Every frame, before the camera moves: the panel follows the state, and the gizmo is picked and dragged.</summary>
        internal void Tick()
        {
            if (!_active)
            {
                return;
            }

            _worldCached = false;
            SyncCombatPose();
            _view?.Tick();
            UpdateGizmo();
            TickTracking();
            TickFocus();
            TickPoint();
            TickPause();
        }

        /// <summary>
        /// After the procedural body has posed itself (at the order the game's <c>HumanoidHoldPoses</c> runs, before a gesture
        /// like the point goes on top): each shown arm into the hold, its socket to the hold's grip point, and the item hung from
        /// the socket by its grip. The hold gives way as the arms are taken (a throw), and a combat stance poses the arms itself,
        /// so out of Peaceful nothing here applies. A hand not shown is left to the animation, empty. The Compare view takes the
        /// saved hold, the saved grips and the saved hold style for the hands it shows as saved.
        /// </summary>
        internal void PoseHolds()
        {
            if (!_active || _edit == null)
            {
                return;
            }

            SyncTwinGun();
            PoseCarryHolds();
            PoseSituationHands();
            ReaimDualGuns();
        }

        /// <summary>The carry hold: each shown arm into the hold style's pose and the item hung from the socket by its grip.</summary>
        private void PoseCarryHolds()
        {
            bool carrying = Carrying;
            float free = carrying && _viewer.ProceduralAnimator != null ? 1f - Mathf.Clamp01(_viewer.ProceduralAnimator.ArmsTaken) : 0f;
            foreach (HandSlot hand in _hands)
            {
                if (hand.Socket == null)
                {
                    continue;
                }

                bool shown = ShowsHand(hand.Left);
                bool thrown = _viewer.Throws.InProgress && _viewer.Throws.ThrowingLeft == hand.Left;
                bool copyOn = shown && carrying && !thrown;
                if (hand.Pivot != null && hand.Pivot.activeSelf != copyOn)
                {
                    hand.Pivot.SetActive(copyOn);
                }

                if (!shown || !carrying)
                {
                    hand.Socket.SetLocalPositionAndRotation(hand.RestPosition, hand.RestRotation);
                    continue;
                }

                ViewerHoldCompare compare = ActiveCompare;
                bool saved = compare == ViewerHoldCompare.Saved || (compare == ViewerHoldCompare.Split && hand.Left);
                HoldStyle style = saved ? _edit.SavedResolvedStyle : _style;
                HoldGuide.Pose pose = saved ? _handPose.SavedPoseOf(style) : _handPose.PoseOf(style);
                if (pose != null && free > 0f)
                {
                    if (!hand.Resolved.TryGetValue(pose, out Transform[] bones) || bones.Length != pose.Bones.Length)
                    {
                        bones = HoldGuide.Resolve(pose, hand.Bones);
                        hand.Resolved[pose] = bones;
                    }

                    HoldGuide.Apply(pose, bones, hand.Left, free);

                    // What this item sets over the preset (its own arm, wrist and fingers), as the game's hold lays them.
                    HoldGuide.Pose own = saved ? _edit.SavedHandPoseOf(HeldItemSituation.Carry, false) : _edit.HandPoseOf(HeldItemSituation.Carry, false);
                    if (own != null && own.Bones.Length > 0)
                    {
                        if (!hand.Resolved.TryGetValue(own, out Transform[] ownBones) || ownBones.Length != own.Bones.Length)
                        {
                            ownBones = HoldGuide.Resolve(own, hand.Bones);
                            hand.Resolved[own] = ownBones;
                        }

                        HoldGuide.Apply(own, ownBones, hand.Left, free);
                    }
                }

                HoldGuide.SocketPose(pose, hand.Left, free, hand.RestPosition, hand.RestRotation, out Vector3 position, out Quaternion rotation);
                hand.Socket.SetLocalPositionAndRotation(position, rotation);
                if (hand.Pivot != null)
                {
                    ItemGrip grip = saved ? _edit.SavedGripOf(hand.Left) : _edit.GripOf(hand.Left);
                    float throwing = !saved && (_edit.HasThrow || _edit.HasThrowUnder) && hand.Left == WeaponLeft ? Mathf.Clamp01(_viewer.ProceduralAnimator.ThrowWeight) : 0f;
                    if (throwing > 0f)
                    {
                        // The throwing hand takes the throw grip (from above, from below, or between) by the throw's weight, as the game does.
                        grip = Blend(grip, ThrowGripMix(hand.Left), throwing);
                    }

                    float pointing = !saved && _edit.HasPoint && _point != null && hand.Left == (_point.Side == HandSide.Left) ? Mathf.Clamp01(_point.Weight) : 0f;
                    if (pointing > 0f)
                    {
                        // The pointing hand takes the point grip by how far its arm is out, as the game does.
                        grip = Blend(grip, _edit.PointGripOf(hand.Left), pointing);
                    }

                    ViewerHeldItem.PlaceByGrip(hand.Pivot.transform, hand.ItemRoot, grip.Position, grip.Rotation);
                }
            }
        }

        private void RefreshStyle()
        {
            _style = _edit != null ? _edit.ResolvedStyle : HoldStyle.None;
            ViewerHoldCatalog.Entry entry = _edit != null ? _catalog.Find(_edit.Prefab) : null;
            if (entry != null)
            {
                entry.Style = _style;
            }
        }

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
            Setup(_hands[0], rig.HoldRight, rig.ArmRight.Upper);
            Setup(_hands[1], rig.HoldLeft, rig.ArmLeft.Upper);
            AttachBodyParts();
            _prepared = true;
            return true;
        }

        private static void Setup(HandSlot hand, Transform socket, Transform upperArm)
        {
            hand.Socket = socket;
            hand.RestPosition = socket.localPosition;
            hand.RestRotation = socket.localRotation;
            hand.Bones = HoldGuide.ArmBones(upperArm, hand.Left);
        }

        private void Enter()
        {
            if (!Prepare())
            {
                return;
            }

            _active = true;
            RememberBeforeEnter();
            _viewer.ItemPositioning.Active = false;
            _viewer.Stance = ViewerStance.Peaceful;
            _viewer.Program = ViewerProgram.Manual;
            _viewer.Restart();
            _showTwinBefore = _viewer.ShowTwin;
            _viewer.ShowTwin = false;
            if (_viewer.ProceduralAnimator != null)
            {
                // The foot rings and body lines are clutter around a hold; the grip axes are drawn through the same lines.
                _debugDrawBefore = _viewer.ProceduralAnimator.DebugDraw;
                _viewer.ProceduralAnimator.DebugDraw = false;
            }

            if (_viewer.View.Orbit != null)
            {
                _distanceBefore = _viewer.View.Orbit.Distance;
            }

            if (_catalog.Total == 0)
            {
                _catalog.Reload(_viewer.HeldItems);
            }

            _view ??= new ViewerHoldView(this, _viewer);
            _view.Show();
            if (_edit == null && _catalog.Shown.Count > 0)
            {
                Select(_catalog.Shown[0].Prefab);
            }
            else
            {
                BuildCopies();
            }

            ModeChanged();
            Frame();
        }

        private void Leave()
        {
            _active = false;
            _gizmo.Cancel();
            _view?.Hide();
            DisposeCopies();
            LeaveModes();
            foreach (HandSlot hand in _hands)
            {
                if (hand.Socket != null)
                {
                    hand.Socket.SetLocalPositionAndRotation(hand.RestPosition, hand.RestRotation);
                }
            }

            _viewer.ShowTwin = _showTwinBefore;
            if (_viewer.ProceduralAnimator != null)
            {
                _viewer.ProceduralAnimator.DebugDraw = _debugDrawBefore;
            }

            if (_viewer.View.Orbit != null)
            {
                _viewer.View.Orbit.Distance = _distanceBefore;
            }
        }

        private void BuildCopies()
        {
            DisposeCopies();
            if (_edit == null)
            {
                return;
            }

            foreach (HandSlot hand in _hands)
            {
                if (hand.Socket != null)
                {
                    hand.Pivot = ViewerHeldItem.Attach(_edit.Prefab, hand.Socket, hand.Left, out _, out hand.ItemRoot);
                    hand.Pivot.SetActive(Carrying && ShowsHand(hand.Left));
                }
            }
        }

        private void DisposeCopies()
        {
            DisposeTwinGun();
            foreach (HandSlot hand in _hands)
            {
                if (hand.Pivot != null)
                {
                    hand.Pivot.Dispose(true);
                }

                hand.Pivot = null;
                hand.ItemRoot = null;
            }
        }

        /// <summary>One hand: its hold socket, the arm's bones the hold guide turns, and the item copy hung from the socket.</summary>
        private sealed class HandSlot
        {
            internal readonly bool Left;
            internal readonly Dictionary<HoldGuide.Pose, Transform[]> Resolved = new();
            internal Transform Socket;
            internal Vector3 RestPosition;
            internal Quaternion RestRotation;
            internal Dictionary<string, Transform> Bones;
            internal GameObject Pivot;
            internal Transform ItemRoot;
            internal readonly HoldGuide.ArmTurns Turns = new();

            internal HandSlot(bool left)
            {
                Left = left;
            }
        }
    }
}
