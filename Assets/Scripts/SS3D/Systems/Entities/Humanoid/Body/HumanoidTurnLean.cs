using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Sells the motion (Eiko's Space Station 3D Deluxe <c>CharacterLean</c>, ported): the body banks into turns
    /// (from how sharply the path curves at the speed it is taken) and leans with its speed, a little back when it
    /// brakes. The arithmetic is <see cref="TurnLeanModel"/>. Applied after animation as a rotation of the whole
    /// skeleton about the feet, so the Animator's next frame starts clean and a ragdoll never inherits it.
    /// Presentation only: each peer measures the body's own movement, so remote bodies lean too.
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

        [SerializeField]
        [Tooltip("Turning slower than this (deg/s) is going straight: movement jitter must not twitch the bank.")]
        private float _turnDeadZone = 25f;

        [Header("Lean with speed")]
        [SerializeField]
        [Tooltip("Degrees of pitch per m/s² of forward acceleration.")]
        private float _pitchPerAccel = 0.45f;

        [SerializeField]
        [Tooltip("Constant forward lean per m/s of speed.")]
        private float _pitchPerSpeed = 1.1f;

        [SerializeField]
        private float _maxLeanPitch = 10f;

        [SerializeField]
        [Tooltip("The most the body leans back when it brakes.")]
        private float _maxBrakePitch = 3f;

        [SerializeField]
        [Tooltip("How much of a stop's deceleration leans the body back (a run stops in under a tenth of a second).")]
        private float _brakePitchScale = 0.25f;

        [Header("Spring")]
        [SerializeField]
        [Tooltip("Spring frequency in Hz; higher is stiffer.")]
        private float _frequency = 3.2f;

        [SerializeField]
        [Range(0.1f, 1.5f)]
        [Tooltip("The bank's damping; below 1 it overshoots a little, which reads as weight.")]
        private float _rollDamping = 0.8f;

        [SerializeField]
        [Range(0.1f, 1.5f)]
        [Tooltip("The lean's damping; 1 settles a stop without rocking back past upright.")]
        private float _pitchDamping = 1f;

        private readonly TurnLeanModel _model = new();
        private Animator _animator;
        private Transform _hips;
        private Ragdoll _ragdoll;

        /// <summary>Current forward lean (degrees, positive leans forward).</summary>
        public float Pitch => _model.Pitch;

        /// <summary>Current bank (degrees, positive rolls toward the body's left).</summary>
        public float Roll => _model.Roll;

        private void Awake()
        {
            _animator = GetComponent<Animator>();
            _ragdoll = GetComponent<Ragdoll>();
            _hips = _animator != null && _animator.isHuman ? _animator.GetBoneTransform(HumanBodyBones.Hips) : null;
        }

        private void OnEnable() => _model.Reset();

        private void LateUpdate()
        {
            // A covering procedural body leans by itself; the next time this one shows, it starts upright.
            if (TryGetComponent(out ProceduralGameBody procedural) && procedural.HidesAnimatorPose)
            {
                _model.Reset();
                return;
            }

            Configure();
            _model.Step(transform.position, transform.forward, Time.deltaTime);

            bool upright = _hips != null && _animator.enabled
                && (_ragdoll == null || _ragdoll.Presentation == BodyPresentationState.Locomotion);
            if (!upright)
            {
                // Lying down or ragdolled: the lean settles at once and nothing is applied.
                _model.Settle();
                return;
            }

            // Rotate the whole skeleton about the feet: the hips carry every other bone.
            Quaternion lean = transform.rotation * Quaternion.Euler(_model.Pitch, 0f, _model.Roll) * Quaternion.Inverse(transform.rotation);
            Vector3 pivot = transform.position;
            _hips.SetPositionAndRotation(pivot + (lean * (_hips.position - pivot)), lean * _hips.rotation);
        }

        /// <summary>Copies the Inspector's tuning into the model (cheap, and live while tuning in play mode).</summary>
        private void Configure()
        {
            _model.TurnBankPerAccel = _turnBankPerAccel;
            _model.MaxTurnBank = _maxTurnBank;
            _model.BankFromSpeed = _bankFromSpeed;
            _model.TurnDeadZone = _turnDeadZone;
            _model.PitchPerAccel = _pitchPerAccel;
            _model.PitchPerSpeed = _pitchPerSpeed;
            _model.MaxLeanPitch = _maxLeanPitch;
            _model.MaxBrakePitch = _maxBrakePitch;
            _model.BrakePitchScale = _brakePitchScale;
            _model.Frequency = _frequency;
            _model.RollDamping = _rollDamping;
            _model.PitchDamping = _pitchDamping;
        }
    }
}
