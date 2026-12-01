using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The procedural reach for picking things up and putting them down (Eiko's Space Station 3D Deluxe
    /// <c>HumanPoser</c>, ported). After animation, the body bends at the waist toward the spot (pelvis tipping at
    /// the hip joints, then spine and chest, more for a low target, legs and hips where they stand) and the arm
    /// reaches it with two-bone IK, then comes back. Presentation only: each peer plays it from the interaction
    /// RPC, and the server times the effect from <see cref="InteractionAnimation.ContactSeconds"/>, the moment
    /// this reach puts the hand there.
    /// </summary>
    [DefaultExecutionOrder(20)]
    public sealed class HumanoidReachIk : MonoBehaviour
    {
        /// <summary>Fraction of a reach spent going out; the hand is at the target here.</summary>
        public const float Peak = 0.42f;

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
        private bool _rightHand;
        private float _start;
        private float _duration;

        /// <summary>True while a reach is playing (client presentation).</summary>
        public bool IsReaching => _active && Time.time - _start < _duration;

        /// <summary>The reach's weight now: 0 at rest, 1 with the hand at the target.</summary>
        public float Weight => _active ? WeightAt((Time.time - _start) / _duration) : 0f;

        /// <summary>The point being reached for.</summary>
        public Vector3 Target => _point;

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

            _point = point;
            _rightHand = rightHand;
            _start = Time.time;
            _duration = Mathf.Max(0.2f, arriveSeconds / Peak);
            _active = true;
            return true;
        }

        /// <summary>
        /// The reach for an interaction playing <paramref name="clip"/> (a pickup or put-down,
        /// <see cref="InteractionAnimation.UsesReachIk"/>): the hand arrives at the clip's contact time, when the server
        /// runs the effect.
        /// </summary>
        public bool ReachFor(int clip, Vector3 point, bool rightHand)
        {
            float arrive = InteractionAnimation.ContactSeconds(clip);
            return Reach(point, rightHand, arrive > 0f ? arrive : DefaultArriveSeconds);
        }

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
            return d < 0.2f ? 1f : 1f - Mathf.SmoothStep(0f, 1f, (d - 0.2f) / 0.8f);
        }

        private Transform[] Arm(HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones hand)
        {
            Transform[] arm = { _animator.GetBoneTransform(upper), _animator.GetBoneTransform(lower), _animator.GetBoneTransform(hand) };
            return arm[0] != null && arm[1] != null && arm[2] != null ? arm : null;
        }

        private void LateUpdate()
        {
            if (!_active)
            {
                return;
            }

            if (Time.time - _start >= _duration || _animator == null || !_animator.enabled)
            {
                _active = false;
                return;
            }

            float w = Weight;
            Transform[] arm = _rightHand ? _armRight : _armLeft;
            if (w <= 0.001f || arm == null)
            {
                return;
            }

            Vector3 body = transform.position;
            Vector3 flat = _point - body;
            flat.y = 0f;
            Vector3 forward = flat.sqrMagnitude > 0.01f ? flat.normalized : transform.forward;
            Vector3 right = Vector3.Cross(Vector3.up, forward);

            // How low the target is: 0 at table height, 1 at the floor. The hips stay put; the body folds at the waist.
            float hipHeight = _hips != null ? _hips.position.y : body.y + 0.95f;
            float low = Mathf.Clamp01((hipHeight - _point.y) / LowReachDepth);
            float bend = (_tableBend + (_floorBend * low)) * w;
            float twist = _twist * w * (_rightHand ? 1f : -1f);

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
            Quaternion spineBend = Quaternion.AngleAxis(bend * upperShare, right) * Quaternion.AngleAxis(-twist * 0.5f, Vector3.up);
            if (_spine != null)
            {
                _spine.rotation = spineBend * _spine.rotation;
            }

            if (_chest != null)
            {
                _chest.rotation = spineBend * _chest.rotation;
            }

            // Then the arm: two-bone IK toward the (reachable part of the) target, blended in, elbow out and down.
            Vector3 elbowOut = (-Vector3.up * 0.3f) + (right * (_rightHand ? 0.4f : -0.4f));
            Vector3 pole = arm[1].position - arm[0].position + (elbowOut * 0.2f);
            Vector3 target = Vector3.Lerp(arm[2].position, _point, w);
            TwoBone(arm[0], arm[1], arm[2], target, pole);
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
