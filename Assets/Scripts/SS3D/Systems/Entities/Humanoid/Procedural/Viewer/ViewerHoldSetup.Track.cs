using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The trigger hand moving on a weapon that hangs from it. Where the hand is on the gun is the grip, which is what the edit
    /// writes; where the hand is on the body is the arm, which has to follow. The weapon is pinned where it was when the edit began
    /// (in the body's frame, so a body that moves takes it along), and every frame the arm is turned from where the hand is now
    /// to where the pin and the grip put it. It is a follow, not a one-off move, because the body does not leave the hand where
    /// the arm turns put it: the aim layer turns the gun hand so the muzzle points at the aim, and when the grip's turn changes
    /// where the muzzle points in the hand, it turns the hand with it. A turn computed once and written with the grip would
    /// land short, and the weapon would drift away by what fell short.
    /// </summary>
    public sealed partial class ViewerHoldSetup
    {
        /// <summary>Seconds the arm keeps following after the last edit (a drag keeps it going while the button is held).</summary>
        private const float TrackSeconds = 0.6f;

        /// <summary>The hand is where the grip puts it when it is within these, and the arm is left alone.</summary>
        private const float TrackMetres = 0.0003f;

        private const float TrackDegrees = 0.1f;

        private bool _tracking;
        private float _trackUntil;
        private int _trackedFrame = -1;
        private Transform _trackItem;
        private Transform _trackFrame;
        private Vector3 _pinPosition;
        private Quaternion _pinRotation;

        /// <summary>The arm is following the grip, which keeps the weapon where it was when the edit began.</summary>
        internal bool TrackingGrip => _tracking;

        /// <summary>
        /// Pins the weapon where it is now, unless the arm is already following a grip on it, and keeps the follow going for a
        /// little longer. The pin is kept in the body's frame, so it goes with the body.
        /// </summary>
        private void StartTracking()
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

        /// <summary>The pinned weapon's rotation in the world now (the weapon's own while nothing is pinned).</summary>
        private Quaternion PinnedRotation(Transform item) => _tracking && _trackFrame != null ? _trackFrame.rotation * _pinRotation : item.rotation;

        /// <summary>Every frame, after the gizmo: the arm follows the trigger hand's grip while an edit of it is going on.</summary>
        private void TickTracking()
        {
            if (!_tracking)
            {
                return;
            }

            if (!HandMovesOnWeapon || _viewer.ItemPositioning.HeldItemRoot != _trackItem || _trackFrame == null)
            {
                _tracking = false;
                return;
            }

            if (_gizmo.Dragging)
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
        private void FollowGrip(bool quiet)
        {
            HeldItemPose pose = _edit?.CombatPose;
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
