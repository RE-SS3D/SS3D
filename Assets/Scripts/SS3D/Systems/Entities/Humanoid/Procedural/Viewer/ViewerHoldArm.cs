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
    /// The trigger hand moving on a weapon that hangs from it: where the hand is on the gun is the grip, which is what the edit
    /// writes; where the hand is on the body is the arm, which has to follow. The weapon is pinned where it was when the edit
    /// began (in the body's frame, so a body that moves takes it along), and every frame the arm is turned from where the hand is
    /// now to where the pin and the grip put it. It is a follow, not a one-off move, because the aim layer turns the gun hand so
    /// the muzzle points at the aim, and when the grip's turn changes where the muzzle points in the hand, it turns the hand with
    /// it: a turn computed once would land short, and the weapon would drift away by what fell short.
    /// </para>
    /// </summary>
    internal sealed class ViewerHoldArm
    {
        private static readonly string[] ArmBoneNames = { "upper_arm_r", "forearm_r", HoldGuide.WristBone };

        /// <summary>Seconds the arm keeps following after the last edit (a drag keeps it going while the button is held).</summary>
        private const float TrackSeconds = 0.6f;

        /// <summary>The hand is where the grip puts it when it is within these, and the arm is left alone.</summary>
        private const float TrackMetres = 0.0003f;

        private const float TrackDegrees = 0.1f;

        /// <summary>Under this much of a hold, the body is not in it: an arm turn read from it would be scaled up past use.</summary>
        private const float MinWeight = 0.05f;

        private readonly ViewerHoldSetup _setup;
        private readonly ProceduralAnimationViewer _viewer;

        private bool _tracking;
        private float _trackUntil;
        private int _trackedFrame = -1;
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
            if (hand.Bones == null || (needsPreset && _setup.HandPose.PoseOf(_setup.Style) == null))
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
        internal bool CanCarryHandInAim(bool weaponLeft) => CanMoveHand(_setup.HandOf(weaponLeft), false);

        /// <summary>
        /// Moves the item in the edited hand by <paramref name="move"/> and turns it by <paramref name="turn"/> about the hand's
        /// grip socket (world terms, what the gizmo gives), the hand bone with it, and turns the arm to reach: the item's own
        /// carry pose takes the new rotations.
        /// </summary>
        internal void MoveItemAndHand(Vector3 move, Quaternion turn)
        {
            ViewerHoldHand hand = _setup.EditedHand;
            if (hand.Socket == null || !CanMoveHand(hand) || !Solve(hand, hand.Socket.position, move, turn, out Quaternion upper, out Quaternion fore, out Quaternion wrist))
            {
                return;
            }

            WriteCarryArm(hand, ArmBoneNames[0], upper);
            WriteCarryArm(hand, ArmBoneNames[1], fore);
            WriteCarryArm(hand, ArmBoneNames[2], wrist);
            _setup.WakeBody();
        }

        /// <summary>
        /// Turns the trigger arm so the hand bone moves as a rigid body does when it is turned by <paramref name="turn"/> about
        /// <paramref name="pivot"/> and then moved by <paramref name="move"/> (world terms), as arm turns of the item's aim hand
        /// pose (a turn, not a pose: it scales with how far the body is into the aim). The weapon is not touched: it hangs from the
        /// hand, so it goes wherever the hand goes unless the caller changes the grip by the same move. False when the arm did not
        /// take it (the body is not aiming, or the arm cannot be solved).
        /// </summary>
        internal bool CarryHandInAim(Vector3 pivot, Vector3 move, Quaternion turn, bool quiet = false)
        {
            ViewerHoldHand hand = _setup.HandOf(_setup.Target.WeaponLeft);
            if (!CanMoveHand(hand, false))
            {
                return false;
            }

            float weight = _setup.Posing.SituationWeight(HeldItemSituation.Aim, hand.Left);
            if (weight < MinWeight)
            {
                if (!quiet)
                {
                    _setup.Say("The body is not aiming now: wait for the stance to settle, or turn the arm with the numbers.", ViewerStatusKind.Info);
                }

                return false;
            }

            if (!Solve(hand, pivot, move, turn, out Quaternion upper, out Quaternion fore, out Quaternion wrist))
            {
                return false;
            }

            SetArmTurn(hand, ViewerHandPose.Parts[1], hand.Bones[ArmBoneNames[0]], upper, weight);
            SetArmTurn(hand, ViewerHandPose.Parts[2], hand.Bones[ArmBoneNames[1]], fore, weight);
            SetArmTurn(hand, ViewerHandPose.Parts[3], hand.Bones[ArmBoneNames[2]], wrist, weight);
            _setup.WakeBody();
            return true;
        }

        /// <summary>
        /// The local rotations of the upper arm, forearm and wrist that put the hand bone where a rigid turn by
        /// <paramref name="turn"/> about <paramref name="pivot"/> and a move by <paramref name="move"/> take it (world terms).
        /// </summary>
        private static bool Solve(ViewerHoldHand hand, Vector3 pivot, Vector3 move, Quaternion turn, out Quaternion upperLocal, out Quaternion foreLocal, out Quaternion wristLocal)
        {
            upperLocal = foreLocal = wristLocal = Quaternion.identity;
            Transform upper = hand.Bones[ArmBoneNames[0]];
            Transform fore = hand.Bones[ArmBoneNames[1]];
            Transform wrist = hand.Bones[ArmBoneNames[2]];
            if (upper.parent == null)
            {
                return false;
            }

            Vector3 position = pivot + (turn * (wrist.position - pivot)) + move;
            Quaternion rotation = turn * wrist.rotation;
            if (!ViewerArmIk.Solve(upper, fore, wrist, position, rotation, out Quaternion upperWorld, out Quaternion foreWorld, out Quaternion handWorld))
            {
                return false;
            }

            upperLocal = Quaternion.Inverse(upper.parent.rotation) * upperWorld;
            foreLocal = Quaternion.Inverse(upperWorld) * foreWorld;
            wristLocal = Quaternion.Inverse(foreWorld) * handWorld;
            return true;
        }

        /// <summary>
        /// Writes the turn that puts an arm bone at <paramref name="newLocal"/> (its local rotation, the left arm's own) into the
        /// hand pose edited: the bone is now at the body's pose turned by what is set, so the body's pose is that undone, and the
        /// new turn is what takes it from there (scaled up by how far the body is into the hold, which is how it is applied). It
        /// does not wake the body: the caller does once.
        /// </summary>
        internal void SetArmTurn(ViewerHoldHand hand, HandPart part, Transform bone, Quaternion newLocal, float weight)
        {
            ViewerHoldTarget target = _setup.Target;
            bool mirror = hand.Left;
            Quaternion current = mirror ? HoldGuide.MirrorRotation(bone.localRotation) : bone.localRotation;
            Quaternion wanted = mirror ? HoldGuide.MirrorRotation(newLocal) : newLocal;
            _setup.Poses.TryGetPartRotation(part, out Quaternion turnNow);
            Quaternion applied = Quaternion.Slerp(Quaternion.identity, turnNow, weight);
            Quaternion body = current * Quaternion.Inverse(applied);
            Quaternion appliedWanted = Quaternion.Inverse(body) * wanted;
            _setup.Edit.SetHandBone(target.Situation.Value, target.EditsOtherHandPose, part.Bone,
                weight >= 0.999f ? appliedWanted : Quaternion.SlerpUnclamped(Quaternion.identity, appliedWanted, 1f / weight));
        }

        /// <summary>Under this much of a hold, an arm bone of it cannot be turned by the gizmo.</summary>
        internal static bool TooFarOut(float weight) => weight < MinWeight;

        private void WriteCarryArm(ViewerHoldHand hand, string bone, Quaternion local)
        {
            _setup.Edit.SetHandBone(HeldItemSituation.Carry, false, bone, hand.Left ? HoldGuide.MirrorRotation(local) : local);
        }

        // The trigger hand on the weapon ------------------------------------------------------------------------------------

        /// <summary>
        /// Pins the weapon where it is now, unless the arm is already following a grip on it, and keeps the follow going for a
        /// little longer. The pin is kept in the body's frame, so it goes with the body.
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
            _trackUntil = Time.unscaledTime + TrackSeconds;
        }

        /// <summary>The arm stops following (a failure, or nothing to follow).</summary>
        internal void StopTracking() => _tracking = false;

        /// <summary>The pinned weapon's rotation in the world now (the weapon's own while nothing is pinned).</summary>
        internal Quaternion PinnedRotation(Transform item) => _tracking && _trackFrame != null ? _trackFrame.rotation * _pinRotation : item.rotation;

        /// <summary>Every frame, after the gizmo: the arm follows the trigger hand's grip while an edit of it is going on.</summary>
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

            if (_setup.Gizmos.Dragging)
            {
                _trackUntil = Time.unscaledTime + TrackSeconds;
            }
            else if (Time.unscaledTime > _trackUntil)
            {
                _tracking = false;
                return;
            }

            FollowGrip(true);
        }

        /// <summary>
        /// Turns the arm so the hand is where the grip puts it on the pinned weapon: the hand's pose in the weapon's frame is the
        /// grip, so the hand is the pin carried by the grip. Once a frame at most (a second write before the body has posed again
        /// would read the arm as it was and the turn already written as if both were in the pose).
        /// </summary>
        internal void FollowGrip(bool quiet)
        {
            HeldItemPose pose = _setup.Edit?.CombatPose;
            Transform hand = _viewer.ItemPositioning.PrimaryHand;
            if (!_tracking || pose == null || hand == null || _trackFrame == null || _trackedFrame == Time.frameCount || Time.timeScale <= 0f)
            {
                return;
            }

            Vector3 pinPosition = _trackFrame.TransformPoint(_pinPosition);
            Quaternion pinRotation = _trackFrame.rotation * _pinRotation;
            Vector3 move = pinPosition + (pinRotation * pose.Primary.Position) - hand.position;
            Quaternion turn = pinRotation * pose.Primary.RotationQuaternion * Quaternion.Inverse(hand.rotation);
            if (move.sqrMagnitude < TrackMetres * TrackMetres && Quaternion.Angle(turn, Quaternion.identity) < TrackDegrees)
            {
                return;
            }

            if (CarryHandInAim(hand.position, move, turn, quiet))
            {
                _trackedFrame = Time.frameCount;
            }
        }
    }
}
