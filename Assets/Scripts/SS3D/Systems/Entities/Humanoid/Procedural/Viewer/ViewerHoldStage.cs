using System;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The Item holds mode's stage: the intent (Help or Harm) and the mode on top of carrying (aim, throw, point), the stance and
    /// the item they put in the hands, the pause, the aim and the compare of a pending hold with the saved one. The stance, aim,
    /// throw and point run on the same machinery the animation tests and the game use; this only sets them up for the item in
    /// hand. A mode and the hands a gun is wielded with have defaults (<see cref="ViewerHoldModes"/>) the tester can override per
    /// item; the overrides live in the viewer and are not saved.
    /// <para>
    /// The viewer's settings the hold needs (the stance, the item in the hands, one hand or two) are set again every frame
    /// (<see cref="Apply"/>), so nothing else can leave them changed under the hold; the ones the animation tests had are kept
    /// when the mode starts and given back when it ends.
    /// </para>
    /// </summary>
    internal sealed class ViewerHoldStage
    {
        /// <summary>The least the body runs while paused to settle: an arm that let go of the item comes back to the animation in that time.</summary>
        private const float MinSettleSeconds = 0.25f;

        /// <summary>The most the body runs while paused to settle, waiting for the stance to blend and the arms to come back, before it freezes anyway.</summary>
        private const float MaxSettleSeconds = 3f;

        /// <summary>The stance has blended, an action has let go of the arms and a shot's kick has died away, once they are within this of where they go.</summary>
        private const float SettledBlend = 0.01f;

        /// <summary>A readied throw or a point is settled once the arm has this much of it.</summary>
        private const float ReadySettled = 0.97f;

        /// <summary>The aim point as far as this makes a throw as far as it goes (the longer the throw, the further the arm is wound back), metres.</summary>
        private const float ThrowReachMetres = 10f;

        /// <summary>The height a throw's aim is measured from, metres.</summary>
        private const float ThrowAimHeight = 1.3f;

        private readonly ViewerHoldSetup _setup;
        private readonly ProceduralAnimationViewer _viewer;

        // The tester's pause (the PAUSE button, Space): on until they turn it off. Nothing else turns it off: a change that needs
        // the body to move runs time until the body has settled, from the first time to the last (unscaled), then freezes it again.
        private bool _latched = true;
        private float _freezeAfter = float.PositiveInfinity;
        private float _freezeBy = float.PositiveInfinity;
        private ViewerAimMode _aimPick = ViewerAimMode.Fixed;
        private ViewerHoldIntent _intent = ViewerHoldIntent.Help;
        private ViewerHoldCompare _compare = ViewerHoldCompare.Pending;
        private HumanoidPointGesture _point;

        // What the viewer had before the mode started, given back when it ends.
        private ViewerAimMode _aimBefore;
        private bool _pausedBefore;
        private bool _weaponLeftBefore;
        private bool _showTwinBefore;
        private bool _debugDrawBefore;
        private float _distanceBefore = 6.5f;

        internal ViewerHoldStage(ViewerHoldSetup setup)
        {
            _setup = setup;
            _viewer = setup.Viewer;
        }

        /// <summary>The intent the body is in: Help carries, Harm is combat's stance.</summary>
        internal ViewerHoldIntent Intent
        {
            get => _intent;
            set
            {
                if (_intent != value)
                {
                    _intent = value;
                    ModeChanged();
                }
            }
        }

        /// <summary>What the body is doing with the item, in the current intent (the item's own pick, else the default).</summary>
        internal ViewerHoldMode Mode => _setup.Edit != null ? _setup.Edit.ModeFor(_intent) : ViewerHoldMode.Carry;

        /// <summary>The mode the game would show the item in, in the current intent.</summary>
        internal ViewerHoldMode DefaultMode => _setup.Edit != null ? ViewerHoldModes.DefaultMode(_setup.Edit.Kind, _intent, _setup.Edit.IsAimedTool) : ViewerHoldMode.Carry;

        /// <summary>The item is a gun, so it can be aimed and wielded in one hand or two.</summary>
        internal bool IsGun => _setup.Edit != null && ViewerHoldModes.CanAim(_setup.Edit.Kind);

        /// <summary>The stance the body is in has the arms carrying the item by the hold guide (Peaceful); a combat stance poses them itself.</summary>
        internal bool Carrying => _viewer.Stance == ViewerStance.Peaceful;

        /// <summary>The point gesture on the procedural body, or null before the mode first started.</summary>
        internal HumanoidPointGesture Point => _point;

        /// <summary>A gun held in two hands, or one.</summary>
        internal ViewerHoldWield Wield
        {
            get => _setup.Edit != null ? _setup.Edit.Wield : ViewerHoldWield.Two;
            set
            {
                ViewerHoldEdit edit = _setup.Edit;
                if (edit != null && edit.Wield != value)
                {
                    // Another wield is another stance and another hold being edited: a drag of the old one ends, the edited hand
                    // goes back to the one that holds the weapon, and a paused body runs a moment to take the new stance (frozen it
                    // would show the arms of the old one under the new hold).
                    _setup.PicksChanged();
                    edit.Wield = value;
                    Apply();
                    _setup.AlignEditHand();
                    Settle();
                }
            }
        }

        /// <summary>The GUN HANDS pick: the hands only show on an aimed gun, so a gun not aimed yet is aimed.</summary>
        internal void PickWield(ViewerHoldWield wield)
        {
            Wield = wield;
            if (IsGun && Mode != ViewerHoldMode.Aim)
            {
                SetMode(ViewerHoldMode.Aim);
            }
        }

        /// <summary>Which hold is shown: pending, saved, or both side by side.</summary>
        internal ViewerHoldCompare Compare
        {
            get => _compare;
            set
            {
                if (_compare == value)
                {
                    return;
                }

                _compare = value;
                _setup.PicksChanged();

                // A bone only the pending hold poses (an item's own arm over a preset that leaves it to the animation) goes back
                // to the animation's in a body that stands still, so it has to pose once.
                _setup.WakeBody();
                if (value == ViewerHoldCompare.Split)
                {
                    // Right pending, left saved: both hands have to show.
                    _setup.Hands = ViewerHands.Both;
                    _setup.EditLeft = false;
                }
            }
        }

        /// <summary>
        /// The tester's pause: the body holds still while an edit is made. It starts on and stays as the tester leaves it: a
        /// mode, an item, the hands or an action that needs the body to move lets time run until the pose has settled (a stance
        /// blends, an arm lowers, a shot's kick dies away) and freezes it again, and shows as on meanwhile.
        /// </summary>
        internal bool Paused
        {
            get => _latched;
            set
            {
                _latched = value;
                _freezeAfter = float.PositiveInfinity;
                _viewer.Clock.SetPaused(value);
            }
        }

        /// <summary>
        /// Where the aim point comes from for the aimed, thrown and pointed modes. A fixed point down the lane is the start, so
        /// the aim holds still while the hold is edited; the pick stays for the modes after it (carrying has none).
        /// </summary>
        internal ViewerAimMode AimAt
        {
            get => _viewer.AimMode;
            set
            {
                if (value != ViewerAimMode.Off)
                {
                    _aimPick = value;
                }

                _viewer.AimMode = value;
            }
        }

        /// <summary>What the mode's button does (fire, throw, swing), or null when it has none.</summary>
        internal string ActionLabel => _setup.Edit == null ? null : ViewerHoldModes.ActionLabel(_setup.Edit.Kind, _intent, Mode, _setup.Edit.IsAimedTool);

        /// <summary>What the game does differently from what is shown, or null.</summary>
        internal string GameNote => ViewerHoldModes.GameNote(_intent, Mode);

        /// <summary>Picks the mode for the item in the current intent (Aim only for a gun); the default one clears the pick.</summary>
        internal void SetMode(ViewerHoldMode mode)
        {
            if (_setup.Edit == null || (mode == ViewerHoldMode.Aim && !IsGun))
            {
                return;
            }

            _setup.Edit.SetMode(_intent, mode);
            ModeChanged();
        }

        /// <summary>
        /// The mode's button: fires the gun, throws the item or swings it. Paused, time runs until it has played (the kick dies
        /// away, the ready or the stance comes back) and freezes again for the next edit.
        /// </summary>
        internal void DoAction()
        {
            if (!_setup.Active || _setup.Edit == null)
            {
                return;
            }

            RunUntilSettled(MinSettleSeconds);
            switch (Mode)
            {
                case ViewerHoldMode.Aim:
                    _viewer.Guns.Fire();
                    break;
                case ViewerHoldMode.Throw:
                    _viewer.Throws.Throw();
                    break;
                case ViewerHoldMode.ThrowUnder:
                    _viewer.Throws.Throw(ThrowAnimation.Underhand);
                    break;
                default:
                    if (_viewer.Stance == ViewerStance.Melee)
                    {
                        _viewer.Swings.Swing();
                        RunUntilSettled(_viewer.Swings.CurrentWindup + MinSettleSeconds);
                    }

                    break;
            }
        }

        /// <summary>A mode, intent or item changed: the body goes to the stance for it, and the aim and the pause follow.</summary>
        internal void ModeChanged()
        {
            _setup.TargetChanged();
            if (!_setup.Active || _setup.Edit == null)
            {
                return;
            }

            _setup.Gizmos.Cancel();
            Apply();
            ViewerHoldMode mode = Mode;
            if (mode == ViewerHoldMode.Carry)
            {
                _viewer.AimMode = ViewerAimMode.Off;
            }
            else if (_viewer.AimMode == ViewerAimMode.Off)
            {
                _viewer.AimMode = _aimPick;
            }

            _setup.AlignEditHand();

            // Paused, the body runs into the new stance, aim, point or throw's ready and freezes there; running, it runs on.
            Settle();
        }

        /// <summary>
        /// A paused body does not pose, so an arm that lost its hold (one hand let go of the item) stays where it was, and a new
        /// stance or mode would not show: lets time run until the body has settled, then freezes it again. Running, nothing to do.
        /// </summary>
        internal void Settle() => RunUntilSettled(MinSettleSeconds);

        /// <summary>
        /// While paused: time runs until the body has settled, and at least <paramref name="atLeast"/> seconds from now (or
        /// longer, if a settle already under way asked for longer), then freezes again. The pause stays on throughout.
        /// </summary>
        private void RunUntilSettled(float atLeast)
        {
            if (!_latched)
            {
                return;
            }

            float after = Time.unscaledTime + atLeast;
            _freezeAfter = float.IsPositiveInfinity(_freezeAfter) ? after : Mathf.Max(_freezeAfter, after);
            _freezeBy = _freezeAfter + MaxSettleSeconds;
            _viewer.Clock.SetPaused(false);
        }

        /// <summary>
        /// Sets the stance, the held item and the thrown item for the intent and mode. Every frame, and at once when one of them
        /// changes: what is the same is left alone.
        /// </summary>
        internal void Apply()
        {
            ViewerHoldEdit edit = _setup.Edit;
            if (!_setup.Active || edit == null)
            {
                return;
            }

            ViewerLoadout loadout = _viewer.Loadout;
            loadout.KeepChosenItem = true;
            bool left = _setup.Hands == ViewerHands.Left;
            if (loadout.ChosenItem != edit.Prefab || loadout.WeaponInLeftHand != left || loadout.OffHandBusy || loadout.EmptyHanded)
            {
                loadout.ChosenItem = edit.Prefab;
                loadout.WeaponInLeftHand = left;
                loadout.OffHandBusy = false;
                loadout.EmptyHanded = false;
                loadout.MarkDirty();
            }

            ViewerStance stance = ViewerHoldModes.StanceFor(edit.Kind, _intent, Mode, edit.Wield, edit.IsAimedTool);
            _viewer.Stance = stance;
            _viewer.Throws.HeldInHands = edit.Prefab;

            // A gun in one hand has the other hand off it; a pistol is held out and any other gun held from the hip, and either has its
            // own grip (the one-handed variant of the combat hold, never the two-handed aim's) that the item is placed by and the
            // numbers edit. The viewer picks that grip by its own rule, at once.
            bool combat = stance == ViewerStance.Rifle || stance == ViewerStance.Pistol;
            bool oneHanded = combat && ViewerHoldModes.OneHandedAim(edit.Kind, edit.Wield);
            _viewer.OneHandedAim = oneHanded;
            edit.OneHanded = oneHanded;
            _viewer.SyncHeldGrip();
            _setup.TargetChanged();
        }

        /// <summary>Every frame: the arm points at the aim point while the mode is Point, and a settling body freezes again once it has settled.</summary>
        internal void Tick()
        {
            TickPoint();
            TickSettle();
        }

        /// <summary>
        /// A body running to settle while paused freezes again once it has: the stance has blended, an action has let go of the
        /// arms (a readied throw is held instead), no throw is playing, a shot's kick has died away and the arm has pointed (or
        /// lowered). One that does not settle freezes after <see cref="MaxSettleSeconds"/> all the same, so the pause always comes back.
        /// </summary>
        private void TickSettle()
        {
            float now = Time.unscaledTime;
            if (float.IsPositiveInfinity(_freezeAfter) || now < _freezeAfter || (now < _freezeBy && !BodySettled()))
            {
                return;
            }

            _freezeAfter = float.PositiveInfinity;
            _viewer.Clock.SetPaused(_latched);
        }

        /// <summary>The body shows the mode as it stays: the stance, the arms, a throw's ready, a point and a shot have all come to rest.</summary>
        private bool BodySettled()
        {
            ProceduralHumanoidAnimator body = _viewer.ProceduralAnimator;
            if (body == null)
            {
                return true;
            }

            float stance = Carrying ? 0f : 1f;
            bool pointing = Mode == ViewerHoldMode.Point;
            return Mathf.Abs(body.CombatBlend - stance) < SettledBlend
                && (ViewerHoldModes.IsThrow(Mode) || Mathf.Max(body.ArmTaken(true), body.ArmTaken(false)) < SettledBlend)
                && Mathf.Abs(body.ShotKick) < SettledBlend
                && !_viewer.Throws.InProgress
                && ThrowSettled()
                && (_point == null || (pointing ? _point.Weight >= ReadySettled : !_point.IsPointing));
        }

        /// <summary>The arm points at the aim point while the mode is Point, and comes down otherwise.</summary>
        private void TickPoint()
        {
            if (_point == null)
            {
                return;
            }

            if (!_setup.Active || _setup.Edit == null || Mode != ViewerHoldMode.Point)
            {
                _point.Stop();
                return;
            }

            _point.Aim(_setup.Hands == ViewerHands.Left ? HandSide.Left : HandSide.Right, AimPoint());
        }

        /// <summary>Where the aimed, thrown and pointed modes aim: the viewer's aim point, else a point ahead of the body.</summary>
        private Vector3 AimPoint()
        {
            Transform body = _viewer.Procedural.transform;
            return _viewer.Aim.TryGetAimPoint(out Vector3 target) ? target : ViewerHoldModes.FallbackPoint(body.position, body.rotation);
        }

        /// <summary>
        /// Throw mode readies the throw, as the game's throw mode does: the arm wound back toward the aim point, the item held in
        /// its throw grip, until the throw button lets it go.
        /// </summary>
        internal void DriveThrowReady(ref ProceduralCombatState state)
        {
            // Only the Items mode: the item and its hold mode are kept while Actions or Objects is open, the wound-back arm is not.
            if (_setup.Mode != ViewerMode.ItemHolds || _setup.Edit == null || !ViewerHoldModes.IsThrow(Mode) || _viewer.Procedural == null)
            {
                return;
            }

            Transform body = _viewer.Procedural.transform;
            Vector3 to = AimPoint() - body.position;
            float flat = new Vector2(to.x, to.z).magnitude;
            state.ThrowReady = true;
            // The mode picks the throw (the game picks it by the distance: from below within three and a half metres, else from above).
            state.ThrowReadyVariant = (byte)(Mode == ViewerHoldMode.ThrowUnder ? ThrowAnimation.Underhand : ThrowAnimation.Overhand);
            state.ThrowReach = Mathf.Clamp01(flat / ThrowReachMetres);
            state.ThrowAimYaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            state.ThrowAimPitch = Mathf.Atan2(to.y - ThrowAimHeight, Mathf.Max(0.01f, flat)) * Mathf.Rad2Deg;
        }

        /// <summary>The arm has come to the throw's ready (and no throw is playing), so a pause can freeze it.</summary>
        private bool ThrowSettled()
        {
            return !ViewerHoldModes.IsThrow(Mode)
                || (!_viewer.Throws.InProgress && _viewer.ProceduralAnimator != null && _viewer.ProceduralAnimator.ThrowWeight >= ReadySettled);
        }

        /// <summary>Puts the point gesture on the procedural body, with the item's arm turns inside it (<paramref name="armTurned"/>).</summary>
        internal void AttachPoint(GameObject body, Action armTurned)
        {
            if (!body.TryGetComponent(out _point))
            {
                _point = body.AddComponent<HumanoidPointGesture>();
            }

            // A point's wrist turn goes on inside the gesture, after it has turned the arm.
            _point.ArmTurned -= armTurned;
            _point.ArmTurned += armTurned;

            // The viewer's body has no hands component to ask: a hand that shows the item keeps its grip while the arm points.
            _point.HoldsItemOverride = side => _setup.Active && !_setup.ActionsMode && _setup.Edit != null && Carrying
                && _setup.ShowsHand(side == HandSide.Left);
        }

        /// <summary>The mode starts: the viewer's settings are kept, and set for the hold (the body standing in the lane, peaceful, without the twin or the debug lines).</summary>
        internal void Enter()
        {
            _aimBefore = _viewer.AimMode;
            // The hold starts with no aim (carrying): the first mode that aims takes the pick.
            _viewer.AimMode = ViewerAimMode.Off;
            _weaponLeftBefore = _viewer.Loadout.WeaponInLeftHand;
            _pausedBefore = _viewer.Clock.Paused;
            // The pause the tester left the mode with (on the first time): the mode change that follows runs the body into the
            // hold and freezes it there.
            _viewer.Clock.SetPaused(_latched);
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
        }

        /// <summary>The mode ends: the viewer gets back the settings it had.</summary>
        internal void Leave()
        {
            _freezeAfter = float.PositiveInfinity;
            _point?.Stop();
            _viewer.Loadout.KeepChosenItem = false;
            _viewer.Loadout.WeaponInLeftHand = _weaponLeftBefore;
            _viewer.Loadout.MarkDirty();
            _viewer.Stance = ViewerStance.Peaceful;
            _viewer.OneHandedAim = false;
            _viewer.SyncHeldGrip();
            if (_setup.Edit != null)
            {
                _setup.Edit.OneHanded = false;
            }

            _viewer.Throws.HeldInHands = null;
            _viewer.AimMode = _aimBefore;
            _viewer.Clock.SetPaused(_pausedBefore);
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
    }
}
