using System;
using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The viewer's pose editor: the procedural body standing alone in its lane, and the modes that edit what it does there, as
    /// equals: Item holds (<see cref="ViewerHoldSetup"/>), Actions (<see cref="ViewerActionStage"/>), Objects
    /// (<see cref="ViewerSeatEdit"/>) and Floor (<see cref="ViewerFloorEdit"/>). A new mode is a <see cref="ViewerEditMode"/> added to the list here.
    /// <para>
    /// This switches between them, runs the frame of the one that shows, and holds only what they share: the body's hands and clothes,
    /// the hold styles' hand poses, the item catalog, the gizmo's tools, the pause, the camera, the panel and the status line. The
    /// viewer's settings a mode needs are kept when one starts and given back when it ends.
    /// </para>
    /// </summary>
    public sealed class ViewerWorkbench
    {
        private readonly ViewerHoldHand[] _hands = { new(false), new(true) };
        private readonly HashSet<string> _reportedFailures = new();
        private readonly ViewerEditMode[] _modes;

        private ViewerEditMode _current;
        private ViewerWorkbenchPanel _panel;
        private bool _active;
        private bool _prepared;

        // What the viewer had before a mode started, given back when it ends.
        private ViewerAimMode _aimBefore;
        private bool _pausedBefore;
        private bool _showTwinBefore;
        private bool _debugDrawBefore;
        private float _distanceBefore = 6.5f;

        internal ViewerWorkbench(ProceduralAnimationViewer viewer)
        {
            Viewer = viewer;
            Pause = new ViewerPause(viewer);
            Framing = new ViewerFraming(this);
            Outfit = new ViewerOutfit(viewer);
            Holds = new ViewerHoldSetup(this);
            Actions = new ViewerActionStage(this);
            Seats = new ViewerSeatEdit(this);
            Floor = new ViewerFloorEdit(this);
            _modes = new ViewerEditMode[] { Holds, Actions, Seats, Floor };
            _current = Holds;
        }

        /// <summary>What the last save, scan or refusal said, for the panel.</summary>
        public string Status { get; private set; }

        /// <summary>How the last status line reads: a result, a refusal, or plain news.</summary>
        public ViewerStatusKind StatusKind { get; private set; }

        /// <summary>The Item holds mode.</summary>
        public ViewerHoldSetup Holds { get; }

        /// <summary>One of the modes shows; on, the last one that did comes back.</summary>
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

        /// <summary>The Actions mode: the action picked, its timeline's playhead, the target it strikes.</summary>
        internal ViewerActionStage Actions { get; }

        /// <summary>The Objects mode: the body's pose on a seat.</summary>
        internal ViewerSeatEdit Seats { get; }

        /// <summary>The Floor mode: how an item lies when it is put down.</summary>
        internal ViewerFloorEdit Floor { get; }

        internal IReadOnlyList<ViewerEditMode> Modes => _modes;

        /// <summary>The mode that shows, or that did last.</summary>
        internal ViewerEditMode Current => _current;

        /// <summary>The viewer's mode: the one that shows here, or the animation tests.</summary>
        internal ViewerMode Mode => _active ? _current.Kind : ViewerMode.Animation;

        internal ProceduralAnimationViewer Viewer { get; }

        internal ViewerTools Tools { get; } = new();

        internal ViewerPause Pause { get; }

        internal ViewerFraming Framing { get; }

        /// <summary>What the body wears while a mode runs.</summary>
        internal ViewerOutfit Outfit { get; }

        /// <summary>The prefabs the modes work on, searched for once.</summary>
        internal ViewerContent Content { get; } = new();

        internal ViewerItemCatalog Catalog { get; } = new();

        /// <summary>The hold styles' hand poses (the presets), as they are being edited.</summary>
        internal ViewerHandPose HandPoses { get; } = new();

        /// <summary>The point gesture on the procedural body, or null before a mode first started.</summary>
        internal HumanoidPointGesture Point { get; private set; }

        internal IReadOnlyList<ViewerHoldHand> HandSlots => _hands;

        /// <summary>Whether a text field of the panel has the keyboard: the viewer's keys wait while the search is typed in.</summary>
        internal bool IsTyping => _panel != null && _panel.IsTyping;

        /// <summary>A number box of the panel has the keyboard.</summary>
        internal bool IsTypingNumber => _panel != null && _panel.IsTypingNumber;

        internal ViewerHoldHand HandOf(bool left) => _hands[left ? 1 : 0];

        /// <summary>The hand's hold socket on the procedural body (where the item's grip lands), or null.</summary>
        internal Transform SocketOf(bool left) => HandOf(left).Socket;

        /// <summary>Switches the viewer's mode; from one mode here to another it leaves and comes back in the other.</summary>
        internal void SetMode(ViewerMode mode)
        {
            if (_active && mode != _current.Kind)
            {
                Active = false;
            }

            _current = Array.Find(_modes, other => other.Kind == mode) ?? _current;
            Active = mode != ViewerMode.Animation;
        }

        /// <summary>
        /// A paused body does not pose, so an edit would not reach the hands (the arm reaches for the weapon in the body's pose, the
        /// fingers keep their last pose): lets one frame through for them to follow it.
        /// </summary>
        internal void WakeBody() => Viewer.Clock.StepFrame();

        // Saving --------------------------------------------------------------------------------------------------------------

        /// <summary>Saves everything the viewer edits that is not saved yet, whatever mode edits it.</summary>
        public void SaveAll() => Viewer.Documents.SaveAll();

        /// <summary>How many edits are not saved yet (the hand poses count as one).</summary>
        public int DirtyCount() => Viewer.Documents.DirtyCount();

        // The panel -----------------------------------------------------------------------------------------------------------

        /// <summary>Takes the keyboard back from the panel's text boxes (after which a key goes to the viewer).</summary>
        internal void Unfocus() => _panel?.Unfocus();

        /// <summary>H: shows or hides the panel.</summary>
        internal void TogglePanel() => _panel?.Toggle();

        /// <summary>The panel's own pointer test: the pointer is over one of its plates.</summary>
        internal bool IsOverPanel(Vector2 screen) => _panel != null && _panel.IsOver(screen);

        internal void Say(string text, ViewerStatusKind kind)
        {
            Status = text;
            StatusKind = kind;
        }

        /// <summary>Steps <paramref name="history"/> back or forward, puts the state back with <paramref name="restore"/>, and says what it did.</summary>
        internal void Step<T>(ViewerUndo<T> history, Action<T> restore, bool undo) where T : IViewerUndoState<T>
        {
            if (!(undo ? history.TryUndo(out T state, out string label) : history.TryRedo(out state, out label)))
            {
                Say(undo ? "Nothing to undo." : "Nothing to redo.", ViewerStatusKind.Info);
                return;
            }

            restore(state);
            Say($"{(undo ? "Undid" : "Redid")} {label}.", ViewerStatusKind.Info);
        }

        // The frame -----------------------------------------------------------------------------------------------------------

        internal void HandleKeys(Keyboard keyboard) => _current.HandleKeys(keyboard);

        /// <summary>Every frame, before the camera moves.</summary>
        internal void Tick()
        {
            if (_active)
            {
                _current.Tick();
            }
        }

        /// <summary>The panel follows the state: each mode says when in its frame. It guards each of its parts itself.</summary>
        internal void TickPanel() => _panel?.Tick();

        /// <summary>
        /// After the procedural body has posed itself (at the order the game's <c>HumanoidHoldPoses</c> runs, before a gesture
        /// like the point goes on top).
        /// </summary>
        internal void Pose()
        {
            if (_active)
            {
                Guard(_current.Pose, "Posing the body");
            }
        }

        internal void DrawGizmos()
        {
            if (_active)
            {
                Guard(_current.Draw, "Drawing the gizmo");
            }
        }

        /// <summary>One part of the frame that throws is reported, and the others still run.</summary>
        internal void Guard(Action step, string where)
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

        /// <summary>
        /// Something in the editor threw: the edit under way stops (a half-applied one must not go on), the panel's status says so,
        /// and the console gets the exception once (it would otherwise repeat every frame).
        /// </summary>
        internal void ReportFailure(Exception exception, string where)
        {
            _current.StopEdits();
            Say($"{where} failed: {exception.Message} (the console has the details).", ViewerStatusKind.Error);
            if (_reportedFailures.Add($"{where}|{exception.GetType().Name}|{exception.Message}"))
            {
                UnityEngine.Debug.LogException(exception, Viewer);
            }
        }

        // Entering and leaving ------------------------------------------------------------------------------------------------

        private bool Prepare()
        {
            if (_prepared)
            {
                return true;
            }

            ProceduralRig rig = Viewer.ProceduralAnimator != null ? Viewer.ProceduralAnimator.Rig : null;
            if (rig == null || rig.HoldRight == null || rig.HoldLeft == null)
            {
                Say("The procedural body has no hold sockets (hold.r, hold.l).", ViewerStatusKind.Error);
                return false;
            }

            HumanoidHoldPoses holds = Viewer.Procedural.GetComponent<HumanoidHoldPoses>();
            TextAsset guide = holds != null ? holds.Guide : null;
            if (guide == null)
            {
                Say("The Human prefab's HumanoidHoldPoses has no hold guide.", ViewerStatusKind.Error);
                return false;
            }

            string guidePath = UnityEditor.AssetDatabase.GetAssetPath(guide);
            HandPoses.Load(guide.text, guidePath);
            _hands[0].Setup(rig.HoldRight, rig.ArmRight.Upper);
            _hands[1].Setup(rig.HoldLeft, rig.ArmLeft.Upper);
            AttachBodyParts();
            _prepared = true;
            return true;
        }

        /// <summary>Puts the poser (which runs a mode's pose at the game's order) and the point gesture on the procedural body.</summary>
        private void AttachBodyParts()
        {
            GameObject body = Viewer.Procedural;
            if (!body.TryGetComponent(out ViewerWorkbenchPoser poser))
            {
                poser = body.AddComponent<ViewerWorkbenchPoser>();
            }

            poser.Bind(this);
            if (!body.TryGetComponent(out HumanoidPointGesture point))
            {
                point = body.AddComponent<HumanoidPointGesture>();
            }

            Point = point;
            foreach (ViewerEditMode mode in _modes)
            {
                mode.BodyReady(point);
            }
        }

        private void Enter()
        {
            if (!Prepare())
            {
                return;
            }

            _active = true;
            TakeBody();
            if (Catalog.Total == 0)
            {
                Catalog.Load(Content);
            }

            // Before the panel is built: it has a button per outfit.
            Outfit.Load();
            Outfit.Dress();
            Framing.Forget();
            _panel ??= new ViewerWorkbenchPanel(this);
            _panel.Show();
            _current.Enter();
        }

        private void Leave()
        {
            _current.Leave();
            _active = false;
            _panel?.Hide();
            Outfit.Strip();
            foreach (ViewerHoldHand hand in _hands)
            {
                hand.Rest();
            }

            WakeBody();
            GiveBackBody();
        }

        /// <summary>The viewer's settings are kept, and set for a mode: the body standing in the lane, peaceful, without the twin or the debug lines.</summary>
        private void TakeBody()
        {
            _aimBefore = Viewer.AimMode;
            Viewer.AimMode = ViewerAimMode.Off;
            _pausedBefore = Viewer.Clock.Paused;
            Pause.Begin();
            Viewer.Stance = ViewerStance.Peaceful;
            Viewer.Program = ViewerProgram.Manual;
            Viewer.Restart();
            _showTwinBefore = Viewer.ShowTwin;
            Viewer.ShowTwin = false;
            if (Viewer.ProceduralAnimator != null)
            {
                // The foot rings and body lines are clutter around a hold; the grip axes are drawn through the same lines.
                _debugDrawBefore = Viewer.ProceduralAnimator.DebugDraw;
                Viewer.ProceduralAnimator.DebugDraw = false;
            }

            if (Viewer.View.Orbit != null)
            {
                _distanceBefore = Viewer.View.Orbit.Distance;
            }
        }

        /// <summary>The viewer gets back the settings it had.</summary>
        private void GiveBackBody()
        {
            Pause.End();
            Viewer.Loadout.MarkDirty();
            Viewer.Stance = ViewerStance.Peaceful;
            Viewer.AimMode = _aimBefore;
            Viewer.Clock.SetPaused(_pausedBefore);
            Viewer.ShowTwin = _showTwinBefore;
            if (Viewer.ProceduralAnimator != null)
            {
                Viewer.ProceduralAnimator.DebugDraw = _debugDrawBefore;
            }

            if (Viewer.View.Orbit != null)
            {
                Viewer.View.Orbit.Distance = _distanceBefore;
            }
        }
    }
}
