using System;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>What a combat hold's gizmo and numbers edit: the weapon's place, or where one of the hands grips it.</summary>
    public enum ViewerCombatTarget
    {
        /// <summary>Where the weapon sits (in the chest's or the body's frame); both hands follow it. Only while the weapon is placed from the body.</summary>
        Weapon,
        /// <summary>Where the hand that holds the weapon grips it (the trigger hand).</summary>
        TriggerHand,
        /// <summary>Where the other hand grips the weapon.</summary>
        OtherHand,
    }

    /// <summary>
    /// The Item holds mode's holds, each with its own grip: carrying (the item's attachment grips, saved in its prefab),
    /// throwing from above the head and from below the waist (the throw grips the throwing hand holds it by while it is
    /// readied and thrown, saved in the held item poses asset), pointing (the point grip) and a combat stance (the combat
    /// grip of the same asset). Which one the Grip tab edits follows what the body is doing (<see cref="Context"/>); the
    /// gizmo, the numbers, revert and save all follow it. Every edit is also an undo step.
    /// </summary>
    public sealed partial class ViewerHoldSetup
    {
        /// <summary>A readied throw is settled once the arm has this much of the throw.</summary>
        private const float ThrowReadySettled = 0.97f;

        /// <summary>The aim point as far as this makes a throw as far as it goes (the longer the throw, the further the arm is wound back), metres.</summary>
        private const float ThrowReachMetres = 10f;

        /// <summary>The height a throw's aim is measured from, metres.</summary>
        private const float ThrowAimHeight = 1.3f;

        private readonly ViewerHoldHistory _history = new();
        private ViewerHoldSnapshot _gestureBefore;
        private bool _gestureOpen;
        private bool _combatWeapon;

        /// <summary>Which hold the tabs edit: a throw is a throw grip (above the head or below the waist), a point the point grip, a combat stance the combat grip, else the carry grip.</summary>
        public ViewerHoldContext Context => _edit == null ? ViewerHoldContext.Carry : ViewerHoldModes.ContextFor(Mode, Carrying);

        /// <summary>The hand that throws (and holds a combat weapon) is the left.</summary>
        private bool WeaponLeft => _viewer.Loadout.WeaponInLeftHand;

        /// <summary>The compare view the hands show: only the carry hold has a saved one to compare with.</summary>
        private ViewerHoldCompare ActiveCompare => Context == ViewerHoldContext.Carry ? _compare : ViewerHoldCompare.Pending;

        // What can be edited ------------------------------------------------------------------------------------------------

        /// <summary>The gizmo and the numbers work on the edited hand now.</summary>
        internal bool Editing => CanEditHand(_editLeft);

        /// <summary>The hand's grip can be edited now: the arms are in the hold being edited, and the hand is one that grip is for.</summary>
        internal bool CanEditHand(bool left) => _active && _edit != null && BlockFor(left) == null;

        /// <summary>Why editing the edited hand is off now (the panel says so), or null when it is on.</summary>
        internal string EditBlock => _active && _edit != null ? BlockFor(_editLeft) : null;

        private string BlockFor(bool left)
        {
            ViewerHoldContext context = Context;
            if (Mode == ViewerHoldMode.Point && context != ViewerHoldContext.Point)
            {
                return "THE ARM IS POINTING IN A COMBAT STANCE: SWITCH TO CARRY OR THROW TO EDIT THE HOLD.";
            }

            if (_tab == ViewerHoldTab.Pose)
            {
                // Every hold has a hand pose: the carry hold's is the hold style's (every item held that way), the others are the item's own fingers.
                return context == ViewerHoldContext.Carry ? CompareBlock(left) : HandPoseBlock(left, context);
            }

            switch (context)
            {
                case ViewerHoldContext.Throw:
                case ViewerHoldContext.ThrowUnder:
                    return left == WeaponLeft ? null : $"ONLY THE THROWING HAND ({(WeaponLeft ? "LEFT" : "RIGHT")}) HAS THE THROW GRIP: THE OTHER ONE POINTS.";
                case ViewerHoldContext.Point:
                    return left == (PointSide == HandSide.Left) ? null : $"ONLY THE POINTING HAND ({(PointSide == HandSide.Left ? "LEFT" : "RIGHT")}) HAS THE POINT GRIP: THE OTHER ONE CARRIES.";
                case ViewerHoldContext.Combat:
                    return CombatBlock(left);
                default:
                    if (MovesHand && !CanMoveHand(_hands[left ? 1 : 0]))
                    {
                        return "THIS HOLD HAS NO ARM POSE IN THE GUIDE, SO THE HAND CANNOT FOLLOW: EDIT THE GRIP ON THE ITEM, OR PICK ANOTHER HOLD.";
                    }

                    return CompareBlock(left);
            }
        }

        private string CompareBlock(bool left)
        {
            if (_compare == ViewerHoldCompare.Saved)
            {
                return "SHOWING THE SAVED HOLD: SWITCH BACK TO PENDING TO EDIT.";
            }

            return _compare == ViewerHoldCompare.Split && left ? "SPLIT SHOWS THE SAVED HOLD ON THE LEFT HAND: EDIT THE RIGHT ONE." : null;
        }

        /// <summary>
        /// Why the hand pose of a hold other than carrying cannot be edited on a hand, or null when it can: only the hand that
        /// throws, points or holds the weapon has one (and in a combat stance the other hand of a two-handed hold).
        /// </summary>
        private string HandPoseBlock(bool left, ViewerHoldContext context)
        {
            switch (context)
            {
                case ViewerHoldContext.Throw:
                case ViewerHoldContext.ThrowUnder:
                    return left == WeaponLeft ? null : $"ONLY THE THROWING HAND ({(WeaponLeft ? "LEFT" : "RIGHT")}) HAS A THROW HAND POSE: THE OTHER ONE POINTS.";
                case ViewerHoldContext.Point:
                    return left == (PointSide == HandSide.Left) ? null : $"ONLY THE POINTING HAND ({(PointSide == HandSide.Left ? "LEFT" : "RIGHT")}) HAS A POINT HAND POSE: THE OTHER ONE CARRIES.";
                default:
                    if (left != WeaponLeft && DualWield)
                    {
                        // The second gun's hand is the first's, mirrored, unless the item gives it a pose of its own.
                        return _edit.DualCustom ? null : TwinBlock;
                    }

                    return left != WeaponLeft && !OtherHandInHold ? "THE OTHER HAND IS NOT PART OF THIS ITEM'S COMBAT HOLD: ONLY A TWO-HANDED HOLD, OR THE UNARMED GUARD, HAS A HAND POSE FOR IT." : null;
            }
        }

        /// <summary>Why the second gun's hand cannot be edited: it is the first's, mirrored.</summary>
        private const string TwinBlock = "THE SECOND GUN IS HELD AS THE FIRST, MIRRORED: EDIT THE HAND THAT HOLDS THE ITEM AND IT FOLLOWS, OR SET TWO GUNS TO CUSTOM FOR A POSE OF ITS OWN.";

        /// <summary>
        /// Why a grip cannot be edited while two guns are shown: the arms of a dual wield are spread apart, so the arm turns that
        /// keep a gun where its grip puts it are those of that spread, and are not those of one gun held out on its own (the hold
        /// the grip belongs to). The fingers are the same in both and can be edited.
        /// </summary>
        private const string TwoGunsBlock = "TWO GUNS: DRAG THE GIZMO TO MOVE THE HANDS APART. SHOW ONE HAND TO EDIT ITS GRIP. THE FINGERS ARE ON THE HAND POSE TAB.";

        private string CombatBlock(bool left)
        {
            HeldItemPose pose = _edit.CombatPose;
            if (pose == null)
            {
                return "WAITING FOR THE COMBAT STANCE TO TAKE THE ITEM.";
            }

            if (WeaponLeft)
            {
                return "HELD LEFT-HANDED IT IS THE RIGHT HAND'S HOLD, MIRRORED: SHOW THE RIGHT HAND TO EDIT IT.";
            }

            if (DualWield)
            {
                return TwoGunsBlock;
            }

            if (EditsWeapon)
            {
                return null;
            }

            if (left != WeaponLeft && !pose.HasSecondary)
            {
                return OffHandGuards
                    ? "THE OTHER HAND GUARDS BESIDE THE ITEM, AS THE GAME HOLDS A MELEE ITEM WITHOUT A WEAPON TRAIT: EDIT ITS ARM AND FINGERS ON THE HAND POSE TAB."
                    : "THE OTHER HAND DOES NOT HOLD THIS ITEM IN A COMBAT STANCE.";
            }

            return null;
        }

        /// <summary>
        /// The weapon is placed from the chest or the body (the hold's anchor), so it has a place of its own and both hands
        /// reach their grips on it; else it hangs from the hand that holds it, and that hand's grip is its place.
        /// </summary>
        public bool Placed => Context == ViewerHoldContext.Combat && _edit?.CombatPose != null && _edit.CombatPose.Anchor != HeldItemAnchor.PrimaryHand;

        /// <summary>What the weapon hangs from in the combat hold, or the hand when there is no combat hold yet.</summary>
        public HeldItemAnchor CombatAnchor => _edit?.CombatPose != null ? _edit.CombatPose.Anchor : HeldItemAnchor.PrimaryHand;

        /// <summary>
        /// The other hand is part of the combat hold: it grips the item too (a two-handed hold), or guards beside it (a melee
        /// item the game does not hold as a weapon: both fists come up, the unarmed guard). Either way it has an arm and
        /// fingers of its own to edit.
        /// </summary>
        internal bool OtherHandInHold => Context == ViewerHoldContext.Combat && !_viewer.OneHandedAim && ((_edit?.CombatPose?.HasSecondary ?? false) || OffHandGuards);

        /// <summary>The stance is the unarmed guard round an item: a melee item the game holds as a plain item, not a weapon (<see cref="ProceduralCombatState.GuardsBothFists"/>).</summary>
        internal bool OffHandGuards => _viewer.Stance == ViewerStance.Melee && _viewer.Loadout.Weapon != null && _viewer.Loadout.ArmHold != ArmHoldPose.Weapon;

        /// <summary>
        /// The weapon can be placed from the chest or the body: guns only (a melee weapon swings in the hand), and not from the
        /// hip or held out (a gun aimed with one hand hangs from that hand).
        /// </summary>
        public bool CanPlace => IsGun && !OneHandedHold;

        /// <summary>The gizmo and the numbers edit the weapon's place (it is placed from the body and that was picked).</summary>
        public bool EditsWeapon => _combatWeapon && Placed;

        /// <summary>
        /// The gizmo and the numbers move the weapon with the hand it hangs from: the weapon follows that hand, so its place is
        /// the hand's, and moving it turns the arm to carry the hand along (the arm turns of the item's aim hand pose, on top
        /// of what the stance does with the arm).
        /// </summary>
        public bool MovesWeaponHand => _combatWeapon && Context == ViewerHoldContext.Combat && !Placed && _edit?.CombatPose != null;

        /// <summary>
        /// The trigger hand's grip is edited on a weapon that hangs from it, and the arm can carry the hand: the hand moves on the
        /// weapon, which stays (the grip is where the hand is on the weapon, and the arm follows it: <c>FollowGrip</c>).
        /// </summary>
        internal bool HandMovesOnWeapon => Context == ViewerHoldContext.Combat && CombatTarget == ViewerCombatTarget.TriggerHand && !Placed
            && _edit?.CombatPose != null && _viewer.ItemPositioning.HeldItemRoot != null && _viewer.ItemPositioning.PrimaryHand != null && CanCarryHandInAim();

        /// <summary>A combat grip being edited is the other hand's (the one that does not hold the item), not the hand that holds it.</summary>
        internal bool EditsSecondary => !EditsWeapon && !MovesWeaponHand && _editLeft != WeaponLeft;

        /// <summary>What the combat hold's gizmo and numbers edit now.</summary>
        public ViewerCombatTarget CombatTarget => EditsWeapon || MovesWeaponHand ? ViewerCombatTarget.Weapon : EditsSecondary ? ViewerCombatTarget.OtherHand : ViewerCombatTarget.TriggerHand;

        /// <summary>
        /// Picks what the combat hold's gizmo edits: the weapon (its place while it is placed on the chest or the body; moved
        /// with its hand while it hangs from it), or one of the two hands' grips.
        /// </summary>
        public void SetCombatTarget(ViewerCombatTarget target)
        {
            if (Context != ViewerHoldContext.Combat || _edit == null)
            {
                return;
            }

            _gizmo.Cancel();
            _worldCached = false;
            if (target == ViewerCombatTarget.Weapon)
            {
                _combatWeapon = true;
                _editLeft = WeaponLeft;
                return;
            }

            _combatWeapon = false;
            _editLeft = target == ViewerCombatTarget.OtherHand ? !WeaponLeft : WeaponLeft;
        }

        /// <summary>
        /// Hangs the weapon from the trigger hand again, or places it on the chest or the body (an undo step). It stays where
        /// it is in the view: the place is read off where it is now, and both hands then reach their grips on it.
        /// </summary>
        public void SetCombatAnchor(HeldItemAnchor anchor)
        {
            HeldItemPose pose = _edit?.CombatPose;
            ViewerItemPositioning positioning = _viewer.ItemPositioning;
            if (pose == null || Context != ViewerHoldContext.Combat || pose.Anchor == anchor || positioning.HeldItemRoot == null)
            {
                return;
            }

            if (WeaponLeft)
            {
                Say("Show the right hand to change how the weapon is held.", ViewerStatusKind.Info);
                return;
            }

            if (anchor != HeldItemAnchor.PrimaryHand && !CanPlace)
            {
                Say(OneHandedHold
                    ? "A gun aimed with one hand hangs from that hand: only the two-handed aim is placed from the chest or the body."
                    : "Only guns are placed from the chest or the body.", ViewerStatusKind.Info);
                return;
            }

            Transform frame = positioning.FrameFor(anchor);
            if (anchor != HeldItemAnchor.PrimaryHand && frame == null)
            {
                return;
            }

            Record("weapon hold", () =>
            {
                if (frame != null)
                {
                    Transform item = positioning.HeldItemRoot;
                    pose.ItemPlacement = HeldItemPlacement.PoseIn(frame, item.position, item.rotation);
                }

                pose.Anchor = anchor;
                TouchCombat(pose);
            });
            // Placing it picks the weapon to move; hanging it from the hand again goes back to the trigger hand's grip.
            _combatWeapon = anchor != HeldItemAnchor.PrimaryHand;
            _gizmo.Cancel();
        }

        /// <summary>The hand's grip in the hold being edited, for the numbers: the carry grip, the throw grip, or the combat grip's hand on the item.</summary>
        internal ItemGrip EditedGrip()
        {
            if (_edit == null)
            {
                return new ItemGrip(Vector3.zero, Quaternion.identity);
            }

            switch (Context)
            {
                case ViewerHoldContext.Throw:
                    return _edit.ThrowGripOf(_editLeft);
                case ViewerHoldContext.ThrowUnder:
                    return _edit.ThrowUnderGripOf(_editLeft);
                case ViewerHoldContext.Point:
                    return _edit.PointGripOf(_editLeft);
                case ViewerHoldContext.Combat:
                    HeldItemPose pose = _edit.CombatPose;
                    if (pose == null)
                    {
                        return new ItemGrip(Vector3.zero, Quaternion.identity);
                    }

                    if (MovesWeaponHand)
                    {
                        return ItemOnBody();
                    }

                    HandGrip grip = EditsWeapon ? pose.ItemPlacement : EditsSecondary ? pose.Secondary : pose.Primary;
                    return new ItemGrip(grip.Position, grip.RotationQuaternion);
                default:
                    return MovesHand ? ItemOnBody() : _edit.GripOf(_editLeft);
            }
        }

        /// <summary>Sets the edited hand's grip in the hold being edited (a typed number); one undo step with its neighbours.</summary>
        internal void SetEditedGrip(ItemGrip grip)
        {
            if (_edit == null || !CanEditHand(_editLeft))
            {
                return;
            }

            if (MovesHand || MovesWeaponHand)
            {
                SetItemOnBody(grip);
                return;
            }

            if (HandMovesOnWeapon)
            {
                // The numbers are where the hand is on the weapon: the weapon is pinned where it is and the arm follows the grip there.
                Record("grip", () =>
                {
                    StartTracking();
                    WriteGrip(grip);
                    FollowGrip(false);
                }, true);
                return;
            }

            Record("grip", () => WriteGrip(grip), true);
        }

        private void WriteGrip(ItemGrip grip)
        {
            switch (Context)
            {
                case ViewerHoldContext.Throw:
                    _edit.SetThrowGrip(_editLeft, grip);
                    break;
                case ViewerHoldContext.ThrowUnder:
                    _edit.SetThrowUnderGrip(_editLeft, grip);
                    break;
                case ViewerHoldContext.Point:
                    _edit.SetPointGrip(_editLeft, grip);
                    break;
                case ViewerHoldContext.Combat:
                    HeldItemPose pose = _edit.CombatPose;
                    if (pose == null)
                    {
                        break;
                    }

                    HandGrip written = HandGrip.FromHandInItem(grip.Position, grip.Rotation);
                    if (EditsWeapon)
                    {
                        pose.ItemPlacement = written;
                    }
                    else if (EditsSecondary)
                    {
                        pose.Secondary = written;
                    }
                    else
                    {
                        pose.Primary = written;
                    }

                    TouchCombat(pose);
                    break;
                default:
                    _edit.SetGrip(_editLeft, grip);
                    break;
            }
        }

        /// <summary>Marks the combat grips as the user's own (the twin's capture no longer overwrites them) and the poses asset as changed.</summary>
        private void TouchCombat(HeldItemPose pose)
        {
            pose.CapturedFromAnimation = true;
            MarkLibraryDirty();
            WakeBody();
        }

        /// <summary>
        /// A paused body does not pose, so an edit of a combat hold would not reach the hands (the arm reaches for the weapon in
        /// the body's pose): lets one frame through for them to follow it.
        /// </summary>
        private void WakeBody()
        {
            _viewer.Clock.StepFrame();
        }

        private void MarkLibraryDirty()
        {
#if UNITY_EDITOR
            if (_viewer.HeldItemPoses != null)
            {
                UnityEditor.EditorUtility.SetDirty(_viewer.HeldItemPoses);
            }
#endif
        }

        /// <summary>The item is thrown from its carry grip again (the throw grip is dropped).</summary>
        internal void ClearThrowGrip()
        {
            if (_edit != null && _edit.HasThrow)
            {
                Record("clear throw grip", _edit.ClearThrowGrip);
            }
        }

        /// <summary>The item is thrown from below by its throw grip (else its carry grip) again (the underhand grip is dropped).</summary>
        internal void ClearThrowUnderGrip()
        {
            if (_edit != null && _edit.HasThrowUnder)
            {
                Record("clear underhand grip", _edit.ClearThrowUnderGrip);
            }
        }

        /// <summary>The left hand has a grip of its own (starting where the mirrored one is), as an undo step.</summary>
        internal void SplitLeft()
        {
            if (_edit != null && !_edit.LeftOwn)
            {
                Record("split left", _edit.SplitLeft);
            }
        }

        /// <summary>The left hand shares the right's grip again (mirrored), as an undo step.</summary>
        internal void JoinLeft()
        {
            if (_edit != null && _edit.LeftOwn)
            {
                Record("share grip", _edit.JoinLeft);
            }
        }

        /// <summary>The item is held by its carry grip while the arm points again (the point grip is dropped).</summary>
        internal void ClearPointGrip()
        {
            if (_edit != null && _edit.HasPoint)
            {
                Record("clear point grip", _edit.ClearPointGrip);
            }
        }

        // Where the throw grip shows ----------------------------------------------------------------------------------------

        /// <summary>The throw grip the item leaves the hand from (the one for the throw being shown: from above or from below), or null when it is thrown from its carry grip.</summary>
        internal ItemGrip? ThrowGripFor(GameObject item, bool left)
        {
            if (!_active || _edit == null || _edit.Prefab != item)
            {
                return null;
            }

            bool under = Mode == ViewerHoldMode.ThrowUnder;
            return _edit.HasThrow || (under && _edit.HasThrowUnder) ? (under ? _edit.ThrowUnderGripOf(left) : _edit.ThrowGripOf(left)) : null;
        }

        /// <summary>
        /// While the item is readied or thrown, the item the combat stance holds sits in its throw grip by the throw's weight, as
        /// the game does it (<c>ProceduralGameBody</c>): the hold socket's pose in the item, measured as a carry grip is.
        /// </summary>
        internal void ApplyThrowGrip(Transform itemRoot, bool left, GameObject prefab)
        {
            if (!_active || _edit == null || _edit.Prefab != prefab || !(_edit.HasThrow || _edit.HasThrowUnder) || itemRoot == null || _viewer.ProceduralAnimator == null)
            {
                return;
            }

            float weight = Mathf.Clamp01(_viewer.ProceduralAnimator.ThrowWeight);
            Transform socket = SocketOf(left);
            if (weight <= 0f || socket == null)
            {
                return;
            }

            // From above the head by the throw grip, from below the waist by the underhand one, mixed as the ready moves between them.
            ItemGrip mixed = ThrowGripMix(left);
            mixed.ItemInSocket(itemRoot.localScale, out Vector3 position, out Quaternion rotation);
            itemRoot.SetPositionAndRotation(Vector3.Lerp(itemRoot.position, socket.TransformPoint(position), weight),
                Quaternion.Slerp(itemRoot.rotation, socket.rotation * rotation, weight));
        }

        /// <summary>A hand's grip while thrown, as far as the ready is from above the head (the throw grip) and from below the waist (the underhand one).</summary>
        internal ItemGrip ThrowGripMix(bool left)
        {
            float above = _viewer.ProceduralAnimator != null ? Mathf.Clamp01(_viewer.ProceduralAnimator.ThrowOverFraction) : 1f;
            return Blend(_edit.ThrowUnderGripOf(left), _edit.ThrowGripOf(left), above);
        }

        /// <summary>A grip part of the way from one to another.</summary>
        internal static ItemGrip Blend(ItemGrip from, ItemGrip to, float weight) =>
            new(Vector3.Lerp(from.Position, to.Position, weight), Quaternion.Slerp(from.Rotation, to.Rotation, weight));

        /// <summary>
        /// Throw mode readies the throw, as the game's throw mode does: the arm wound back toward the aim point, the item held in
        /// its throw grip, until the throw button lets it go.
        /// </summary>
        internal void DriveThrowReady(ref ProceduralCombatState state)
        {
            if (!_active || _edit == null || !ViewerHoldModes.IsThrow(Mode) || _viewer.Procedural == null)
            {
                return;
            }

            Transform body = _viewer.Procedural.transform;
            if (!_viewer.Aim.TryGetAimPoint(out Vector3 target))
            {
                target = ViewerHoldModes.FallbackPoint(body.position, body.rotation);
            }

            Vector3 to = target - body.position;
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
                || (!_viewer.Throws.InProgress && _viewer.ProceduralAnimator != null && _viewer.ProceduralAnimator.ThrowWeight >= ThrowReadySettled);
        }

        // The combat grips --------------------------------------------------------------------------------------------------

        /// <summary>Keeps the item's combat entry (the poses asset's, which the stance reads live) with its edit, and its first look as the baseline.</summary>
        private void SyncCombatPose()
        {
            ViewerItemPositioning positioning = _viewer.ItemPositioning;
            if (_edit == null || positioning.HeldPose == null || positioning.HeldItemPrefab != _edit.Prefab)
            {
                return;
            }

            _edit.CombatPose = positioning.HeldPose;
            if (!_edit.HasCombatBaseline)
            {
                _edit.RememberCombat();
            }
        }

        /// <summary>
        /// Where the gizmo sits in a combat hold: on the weapon (the middle of it) when its place is edited, on a hand's grip
        /// marker on the weapon, or on the hand that holds a weapon that hangs from it (the hand moves on the weapon).
        /// </summary>
        private bool TryBuildCombatFrame()
        {
            // Two guns: the gizmo moves the hands apart, as the grips cannot be edited while both are shown.
            if (EditsSpread)
            {
                return TryBuildSpreadFrame();
            }

            // The hand pose tab edits the fingers: they have numbers and a slider, no gizmo.
            if (_tab == ViewerHoldTab.Pose || !CanEditHand(_editLeft))
            {
                return false;
            }

            ViewerItemPositioning positioning = _viewer.ItemPositioning;
            switch (CombatTarget)
            {
                case ViewerCombatTarget.Weapon:
                    Transform item = positioning.HeldItemRoot;
                    if (item == null)
                    {
                        return false;
                    }

                    // The weapon's middle moves with it, so the gizmo goes with the drag (as it does for the item in the hand), unless the
                    // body carries it: a weapon that moves with its hand is where the arm puts it, one frame after the edit.
                    SetFrame(ViewerItemPositioning.ItemCentre(item), item.rotation, _tool, _tool == ViewerGizmo.Tool.Move && !MovesWeaponHand);
                    return true;
                case ViewerCombatTarget.OtherHand:
                    return SetFrameOnMarker(positioning.SecondaryGrip);
                default:
                    if (Placed)
                    {
                        return SetFrameOnMarker(positioning.PrimaryGrip);
                    }

                    Transform hand = positioning.PrimaryHand;
                    if (hand == null)
                    {
                        return false;
                    }

                    // The arm follows the grip a frame behind the edit, so the arrows go with the drag until the arm has caught up.
                    SetFrame(hand.position, hand.rotation, _tool, _tool == ViewerGizmo.Tool.Move);
                    return true;
            }
        }

        private bool SetFrameOnMarker(Transform marker)
        {
            if (marker == null)
            {
                return false;
            }

            SetFrame(marker.position, marker.rotation, _tool, false);
            return true;
        }

        /// <summary>
        /// Moves what the combat gizmo edits by <paramref name="move"/> and <paramref name="turn"/> (world terms): the weapon
        /// moves in its frame, both hands following it; a hand's grip moves on the weapon, which stays, and so does the weapon
        /// that hangs from the trigger hand (that hand moves on it, the arm turning to carry it there).
        /// </summary>
        private void ShiftCombat(Vector3 move, Quaternion turn)
        {
            if (EditsSpread)
            {
                ShiftSpread(move);
                return;
            }

            HeldItemPose pose = _edit?.CombatPose;
            ViewerItemPositioning positioning = _viewer.ItemPositioning;
            if (pose == null || positioning.HeldItemRoot == null)
            {
                return;
            }

            Transform item = positioning.HeldItemRoot;
            switch (CombatTarget)
            {
                case ViewerCombatTarget.Weapon:
                    Transform frame = positioning.PlacementFrame;
                    if (frame == null)
                    {
                        // Hanging from the hand: the weapon and the hand move together, by the arm's turns.
                        MoveWeaponWithHand(move, turn);
                        return;
                    }

                    // Turned about its middle, then moved: the item's new world pose, read back into the frame it is placed in.
                    Vector3 centre = ViewerItemPositioning.ItemCentre(item);
                    pose.ItemPlacement = HeldItemPlacement.PoseIn(frame, centre + (turn * (item.position - centre)) + move, turn * item.rotation);
                    break;
                case ViewerCombatTarget.OtherHand:
                    pose.Secondary = ShiftedOnItem(pose.Secondary, item.rotation, move, turn);
                    break;
                default:
                    if (Placed)
                    {
                        pose.Primary = ShiftedOnItem(pose.Primary, item.rotation, move, turn);
                    }
                    else if (positioning.PrimaryHand != null && CanCarryHandInAim())
                    {
                        // The hand moves on the weapon, which stays: the grip takes the move (where the hand is on the weapon, in the
                        // weapon's pinned frame) and the arm follows it every frame (where it is on the body, TickTracking).
                        StartTracking();
                        pose.Primary = ShiftedOnItem(pose.Primary, PinnedRotation(item), move, turn);
                    }
                    else if (positioning.PrimaryHand != null)
                    {
                        // No arm to turn: the weapon moves in the hand, which stays.
                        Transform hand = positioning.PrimaryHand;
                        Quaternion toHand = Quaternion.Inverse(hand.rotation);
                        ItemGrip shifted = new ItemGrip(pose.Primary.Position, pose.Primary.RotationQuaternion)
                            .Shifted(Vector3.one, toHand * move, toHand * turn * hand.rotation);
                        pose.Primary = HandGrip.FromHandInItem(shifted.Position, shifted.Rotation);
                    }

                    break;
            }

            TouchCombat(pose);
        }

        /// <summary>A grip on the item, turned and moved by what the gizmo gave in world terms (the grip's own point is the turn's centre).</summary>
        private static HandGrip ShiftedOnItem(HandGrip grip, Quaternion itemRotation, Vector3 move, Quaternion turn)
        {
            Quaternion toItem = Quaternion.Inverse(itemRotation);
            return HandGrip.FromHandInItem(grip.Position + (toItem * move), toItem * turn * itemRotation * grip.RotationQuaternion);
        }

        /// <summary>The item's outline and the two hands' grips on it, and the gizmo, for a combat stance.</summary>
        private void DrawCombatGizmos(Camera camera)
        {
            ViewerItemPositioning positioning = _viewer.ItemPositioning;
            if (positioning.HeldItemRoot == null)
            {
                return;
            }

            ViewerCombatTarget target = CombatTarget;
            ViewerItemPositioning.DrawItemOutline(positioning.HeldItemRoot, new Color(1f, 1f, 1f, target == ViewerCombatTarget.Weapon ? 0.9f : 0.5f));
            if (camera == null)
            {
                return;
            }

            // A weapon placed from the body has the grips on it as markers; the hands reach them (an orange line where one falls short).
            bool placed = Placed;
            Transform primary = placed ? positioning.PrimaryGrip : positioning.PrimaryHand;
            DrawGripMark(camera, primary != null ? primary.position : positioning.HeldItemRoot.position,
                WeaponLeft ? LeftColor : RightColor, target == ViewerCombatTarget.TriggerHand);
            if (EditsSpread && _viewer.ProceduralAnimator != null && _viewer.ProceduralAnimator.Rig != null)
            {
                // The hand the spread gizmo mirrors onto: marked as the gun hand is.
                ProceduralRig rig = _viewer.ProceduralAnimator.Rig;
                DrawGripMark(camera, (WeaponLeft ? rig.ArmRight : rig.ArmLeft).End.position, WeaponLeft ? RightColor : LeftColor, false);
            }

            bool hasSecondary = _edit.CombatPose != null && _edit.CombatPose.HasSecondary && positioning.SecondaryGrip != null;
            if (hasSecondary)
            {
                DrawGripMark(camera, positioning.SecondaryGrip.position, WeaponLeft ? RightColor : LeftColor, target == ViewerCombatTarget.OtherHand);
            }

            if (placed)
            {
                if (positioning.PrimaryHand != null && primary != null)
                {
                    ViewerItemPositioning.DrawReach(positioning.PrimaryHand.position, primary.position);
                }

                if (hasSecondary && positioning.OtherHand != null)
                {
                    ViewerItemPositioning.DrawReach(positioning.OtherHand.position, positioning.SecondaryGrip.position);
                }
            }

            if (TryBuildCombatFrame())
            {
                _gizmo.Draw(camera, _frame);
            }
        }

        private static void DrawGripMark(Camera camera, Vector3 centre, Color color, bool edited)
        {
            float size = ProceduralDebugLines.WorldPerPixel(camera, centre) * (edited ? 5f : 3.5f);
            Vector3 right = camera.transform.right * size;
            Vector3 up = camera.transform.up * size;
            ProceduralDebugLines.Quad(centre - up, centre + right, centre + up, centre - right, edited ? color : new Color(color.r, color.g, color.b, 0.6f));
        }

        // Undo and redo -----------------------------------------------------------------------------------------------------

        /// <summary>There is an edit to undo.</summary>
        public bool CanUndo => _history.CanUndo;

        /// <summary>There is an undone edit to redo.</summary>
        public bool CanRedo => _history.CanRedo;

        /// <summary>What the next undo would undo, or null.</summary>
        public string UndoLabel => _history.UndoLabel;

        /// <summary>What the next redo would redo, or null.</summary>
        public string RedoLabel => _history.RedoLabel;

        /// <summary>Ctrl+Z: puts back the state before the last edit (switching to its item when it was on another).</summary>
        public void Undo()
        {
            if (_history.TryUndo(out ViewerHoldSnapshot restore, out string label))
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
            if (_history.TryRedo(out ViewerHoldSnapshot restore, out string label))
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

        /// <summary>Does <paramref name="change"/> and keeps it as an undo step; <paramref name="join"/> lets a run of the same kind be one step.</summary>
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
        }

        private void Restore(ViewerHoldSnapshot snapshot)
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
            _gizmo.Cancel();

            // The fingers an undo or a redo changed show once the body poses again.
            WakeBody();

            // A trigger hand's grip put back: the arm settles on it (the aim layer turns the hand with the grip, which an edit's snapshot may have caught half way).
            if (HandMovesOnWeapon)
            {
                StartTracking();
            }

            // An undo or a redo changes the hold, not where the camera looks.
            KeepFocus();
        }

        /// <summary>
        /// Every frame, round the gizmo: a drag is one undo step, from the state when the button went down to the state when
        /// it came up (Ctrl+Z puts the whole drag back, not a frame of it).
        /// </summary>
        private void TrackGesture()
        {
            if (_gizmo.Dragging)
            {
                _gestureOpen = true;
            }
            else if (_gestureOpen)
            {
                _gestureOpen = false;
                if (_gestureBefore != null && _edit != null)
                {
                    _history.Push("drag", _gestureBefore, Capture(), Time.unscaledTime, false);
                }
            }
        }
    }
}
