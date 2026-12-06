using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>Which hold the Item holds mode shows: the one being edited, the one last saved, or the two side by side.</summary>
    public enum ViewerHoldCompare
    {
        /// <summary>What is being edited (the pending hold).</summary>
        Pending,
        /// <summary>What is saved: the prefab's grips and style, the hold guide's pose.</summary>
        Saved,
        /// <summary>The right hand shows the pending hold, the left the saved one.</summary>
        Split,
    }

    /// <summary>
    /// The Item holds mode's situations: the intent (Help or Harm) and the mode on top of carrying (aim, throw, point), the
    /// pause, and the compare of a pending hold with the saved one. The stance, aim, throw and point run on the same
    /// machinery the animation tests and the game use; this only sets them up for the item in hand. A mode and the hands a
    /// gun is wielded with have defaults (<see cref="ViewerHoldModes"/>) the tester can override per item; the overrides live
    /// in the viewer and are not saved.
    /// </summary>
    public sealed partial class ViewerHoldSetup
    {
        /// <summary>How long the body runs after a mode change before the pause stops it: a stance blends and an arm lowers in that time.</summary>
        private const float PauseSettleSeconds = 0.8f;

        /// <summary>How long a melee swing runs, after its windup, before the pause freezes the stance again.</summary>
        private const float SwingSettleSeconds = 1.5f;

        private float _pauseAt = float.PositiveInfinity;
        private ViewerAimMode _aimPick = ViewerAimMode.Fixed;
        private ViewerHoldIntent _intent = ViewerHoldIntent.Help;
        private ViewerHoldCompare _compare = ViewerHoldCompare.Pending;
        private ViewerAimMode _aimBefore;
        private bool _pausedBefore;
        private bool _weaponLeftBefore;
        private HumanoidPointGesture _point;

        /// <summary>The intent the body is in: Help carries, Harm is combat's stance.</summary>
        public ViewerHoldIntent Intent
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
        public ViewerHoldMode Mode => _edit != null ? _edit.ModeFor(_intent) : ViewerHoldMode.Carry;

        /// <summary>The mode the game would show the item in, in the current intent.</summary>
        public ViewerHoldMode DefaultMode => _edit != null ? ViewerHoldModes.DefaultMode(_edit.Kind, _intent) : ViewerHoldMode.Carry;

        /// <summary>The mode is the default one, not the tester's pick.</summary>
        public bool ModeIsDefault => _edit == null || _edit.ModeIsDefault(_intent);

        /// <summary>The item is a gun, so it can be aimed and wielded in one hand or two.</summary>
        public bool IsGun => _edit != null && ViewerHoldModes.CanAim(_edit.Kind);

        /// <summary>Picks the mode for the item in the current intent (Aim only for a gun); the default one clears the pick.</summary>
        public void SetMode(ViewerHoldMode mode)
        {
            if (_edit == null || (mode == ViewerHoldMode.Aim && !IsGun))
            {
                return;
            }

            _edit.SetMode(_intent, mode);
            ModeChanged();
        }

        /// <summary>A gun held in two hands, or one, or as its hold style says (Auto).</summary>
        public ViewerHoldWield Wield
        {
            get => _edit != null ? _edit.Wield : ViewerHoldWield.Auto;
            set
            {
                if (_edit != null && _edit.Wield != value)
                {
                    // Another wield is another stance and another hold being edited: a drag of the old one ends, the edited hand
                    // goes back to the one that holds the weapon, and a paused body runs a moment to take the new stance (frozen it
                    // would show the arms of the old one under the new hold).
                    _gizmo.Cancel();
                    _edit.Wield = value;
                    ApplyPresentation();
                    AlignEditHand();
                    Settle();
                }
            }
        }

        /// <summary>The stance the body is in has the arms carrying the item by the hold guide (Peaceful); a combat stance poses them itself.</summary>
        public bool Carrying => _viewer.Stance == ViewerStance.Peaceful;

        /// <summary>Which hold is shown: pending, saved, or both side by side.</summary>
        public ViewerHoldCompare Compare
        {
            get => _compare;
            set
            {
                if (_compare == value)
                {
                    return;
                }

                _compare = value;
                _gizmo.Cancel();

                // A bone only the pending hold poses (an item's own arm over a preset that leaves it to the animation) goes back
                // to the animation's in a body that stands still, so it has to pose once.
                WakeBody();
                if (value == ViewerHoldCompare.Split)
                {
                    // Right pending, left saved: both hands have to show.
                    Hands = ViewerHands.Both;
                    EditLeft = false;
                }
            }
        }

        /// <summary>
        /// Time is stopped, so the body holds still while an edit is made. It starts on, and a test mode runs. A pause asked
        /// for by a mode change waits for the pose to settle (a stance blends, an arm lowers), and shows as on meanwhile.
        /// </summary>
        public bool Paused
        {
            get => _viewer.Clock.Paused || !float.IsPositiveInfinity(_pauseAt);
            set
            {
                _pauseAt = float.PositiveInfinity;
                _viewer.Clock.SetPaused(value);
            }
        }

        /// <summary>
        /// Where the aim point comes from for the aimed, thrown and pointed modes. A fixed point down the lane is the start, so
        /// the aim holds still while the hold is edited; the pick stays for the modes after it (carrying has none).
        /// </summary>
        public ViewerAimMode AimAt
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
        public string ActionLabel => _edit == null ? null : ViewerHoldModes.ActionLabel(_edit.Kind, _intent, Mode);

        /// <summary>What the game does differently from what is shown, or null.</summary>
        public string GameNote => ViewerHoldModes.GameNote(_intent, Mode);

        /// <summary>The mode's button: fires the gun, throws the item or swings it, and lets time run so it plays.</summary>
        internal void DoAction()
        {
            if (!_active || _edit == null)
            {
                return;
            }

            Paused = false;
            switch (Mode)
            {
                case ViewerHoldMode.Aim:
                    _viewer.Guns.Fire();
                    break;
                case ViewerHoldMode.Throw:
                    _viewer.Throws.Throw();
                    // The ready comes back after the throw, and the pause with it, for the next edit.
                    _pauseAt = Time.unscaledTime + PauseSettleSeconds;
                    break;
                case ViewerHoldMode.ThrowUnder:
                    _viewer.Throws.Throw(ThrowAnimation.Underhand);
                    // The ready comes back after the throw, and the pause with it, for the next edit.
                    _pauseAt = Time.unscaledTime + PauseSettleSeconds;
                    break;
                default:
                    if (_viewer.Stance == ViewerStance.Melee)
                    {
                        _viewer.Swings.Swing();
                        if (Mode == ViewerHoldMode.Carry)
                        {
                            // The stance comes back after the swing, and the pause with it, for the next edit.
                            _pauseAt = Time.unscaledTime + _viewer.Swings.CurrentWindup + SwingSettleSeconds;
                        }
                    }

                    break;
            }
        }

        /// <summary>A mode, intent or item changed: the body goes to the stance for it, and the aim and the pause follow.</summary>
        private void ModeChanged()
        {
            if (!_active || _edit == null)
            {
                return;
            }

            _gizmo.Cancel();
            ApplyPresentation();
            ViewerHoldMode mode = Mode;
            if (mode == ViewerHoldMode.Carry)
            {
                _viewer.AimMode = ViewerAimMode.Off;
            }
            else if (_viewer.AimMode == ViewerAimMode.Off)
            {
                _viewer.AimMode = _aimPick;
            }

            AlignEditHand();

            // A hold (peaceful or a combat stance, once it has blended) and a readied throw are edited with the body still;
            // aiming and pointing need time to run.
            if (mode == ViewerHoldMode.Carry || ViewerHoldModes.IsThrow(mode))
            {
                _viewer.Clock.SetPaused(false);
                _pauseAt = Time.unscaledTime + PauseSettleSeconds;
            }
            else
            {
                Paused = false;
            }
        }

        /// <summary>
        /// A paused body does not pose, so an arm that lost its hold (one hand let go of the item) stays where it was: lets time
        /// run for a moment for it to come back to the animation, then pauses again.
        /// </summary>
        private void Settle()
        {
            if (!Paused)
            {
                return;
            }

            _viewer.Clock.SetPaused(false);
            _pauseAt = Time.unscaledTime + PauseSettleSeconds;
        }

        /// <summary>
        /// The hand the gizmo edits follows the hold: a throw's is the throwing hand, a point's the pointing hand, a combat grip
        /// starts on the hand that holds the item (the other hand's grip is one click away).
        /// </summary>
        private void AlignEditHand()
        {
            if (Context != ViewerHoldContext.Carry)
            {
                _editLeft = WeaponLeft;
                _combatWeapon = false;
            }
        }

        /// <summary>Sets the stance, the held item and the thrown item for the intent and mode (safe to repeat).</summary>
        private void ApplyPresentation()
        {
            if (!_active || _edit == null)
            {
                return;
            }

            ViewerLoadout loadout = _viewer.Loadout;
            loadout.KeepChosenItem = true;
            bool left = _handsShown == ViewerHands.Left;
            if (loadout.ChosenItem != _edit.Prefab || loadout.WeaponInLeftHand != left || loadout.OffHandBusy || loadout.EmptyHanded)
            {
                loadout.ChosenItem = _edit.Prefab;
                loadout.WeaponInLeftHand = left;
                loadout.OffHandBusy = false;
                loadout.EmptyHanded = false;
                loadout.MarkDirty();
            }

            ViewerStance stance = ViewerHoldModes.StanceFor(_edit.Kind, _intent, Mode, _edit.Wield);
            _viewer.Stance = stance;
            _viewer.Throws.HeldInHands = _edit.Prefab;

            // A gun in one hand has the other hand off it; a pistol is held out and any other gun held from the hip, and either has its
            // own grip (the one-handed variant of the combat hold, never the two-handed aim's) that the item is placed by and the
            // numbers edit.
            bool combat = stance == ViewerStance.Rifle || stance == ViewerStance.Pistol;
            bool oneHanded = combat && ViewerHoldModes.OneHandedAim(_edit.Kind, _edit.Wield);
            _viewer.OneHandedAim = oneHanded;
            _edit.OneHanded = oneHanded;
            _viewer.ItemPositioning.OneHanded = oneHanded;
        }

        /// <summary>Every frame: a pause asked for freezes time once the stance has blended, the arm has come down and no throw is playing.</summary>
        private void TickPause()
        {
            if (float.IsPositiveInfinity(_pauseAt) || Time.unscaledTime < _pauseAt)
            {
                return;
            }

            if ((_point != null && _point.IsPointing) || _viewer.Throws.InProgress || !ThrowSettled())
            {
                return;
            }

            Paused = true;
        }

        /// <summary>Every frame: the arm points at the aim point while the mode is Point, and comes down otherwise.</summary>
        private void TickPoint()
        {
            if (_point == null)
            {
                return;
            }

            if (!_active || _edit == null || Mode != ViewerHoldMode.Point)
            {
                _point.Stop();
                return;
            }

            Transform body = _viewer.Procedural.transform;
            if (!_viewer.Aim.TryGetAimPoint(out Vector3 target))
            {
                target = ViewerHoldModes.FallbackPoint(body.position, body.rotation);
            }

            _point.Aim(PointSide, target);
        }

        /// <summary>Puts the point gesture and the hold poser (which runs the arms at the game's order) on the procedural body.</summary>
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
            if (!body.TryGetComponent(out _point))
            {
                _point = body.AddComponent<HumanoidPointGesture>();
            }

            // A point's wrist turn goes on inside the gesture, after it has turned the arm.
            _point.ArmTurned -= PointArmTurned;
            _point.ArmTurned += PointArmTurned;

            // The viewer's body has no hands component to ask: a hand that shows the item keeps its grip while the arm points.
            _point.HoldsItemOverride = side => _active && _edit != null && Carrying && ShowsHand(side == HandSide.Left);
        }

        /// <summary>The arm that points: the left one when only the left hand is shown, else the right.</summary>
        private HandSide PointSide => _handsShown == ViewerHands.Left ? HandSide.Left : HandSide.Right;

        private void LeaveModes()
        {
            _pauseAt = float.PositiveInfinity;
            _point?.Stop();
            _viewer.Loadout.KeepChosenItem = false;
            _viewer.Loadout.WeaponInLeftHand = _weaponLeftBefore;
            _viewer.Loadout.MarkDirty();
            _viewer.Stance = ViewerStance.Peaceful;
            _viewer.OneHandedAim = false;
            _viewer.ItemPositioning.OneHanded = false;
            if (_edit != null)
            {
                _edit.OneHanded = false;
            }

            _viewer.Throws.HeldInHands = null;
            _viewer.AimMode = _aimBefore;
            _viewer.Clock.SetPaused(_pausedBefore);
        }

        private void RememberBeforeEnter()
        {
            _aimBefore = _viewer.AimMode;
            // The hold starts with no aim (carrying): the first mode that aims takes the pick.
            _viewer.AimMode = ViewerAimMode.Off;
            _weaponLeftBefore = _viewer.Loadout.WeaponInLeftHand;
            _pausedBefore = _viewer.Clock.Paused;
        }
    }
}
