using System.Collections.Generic;
using SS3D.Interactions;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The viewer's Actions mode: the generic actions (<see cref="ViewerBasicAction"/>) played on the procedural body toward what
    /// they work in front of it (a person who takes the hit as in a round, an item, a fitting), and held at any moment of the
    /// timeline (<see cref="ProceduralHumanoidAnimator.ActionHeldTime"/>). It plays them the way
    /// the game does (the swing's windup, the punch's follow-through rate, the strike pull, the reach onto what is shoved), so
    /// what shows here is what a round shows. The viewer's settings it changes are given back when the mode ends.
    /// </summary>
    internal sealed class ViewerActionStage : ViewerEditMode
    {
        /// <summary>The take's frames per second: one step of the timeline's arrow keys.</summary>
        internal const float FrameSeconds = 1f / MeleeSwingAnimation.ClipFps;

        /// <summary>A looping action waits this long between plays, so the person hit comes to rest before the next.</summary>
        private const float LoopGapSeconds = 0.9f;

        /// <summary>One that moves an item waits longer: what the arm settles into is what follows it.</summary>
        private const float ItemGapSeconds = 1.8f;

        /// <summary>How far a hand reaches in the game (<c>Hand</c>'s range): a person further off takes no hit.</summary>
        private const float HandReach = 1.5f;

        /// <summary>A held action that did not start (the body was busy) is asked again after this long.</summary>
        private const float RetrySeconds = 0.25f;

        private static readonly float[] Speeds = { 0.1f, 0.25f, 0.5f, 1f };

        private readonly ProceduralAnimationViewer _viewer;
        private readonly List<ViewerBasicAction> _actions = ViewerBasicAction.All();
        private readonly ViewerActionProps _props;
        // Each action's own: a point is at someone across the room, a punch at someone near.
        private readonly List<float> _distances = new();
        // The drinks follow the fixed actions in the list; their entries are made again as items get clips of their own.
        private readonly ViewerItemClips _itemClips = new();
        private readonly int _fixedActions;

        private int _selected;
        private bool _playing = true;
        private bool _loop = true;
        private float _time;
        private float _loopAt = float.PositiveInfinity;
        private float _retryAt;
        // The person has taken this play's hit.
        private bool _struck;
        // A play that does not loop is over: the body is left in its idle.
        private bool _ended;
        // An action was asked for and the body has not shown it yet (it starts on the body's next update, or not at all when busy).
        private bool _awaiting;
        private int _speedIndex = Speeds.Length - 1;
        private BodyZone _targetZone = BodyZone.Chest;
        private ViewerActionStance _stance = ViewerActionStance.Idle;

        // What the viewer had before the mode started.
        private ViewerStance _stanceBefore;
        private ViewerAimMode _aimBefore;
        private bool _emptyHandedBefore;
        private int _speedBefore;

        internal ViewerActionStage(ViewerWorkbench bench)
            : base(bench)
        {
            _viewer = bench.Viewer;
            Editor = new ViewerClipEditor(bench);
            Item = new ViewerActionItem(bench);
            _props = new ViewerActionProps(_viewer.transform);
            _fixedActions = _actions.Count;
            foreach (ViewerBasicAction action in _actions)
            {
                _distances.Add(action.Distance);
            }
        }

        internal override ViewerMode Kind => ViewerMode.Actions;

        internal override void HandleKeys(Keyboard keyboard) => ViewerActionKeys.Handle(keyboard, this);

        internal override IViewerModePanel CreatePanel(ViewerWidgets ui) => new ViewerActionPanels(Bench, ui);

        /// <summary>The item the pickups and the put-down move.</summary>
        internal ViewerActionItem Item { get; }

        /// <summary>The selected action's clip: converting the take, and editing its keys.</summary>
        internal ViewerClipEditor Editor { get; }

        /// <summary>
        /// While playing, the arm is carried onto the target as in a round (a punch's pull, an interaction's reach). Off, which is
        /// how the mode starts, the action plays as keyed: the same pose as holding the timeline there.
        /// </summary>
        internal bool TargetPull { get; set; }

        /// <summary>The actions the browser lists.</summary>
        internal IReadOnlyList<ViewerBasicAction> List => _actions;

        internal int SelectedIndex => _selected;

        /// <summary>Goes up each time the list's entries are made again.</summary>
        internal int ListVersion { get; private set; }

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

        /// <summary>How far in front of the body the selected action's spot is, metres.</summary>
        internal float TargetDistance
        {
            get => _distances[_selected];
            set => _distances[_selected] = Mathf.Clamp(value, 0.3f, 4f);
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

        internal override void Enter()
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
            RefreshItemClips();
            PlaceTarget();
            FrameCamera();
            HoldActionItem();
            MakeItemClip();
            Play();
        }

        /// <summary>From the Items mode: the Actions mode on <paramref name="prefab"/>'s drink or opening, holding it.</summary>
        internal void OpenItemAction(ViewerBasicActionKind kind, GameObject prefab)
        {
            Bench.SetMode(ViewerMode.Actions);
            Item.Prefab = prefab;
            Select(IndexOf(kind, prefab));
        }

        /// <summary>The item in hand gets a clip of its own for the action: a copy of the shared one as it is now.</summary>
        internal void SplitItemClip()
        {
            GameObject item = Item.Prefab;
            ActionClip shared = Editor.Clip;
            HumanoidAction take = Take;
            if (!Selected.CanSplit || item == null || shared == null || take == null)
            {
                return;
            }

            ViewerBasicActionKind kind = Selected.Kind;
            string own = ViewerItemClips.OwnClip(kind, item);
            Editor.Edits.Give(own, shared.CopyFor(own, take), "make unique");
            RefreshItemClips();
            Select(IndexOf(kind, item));
            Say($"{ViewerItemClips.ShortName(item)} has its own animation now. SAVE keeps it.", ViewerStatusKind.Ok);
        }

        /// <summary>The item's own clip goes, from the action library too if it was saved, and it uses the shared one again.</summary>
        internal void ShareItemClip()
        {
            GameObject item = Item.Prefab;
            if (!Selected.OwnClip || item == null)
            {
                return;
            }

            Editor.Forget();
            Editor.Edits.Remove(Selected.ClipName);
            if (RefreshItemClips())
            {
                ShowMovedItemClip();
                Say($"{ViewerItemClips.ShortName(item)} uses the shared one again.", ViewerStatusKind.Ok);
            }
        }

        private int IndexOf(ViewerBasicActionKind kind, GameObject item) =>
            _actions.FindIndex(action => action.Kind == kind && action.Items.Contains(item));

        /// <summary>
        /// The items' entries follow which have a clip of their own, the selection staying on its clip, else going to its item's.
        /// True when it had to move.
        /// </summary>
        private bool RefreshItemClips()
        {
            HumanoidActionLibrary library = _viewer.ProceduralAnimator != null ? _viewer.ProceduralAnimator.ActionLibrary : null;
            if (library == null || !_itemClips.Changed(Bench.Catalog, library))
            {
                return false;
            }

            ViewerBasicAction was = Selected;
            _actions.RemoveRange(_fixedActions, _actions.Count - _fixedActions);
            _distances.RemoveRange(_fixedActions, _distances.Count - _fixedActions);
            foreach (ViewerBasicAction action in _itemClips.Entries())
            {
                _actions.Add(action);
                _distances.Add(action.Distance);
            }

            ListVersion++;
            if (!was.MadeFromHold)
            {
                return false;
            }

            int index = _actions.FindIndex(action => action.ClipName == was.ClipName);
            _selected = index >= 0 ? index : Mathf.Max(0, IndexOf(was.Kind, Item.Prefab));
            return index < 0;
        }

        private void ShowMovedItemClip()
        {
            _time = 0f;
            Editor.Forget();
            HoldActionItem();
            MakeItemClip();
            Play();
        }

        /// <summary>An item's action works one of its own items: the one in hand, else the item editor's, else its first.</summary>
        private void HoldActionItem()
        {
            List<GameObject> items = Selected.Items;
            if (items == null || items.Contains(Item.Prefab))
            {
                return;
            }

            Item.Prefab = Bench.Holds.Edit != null && items.Contains(Bench.Holds.Edit.Prefab) ? Bench.Holds.Edit.Prefab : items[0];
        }

        /// <summary>A drink or an opening has no take to play: without a clip it gets the one made from the item's hold.</summary>
        private void MakeItemClip()
        {
            if (Selected.MadeFromHold && Editor.Clip == null && Take != null && _viewer.ProceduralAnimator != null)
            {
                Editor.Convert();
            }
        }

        internal override void Leave()
        {
            ProceduralHumanoidAnimator body = _viewer.ProceduralAnimator;
            if (body != null)
            {
                body.ActionHeldTime = float.NaN;
                body.StopAction();
                body.TargetPullOff = false;
            }

            Editor.Forget();
            Item.Clear();
            _props.Clear();
            LetGo();
            StopPointing();
            StandTargetAgain();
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
                HoldActionItem();
                MakeItemClip();
                Play();
                return;
            }

            LetGo();
            StopPointing();
            _selected = index;
            _time = 0f;
            Editor.Forget();
            HoldActionItem();
            MakeItemClip();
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
            _struck = HitTime() >= 0f && _time >= HitTime();
            body.ActionHeldTime = float.NaN;
        }

        /// <summary>Holds the body at <paramref name="time"/> (seconds at natural speed), starting the action if it is not on the body.</summary>
        internal void Hold(float time)
        {
            HumanoidAction source = Source;
            _playing = false;
            _ended = false;
            _loopAt = float.PositiveInfinity;
            float next = source != null ? OnFrame(time, source.Length) : 0f;
            if (Mathf.Abs(next - _time) > 0.001f)
            {
                // Scrubbed: the person is back where they stood, to line the pose up on.
                StandTargetAgain();
            }

            _time = next;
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
            HumanoidAction source = Source;
            _time = source != null ? OnFrame(time, source.Length) : Mathf.Max(0f, time);
            Reload();
        }

        /// <summary>Holds one take frame later (1) or earlier (-1).</summary>
        internal void StepFrame(int direction)
        {
            float at = _time / FrameSeconds;
            float next = direction > 0 ? Mathf.Floor(at + 0.25f) + 1f : Mathf.Ceil(at - 0.25f) - 1f;
            Hold(next * FrameSeconds);
        }

        /// <summary>The playhead stays on frames, as the keys do; the action's end counts as one.</summary>
        private static float OnFrame(float time, float length) => ActionClip.OnFrame(Mathf.Clamp(time, 0f, length), length, FrameSeconds);

        internal void SetSpeed(int index)
        {
            _speedIndex = Mathf.Clamp(index, 0, Speeds.Length - 1);
            _viewer.Clock.SetTimeScaleIndex(_speedIndex);
        }

        /// <summary>Every frame: the playhead follows the body while it plays, loops it, and keeps a held one on the body.</summary>
        internal override void Tick()
        {
            Bench.Guard(PlayOn, "Playing the action");
            Bench.TickPanel();
        }

        private void PlayOn()
        {
            TickAction();
            ShowProps();
        }

        /// <summary>The arm in the item's carry hold, after the body has posed.</summary>
        internal override void Pose() => Item.Pose();

        /// <summary>The item's part of the body's state: how the arm holds it.</summary>
        internal void Drive(ref ProceduralCombatState state)
        {
            Item.Drive(ref state);
            state.ActionClip = Selected.MadeFromHold ? Selected.ClipName : null;
        }

        private void TickAction()
        {
            ProceduralHumanoidAnimator body = _viewer.ProceduralAnimator;
            if (body == null)
            {
                return;
            }

            // The clock stays running: a held action still needs the body to pose every frame.
            _viewer.Clock.SetPaused(false);
            body.TargetPullOff = !TargetPull;
            if (RefreshItemClips())
            {
                // An item's own drink was undone or reverted away: its shared one shows.
                ShowMovedItemClip();
                return;
            }

            PlaceTarget();
            Editor.Tick();
            if (Selected.Kind == ViewerBasicActionKind.Point)
            {
                TickPoint();
                return;
            }

            bool onBody = IsPlayingSelected();
            if (onBody)
            {
                _awaiting = false;
            }

            if (_ended)
            {
                return;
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
                _loopAt = float.PositiveInfinity;
                if (Selected.Kind == ViewerBasicActionKind.Hold)
                {
                    TickHeld(body);
                    return;
                }

                _time = body.ActionTime;
                Strike();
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
                _ended = true;
                _time = source != null ? source.Length : 0f;
                body.ActionHeldTime = float.NaN;
                return;
            }

            PlayAgain();
        }

        /// <summary>A finished play starts over after its rest.</summary>
        private void PlayAgain()
        {
            if (float.IsPositiveInfinity(_loopAt))
            {
                _loopAt = UnityEngine.Time.unscaledTime + (Selected.TakesItem ? ItemGapSeconds : LoopGapSeconds);
            }
            else if (UnityEngine.Time.unscaledTime >= _loopAt)
            {
                _loopAt = float.PositiveInfinity;
                Restart();
            }
        }

        /// <summary>A held loop cycles for as long as it is held; with LOOP off it is let go after one cycle and the body stands up.</summary>
        private void TickHeld(ProceduralHumanoidAnimator body)
        {
            float at = body.LoopClock;
            if (!_loop && at < _time - 0.001f)
            {
                HumanoidAction source = Source;
                LetGo();
                _playing = false;
                _ended = true;
                _time = source != null ? source.Length : 0f;
                return;
            }

            _time = at;
        }

        /// <summary>The point is the game's gesture, not an action: aimed once, it lowers by itself; held, it is aimed every frame.</summary>
        private void TickPoint()
        {
            HumanoidPointGesture point = Bench.Point;
            if (point == null || _ended)
            {
                return;
            }

            if (!_playing)
            {
                Begin();
            }
            else if (point.IsPointing)
            {
                _loopAt = float.PositiveInfinity;
            }
            else if (_loop)
            {
                PlayAgain();
            }
            else
            {
                _playing = false;
                _ended = true;
            }
        }

        private void StopPointing()
        {
            HumanoidPointGesture point = Bench.Point;
            if (point != null)
            {
                point.Stop();
            }
        }

        /// <summary>The held loops are dropped: the body stands up.</summary>
        private void LetGo()
        {
            _viewer.Interactions.Kneeling = false;
            _viewer.Interactions.WorkingAtWall = false;
        }

        /// <summary>A cross where the action is aimed: the strike's or the reach's point on the target.</summary>
        internal override void Draw()
        {
            // An item or a fitting shows its spot by itself.
            if (Selected.OnPerson && _viewer.Dummies.TryGetZonePoint(out Vector3 point))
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

            _ended = false;
            _time = 0f;
            StandTargetAgain();
            body.ActionHeldTime = float.NaN;
            body.StopAction();
            LetGo();
            _viewer.Interactions.Forget();
            Begin();
        }

        /// <summary>
        /// The play passed the moment the game lands it, so the person takes it: a punch at its strike, a shove when the game's
        /// server runs it.
        /// </summary>
        private void Strike()
        {
            float at = HitTime();
            if (_struck || at < 0f || _time < at)
            {
                return;
            }

            _struck = true;
            ViewerTargetBody target = _viewer.Dummies.Person;
            if (target == null || TargetDistance > HandReach)
            {
                return;
            }

            Vector3 from = ViewerScene.LaneOffset(ViewerScene.ProceduralLaneX) + _viewer.Driver.Position;
            if (Selected.Kind == ViewerBasicActionKind.Punch)
            {
                target.Punched(from);
            }
            else
            {
                target.Shoved(from, Quaternion.Euler(0f, _viewer.Driver.Yaw, 0f) * Vector3.forward);
            }
        }

        /// <summary>When in the action the game lands its hit, in the take's time; below zero for one that hits nobody.</summary>
        private float HitTime()
        {
            if (Selected.Kind == ViewerBasicActionKind.Shove)
            {
                return ContactTime();
            }

            HumanoidAction source = Source;
            return Selected.Kind == ViewerBasicActionKind.Punch && source != null && source.TryGetMark(HumanoidAction.StrikeMark, out float mark)
                ? mark
                : -1f;
        }

        /// <summary>
        /// An interaction's contact in the take's time, which is the playhead's: the body plays a reach to get there when the game
        /// lands it (<see cref="ActionClock.ReachRate"/>).
        /// </summary>
        private float ContactTime()
        {
            HumanoidAction source = Source;
            return source != null && source.TryGetMark(HumanoidAction.ContactMark, out float mark)
                ? mark
                : InteractionAnimation.ContactSeconds(Selected.Interaction);
        }

        private void StandTargetAgain()
        {
            _struck = false;
            ViewerTargetBody target = _viewer.Dummies.Person;
            if (target != null)
            {
                target.StandAgain();
            }
        }

        /// <summary>
        /// What stands in front of the body: the item where it is until the game would have it in the hand (a put-down the other
        /// way round), or the fitting the action works.
        /// </summary>
        private void ShowProps()
        {
            Vector3 spot = Spot() + ViewerScene.LaneOffset(ViewerScene.ProceduralLaneX);
            float contact = ContactTime();
            Item.KeepsSocket = Selected.Prop == ViewerActionProp.HeldItem;
            if (Selected.Prop == ViewerActionProp.HeldItem)
            {
                Item.Show(spot, true, false, true);
            }
            else if (Selected.TakesItem)
            {
                bool setDown = Selected.Prop == ViewerActionProp.SetDown;
                bool held = setDown ? _time < contact : _time >= contact;
                Item.Show(spot, held, Selected.Prop == ViewerActionProp.TableItem, setDown);
            }
            else
            {
                Item.Clear();
            }

            _props.Show(Selected.Prop, spot, _time, contact);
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

            bool aimed = TryGetAimPoint(out Vector3 point);
            switch (Selected.Kind)
            {
                case ViewerBasicActionKind.Punch:
                    _viewer.Swings.Swing(0);
                    break;
                case ViewerBasicActionKind.Hold:
                    if (Selected.Interaction == InteractionAnimation.Kneel)
                    {
                        _viewer.Interactions.Kneeling = true;
                    }
                    else
                    {
                        _viewer.Interactions.WorkingAtWall = true;
                    }

                    break;
                case ViewerBasicActionKind.Point:
                    HumanoidPointGesture gesture = Bench.Point;
                    if (gesture != null && aimed)
                    {
                        gesture.Aim(HandSide.Right, point);
                    }

                    break;
                default:
                    _viewer.Interactions.TargetOverride = aimed ? point - ViewerScene.LaneOffset(ViewerScene.ProceduralLaneX) : null;
                    _viewer.Interactions.InteractAs(Selected.Gesture);
                    break;
            }
        }

        private bool IsPlayingSelected()
        {
            ProceduralHumanoidAnimator body = _viewer.ProceduralAnimator;
            if (body == null)
            {
                return false;
            }

            if (Selected.Kind != ViewerBasicActionKind.Hold)
            {
                return body.ActionName == Selected.ActionName;
            }

            // A loop let go still shows while it blends out: that is not playing it.
            bool wanted = Selected.Interaction == InteractionAnimation.Kneel ? _viewer.Interactions.Kneeling : _viewer.Interactions.WorkingAtWall;
            return wanted && body.LoopName == Selected.ActionName;
        }

        /// <summary>Where the action is aimed, world space: the person's chosen zone, or the spot it works.</summary>
        internal bool TryGetAimPoint(out Vector3 point)
        {
            if (Selected.OnPerson)
            {
                return _viewer.Dummies.TryGetZonePoint(out point);
            }

            point = Spot() + ViewerScene.LaneOffset(ViewerScene.ProceduralLaneX);
            return true;
        }

        /// <summary>The action's spot in the body's lane: its height, its distance ahead of the feet.</summary>
        private Vector3 Spot()
        {
            Vector3 feet = _viewer.Driver.Position;
            return new Vector3(feet.x, Selected.Height, feet.z + TargetDistance);
        }

        /// <summary>The target dummy stands <see cref="TargetDistance"/> in front of the body's feet, the chosen zone picked.</summary>
        private void PlaceTarget()
        {
            Vector3 feet = _viewer.Driver.Position;
            if (!Selected.OnPerson)
            {
                // An item or a fitting, not a person.
                _viewer.Dummies.Override = null;
                return;
            }

            _viewer.Dummies.Override = new ViewerTargetDummies.Placement(new Vector3(feet.x, 0f, feet.z + TargetDistance), _targetZone);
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
            orbit.Target = feet + new Vector3(0f, 1.15f, TargetDistance * 0.5f);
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
}
