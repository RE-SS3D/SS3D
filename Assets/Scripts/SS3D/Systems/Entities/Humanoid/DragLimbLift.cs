using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Grabbing;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Holds a dragged ragdoll's nearest wrist or ankle up where the dragger's hand takes it (<see cref="DragRules.GripPoint"/>),
    /// so a limp body is seen to be held; the rest of it follows on the floor. A damped pull on the limb's two bones, which carry
    /// no weight while held, so the joints stay together. It also says how fast the body must slide to keep that limb in reach (with the dragger, and after the
    /// grip), and turn to keep that end toward them. Held (<see cref="GrabStage.Hold"/>), it is lifted by the chest instead. <see cref="BodyDraggable"/> runs it on the body's physics authority; the
    /// bone positions reach the other peers.
    /// </summary>
    internal sealed class DragLimbLift
    {
        /// <summary>
        /// The pull toward the grip is a critically damped spring per unit of mass, this fast in radians per second: as stable
        /// on a 1 kg forearm as on a leg. A stiffer one, or one in plain newtons, overshoots every physics step and the limb
        /// buzzes and jams its joints.
        /// </summary>
        private const float Frequency = 12f;
        /// <summary>The hardest it pulls, m/s².</summary>
        private const float MaxAcceleration = 45f;
        /// <summary>
        /// Metres per second the body slides faster per metre the held end lies off the grip. Gentle: the limb's spring is
        /// damped against that speed, and a strong correction makes the pair chase each other, so the limb buzzes (it did at 8).
        /// 3, a quarter of <see cref="Frequency"/>, since 2026-12-14 (2 before), so the body keeps closer to the hand (owner).
        /// </summary>
        private const float FollowGain = 3f;
        /// <summary>
        /// The place the grip hangs from is drawn back to the dragger's over about this long, seconds: their position arrives in
        /// steps over the network (their speed is eased by <see cref="DraggerPace"/>).
        /// </summary>
        private const float PlaceSmoothSeconds = 0.08f;
        /// <summary>
        /// The grip crosses from one side of the dragger to the other no faster than this, m/s over the dragger's own speed, so
        /// a turn doesn't yank the joints apart.
        /// </summary>
        private const float GripSpeed = 1.5f;

        /// <summary>The chest's number after the limbs', for a body held under the arms.</summary>
        private const int Chest = HumanoidLimbs.Count;

        private readonly HumanoidLimbs _limbs;
        private readonly Transform _hips;
        private readonly Transform _head;
        private readonly Rigidbody[] _upper = new Rigidbody[HumanoidLimbs.Count];
        private readonly Rigidbody[] _lower = new Rigidbody[HumanoidLimbs.Count];
        private readonly Rigidbody _chestBody;
        private readonly Rigidbody _headBody;
        private readonly float[] _distances = new float[HumanoidLimbs.Count];
        private int _limb = -1;
        private readonly DraggerPace _pace = new();
        /// <summary>Where the grip hangs from: the dragger's place, moving evenly from step to step.</summary>
        private Vector3 _draggerAt;
        /// <summary>Where the grip is now, from the dragger.</summary>
        private Vector3 _gripOffset;

        public DragLimbLift(Animator animator)
        {
            _limbs = HumanoidLimbs.Of(animator);
            if (_limbs != null)
            {
                _hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                _head = animator.GetBoneTransform(HumanBodyBones.Head);
                _headBody = _head != null ? _head.GetComponent<Rigidbody>() : null;
                Transform chest = HoldPose.ChestOf(animator);
                _chestBody = chest != null ? chest.GetComponentInParent<Rigidbody>() : null;
            }

            for (int i = 0; _limbs != null && i < HumanoidLimbs.Count; i++)
            {
                _upper[i] = _limbs.Upper(i).GetComponent<Rigidbody>();
                _lower[i] = _limbs.Lower(i).GetComponent<Rigidbody>();
            }
        }

        /// <summary>The rope let go, or the body got up: the next pull picks a limb afresh.</summary>
        public void Release()
        {
            _limb = -1;
            _pace.Reset();
        }

        /// <summary>
        /// Every frame while pulling: follows how fast the dragger goes. Physics steps fall unevenly between frames, so
        /// measured per step the speed jumps, and the body with it.
        /// </summary>
        public void Watch(Transform dragger, float seconds) => _pace.Watch(dragger.position, seconds);

        /// <summary>
        /// One physics step of holding a limb for <paramref name="dragger"/>; the body lies at <paramref name="body"/>, on a
        /// rope <paramref name="rope"/> long (<see cref="DragRules.BodyRestDistance"/>, or longer after a placing).
        /// <paramref name="strength"/>, 0 to 1, eases the grip on. <paramref name="follow"/> is the planar velocity the body
        /// should slide at, and <paramref name="turn"/> the yaw speed, degrees per second, that brings the held end round toward
        /// the dragger. False when there is nothing to hold.
        /// </summary>
        public bool Pull(Transform dragger, Vector3 body, GrabGrip grab, float rope, float seconds, float strength,
            out Vector3 follow, out float turn)
        {
            follow = default;
            turn = 0f;
            if (dragger == null || _limbs == null || _hips == null || _head == null)
            {
                return false;
            }

            _draggerAt = _limb >= 0
                ? Vector3.Lerp(_draggerAt + (_pace.Velocity * seconds), dragger.position, seconds / PlaceSmoothSeconds)
                : dragger.position;

            bool byChest = grab.Stage != GrabStage.Drag && _chestBody != null;
            Vector3 offset = (byChest ? HoldPose.LyingGrip(dragger.position, body)
                : DragRules.GripPoint(dragger.position, dragger.right, body, grab.Hand, lying: true)) - dragger.position;
            _gripOffset = _limb >= 0 ? Vector3.MoveTowards(_gripOffset, offset, GripSpeed * seconds) : offset;
            Vector3 grip = _draggerAt + _gripOffset;
            for (int i = 0; i < HumanoidLimbs.Count; i++)
            {
                _distances[i] = (_limbs.End(i).position - grip).magnitude;
            }

            _limb = byChest ? Chest : DragRules.ChooseLimb(_distances, HumanoidLimbs.Count, _limb);
            Rigidbody lower = byChest ? _chestBody : _lower[_limb];
            if (lower == null || lower.isKinematic)
            {
                return false;
            }

            Vector3 end = byChest ? _chestBody.worldCenterOfMass : _limbs.End(_limb).position;
            Vector3 toDragger = dragger.position - _hips.position;
            toDragger.y = 0f;
            float apart = toDragger.magnitude;
            Vector3 toward = apart > 0.01f ? toDragger / apart : Vector3.zero;

            // A rope only pulls: the body slides toward the dragger, never away from or around them, and not at all while
            // they stand within its rest distance. Coming round to face them is the turn's job.
            if (apart > rope)
            {
                Vector3 wanted = _pace.Velocity + ((grip - end) * FollowGain);
                follow = toward * Mathf.Clamp(Vector3.Dot(wanted, toward), 0f, DragRules.CatchUpSpeed);
            }

            // Held by a hand, the head end leads; by an ankle, the feet.
            Vector3 trunk = _head.position - _hips.position;
            turn = DragRules.PullTurnSpeed(!byChest && HumanoidLimbs.IsLeg(_limb) ? -trunk : trunk, toDragger, DragRules.LimpPullAngle,
                DragRules.LimpTurnRate);

            // The limb's spring may place it, but not shove the body away from the dragger. Damped against the speed the body
            // is meant to slide at, so keeping up with the dragger costs it nothing.
            Vector3 spring = (grip - end) * (Frequency * Frequency);
            spring -= toward * Mathf.Min(0f, Vector3.Dot(spring, toward));
            Vector3 pull = Vector3.ClampMagnitude(spring - ((lower.linearVelocity - follow) * (2f * Frequency)), MaxAcceleration);
            Hold(byChest ? _headBody : _upper[_limb], pull, strength);
            Hold(lower, pull, strength);
            return true;
        }

        private static void Hold(Rigidbody bone, Vector3 pull, float strength)
        {
            if (bone == null || bone.isKinematic)
            {
                return;
            }

            Vector3 weight = bone.useGravity ? Physics.gravity : Vector3.zero;
            bone.AddForce((pull - weight) * strength, ForceMode.Acceleration);
        }
    }
}
