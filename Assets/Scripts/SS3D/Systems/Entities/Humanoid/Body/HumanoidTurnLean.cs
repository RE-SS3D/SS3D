using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Sells the motion (Eiko's Space Station 3D Deluxe <c>CharacterLean</c>, ported): the body banks into turns
    /// (from how sharply the path curves at the speed it is taken) and pitches into starts and back on stops, on
    /// a springy, slightly overshooting curve. Applied after animation as a rotation of the whole skeleton about
    /// the feet, so the Animator's next frame starts clean and a ragdoll never inherits it. Presentation only: each
    /// peer measures the body's own movement, so remote bodies lean too.
    /// </summary>
    [DefaultExecutionOrder(-20)]
    public sealed class HumanoidTurnLean : MonoBehaviour
    {
        [Header("Bank into turns")]
        [SerializeField]
        [Tooltip("Degrees of roll per m/s² of centripetal acceleration (speed × how fast the path curves).")]
        private float _turnBankPerAccel = 1.1f;

        [SerializeField]
        private float _maxTurnBank = 11f;

        [SerializeField]
        [Tooltip("Below this speed (m/s) there is no bank at all; it builds to full by twice this.")]
        private float _bankFromSpeed = 1.6f;

        [Header("Pitch into acceleration")]
        [SerializeField]
        [Tooltip("Degrees of pitch per m/s² of forward acceleration.")]
        private float _pitchPerAccel = 0.45f;

        [SerializeField]
        [Tooltip("Constant forward lean per m/s of speed.")]
        private float _pitchPerSpeed = 1.1f;

        [SerializeField]
        private float _maxLeanPitch = 10f;

        [Header("Spring")]
        [SerializeField]
        [Tooltip("Spring frequency in Hz; higher is stiffer.")]
        private float _frequency = 3.2f;

        [SerializeField]
        [Range(0.1f, 1.5f)]
        [Tooltip("Damping ratio; below 1 overshoots a little, which reads as weight.")]
        private float _springDamping = 0.8f;

        [SerializeField]
        [Tooltip("Smoothing of the measured acceleration (1/s).")]
        private float _accelSmoothing = 14f;

        /// <summary>A jump farther than this in one frame is a teleport, not movement.</summary>
        private const float TeleportDistance = 1.5f;

        private Animator _animator;
        private Transform _hips;
        private Ragdoll _ragdoll;
        private Vector3 _lastPosition;
        private Vector3 _velocity;
        private Vector3 _smoothedAccel;
        private float _lastHeading;
        private float _headingRate;
        private bool _hasHeading;
        private bool _hasPosition;
        private float _pitch;
        private float _pitchVelocity;
        private float _roll;
        private float _rollVelocity;

        /// <summary>Current forward lean (degrees, positive leans forward).</summary>
        public float Pitch => _pitch;

        /// <summary>Current bank (degrees, positive rolls toward the body's left).</summary>
        public float Roll => _roll;

        private void Awake()
        {
            _animator = GetComponent<Animator>();
            _ragdoll = GetComponent<Ragdoll>();
            _hips = _animator != null && _animator.isHuman ? _animator.GetBoneTransform(HumanBodyBones.Hips) : null;
        }

        private void OnEnable()
        {
            _hasPosition = false;
            _smoothedAccel = Vector3.zero;
            _pitch = _roll = _pitchVelocity = _rollVelocity = 0f;
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            Measure(dt);

            bool upright = _hips != null && _animator.enabled
                && (_ragdoll == null || _ragdoll.Presentation == BodyPresentationState.Locomotion);
            if (!upright)
            {
                // Lying down, floating or ragdolled: the spring settles, nothing is applied.
                _pitch = _roll = _pitchVelocity = _rollVelocity = 0f;
                return;
            }

            float step = Mathf.Min(dt, 1f / 20f);
            Vector3 flatVelocity = Vector3.ProjectOnPlane(_velocity, Vector3.up);
            float speed = flatVelocity.magnitude;
            Vector3 localAccel = transform.InverseTransformDirection(_smoothedAccel);
            float forwardSpeed = Vector3.Dot(flatVelocity, transform.forward);

            // Centripetal acceleration from the curve of the path: v × ω. Leaning into the turn rolls toward its
            // centre, so a fast, sharp turn leans hard and a gentle or slow one barely at all.
            float lateral = speed * _headingRate * Mathf.Deg2Rad;
            float speedFactor = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(_bankFromSpeed, _bankFromSpeed * 2f, speed));
            float targetRoll = Mathf.Clamp(-lateral * _turnBankPerAccel * speedFactor, -_maxTurnBank, _maxTurnBank);
            float targetPitch = Mathf.Clamp((localAccel.z * _pitchPerAccel) + (forwardSpeed * _pitchPerSpeed), -_maxLeanPitch, _maxLeanPitch);

            Spring(ref _roll, ref _rollVelocity, targetRoll, step);
            Spring(ref _pitch, ref _pitchVelocity, targetPitch, step);

            // Rotate the whole skeleton about the feet: the hips carry every other bone.
            Quaternion lean = transform.rotation * Quaternion.Euler(_pitch, 0f, _roll) * Quaternion.Inverse(transform.rotation);
            Vector3 pivot = transform.position;
            _hips.SetPositionAndRotation(pivot + (lean * (_hips.position - pivot)), lean * _hips.rotation);
        }

        /// <summary>Velocity, acceleration and how fast the path curves, from the body's own movement.</summary>
        private void Measure(float dt)
        {
            Vector3 position = transform.position;
            if (!_hasPosition || (position - _lastPosition).sqrMagnitude > TeleportDistance * TeleportDistance)
            {
                _lastPosition = position;
                _velocity = Vector3.zero;
                _hasPosition = true;
                _hasHeading = false;
                return;
            }

            Vector3 velocity = (position - _lastPosition) / dt;
            _lastPosition = position;
            Vector3 accel = Vector3.ProjectOnPlane((velocity - _velocity) / dt, Vector3.up);
            _velocity = Vector3.Lerp(_velocity, velocity, 1f - Mathf.Exp(-30f * dt));
            _smoothedAccel = Vector3.Lerp(_smoothedAccel, accel, 1f - Mathf.Exp(-_accelSmoothing * dt));

            // How fast the path itself curves (deg/s), not how fast the body spins to face somewhere: turning to face
            // an interaction while standing, or a tiny wobble at a walk, shouldn't throw a lean.
            Vector3 flat = Vector3.ProjectOnPlane(_velocity, Vector3.up);
            float rate = 0f;
            if (flat.sqrMagnitude > 0.25f)
            {
                float heading = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
                if (_hasHeading)
                {
                    rate = Mathf.DeltaAngle(_lastHeading, heading) / dt;
                }

                _lastHeading = heading;
                _hasHeading = true;
            }
            else
            {
                _hasHeading = false;
            }

            _headingRate = Mathf.Lerp(_headingRate, Mathf.Clamp(rate, -400f, 400f), 1f - Mathf.Exp(-8f * dt));
        }

        /// <summary>Semi-implicit damped spring, sub-stepped so it stays stable at low frame rates.</summary>
        private void Spring(ref float x, ref float v, float target, float dt)
        {
            float w = 2f * Mathf.PI * _frequency;
            int steps = Mathf.CeilToInt(dt / (1f / 120f));
            float h = dt / steps;
            for (int i = 0; i < steps; i++)
            {
                float a = (w * w * (target - x)) - (2f * _springDamping * w * v);
                v += a * h;
                x += v * h;
            }
        }
    }
}
