using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The procedural reach for picking things up and putting them down (Eiko's Space Station 3D Deluxe
    /// <c>HumanPoser</c>, ported). After animation, the body bends at the waist toward the spot (pelvis tipping at
    /// the hip joints, then the spine, far over for a low target) while the legs give only a little
    /// (<see cref="ReachLunge"/>), and the arm reaches it with two-bone IK, then comes back; a picked-up item flies the
    /// rest of the way (<c>HeldItemFlyIn</c>). Presentation only: each peer plays it from the interaction
    /// RPC, and the server times the effect from <see cref="InteractionAnimation.ContactSeconds"/>, the moment
    /// this reach puts the hand there.
    /// </summary>
    [DefaultExecutionOrder(20)]
    public sealed class HumanoidReachIk : MonoBehaviour
    {
        /// <summary>Fraction of a reach spent going out; the hand is at the target here.</summary>
        public const float Peak = 0.42f;

        /// <summary>Share of the way back spent holding at the target.</summary>
        private const float HoldShare = 0.3f;

        /// <summary>How far the torso turns into a reach out into the world, against the tuned base angle.</summary>
        private const float WorldTwist = 1.2f;

        /// <summary>A target this far below standing hip height bends right over (0 at table height).</summary>
        private const float LowReachDepth = 0.85f;

        [SerializeField]
        [Tooltip("Degrees of forward bend for a target at table height.")]
        private float _tableBend = 12f;

        [SerializeField]
        [Tooltip("Extra degrees of forward bend for a target on the floor.")]
        private float _floorBend = 72f;

        [SerializeField]
        [Tooltip("Share of the bend taken at the hip joints (pelvis tips, legs stay put); spine and chest share the rest.")]
        private float _pelvisShare = 0.5f;

        [SerializeField]
        [Tooltip("Degrees the shoulders turn to bring the reaching arm forward.")]
        private float _twist = 10f;

        private Animator _animator;
        private Transform _hips;
        private Transform _spine;
        private Transform _chest;
        private Transform _thighLeft;
        private Transform _thighRight;
        private Transform[] _armLeft;
        private Transform[] _armRight;

        private bool _active;
        private Vector3 _point;
        /// <summary>The storage spot on the body being reached for, or null for a world point.</summary>
        private StorageSpot? _spot;
        private bool _rightHand;
        private float _start;
        private float _duration;
        private Transform _armature;
        private ReachLunge _lunge;
        /// <summary>What the last frame posed: the weight, the point reached toward, the bend, twist and elbow (body space).</summary>
        private ReachPose _posed;
        /// <summary>The pose a new reach takes over from, and over how long; zero seconds for a reach from rest.</summary>
        private ReachPose _from;
        private float _handOverStart;
        private float _handOverSeconds;

        /// <summary>A reach started while another plays carries on from where it was over this long, seconds.</summary>
        private const float HandOverSeconds = 0.15f;

        /// <summary>A reach that is to stay takes this long to be kept, and to be let go of, seconds.</summary>
        private const float KeepSeconds = 0.25f;

        // What Guide asked of this reach, and how far it is kept on its point, 0 to 1.
        private bool _stays;
        private float _give = 1f;
        private float _kept;

        private struct ReachPose
        {
            public float Weight;
            public Vector3 Point;
            public float Bend;
            public float Twist;
            public Vector3 Elbow;
        }

        /// <summary>The weight the arm was last posed with (a reach taking over another starts where that one was).</summary>
        public float PosedWeight => IsReaching ? _posed.Weight : 0f;

        /// <summary>True while a reach is playing (client presentation).</summary>
        public bool IsReaching => _active && (Time.time - _start < _duration || _kept > 0f);

        /// <summary>The reach's weight now: 0 at rest, 1 with the hand at the target.</summary>
        public float Weight => _active ? Mathf.Max(WeightAt((Time.time - _start) / _duration), Mathf.SmoothStep(0f, 1f, _kept)) : 0f;

        /// <summary>The point being reached for (a storage spot moves with the body).</summary>
        public Vector3 Target => _spot.HasValue ? SpotPoint(_spot.Value, _rightHand) : _point;

        /// <summary>The storage spot on the body being reached for, if the reach is to one.</summary>
        public StorageSpot? Spot => _active ? _spot : null;

        /// <summary>How many reaches this has started: whoever guides one (<see cref="Guide"/>) stops when another takes its place.</summary>
        internal int Started { get; private set; }

        /// <summary>The body was posed for the reach this frame.</summary>
        internal event System.Action Posed;

        /// <summary>True when the reach is with the right hand.</summary>
        public bool ReachesWithRightHand => _rightHand;

        private void Awake()
        {
            _animator = GetComponent<Animator>();
            if (_animator == null || !_animator.isHuman)
            {
                return;
            }

            _hips = _animator.GetBoneTransform(HumanBodyBones.Hips);
            _spine = _animator.GetBoneTransform(HumanBodyBones.Spine);
            _chest = _animator.GetBoneTransform(HumanBodyBones.Chest);
            _thighLeft = _animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            _thighRight = _animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            _armLeft = Arm(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand);
            _armRight = Arm(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand);
            _armature = TryGetComponent(out HumanoidRigReferences rig) ? rig.ArmatureRoot : null;
            _lunge = new ReachLunge(_animator);
        }

        /// <summary>
        /// Reaches for <paramref name="point"/> with one hand, arriving after <paramref name="arriveSeconds"/> (the
        /// interaction's contact time) and coming back after. A new reach replaces one already playing. Nothing
        /// plays when the body is not on its feet or a full-body interaction (kneel, wall work) has it. True when
        /// the reach plays.
        /// </summary>
        public bool Reach(Vector3 point, bool rightHand, float arriveSeconds)
        {
            if (_animator == null || !_animator.isHuman || !_animator.enabled)
            {
                return false;
            }

            if (TryGetComponent(out Ragdoll ragdoll) && ragdoll.Presentation != BodyPresentationState.Locomotion)
            {
                return false;
            }

            if (TryGetComponent(out AnimationOrchestrator orchestrator) && orchestrator.IsFullBodyInteractionPlaying)
            {
                return false;
            }

            bool takesOver = IsReaching && rightHand == _rightHand && _posed.Weight > 0.001f;
            _from = _posed;
            _handOverStart = Time.time;
            _handOverSeconds = takesOver ? Mathf.Min(HandOverSeconds, arriveSeconds) : 0f;
            _point = point;
            _spot = null;
            Begin(rightHand, arriveSeconds);
            return true;
        }

        /// <summary>
        /// Reaches for a storage spot on the body (<see cref="BodyStorageSpots"/>), which the hand follows as the body walks
        /// and leans, arriving after <paramref name="arriveSeconds"/>. Same rules as <see cref="Reach"/>.
        /// </summary>
        public bool ReachForStorage(StorageSpot spot, bool rightHand, float arriveSeconds)
        {
            if (!Reach(transform.position, rightHand, arriveSeconds))
            {
                return false;
            }

            _spot = spot;
            return true;
        }

        /// <summary>
        /// Every frame of a reach out into the world, by whoever has it do more than touch its spot: where the hand goes now, whether it
        /// stays there, and how much further than for a pickup the hips give to it (<see cref="ReachLunge"/>).
        /// </summary>
        internal void Guide(Vector3 point, bool stays, float give)
        {
            _point = point;
            _stays = stays;
            _give = give;
        }

        private void Begin(bool rightHand, float arriveSeconds)
        {
            Started++;
            _stays = false;
            _give = 1f;
            _kept = 0f;
            _rightHand = rightHand;
            _start = Time.time;
            _duration = Mathf.Max(0.2f, arriveSeconds / Peak);
            _active = true;
        }

        private Vector3 SpotPoint(StorageSpot spot, bool rightHand)
        {
            HumanBodyBones anchorBone = spot == StorageSpot.OtherHand
                ? (rightHand ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand)
                : BodyStorageSpots.Of(spot).Anchor;
            Transform anchor = _animator != null ? _animator.GetBoneTransform(anchorBone) : null;
            float scale = _armature != null ? _armature.lossyScale.y : 1f;
            return BodyStorageSpots.Point(spot, anchor != null ? anchor.position : transform.position + Vector3.up, transform.rotation, rightHand, scale);
        }

        /// <summary>
        /// The reach for an interaction playing <paramref name="clip"/> (a pickup or put-down,
        /// <see cref="InteractionAnimation.UsesReachIk"/>): the hand arrives at the clip's contact time, when the server
        /// runs the effect.
        /// </summary>
        public bool ReachFor(int clip, Vector3 point, bool rightHand)
        {
            if (clip == InteractionAnimation.IntoThigh)
            {
                return ReachForStorage(StorageSpot.Thigh, rightHand, InteractionAnimation.ContactSeconds(clip));
            }

            if (PlaysClipInstead != null && PlaysClipInstead(clip, point))
            {
                // The body plays its own clip for this reach (the procedural body's saved action clip), its hand pulled onto the point.
                return true;
            }

            float arrive = InteractionAnimation.ContactSeconds(clip);
            return Reach(point, rightHand, arrive > 0f ? arrive : DefaultArriveSeconds);
        }

        /// <summary>
        /// Set by the procedural body: starts its own clip for a reach (a shove, a pickup) and returns true, or returns false for this
        /// reach to run.
        /// </summary>
        internal System.Func<int, Vector3, bool> PlaysClipInstead { get; set; }

        /// <summary>Seconds until the hand gets there when a reach's clip has no contact frame.</summary>
        private const float DefaultArriveSeconds = 0.25f;

        /// <summary>Stops a reach at once (knocked down, ragdolled).</summary>
        public void Cancel() => _active = false;

        /// <summary>Out fast, a beat at the target, back slower.</summary>
        public static float WeightAt(float t)
        {
            if (t <= 0f || t >= 1f)
            {
                return 0f;
            }

            if (t < Peak)
            {
                float u = t / Peak;
                return 1f - ((1f - u) * (1f - u));
            }

            float d = (t - Peak) / (1f - Peak);
            return d < HoldShare ? 1f : 1f - Mathf.SmoothStep(0f, 1f, (d - HoldShare) / (1f - HoldShare));
        }

        private Transform[] Arm(HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones hand)
        {
            Transform[] arm = { _animator.GetBoneTransform(upper), _animator.GetBoneTransform(lower), _animator.GetBoneTransform(hand) };
            return arm[0] != null && arm[1] != null && arm[2] != null ? arm : null;
        }

        private void LateUpdate()
        {
            using Unity.Profiling.ProfilerMarker.AutoScope profiled = ProceduralProfiling.Overlays.Auto();
            if (!_active)
            {
                return;
            }

            // Kept on its point, the reach waits where it is on its clock.
            bool keeps = _stays && Time.time - _start >= _duration * Peak;
            _start += keeps ? Time.deltaTime : 0f;
            _kept = Mathf.MoveTowards(_kept, keeps ? 1f : 0f, Time.deltaTime / KeepSeconds);
            if (!IsReaching || _animator == null || !_animator.enabled)
            {
                _active = false;
                return;
            }

            float taken = _handOverSeconds > 0f ? Mathf.SmoothStep(0f, 1f, (Time.time - _handOverStart) / _handOverSeconds) : 1f;
            float w = Mathf.Lerp(_from.Weight, Weight, taken);
            Transform[] arm = _rightHand ? _armRight : _armLeft;
            if (w <= 0.001f || arm == null)
            {
                return;
            }

            Vector3 body = transform.position;
            BodyStorageSpots.Spot storage = _spot.HasValue ? BodyStorageSpots.Of(_spot.Value) : default;
            Vector3 flat = _spot.HasValue ? transform.forward : _point - body;
            flat.y = 0f;
            Vector3 forward = flat.sqrMagnitude > 0.01f ? flat.normalized : transform.forward;
            Vector3 right = Vector3.Cross(Vector3.up, forward);

            // How low the target is: 0 at table height, 1 at the floor. The body folds at the waist, and the legs follow.
            // Reaching into its own storage, the body barely moves: each spot says how far it bends and turns.
            float hipHeight = _hips != null ? _hips.position.y : body.y + 0.95f;
            float low = Mathf.Clamp01((hipHeight - _point.y) / LowReachDepth);
            float bend = Mathf.Lerp(_from.Bend, (_spot.HasValue ? storage.Bend : _tableBend + (_floorBend * low)) * w, taken);
            float twist = Mathf.Lerp(_from.Twist,
                (_spot.HasValue ? storage.Twist : _twist * WorldTwist) * w * (_rightHand ? 1f : -1f), taken);
            if (!_spot.HasValue)
            {
                _lunge.RememberFeet();
            }

            if (_hips != null && _thighLeft != null && _thighRight != null)
            {
                // Tip the pelvis forward at the hip joints, then put the thighs back where they were.
                Quaternion tip = Quaternion.AngleAxis(bend * _pelvisShare, right);
                Quaternion thighLeft = _thighLeft.rotation;
                Quaternion thighRight = _thighRight.rotation;
                _hips.rotation = tip * _hips.rotation;
                _thighLeft.rotation = thighLeft;
                _thighRight.rotation = thighRight;
            }

            float upperShare = (1f - _pelvisShare) * 0.5f;
            // The human avatar maps no chest bone: reaching out into the world, the spine takes the chest's share too.
            // The storage spots were set with the spine's own share, and keep it.
            float spineParts = _chest == null && !_spot.HasValue ? 2f : 1f;
            Quaternion spineBend = Quaternion.AngleAxis(bend * upperShare * spineParts, right)
                * Quaternion.AngleAxis(-twist * 0.5f * spineParts, Vector3.up);
            if (_spine != null)
            {
                _spine.rotation = spineBend * _spine.rotation;
            }

            if (_chest != null)
            {
                _chest.rotation = spineBend * _chest.rotation;
            }

            // Then the arm: two-bone IK toward the (reachable part of the) target, blended in, elbow out and down, or the
            // way the storage spot says (over the shoulder, the elbow goes up).
            float side = _rightHand ? 1f : -1f;
            Vector3 point = taken < 1f ? Vector3.Lerp(transform.TransformPoint(_from.Point), Target, taken) : Target;
            if (!_spot.HasValue)
            {
                _lunge.Apply(transform, arm[0], arm[1], arm[2], point, low, w, _give);
            }

            Vector3 target = Vector3.Lerp(arm[2].position, point, w);
            if (_spot.HasValue)
            {
                // A spot can point the elbow far from where it is: land the hand in the arm's own bend, then turn the elbow
                // round the line to the hand, which keeps the hand there.
                TwoBone(arm[0], arm[1], arm[2], target, arm[1].position - arm[0].position);
                Vector3 elbow = storage.Elbow;
                elbow.x *= side;
                TurnElbow(arm[0], arm[1], arm[2], transform.rotation * elbow, w);
            }
            else
            {
                Vector3 elbowOut = (-Vector3.up * 0.3f) + (right * (side * 0.4f));
                TwoBone(arm[0], arm[1], arm[2], target, arm[1].position - arm[0].position + (elbowOut * 0.2f));
            }

            if (taken < 1f)
            {
                TurnElbow(arm[0], arm[1], arm[2], transform.rotation * _from.Elbow, 1f - taken);
            }

            _posed = new ReachPose
            {
                Weight = w,
                Point = transform.InverseTransformPoint(point),
                Bend = bend,
                Twist = twist,
                Elbow = Quaternion.Inverse(transform.rotation) * (arm[1].position - arm[0].position),
            };
            Posed?.Invoke();
        }

        /// <summary>
        /// Swivels the arm about the line from shoulder to hand until the elbow points toward <paramref name="toward"/>, by
        /// <paramref name="weight"/> of the way. The hand stays where it is.
        /// </summary>
        internal static void TurnElbow(Transform upper, Transform lower, Transform end, Vector3 toward, float weight)
        {
            Vector3 line = (end.position - upper.position).normalized;
            Vector3 elbow = Vector3.ProjectOnPlane(lower.position - upper.position, line);
            Vector3 wanted = Vector3.ProjectOnPlane(toward, line);
            if (elbow.sqrMagnitude > 1e-6f && wanted.sqrMagnitude > 1e-6f)
            {
                upper.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(elbow, wanted, line) * weight, line) * upper.rotation;
            }
        }

        /// <summary>Analytic two-bone IK (bend kept in the plane of the pole), rotating the bones in world space.</summary>
        public static void TwoBone(Transform upper, Transform lower, Transform end, Vector3 target, Vector3 pole)
        {
            Vector3 a = upper.position;
            Vector3 b = lower.position;
            Vector3 c = end.position;
            float lab = (b - a).magnitude;
            float lcb = (c - b).magnitude;
            if (lab < 1e-4f || lcb < 1e-4f)
            {
                return;
            }

            float lat = Mathf.Clamp((target - a).magnitude, 0.01f, lab + lcb - 0.001f);
            float acab0 = Angle(c - a, b - a);
            float babc0 = Angle(a - b, c - b);
            float acab1 = Mathf.Acos(Mathf.Clamp(((lcb * lcb) - (lab * lab) - (lat * lat)) / (-2f * lab * lat), -1f, 1f));
            float babc1 = Mathf.Acos(Mathf.Clamp(((lat * lat) - (lab * lab) - (lcb * lcb)) / (-2f * lab * lcb), -1f, 1f));
            Vector3 axis = Vector3.Cross(c - a, pole);
            if (axis.sqrMagnitude < 1e-8f)
            {
                axis = Vector3.Cross(c - a, Vector3.down);
            }

            axis.Normalize();

            // Set the elbow's angle for the distance, then swing the whole arm onto the target.
            upper.rotation = Quaternion.AngleAxis((acab1 - acab0) * Mathf.Rad2Deg, axis) * upper.rotation;
            lower.rotation = Quaternion.AngleAxis((babc1 - babc0) * Mathf.Rad2Deg, axis) * lower.rotation;
            upper.rotation = Quaternion.FromToRotation(end.position - a, target - a) * upper.rotation;
        }

        private static float Angle(Vector3 u, Vector3 v) =>
            Mathf.Acos(Mathf.Clamp(Vector3.Dot(u.normalized, v.normalized), -1f, 1f));
    }
}
