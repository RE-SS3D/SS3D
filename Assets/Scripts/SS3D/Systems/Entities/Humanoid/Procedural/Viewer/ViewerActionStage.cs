using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The viewer's Actions mode: the bare hands' actions (punch, shove) played on the procedural body toward a target in front of
    /// it, and held at any moment of the timeline (<see cref="ProceduralHumanoidAnimator.ActionHeldTime"/>). It plays them the way
    /// the game does (the swing's windup, the punch's follow-through rate, the strike pull, the reach onto what is shoved), so
    /// what shows here is what a round shows. The viewer's settings it changes are given back when the mode ends.
    /// </summary>
    internal sealed class ViewerActionStage
    {
        /// <summary>The take's frames per second: one step of the timeline's arrow keys.</summary>
        internal const float FrameSeconds = 1f / MeleeSwingAnimation.ClipFps;

        /// <summary>A looping action waits this long between plays, so its end and its start read apart.</summary>
        private const float LoopGapSeconds = 0.45f;

        /// <summary>A held action that did not start (the body was busy) is asked again after this long.</summary>
        private const float RetrySeconds = 0.25f;

        /// <summary>How high the pickup's item sits: a table's top.</summary>
        private const float PickupHeight = 0.85f;

        private static readonly float[] Speeds = { 0.1f, 0.25f, 0.5f, 1f };

        private readonly ViewerHoldSetup _setup;
        private readonly ProceduralAnimationViewer _viewer;
        private readonly List<ViewerBasicAction> _actions = ViewerBasicAction.All();

        private int _selected;
        private bool _playing = true;
        private bool _loop = true;
        private float _time;
        private float _loopAt = float.PositiveInfinity;
        private float _retryAt;
        // An action was asked for and the body has not shown it yet (it starts on the body's next update, or not at all when busy).
        private bool _awaiting;
        private int _speedIndex = Speeds.Length - 1;
        // Close enough that the arm reaches the chest standing up; further away the punch bows the body to reach (StrikePull).
        private float _targetDistance = 0.6f;
        private BodyZone _targetZone = BodyZone.Chest;
        private ViewerActionStance _stance = ViewerActionStance.Idle;

        // What the viewer had before the mode started.
        private ViewerStance _stanceBefore;
        private ViewerAimMode _aimBefore;
        private bool _emptyHandedBefore;
        private int _speedBefore;

        internal ViewerActionStage(ViewerHoldSetup setup)
        {
            _setup = setup;
            _viewer = setup.Viewer;
            Editor = new ViewerClipEditor(setup);
        }

        /// <summary>The selected action's clip: converting the take, and editing its keys.</summary>
        internal ViewerClipEditor Editor { get; }

        /// <summary>A swing's fist is pulled onto the target, as in a round (off: the clip shows as keyed).</summary>
        internal bool TargetPull
        {
            get => _viewer.ProceduralAnimator == null || !_viewer.ProceduralAnimator.StrikePullOff;
            set
            {
                if (_viewer.ProceduralAnimator != null)
                {
                    _viewer.ProceduralAnimator.StrikePullOff = !value;
                }
            }
        }

        /// <summary>The actions the browser lists.</summary>
        internal IReadOnlyList<ViewerBasicAction> List => _actions;

        internal int SelectedIndex => _selected;

        internal ViewerBasicAction Selected => _actions[_selected];

        /// <summary>
        /// The selected action as the body plays it: its take on its clip's timing (<see cref="ActionClip.Timed"/>), or the take; null
        /// when the library has none by that name.
        /// </summary>
        internal HumanoidAction Source
        {
            get
            {
                HumanoidAction take = Take;
                ActionClip clip = Editor.Clip;
                return clip != null ? clip.Timed(take) : take;
            }
        }

        /// <summary>The selected action's take as captured, or null.</summary>
        internal HumanoidAction Take
        {
            get
            {
                HumanoidActionLibrary library = _viewer.ProceduralAnimator != null ? _viewer.ProceduralAnimator.ActionLibrary : null;
                return library != null && library.TryGet(Selected.ActionName, out HumanoidAction action) ? action : null;
            }
        }

        /// <summary>The action runs on its own (false: it holds at <see cref="Time"/>).</summary>
        internal bool Playing => _playing;

        /// <summary>A finished action plays again.</summary>
        internal bool Loop
        {
            get => _loop;
            set => _loop = value;
        }

        /// <summary>The playhead, seconds at natural speed.</summary>
        internal float Time => _time;

        /// <summary>The playhead is the body's: the selected action is playing or held on it now.</summary>
        internal bool OnBody => IsPlayingSelected();

        internal int SpeedIndex => _speedIndex;

        internal static IReadOnlyList<float> SpeedChoices => Speeds;

        /// <summary>How far the target stands in front of the body, metres.</summary>
        internal float TargetDistance
        {
            get => _targetDistance;
            set => _targetDistance = Mathf.Clamp(value, 0.3f, 2.5f);
        }

        /// <summary>
        /// What the body stands in: the game's idle (Harm keeps the Peaceful pose, the torso following the aim), or the old fists
        /// guard the animation tests still show.
        /// </summary>
        internal ViewerActionStance Stance
        {
            get => _stance;
            set
            {
                _stance = value;
                _viewer.GameStance = value == ViewerActionStance.Idle;
            }
        }

        /// <summary>Which part of the target the action strikes or reaches for.</summary>
        internal BodyZone TargetZone
        {
            get => _targetZone;
            set => _targetZone = value;
        }

        internal void Enter()
        {
            _stanceBefore = _viewer.Stance;
            _aimBefore = _viewer.AimMode;
            _emptyHandedBefore = _viewer.Loadout.EmptyHanded;
            _speedBefore = _viewer.Clock.TimeScaleIndex;
            _viewer.Loadout.KeepChosenItem = false;
            _viewer.Loadout.EmptyHanded = true;
            _viewer.Loadout.MarkDirty();
            // The fists' stance swings; the aim on the target turns the torso to it as the game's aim does.
            _viewer.Stance = ViewerStance.Melee;
            _viewer.GameStance = _stance == ViewerActionStance.Idle;
            _viewer.AimMode = ViewerAimMode.Dummy;
            _viewer.Clock.SetPaused(false);
            _viewer.Clock.SetTimeScaleIndex(_speedIndex);
            PlaceTarget();
            FrameCamera();
            Play();
        }

        internal void Leave()
        {
            ProceduralHumanoidAnimator body = _viewer.ProceduralAnimator;
            if (body != null)
            {
                body.ActionHeldTime = float.NaN;
                body.StopAction();
                body.StrikePullOff = false;
            }

            Editor.Forget();
            _viewer.Dummies.Override = null;
            _viewer.GameStance = false;
            _viewer.Interactions.TargetOverride = null;
            _viewer.Loadout.EmptyHanded = _emptyHandedBefore;
            _viewer.Loadout.MarkDirty();
            _viewer.Stance = _stanceBefore;
            _viewer.AimMode = _aimBefore;
            _viewer.Clock.SetTimeScaleIndex(_speedBefore);
        }

        internal void Select(int index)
        {
            index = Mathf.Clamp(index, 0, _actions.Count - 1);
            if (index == _selected)
            {
                Play();
                return;
            }

            _selected = index;
            _time = 0f;
            Editor.Forget();
            Play();
        }

        internal void Step(int direction) => Select((_selected + direction + _actions.Count) % _actions.Count);

        /// <summary>Plays the action from its start, at the chosen speed.</summary>
        internal void Play()
        {
            _playing = true;
            _loopAt = float.PositiveInfinity;
            Restart();
        }

        /// <summary>PLAY while held runs on from the playhead; while playing it holds there.</summary>
        internal void TogglePlay()
        {
            if (_playing)
            {
                Hold(_time);
                return;
            }

            ProceduralHumanoidAnimator body = _viewer.ProceduralAnimator;
            HumanoidAction source = Source;
            if (body == null || source == null || !IsPlayingSelected() || _time >= source.Length - 0.001f)
            {
                Play();
                return;
            }

            _playing = true;
            _loopAt = float.PositiveInfinity;
            body.ActionHeldTime = float.NaN;
        }

        /// <summary>Holds the body at <paramref name="time"/> (seconds at natural speed), starting the action if it is not on the body.</summary>
        internal void Hold(float time)
        {
            HumanoidAction source = Source;
            _playing = false;
            _loopAt = float.PositiveInfinity;
            _time = source != null ? Mathf.Clamp(time, 0f, source.Length) : 0f;
            ProceduralHumanoidAnimator body = _viewer.ProceduralAnimator;
            if (body == null)
            {
                return;
            }

            body.ActionHeldTime = _time;
            if (!IsPlayingSelected())
            {
                Begin();
            }
        }

        /// <summary>The action starts again on the body (its clip was made, changed or dropped): playing from the start, or held where it was.</summary>
        internal void Reload()
        {
            if (_playing)
            {
                Play();
                return;
            }

            ProceduralHumanoidAnimator body = _viewer.ProceduralAnimator;
            if (body != null)
            {
                body.StopAction();
                body.ActionHeldTime = _time;
                Begin();
            }
        }

        /// <summary>As <see cref="Reload"/>, held at <paramref name="time"/> when it is held (the clip's timing changed under it).</summary>
        internal void ReloadAt(float time)
        {
            _time = Mathf.Max(0f, time);
            Reload();
        }

        /// <summary>Holds one take frame later (or earlier).</summary>
        internal void StepFrame(int direction) => Hold(Mathf.Round(_time / FrameSeconds + direction) * FrameSeconds);

        internal void SetSpeed(int index)
        {
            _speedIndex = Mathf.Clamp(index, 0, Speeds.Length - 1);
            _viewer.Clock.SetTimeScaleIndex(_speedIndex);
        }

        /// <summary>Every frame: the playhead follows the body while it plays, loops it, and keeps a held one on the body.</summary>
        internal void Tick()
        {
            ProceduralHumanoidAnimator body = _viewer.ProceduralAnimator;
            if (body == null)
            {
                return;
            }

            // The clock stays running: a held action still needs the body to pose every frame.
            _viewer.Clock.SetPaused(false);
            PlaceTarget();
            Editor.Tick();
            bool onBody = IsPlayingSelected();
            if (onBody)
            {
                _awaiting = false;
            }

            if (!_playing)
            {
                body.ActionHeldTime = _time;
                if (!onBody && UnityEngine.Time.unscaledTime >= _retryAt)
                {
                    Begin();
                }

                return;
            }

            if (onBody)
            {
                _time = body.ActionTime;
                _loopAt = float.PositiveInfinity;
                return;
            }

            if (_awaiting)
            {
                if (UnityEngine.Time.unscaledTime >= _retryAt)
                {
                    Begin();
                }

                return;
            }

            if (!_loop)
            {
                HumanoidAction source = Source;
                _playing = false;
                _time = source != null ? source.Length : 0f;
                body.ActionHeldTime = float.NaN;
                return;
            }

            if (float.IsPositiveInfinity(_loopAt))
            {
                _loopAt = UnityEngine.Time.unscaledTime + LoopGapSeconds;
            }
            else if (UnityEngine.Time.unscaledTime >= _loopAt)
            {
                _loopAt = float.PositiveInfinity;
                Restart();
            }
        }

        /// <summary>A cross where the action is aimed: the strike's or the reach's point on the target.</summary>
        internal void Draw()
        {
            if (Selected.Kind == ViewerBasicActionKind.Pickup)
            {
                ProceduralDebugLines.Cross(PickupPoint() + ViewerScene.LaneOffset(ViewerScene.ProceduralLaneX), 0.06f, new Color(0.45f, 0.9f, 0.65f));
            }
            else if (_viewer.Dummies.TryGetZonePoint(out Vector3 point))
            {
                ProceduralDebugLines.Cross(point, 0.06f, new Color(1f, 0.85f, 0.2f));
            }

            Editor.Draw();
        }

        private void Restart()
        {
            ProceduralHumanoidAnimator body = _viewer.ProceduralAnimator;
            if (body == null)
            {
                return;
            }

            body.ActionHeldTime = float.NaN;
            body.StopAction();
            Begin();
        }

        /// <summary>Starts the selected action on the body as the game would; the body's next update picks it up.</summary>
        private void Begin()
        {
            _awaiting = true;
            _retryAt = UnityEngine.Time.unscaledTime + RetrySeconds;
            ProceduralHumanoidAnimator body = _viewer.ProceduralAnimator;
            if (body != null && body.ActionName != null && body.ActionName != Selected.ActionName)
            {
                // Another action (the other one picked before) would refuse this one: it goes at once.
                body.StopAction();
            }

            switch (Selected.Kind)
            {
                case ViewerBasicActionKind.Punch:
                    _viewer.Swings.Swing(0);
                    break;
                case ViewerBasicActionKind.Shove:
                    _viewer.Interactions.TargetOverride = _viewer.Dummies.TryGetZonePoint(out Vector3 point)
                        ? point - ViewerScene.LaneOffset(ViewerScene.ProceduralLaneX)
                        : null;
                    _viewer.Interactions.InteractByName(Selected.GenericName);
                    break;
                case ViewerBasicActionKind.Pickup:
                    _viewer.Interactions.TargetOverride = PickupPoint();
                    _viewer.Interactions.InteractByName(Selected.GenericName);
                    break;
            }
        }

        private bool IsPlayingSelected()
        {
            ProceduralHumanoidAnimator body = _viewer.ProceduralAnimator;
            return body != null && body.ActionName == Selected.ActionName;
        }

        /// <summary>Where the action is aimed, world space: the pickup's table point, or the target's chosen zone.</summary>
        internal bool TryGetAimPoint(out Vector3 point)
        {
            if (Selected.Kind == ViewerBasicActionKind.Pickup)
            {
                point = PickupPoint() + ViewerScene.LaneOffset(ViewerScene.ProceduralLaneX);
                return true;
            }

            return _viewer.Dummies.TryGetZonePoint(out point);
        }

        /// <summary>Where the pickup reaches: an item at table height, the target's distance ahead (the body's lane).</summary>
        private Vector3 PickupPoint()
        {
            Vector3 feet = _viewer.Driver.Position;
            return new Vector3(feet.x, PickupHeight, feet.z + _targetDistance);
        }

        /// <summary>The target dummy stands <see cref="TargetDistance"/> in front of the body's feet, the chosen zone picked.</summary>
        private void PlaceTarget()
        {
            Vector3 feet = _viewer.Driver.Position;
            if (Selected.Kind == ViewerBasicActionKind.Pickup)
            {
                // A pickup reaches for an item on a table, not for a person.
                _viewer.Dummies.Override = null;
                return;
            }

            _viewer.Dummies.Override = new ViewerTargetDummies.Placement(new Vector3(feet.x, 0f, feet.z + _targetDistance), _targetZone);
        }

        /// <summary>The camera from the body's right side, so the arm's reach to the target reads in profile.</summary>
        private void FrameCamera()
        {
            ViewerOrbitCamera orbit = _viewer.View.Orbit;
            if (orbit == null)
            {
                return;
            }

            Vector3 feet = ViewerScene.LaneOffset(ViewerScene.ProceduralLaneX) + _viewer.Driver.Position;
            orbit.Target = feet + new Vector3(0f, 1.15f, _targetDistance * 0.5f);
            orbit.Yaw = -70f;
            orbit.Pitch = 8f;
            orbit.Distance = 3f;
        }
    }

    /// <summary>What the body stands in while the Actions mode plays an action.</summary>
    internal enum ViewerActionStance
    {
        /// <summary>As in a round: Harm keeps the Peaceful pose and the torso follows the aim.</summary>
        Idle,
        /// <summary>The fists' guard (<see cref="ProceduralBodySettings.MeleePose"/>), which the game no longer shows.</summary>
        Guard,
    }

    /// <summary>What a bare-hand action is, for how the viewer starts it.</summary>
    internal enum ViewerBasicActionKind
    {
        Punch,
        Shove,
        Pickup,
    }

    /// <summary>One of the Actions mode's bare-hand actions: its name, how it is started, and the action it plays.</summary>
    internal sealed class ViewerBasicAction
    {
        private ViewerBasicAction(string label, string detail, ViewerBasicActionKind kind, string actionName, string genericName, string hue,
            string clipName = null)
        {
            ClipName = clipName ?? actionName;
            Hue = hue;
            Label = label;
            Detail = detail;
            Kind = kind;
            ActionName = actionName;
            GenericName = genericName;
        }

        internal string Label { get; }

        /// <summary>The action's colour in the panels (a hue class of the stylesheet).</summary>
        internal string Hue { get; }

        internal string Detail { get; }

        internal ViewerBasicActionKind Kind { get; }

        /// <summary>The action's name in the body's library (<see cref="HumanoidActionLibrary"/>).</summary>
        internal string ActionName { get; }

        /// <summary>The name of its action clip in the library: the take's, or the interaction's own (the shove's).</summary>
        internal string ClipName { get; }

        /// <summary>The interaction's generic name the game plays it for, when it is one.</summary>
        internal string GenericName { get; }

        /// <summary>The bare hands' actions: a harm click's punch, the shove (a body, a locker) and the pickup, each its own clip.</summary>
        internal static List<ViewerBasicAction> All()
        {
            const string shove = "Shove";
            const string pickup = "Pickup";
            int shoveClip = InteractionAnimation.ChooseClip(shove);
            int pickupClip = InteractionAnimation.ChooseClip(pickup);
            return new List<ViewerBasicAction>
            {
                new("PUNCH", "HARM, EMPTY HAND", ViewerBasicActionKind.Punch, MeleeSwingAnimation.Punch.StateName, null, "ih-hue-punch"),
                new("SHOVE", "OPEN HAND ONTO THE TARGET", ViewerBasicActionKind.Shove, TakeOf(shoveClip), shove, "ih-hue-shove",
                    InteractionAnimation.ActionName(shoveClip)),
                new("PICKUP", "REACH FOR A TABLE ITEM", ViewerBasicActionKind.Pickup, TakeOf(pickupClip), pickup, "ih-hue-pickup",
                    InteractionAnimation.ActionName(pickupClip)),
            };
        }

        private static string TakeOf(int clip) =>
            InteractionAnimation.TryGetClip(clip, out InteractionAnimation.Clip entry) ? entry.StateName : string.Empty;
    }
}
