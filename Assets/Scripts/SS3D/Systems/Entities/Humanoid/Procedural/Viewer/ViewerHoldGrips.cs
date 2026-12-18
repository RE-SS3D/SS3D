using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The Item holds mode's grips, each in its own hold: carrying (the item's attachment grips, saved in its prefab), throwing
    /// from above the head and from below the waist (the throw grips the throwing hand holds it by, saved in the held item poses
    /// asset), pointing (the point grip) and a combat stance (the combat grip of the same asset). Which one is edited is the
    /// target's (<see cref="ViewerHoldTarget.Context"/>); the gizmo and the numbers both come here, and every edit is an undo step.
    /// <para>
    /// The numbers follow the top bar's AXES switch: LOCAL shows the grip as it is stored (in the item's own frame), WORLD shows
    /// where the edited thing is in the world (the item in the hand, or the grip marker on a placed weapon) and sets it there,
    /// the hand staying where it is. The edit is the gizmo's own (<see cref="ShiftWorld"/>): the thing turns by the difference of
    /// the two rotations about the gizmo's point, and moves by what is left.
    /// </para>
    /// <para>
    /// How an item is held with a second gun in the other hand (<see cref="HeldItemDualWield"/>): mirrored, or each hand with a
    /// hand pose of its own, and the hands a little nearer, further or lower than the body's own dual wield settings put them.
    /// </para>
    /// </summary>
    internal sealed class ViewerHoldGrips
    {
        /// <summary>How far the hands can be moved from the body's own dual wield settings, metres each way.</summary>
        private const float MaxSpread = 0.4f;

        private readonly ViewerHoldSetup _setup;
        private readonly ProceduralAnimationViewer _viewer;

        internal ViewerHoldGrips(ViewerHoldSetup setup)
        {
            _setup = setup;
            _viewer = setup.Viewer;
        }

        private ViewerHoldEdit Edit => _setup.Edit;

        // Moving a grip -------------------------------------------------------------------------------------------------------

        /// <summary>
        /// Moves the item in the edited hand's grip: turned by <paramref name="turn"/> about the grip point, then moved by
        /// <paramref name="move"/>, both in world terms (what a gizmo gives). The hand stays where it is.
        /// </summary>
        internal void ShiftWorld(Vector3 move, Quaternion turn)
        {
            ViewerHoldTarget target = _setup.Target;
            if (target.Context == ViewerHoldContext.Combat)
            {
                ShiftCombat(move, turn);
                return;
            }

            if (target.MovesHand)
            {
                _setup.Arm.MoveItemAndHand(move, turn);
                return;
            }

            if (target.MovesHandOnItem)
            {
                _setup.Arm.MoveHandOnItem(move, turn);
                return;
            }

            Transform socket = _setup.SocketOf(target.EditLeft);
            if (socket == null || Edit == null)
            {
                return;
            }

            // In the hand socket's own axes.
            Quaternion toSocket = Quaternion.Inverse(socket.rotation);
            Vector3 localMove = toSocket * move;
            Quaternion localTurn = toSocket * turn * socket.rotation;
            bool left = target.EditLeft;
            switch (target.Context)
            {
                case ViewerHoldContext.Throw:
                    Edit.SetThrowGrip(left, Edit.ThrowGripOf(left).Shifted(Edit.Scale, localMove, localTurn));
                    break;
                case ViewerHoldContext.ThrowUnder:
                    Edit.SetThrowUnderGrip(left, Edit.ThrowUnderGripOf(left).Shifted(Edit.Scale, localMove, localTurn));
                    break;
                case ViewerHoldContext.Point:
                    Edit.SetPointGrip(left, Edit.PointGripOf(left).Shifted(Edit.Scale, localMove, localTurn));
                    break;
                default:
                    Edit.SetGrip(left, Edit.GripOf(left).Shifted(Edit.Scale, localMove, localTurn));
                    break;
            }
        }

        /// <summary>
        /// Moves what the combat gizmo edits by <paramref name="move"/> and <paramref name="turn"/> (world terms): the weapon
        /// moves in its frame, both hands following it; a hand's grip moves on the weapon, which stays, and so does the weapon
        /// that hangs from the trigger hand (that hand moves on it, the arm turning to carry it there).
        /// </summary>
        internal void ShiftCombat(Vector3 move, Quaternion turn)
        {
            ViewerHoldTarget target = _setup.Target;
            if (target.EditsSpread)
            {
                ShiftSpread(move);
                return;
            }

            HeldItemPose pose = Edit?.CombatPose;
            ViewerItemPositioning positioning = _viewer.ItemPositioning;
            if (pose == null || positioning.HeldItemRoot == null)
            {
                return;
            }

            Transform item = positioning.HeldItemRoot;
            if (!TryGetWeaponWorld(pose, out Vector3 weaponPosition, out Quaternion weaponRotation))
            {
                return;
            }

            switch (target.CombatTarget)
            {
                case ViewerCombatTarget.Weapon:
                    Transform frame = positioning.PlacementFrame;
                    if (frame == null)
                    {
                        // Hanging from the hand: the weapon and the hand move together, by the arm's turns.
                        _setup.Arm.CarryWeaponInAim(item, move, turn);
                        return;
                    }

                    // Turned about its middle, then moved, from where the stored placement puts it: read back into its frame.
                    ViewerHoldMath.TurnAbout(ref weaponPosition, ref weaponRotation, MiddleOf(item, weaponPosition, weaponRotation), move, turn);
                    pose.ItemPlacement = HeldItemPlacement.PoseIn(frame, weaponPosition, weaponRotation);
                    break;
                case ViewerCombatTarget.OtherHand:
                    pose.Secondary = ShiftedOnItem(pose.Secondary, weaponRotation, move, turn);
                    break;
                default:
                    if (target.Placed)
                    {
                        pose.Primary = ShiftedOnItem(pose.Primary, weaponRotation, move, turn);
                    }
                    else if (positioning.PrimaryHand != null && target.Facts.CanCarryHandInAim)
                    {
                        // The hand moves on the weapon, which stays: the grip takes the move (where the hand is on the weapon, in the
                        // weapon's pinned frame) and the arm follows it every frame (where it is on the body, ViewerHoldArm.Tick).
                        _setup.Arm.StartTracking();
                        pose.Primary = ShiftedOnItem(pose.Primary, _setup.Arm.PinnedRotation(item), move, turn);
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

            _setup.TouchCombat(pose);
        }

        /// <summary>The middle of the item (where the gizmo turns it about) for the item at <paramref name="position"/> and <paramref name="rotation"/>.</summary>
        private static Vector3 MiddleOf(Transform item, Vector3 position, Quaternion rotation)
        {
            return position + (rotation * (Quaternion.Inverse(item.rotation) * (ViewerItemPositioning.ItemCentre(item) - item.position)));
        }

        /// <summary>
        /// The weapon as the stored hold places it: in its frame on the body (mirrored for the left hand), or hanging from the hand
        /// by the trigger hand's grip, the hand as the stored aim lays the arm. False before the body holds it.
        /// </summary>
        private bool TryGetWeaponWorld(HeldItemPose pose, out Vector3 position, out Quaternion rotation)
        {
            ViewerItemPositioning positioning = _viewer.ItemPositioning;
            ProceduralRig rig = _viewer.ProceduralAnimator != null ? _viewer.ProceduralAnimator.Rig : null;
            Transform hand = positioning.PrimaryHand;
            position = Vector3.zero;
            rotation = Quaternion.identity;
            if (rig == null || hand == null || pose == null)
            {
                return false;
            }

            bool mirror = positioning.PrimaryHandLeft;
            Transform frame = positioning.PlacementFrame;
            Vector3 local;
            Quaternion localRotation;
            Vector3 framePosition;
            Quaternion frameRotation;
            if (frame != null)
            {
                HeldItemPlacement.ItemInFrame(pose, rig, frame, mirror, out local, out localRotation);
                framePosition = frame.position;
                frameRotation = frame.rotation;
            }
            else
            {
                pose.Primary.ItemInHand(out local, out localRotation);
                if (mirror)
                {
                    rig.MirrorInBone(hand, ref local, ref localRotation);
                }

                _setup.Arm.WeaponHand(out framePosition, out frameRotation);
            }

            ViewerHoldMath.Carry(framePosition, frameRotation, local, localRotation, out position, out rotation);
            return true;
        }

        /// <summary>A grip on the weapon in the world: the weapon at <paramref name="weaponPosition"/> carrying it (mirrored onto <paramref name="mirroredHand"/> for the left hand).</summary>
        private void OnWeapon(HandGrip grip, Transform mirroredHand, Vector3 weaponPosition, Quaternion weaponRotation, out Vector3 position, out Quaternion rotation)
        {
            HeldItemPlacement.GripInItem(grip, _viewer.ProceduralAnimator.Rig, mirroredHand, out Vector3 local, out Quaternion localRotation);
            ViewerHoldMath.Carry(weaponPosition, weaponRotation, local, localRotation, out position, out rotation);
        }

        /// <summary>A grip on the item, turned and moved by what the gizmo gave in world terms (the grip's own point is the turn's centre).</summary>
        private static HandGrip ShiftedOnItem(HandGrip grip, Quaternion itemRotation, Vector3 move, Quaternion turn)
        {
            Quaternion toItem = Quaternion.Inverse(itemRotation);
            return HandGrip.FromHandInItem(grip.Position + (toItem * move), toItem * turn * itemRotation * grip.RotationQuaternion);
        }

        // The numbers ---------------------------------------------------------------------------------------------------------

        /// <summary>The hand's grip in the hold being edited, for the numbers: the carry grip, the throw grip, or the combat grip's hand on the item.</summary>
        internal ItemGrip EditedGrip()
        {
            ViewerHoldTarget target = _setup.Target;
            if (Edit == null)
            {
                return new ItemGrip(Vector3.zero, Quaternion.identity);
            }

            if (target.Context == ViewerHoldContext.Combat)
            {
                HeldItemPose pose = Edit.CombatPose;
                if (pose == null)
                {
                    return new ItemGrip(Vector3.zero, Quaternion.identity);
                }

                if (target.MovesWeaponHand)
                {
                    return ItemOnBody();
                }

                HandGrip grip = target.EditsWeapon ? pose.ItemPlacement : target.EditsSecondary ? pose.Secondary : pose.Primary;
                return new ItemGrip(grip.Position, grip.RotationQuaternion);
            }

            return target.MovesHand ? ItemOnBody() : StoredGrip(target.EditLeft);
        }

        /// <summary>The hand's grip stored for the hold edited out of a combat stance: the carry grip, a throw grip or the point grip.</summary>
        private ItemGrip StoredGrip(bool left)
        {
            return _setup.Target.Context switch
            {
                ViewerHoldContext.Throw => Edit.ThrowGripOf(left),
                ViewerHoldContext.ThrowUnder => Edit.ThrowUnderGripOf(left),
                ViewerHoldContext.Point => Edit.PointGripOf(left),
                _ => Edit.GripOf(left),
            };
        }

        /// <summary>Sets the edited hand's grip in the hold being edited (a typed number); one undo step with its neighbours.</summary>
        internal void SetEditedGrip(ItemGrip grip)
        {
            ViewerHoldTarget target = _setup.Target;
            if (Edit == null || !target.Editing)
            {
                return;
            }

            if (target.MovesHand || target.MovesWeaponHand)
            {
                // The numbers are the item on the body: it goes there, its hand with it.
                Transform body = _viewer.Procedural != null ? _viewer.Procedural.transform : null;
                if (body != null)
                {
                    SetEditedWorld(body.TransformPoint(grip.Position), body.rotation * grip.Rotation);
                }

                return;
            }

            if (target.MovesHandOnItem)
            {
                _setup.Record("grip", () => _setup.Arm.SetHandOnItem(grip), true);
                return;
            }

            if (target.HandMovesOnWeapon)
            {
                // The numbers are where the hand is on the weapon: the weapon is pinned where it is and the arm follows the grip there.
                _setup.Record("grip", () =>
                {
                    _setup.Arm.StartTracking();
                    WriteGrip(grip);
                    _setup.Arm.FollowGrip(false);
                }, true);
                return;
            }

            _setup.Record("grip", () => WriteGrip(grip), true);
        }

        private void WriteGrip(ItemGrip grip)
        {
            ViewerHoldTarget target = _setup.Target;
            bool left = target.EditLeft;
            switch (target.Context)
            {
                case ViewerHoldContext.Throw:
                    Edit.SetThrowGrip(left, grip);
                    break;
                case ViewerHoldContext.ThrowUnder:
                    Edit.SetThrowUnderGrip(left, grip);
                    break;
                case ViewerHoldContext.Point:
                    Edit.SetPointGrip(left, grip);
                    break;
                case ViewerHoldContext.Combat:
                    HeldItemPose pose = Edit.CombatPose;
                    if (pose == null)
                    {
                        break;
                    }

                    HandGrip written = HandGrip.FromHandInItem(grip.Position, grip.Rotation);
                    if (target.EditsWeapon)
                    {
                        pose.ItemPlacement = written;
                    }
                    else if (target.EditsSecondary)
                    {
                        pose.Secondary = written;
                    }
                    else
                    {
                        pose.Primary = written;
                    }

                    _setup.TouchCombat(pose);
                    break;
                default:
                    Edit.SetGrip(left, grip);
                    break;
            }
        }

        /// <summary>The item in the edited hand (the weapon in a combat hold) as the stored hold holds it, for the numbers: relative to the character.</summary>
        private ItemGrip ItemOnBody()
        {
            Transform body = _viewer.Procedural != null ? _viewer.Procedural.transform : null;
            if (body == null || !TryGetEditedWorld(out Vector3 position, out Quaternion rotation))
            {
                return new ItemGrip(Vector3.zero, Quaternion.identity);
            }

            return new ItemGrip(body.InverseTransformPoint(position), Quaternion.Inverse(body.rotation) * rotation);
        }

        /// <summary>The numbers are in world terms (the AXES switch is on WORLD).</summary>
        internal bool NumbersWorld => !_setup.Gizmos.Local;

        /// <summary>What the world numbers are the place of, for the panel.</summary>
        internal string WorldWhat
        {
            get
            {
                ViewerHoldTarget target = _setup.Target;
                if (target.Context != ViewerHoldContext.Combat)
                {
                    return target.MovesHandOnItem ? "THE HAND IN THE WORLD" : "THE ITEM IN THE WORLD";
                }

                return target.CombatTarget == ViewerCombatTarget.Weapon ? "THE WEAPON IN THE WORLD"
                    : target.HandMovesOnWeapon ? "THE HAND IN THE WORLD"
                    : !target.Placed && target.CombatTarget == ViewerCombatTarget.TriggerHand ? "THE WEAPON IN THE WORLD"
                    : "THE GRIP MARKER IN THE WORLD";
            }
        }

        /// <summary>
        /// The world pose of the thing the grip numbers edit (the item in the hand, the weapon, the hand on it, or the grip marker
        /// on a placed weapon) as the stored hold puts it, or false when it is not on screen. Worked out from the grips and the arm
        /// the hold lays, not read off the item: so a number typed right after another, before the body poses again, starts from it.
        /// </summary>
        internal bool TryGetEditedWorld(out Vector3 position, out Quaternion rotation)
        {
            ViewerHoldTarget target = _setup.Target;
            position = Vector3.zero;
            rotation = Quaternion.identity;
            if (!target.HasItem || Edit == null)
            {
                return false;
            }

            if (target.Context != ViewerHoldContext.Combat)
            {
                ViewerHoldHand hand = _setup.EditedHand;
                Transform itemRoot = _setup.ItemRootOf(hand);
                if (hand.Socket == null || itemRoot == null)
                {
                    return false;
                }

                if (target.MovesHandOnItem)
                {
                    return _setup.Arm.TryGetCarryWrist(hand, out position, out rotation);
                }

                // The item hung from the socket by the stored grip (ItemGrip.ItemInSocket), as the hold places its copy.
                _setup.Arm.SocketWorld(hand, out Vector3 socketPosition, out Quaternion socketRotation);
                StoredGrip(target.EditLeft).ItemInSocket(itemRoot.localScale, out Vector3 local, out Quaternion localRotation);
                ViewerHoldMath.Carry(socketPosition, socketRotation, Vector3.Scale(hand.Socket.lossyScale, local), localRotation, out position, out rotation);
                return true;
            }

            HeldItemPose pose = Edit.CombatPose;
            ViewerItemPositioning positioning = _viewer.ItemPositioning;
            if (pose == null || positioning.HeldItemRoot == null)
            {
                return false;
            }

            if (target.HandMovesOnWeapon)
            {
                // The hand on the weapon: where the pinned weapon and the grip put it while the arm follows, else as the stored aim lays it.
                if (!_setup.Arm.TryGetPinnedHand(out position, out rotation))
                {
                    _setup.Arm.WeaponHand(out position, out rotation);
                }

                return true;
            }

            if (!TryGetWeaponWorld(pose, out Vector3 weaponPosition, out Quaternion weaponRotation))
            {
                return false;
            }

            bool mirror = positioning.PrimaryHandLeft;
            switch (target.CombatTarget)
            {
                case ViewerCombatTarget.OtherHand:
                    OnWeapon(pose.Secondary, mirror ? positioning.OtherHand : null, weaponPosition, weaponRotation, out position, out rotation);
                    return true;
                case ViewerCombatTarget.TriggerHand when target.Placed:
                    OnWeapon(pose.Primary, mirror ? positioning.PrimaryHand : null, weaponPosition, weaponRotation, out position, out rotation);
                    return true;
                default:
                    position = weaponPosition;
                    rotation = weaponRotation;
                    return true;
            }
        }

        /// <summary>Puts what the grip numbers edit at a world pose, by the gizmo's own way (an undo step with its neighbours).</summary>
        internal void SetEditedWorld(Vector3 position, Quaternion rotation)
        {
            ViewerHoldTarget target = _setup.Target;
            if (Edit == null || !target.Editing || !TryGetEditedWorld(out Vector3 now, out Quaternion nowRotation) || !TryGetPivot(now, nowRotation, out Vector3 pivot))
            {
                return;
            }

            Quaternion turn = rotation * Quaternion.Inverse(nowRotation);
            Vector3 move = position - (pivot + (turn * (now - pivot)));
            _setup.Record("grip", () => ShiftWorld(move, turn), true);
        }

        /// <summary>
        /// The point the edit of the thing at <paramref name="now"/> turns about, as the stored hold puts it: the hand's socket (an
        /// item in the hand), the weapon's middle, the trigger hand (a weapon that moves in a hand that cannot be turned), or the
        /// grip itself (a hand on the weapon, or its marker).
        /// </summary>
        private bool TryGetPivot(Vector3 now, Quaternion nowRotation, out Vector3 pivot)
        {
            ViewerHoldTarget target = _setup.Target;
            pivot = now;
            if (target.MovesHandOnItem)
            {
                return _setup.Arm.TryGetCarryWrist(_setup.EditedHand, out pivot, out _);
            }

            if (target.Context != ViewerHoldContext.Combat)
            {
                _setup.Arm.SocketWorld(_setup.EditedHand, out pivot, out _);
                return true;
            }

            ViewerItemPositioning positioning = _viewer.ItemPositioning;
            if (target.CombatTarget == ViewerCombatTarget.Weapon)
            {
                pivot = MiddleOf(positioning.HeldItemRoot, now, nowRotation);
            }
            else if (target.CombatTarget == ViewerCombatTarget.TriggerHand && !target.Placed && !target.HandMovesOnWeapon && positioning.PrimaryHand != null)
            {
                pivot = positioning.PrimaryHand.position;
            }

            return true;
        }

        // The combat hold's picks and the grips' own buttons ------------------------------------------------------------------

        /// <summary>Picks what the combat hold's gizmo edits: the weapon, or one of the two hands' grips.</summary>
        internal void SetCombatTarget(ViewerCombatTarget pick)
        {
            ViewerHoldTarget target = _setup.Target;
            if (target.Context != ViewerHoldContext.Combat || Edit == null)
            {
                return;
            }

            target.PickCombat(pick);
            _setup.PicksChanged();
        }

        /// <summary>
        /// Hangs the weapon from the trigger hand again, or places it on the chest or the body (an undo step). It stays where
        /// it is in the view: the place is read off where it is now, and both hands then reach their grips on it.
        /// </summary>
        internal void SetCombatAnchor(HeldItemAnchor anchor)
        {
            ViewerHoldTarget target = _setup.Target;
            HeldItemPose pose = Edit?.CombatPose;
            ViewerItemPositioning positioning = _viewer.ItemPositioning;
            if (pose == null || target.Context != ViewerHoldContext.Combat || pose.Anchor == anchor || positioning.HeldItemRoot == null)
            {
                return;
            }

            if (target.WeaponLeft)
            {
                _setup.Say("Show the right hand to change how the weapon is held.", ViewerStatusKind.Info);
                return;
            }

            if (anchor != HeldItemAnchor.PrimaryHand && !target.CanPlace)
            {
                _setup.Say(target.Facts.OneHandedHold
                    ? "A gun aimed with one hand hangs from that hand: only the two-handed aim is placed from the chest or the body."
                    : "Only guns are placed from the chest or the body.", ViewerStatusKind.Info);
                return;
            }

            Transform frame = positioning.FrameFor(anchor);
            if (anchor != HeldItemAnchor.PrimaryHand && frame == null)
            {
                return;
            }

            _setup.Record("weapon hold", () =>
            {
                if (frame != null)
                {
                    Transform item = positioning.HeldItemRoot;
                    pose.ItemPlacement = HeldItemPlacement.PoseIn(frame, item.position, item.rotation);
                }

                pose.Anchor = anchor;
                _setup.TouchCombat(pose);
            });

            // Placing it picks the weapon to move; hanging it from the hand again goes back to the trigger hand's grip.
            _setup.PicksChanged();
            _setup.Target.PickWeapon(anchor != HeldItemAnchor.PrimaryHand);
        }

        /// <summary>
        /// The grip's own button: a throw or point grip is dropped (the item is held by the grip it falls back to again), and the
        /// carry hold's left hand gets a grip of its own or shares the right's again (mirrored). An undo step.
        /// </summary>
        internal void ToggleShare()
        {
            if (Edit == null)
            {
                return;
            }

            switch (_setup.Target.Context)
            {
                case ViewerHoldContext.Throw when Edit.HasThrow:
                    _setup.Record("clear throw grip", Edit.ClearThrowGrip);
                    break;
                case ViewerHoldContext.ThrowUnder when Edit.HasThrowUnder:
                    _setup.Record("clear underhand grip", Edit.ClearThrowUnderGrip);
                    break;
                case ViewerHoldContext.Point when Edit.HasPoint:
                    _setup.Record("clear point grip", Edit.ClearPointGrip);
                    break;
                case ViewerHoldContext.Carry when Edit.LeftOwn:
                    _setup.Record("share grip", Edit.JoinLeft);
                    break;
                case ViewerHoldContext.Carry:
                    _setup.Record("split left", Edit.SplitLeft);
                    break;
            }
        }

        // Two guns ------------------------------------------------------------------------------------------------------------

        /// <summary>The item gives each hand its own hand pose while two guns are aimed (the setting, shown or not).</summary>
        internal bool DualCustom => Edit != null && Edit.DualCustom;

        /// <summary>Where the hands sit while two guns are aimed, over the body's own settings: x each hand's distance from the centre line, y below the aim line, z out along it, metres.</summary>
        internal Vector3 DualOffset => Edit != null ? Edit.DualOffset : Vector3.zero;

        /// <summary>Mirrored (the second gun held as the first) or a hand pose of its own for each hand, as an undo step.</summary>
        internal void SetDualCustom(bool custom)
        {
            if (!_setup.Target.CanSetDual || Edit.DualCustom == custom)
            {
                return;
            }

            _setup.PicksChanged();
            _setup.Record(custom ? "two guns: pose for each hand" : "two guns: mirrored", () =>
            {
                Edit.DualCustom = custom;
                _setup.WakeBody();
            });
        }

        /// <summary>Sets where the hands sit while two guns are aimed (a typed number); a run of them is one undo step.</summary>
        internal void SetDualOffset(Vector3 offset)
        {
            if (!_setup.Target.CanSetDual || (Edit.DualOffset - offset).sqrMagnitude < 1e-10f)
            {
                return;
            }

            _setup.Record("two guns: hand spread", () =>
            {
                Edit.DualOffset = offset;
                _setup.WakeBody();
            }, true);
        }

        /// <summary>Each hand's own pose for two guns starts as the one-handed aim's, to tweak from there (what a hand has set is replaced), as an undo step.</summary>
        internal void StartDualFromOneHanded()
        {
            if (Edit == null || !Edit.DualCustom)
            {
                return;
            }

            _setup.Record("two guns: poses from one-handed", () =>
            {
                Edit.SeedDualFromOneHanded(true);
                _setup.WakeBody();
            });
            _setup.Say("Both hands start as the one-handed aim's pose.", ViewerStatusKind.Info);
        }

        /// <summary>The gun hand the spread gizmo sits on (the weapon's), or null when there is no body yet.</summary>
        internal Transform SpreadHand()
        {
            ProceduralRig rig = _viewer.ProceduralAnimator != null ? _viewer.ProceduralAnimator.Rig : null;
            return rig == null ? null : (_setup.Target.WeaponLeft ? rig.ArmLeft : rig.ArmRight).End;
        }

        /// <summary>Where the body aims from its neck: the direction the hand spread is measured along (as <c>PoseGunArm</c> does).</summary>
        internal Vector3 SpreadAim()
        {
            ProceduralHumanoidAnimator body = _viewer.ProceduralAnimator;
            Vector3 aim = body.Rig.Root.forward;
            if (body.Combat.HasAimPoint)
            {
                Vector3 toAim = body.Combat.AimPoint - body.Rig.Neck.position;
                aim = toAim.sqrMagnitude > 1e-4f ? toAim.normalized : aim;
            }

            return aim;
        }

        /// <summary>The gizmo moved by <paramref name="move"/> (world): the hand spread takes it as out to the gun hand's side, down and along the aim, and the other hand mirrors it.</summary>
        private void ShiftSpread(Vector3 move)
        {
            if (Edit == null || _viewer.ProceduralAnimator == null)
            {
                return;
            }

            Vector3 aim = SpreadAim();
            Vector3 toSide = Vector3.Cross(Vector3.up, aim).normalized * (_setup.Target.WeaponLeft ? -1f : 1f);
            Vector3 offset = Edit.DualOffset + new Vector3(Vector3.Dot(move, toSide), -Vector3.Dot(move, Vector3.up), Vector3.Dot(move, aim));
            offset.x = Mathf.Clamp(offset.x, -MaxSpread, MaxSpread);
            offset.y = Mathf.Clamp(offset.y, -MaxSpread, MaxSpread);
            offset.z = Mathf.Clamp(offset.z, -MaxSpread, MaxSpread);
            Edit.DualOffset = offset;
            _setup.WakeBody();
        }
    }
}
