using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The arm that follows an edit. Moving a carried item with its hand: the carry hold poses the arm by the hold style's
    /// rotations (the preset), so the item can only follow the hand if the arm does: a two-bone solve finds the upper arm,
    /// forearm and wrist that reach there (<see cref="ViewerArmIk"/>), and those go into the item's own carry pose
    /// (<see cref="HeldItemSituation.Carry"/>), the right arm's (the left takes it mirrored), laid over the preset. Moving an
    /// aimed weapon that hangs from the trigger hand does the same as arm turns of the item's aim hand pose.
    /// <para>
    /// Every edit starts from the arm the stored hold lays (<see cref="ViewerArmChain"/>): the carry hold's rotations, or the body's
    /// pose under a hold's turns as the hand recorded it the last time it was posed (<see cref="ViewerHoldHand.RecordLaid"/>),
    /// turned by the stored turns. Never from the bones as they show now: those are a frame behind an edit, still while the viewer
    /// is paused, and blended while a hold comes in, so a second edit before the body poses again would start from the wrong place.
    /// </para>
    /// <para>
    /// The trigger hand moving on a weapon that hangs from it: where the hand is on the gun is the grip, which is what the edit
    /// writes; where the hand is on the body is the arm, which has to follow. The weapon is pinned where it was when the edit
    /// began (in the body's frame, so a body that moves takes it along), and the arm is turned until the hand is where the pin and
    /// the grip put it. It is a follow, not a one-off move, because the aim layer turns the gun hand so the muzzle points at the
    /// aim, and a grip that turns in the hand turns the hand with it the next time the body poses: the first turn lands short by
    /// that, and the next one, from the arm the body then laid, lands. It ends once the hand has stayed on its grip for a few
    /// frames, and what it writes joins the edit's undo step.
    /// </para>
    /// </summary>
    internal sealed class ViewerHoldArm
    {
        private static readonly string[] ArmBoneNames = HoldGuide.ArmTurnBones;

        /// <summary>The most frames the arm keeps following after the last edit (a drag keeps it going while the button is held).</summary>
        private const int FollowFrames = 30;

        /// <summary>Frames in a row the hand has to stay on its grip for the follow to end.</summary>
        private const int SettledFrames = 3;

        /// <summary>The hand is where the grip puts it when it is within these, and the arm is left alone.</summary>
        private const float TrackMetres = 0.0003f;

        private const float TrackDegrees = 0.1f;

        /// <summary>Under this much of a hold, the body is not in it: an arm turn worked out from it would be scaled up past use.</summary>
        private const float MinWeight = 0.05f;

        private readonly ViewerHoldSetup _setup;
        private readonly ProceduralAnimationViewer _viewer;

        private bool _tracking;
        private int _framesLeft;
        private int _settled;
        private Transform _trackItem;
        private Transform _trackFrame;
        private Vector3 _pinPosition;
        private Quaternion _pinRotation;

        internal ViewerHoldArm(ViewerHoldSetup setup)
        {
            _setup = setup;
            _viewer = setup.Viewer;
        }

        /// <summary>The arm is following the grip, which keeps the weapon where it was when the edit began.</summary>
        internal bool Tracking => _tracking;

        /// <summary>The rig has the arm's bones and, for the carry hold, the hold style has an arm pose to lay the item's over (a combat stance has the body's).</summary>
        internal bool CanMoveHand(ViewerHoldHand hand, bool needsPreset = true)
        {
            if (hand.Bones == null || (needsPreset && _setup.Bench.HandPoses.PoseOf(_setup.Style) == null))
            {
                return false;
            }

            foreach (string name in ArmBoneNames)
            {
                if (!hand.Bones.ContainsKey(name))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>The trigger hand's arm can be turned to carry the hand somewhere in the aim (it has the bones and the stance's arm to turn over).</summary>
        internal bool CanCarryHandInAim(bool weaponLeft) => CanMoveHand(_setup.Bench.HandOf(weaponLeft), false);

        // The arm as the stored hold lays it ----------------------------------------------------------------------------------

        /// <summary>The carry hold's arm as the stored pose lays it: the item's own bones over the hold style's preset (a bone neither sets is as the body has it).</summary>
        internal bool TryCarryArm(ViewerHoldHand hand, out ViewerArmChain arm)
        {
            if (!TryArm(hand, out arm))
            {
                return false;
            }

            HoldGuide.Pose preset = _setup.Bench.HandPoses.PoseOf(_setup.Style);
            HoldGuide.Pose own = _setup.Edit?.HandPoseOf(HeldItemSituation.Carry, false);
            for (int i = 0; i < ArmBoneNames.Length; i++)
            {
                if (TryRotation(own, ArmBoneNames[i], out Quaternion right) || TryRotation(preset, ArmBoneNames[i], out right))
                {
                    arm.SetLocal(i, hand.Left ? HoldGuide.MirrorRotation(right) : right);
                }
            }

            return true;
        }

        /// <summary>
        /// A hold's arm (other than carrying) as its stored turns lay it over what the body laid under them; false while the body
        /// is not in the hold (not laid lately, or under <see cref="MinWeight"/> of the way in).
        /// </summary>
        internal bool TryHoldArm(ViewerHoldHand hand, HeldItemSituation situation, bool other, out ViewerArmChain arm)
        {
            if (!TryArm(hand, out arm) || _setup.Edit == null)
            {
                return false;
            }

            HoldGuide.Pose pose = _setup.Edit.EffectiveHandPoseOf(situation, other);
            for (int i = 0; i < ArmBoneNames.Length; i++)
            {
                if (!hand.TryGetLaid(situation, other, i, out Quaternion before, out float weight) || weight < MinWeight)
                {
                    return false;
                }

                TryRotation(pose, ArmBoneNames[i], out Quaternion turn);
                Quaternion right = ViewerHoldMath.LaidLocal(before, turn, weight);
                arm.SetLocal(i, hand.Left ? HoldGuide.MirrorRotation(right) : right);
            }

            return true;
        }

        /// <summary>The weapon hand as the stored aim lays its arm, else as it is now.</summary>
        internal void WeaponHand(out Vector3 position, out Quaternion rotation)
        {
            ViewerHoldHand hand = _setup.Bench.HandOf(_setup.Target.WeaponLeft);
            Transform wrist = _viewer.ItemPositioning.PrimaryHand;
            position = wrist != null ? wrist.position : Vector3.zero;
            rotation = wrist != null ? wrist.rotation : Quaternion.identity;
            if (CanMoveHand(hand, false) && TryHoldArm(hand, _setup.Posing.WeaponAim, false, out ViewerArmChain arm))
            {
                position = arm.Wrist;
                rotation = arm.HandWorld;
            }
        }

        /// <summary>Where the hand's grip socket is as the stored hold lays the arm: the carry hold's, when the item moves with its hand; else as it is now.</summary>
        internal void SocketWorld(ViewerHoldHand hand, out Vector3 position, out Quaternion rotation)
        {
            position = hand.Socket.position;
            rotation = hand.Socket.rotation;
            if (!(_setup.Target.MovesHand || _setup.Target.MovesHandOnItem) || !CanMoveHand(hand) || !TryCarryArm(hand, out ViewerArmChain arm))
            {
                return;
            }

            SocketOn(hand, arm, out position, out rotation);
        }

        /// <summary>Where the hand's grip socket rides on <paramref name="arm"/>'s hand.</summary>
        private static void SocketOn(ViewerHoldHand hand, in ViewerArmChain arm, out Vector3 position, out Quaternion rotation)
        {
            Transform wrist = hand.Bones[ArmBoneNames[2]];
            Quaternion toWrist = Quaternion.Inverse(wrist.rotation);
            ViewerHoldMath.Carry(arm.Wrist, arm.HandWorld, toWrist * (hand.Socket.position - wrist.position), toWrist * hand.Socket.rotation,
                out position, out rotation);
        }

        /// <summary>The wrist as the stored carry hold lays it; false when the arm cannot be moved.</summary>
        internal bool TryGetCarryWrist(ViewerHoldHand hand, out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            if (hand.Socket == null || !CanMoveHand(hand) || !TryCarryArm(hand, out ViewerArmChain arm))
            {
                return false;
            }

            position = arm.Wrist;
            rotation = arm.HandWorld;
            return true;
        }

        private static bool TryArm(ViewerHoldHand hand, out ViewerArmChain arm)
        {
            arm = default;
            if (hand.Bones == null || !hand.Bones.TryGetValue(ArmBoneNames[0], out Transform upper) || !hand.Bones.TryGetValue(ArmBoneNames[1], out Transform fore)
                || !hand.Bones.TryGetValue(ArmBoneNames[2], out Transform wrist) || upper == null || fore == null || wrist == null)
            {
                return false;
            }

            arm = ViewerArmChain.Of(upper, fore, wrist);
            return true;
        }

        private static bool TryRotation(HoldGuide.Pose pose, string bone, out Quaternion rotation)
        {
            int index = pose != null ? pose.IndexOf(bone) : -1;
            rotation = index >= 0 ? pose.Rotations[index] : Quaternion.identity;
            return index >= 0;
        }

        // The edits ---------------------------------------------------------------------------------------------------------

        /// <summary>
        /// Moves the item in the edited hand by <paramref name="move"/> and turns it by <paramref name="turn"/> about the hand's
        /// grip socket (world terms, what the gizmo gives), the hand bone with it, and turns the arm to reach: the item's own
        /// carry pose takes the new rotations.
        /// </summary>
        internal void MoveItemAndHand(Vector3 move, Quaternion turn)
        {
            ViewerHoldHand hand = _setup.EditedHand;
            if (hand.Socket == null || !CanMoveHand(hand) || !TryCarryArm(hand, out ViewerArmChain arm))
            {
                return;
            }

            SocketWorld(hand, out Vector3 pivot, out _);
            if (!Reach(ref arm, pivot, move, turn))
            {
                return;
            }

            for (int i = 0; i < ArmBoneNames.Length; i++)
            {
                Quaternion local = arm.Local(i);
                _setup.Edit.SetHandBone(HeldItemSituation.Carry, false, ArmBoneNames[i], hand.Left ? HoldGuide.MirrorRotation(local) : local);
            }

            _setup.WakeBody();
        }

        /// <summary>
        /// Moves the hand by <paramref name="move"/> and turns it by <paramref name="turn"/> about the wrist (world terms) while
        /// the item stays where it is: the item's own carry pose takes the arm's new rotations, and the grip is written again for
        /// where the item now is in the hand (where the arm got to, if it could not reach all the way).
        /// </summary>
        internal void MoveHandOnItem(Vector3 move, Quaternion turn)
        {
            ViewerHoldHand hand = _setup.EditedHand;
            if (hand.Socket == null || !CanMoveHand(hand) || !TryCarryArm(hand, out ViewerArmChain arm)
                || !TryGetItem(hand, out Vector3 itemPosition, out Quaternion itemRotation)
                || !Reach(ref arm, arm.Wrist, move, turn))
            {
                return;
            }

            for (int i = 0; i < ArmBoneNames.Length; i++)
            {
                Quaternion local = arm.Local(i);
                _setup.Edit.SetHandBone(HeldItemSituation.Carry, false, ArmBoneNames[i], hand.Left ? HoldGuide.MirrorRotation(local) : local);
            }

            SocketOn(hand, arm, out Vector3 socketPosition, out Quaternion socketRotation);
            Quaternion toSocket = Quaternion.Inverse(socketRotation);
            Vector3 scale = hand.Socket.lossyScale;
            Vector3 local2 = toSocket * (itemPosition - socketPosition);
            _setup.Edit.SetGrip(_setup.Target.EditLeft, ItemGrip.FromItemInSocket(_setup.Edit.Scale,
                new Vector3(local2.x / scale.x, local2.y / scale.y, local2.z / scale.z), toSocket * itemRotation));
            _setup.WakeBody();
        }

        /// <summary>A typed grip on the hand target: the hand goes where that grip puts it on the item, which stays.</summary>
        internal void SetHandOnItem(ItemGrip grip)
        {
            ViewerHoldHand hand = _setup.EditedHand;
            if (!TryGetItem(hand, out Vector3 itemPosition, out Quaternion itemRotation)
                || !TryGetCarryWrist(hand, out Vector3 wrist, out _))
            {
                return;
            }

            SocketWorld(hand, out Vector3 now, out Quaternion nowRotation);
            grip.ItemInSocket(_setup.Edit.Scale, out Vector3 local, out Quaternion localRotation);
            Quaternion wantedRotation = itemRotation * Quaternion.Inverse(localRotation);
            Vector3 wanted = itemPosition - (wantedRotation * Vector3.Scale(hand.Socket.lossyScale, local));
            Quaternion turn = wantedRotation * Quaternion.Inverse(nowRotation);
            MoveHandOnItem(wanted - (turn * (now - wrist)) - wrist, turn);
        }

        /// <summary>Where the stored carry hold puts the edited hand's item.</summary>
        private bool TryGetItem(ViewerHoldHand hand, out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            if (hand.Socket == null || _setup.Edit == null)
            {
                return false;
            }

            SocketWorld(hand, out Vector3 socketPosition, out Quaternion socketRotation);
            _setup.Edit.GripOf(_setup.Target.EditLeft).ItemInSocket(_setup.Edit.Scale, out Vector3 local, out Quaternion localRotation);
            ViewerHoldMath.Carry(socketPosition, socketRotation, Vector3.Scale(hand.Socket.lossyScale, local), localRotation, out position, out rotation);
            return true;
        }

        /// <summary>
        /// Moves the weapon that hangs from the trigger hand by <paramref name="move"/>, turned by <paramref name="turn"/> about its
        /// middle (world terms), by turning the arm: arm turns of the item's aim hand pose (a turn, not a pose: it scales with how
        /// far the body is into the aim).
        /// </summary>
        internal void CarryWeaponInAim(Transform item, Vector3 move, Quaternion turn)
        {
            ViewerHoldHand hand = _setup.Bench.HandOf(_setup.Target.WeaponLeft);
            if (!TryAimArm(hand, false, out ViewerArmChain arm))
            {
                return;
            }

            // The weapon's middle on the hand: it hangs from the hand, so where it is on the hand holds whatever the arm does.
            Transform wrist = hand.Bones[ArmBoneNames[2]];
            Vector3 middle = Quaternion.Inverse(wrist.rotation) * (ViewerItemPositioning.ItemCentre(item) - wrist.position);
            if (Reach(ref arm, arm.Wrist + (arm.HandWorld * middle), move, turn))
            {
                WriteAimArm(hand, arm);
            }
        }

        /// <summary>The selected arm bone of a hold other than carrying turns by <paramref name="turn"/> (world, about its joint), as a turn of the item's hand pose.</summary>
        internal void TurnArmBone(ViewerHoldHand hand, HandPart part, Quaternion turn)
        {
            ViewerHoldTarget target = _setup.Target;
            int index = System.Array.IndexOf(ArmBoneNames, part.Bone);
            if (index < 0 || target.Situation is not { } situation)
            {
                return;
            }

            bool other = target.EditsOtherHandPose;
            if (!TryHoldArm(hand, situation, other, out ViewerArmChain arm))
            {
                _setup.Say($"The body is not in this hold now: wait for it, or turn the {part.Label.ToLowerInvariant()} with the numbers.", ViewerStatusKind.Info);
                return;
            }

            WriteArmTurn(hand, situation, other, index, ViewerHoldMath.TurnInParent(arm.ParentWorldOf(index), turn, arm.Local(index)));
            _setup.WakeBody();
        }

        /// <summary>The weapon hand's aimed arm as the stored hold lays it, or false (saying why unless <paramref name="quiet"/>).</summary>
        private bool TryAimArm(ViewerHoldHand hand, bool quiet, out ViewerArmChain arm)
        {
            arm = default;
            if (CanMoveHand(hand, false) && TryHoldArm(hand, _setup.Posing.WeaponAim, false, out arm))
            {
                return true;
            }

            if (!quiet)
            {
                _setup.Say("The body is not aiming now: wait for the stance to settle, or turn the arm with the numbers.", ViewerStatusKind.Info);
            }

            return false;
        }

        /// <summary>The arm solved so its hand moves as a rigid body does, turned by <paramref name="turn"/> about <paramref name="pivot"/> and moved by <paramref name="move"/>.</summary>
        private static bool Reach(ref ViewerArmChain arm, Vector3 pivot, Vector3 move, Quaternion turn)
        {
            Vector3 position = arm.Wrist;
            Quaternion rotation = arm.HandWorld;
            ViewerHoldMath.TurnAbout(ref position, ref rotation, pivot, move, turn);
            return ReachTo(ref arm, position, rotation);
        }

        private static bool ReachTo(ref ViewerArmChain arm, Vector3 position, Quaternion rotation)
        {
            if (!ViewerArmIk.Solve(arm, position, rotation, out Quaternion upper, out Quaternion fore, out Quaternion wrist))
            {
                return false;
            }

            arm.SetWorld(upper, fore, wrist);
            return true;
        }

        /// <summary>The weapon hand's arm into the item's aim hand pose as turns, and the body let through a frame to show them.</summary>
        private void WriteAimArm(ViewerHoldHand hand, in ViewerArmChain arm)
        {
            HeldItemSituation aim = _setup.Posing.WeaponAim;
            for (int i = 0; i < ArmBoneNames.Length; i++)
            {
                WriteArmTurn(hand, aim, false, i, arm.Local(i));
            }

            _setup.WakeBody();
        }

        /// <summary>
        /// Writes the turn that puts an arm bone at <paramref name="newLocal"/> (its local rotation, the hand's own side) into the
        /// hand pose: from what the body laid under the hold and how far in it was (the caller has checked the hand has them).
        /// </summary>
        private void WriteArmTurn(ViewerHoldHand hand, HeldItemSituation situation, bool other, int index, Quaternion newLocal)
        {
            hand.TryGetLaid(situation, other, index, out Quaternion before, out float weight);
            Quaternion wanted = hand.Left ? HoldGuide.MirrorRotation(newLocal) : newLocal;
            _setup.Edit.SetHandBone(situation, other, ArmBoneNames[index], ViewerHoldMath.ArmTurnFor(before, wanted, weight));
        }

        // The trigger hand on the weapon ------------------------------------------------------------------------------------

        /// <summary>
        /// Pins the weapon where it is now, unless the arm is already following a grip on it, and keeps the follow going. The pin
        /// is kept in the body's frame, so it goes with the body.
        /// </summary>
        internal void StartTracking()
        {
            Transform item = _viewer.ItemPositioning.HeldItemRoot;
            ProceduralRig rig = _viewer.ProceduralAnimator != null ? _viewer.ProceduralAnimator.Rig : null;
            Transform frame = rig?.Root;
            if (item == null || frame == null)
            {
                return;
            }

            if (!_tracking || _trackItem != item || _trackFrame != frame)
            {
                _trackItem = item;
                _trackFrame = frame;
                _pinPosition = frame.InverseTransformPoint(item.position);
                _pinRotation = Quaternion.Inverse(frame.rotation) * item.rotation;
            }

            _tracking = true;
            _framesLeft = FollowFrames;
            _settled = 0;
        }

        /// <summary>The arm stops following (a failure, an undo, or nothing to follow).</summary>
        internal void StopTracking() => _tracking = false;

        /// <summary>The pinned weapon's rotation in the world now (the weapon's own while nothing is pinned).</summary>
        internal Quaternion PinnedRotation(Transform item) => _tracking && _trackFrame != null ? _trackFrame.rotation * _pinRotation : item.rotation;

        /// <summary>Where the hand goes while the arm follows a grip: the pinned weapon carrying the trigger hand's grip. False while it follows none.</summary>
        internal bool TryGetPinnedHand(out Vector3 position, out Quaternion rotation)
        {
            HeldItemPose pose = _setup.Edit?.CombatPose;
            if (!_tracking || pose == null || _trackFrame == null)
            {
                position = Vector3.zero;
                rotation = Quaternion.identity;
                return false;
            }

            ViewerHoldMath.Carry(_trackFrame.TransformPoint(_pinPosition), _trackFrame.rotation * _pinRotation, pose.Primary.Position,
                pose.Primary.RotationQuaternion, out position, out rotation);
            return true;
        }

        /// <summary>
        /// Every frame, after the gizmo: while an edit of the trigger hand's grip goes on, the arm follows it, until the hand has
        /// stayed on the grip for <see cref="SettledFrames"/> frames or <see cref="FollowFrames"/> have passed. What it writes after
        /// the edit was kept joins the edit's undo step; a paused body is let through a frame at a time until the hand is there.
        /// </summary>
        internal void Tick()
        {
            if (!_tracking)
            {
                return;
            }

            if (!_setup.Target.HandMovesOnWeapon || _viewer.ItemPositioning.HeldItemRoot != _trackItem || _trackFrame == null)
            {
                _tracking = false;
                return;
            }

            bool dragging = _setup.Gizmos.Dragging;
            if (dragging)
            {
                _framesLeft = FollowFrames;
            }
            else if (--_framesLeft < 0)
            {
                _tracking = false;
                return;
            }

            if (FollowGrip(true))
            {
                _settled = 0;
                if (!dragging)
                {
                    _setup.AmendLast();
                }
            }
            else if (++_settled >= SettledFrames)
            {
                _tracking = false;
            }
            else
            {
                _setup.WakeBody();
            }
        }

        /// <summary>
        /// Turns the arm so the hand is where the grip puts it on the pinned weapon (<see cref="TryGetPinnedHand"/>), from the arm
        /// the stored hold lays, so a second call before the body poses again writes the same. False when the hand on screen is
        /// there already, or the arm cannot take it.
        /// </summary>
        internal bool FollowGrip(bool quiet)
        {
            Transform shown = _viewer.ItemPositioning.PrimaryHand;
            if (shown == null || !TryGetPinnedHand(out Vector3 position, out Quaternion rotation))
            {
                return false;
            }

            if ((position - shown.position).sqrMagnitude < TrackMetres * TrackMetres && Quaternion.Angle(rotation, shown.rotation) < TrackDegrees)
            {
                return false;
            }

            ViewerHoldHand hand = _setup.Bench.HandOf(_setup.Target.WeaponLeft);
            if (!TryAimArm(hand, quiet, out ViewerArmChain arm) || !ReachTo(ref arm, position, rotation))
            {
                return false;
            }

            WriteAimArm(hand, arm);
            return true;
        }
    }
}
