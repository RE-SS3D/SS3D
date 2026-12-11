using UnityEngine;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// Clients: plays a creature's state on its model. The model's Animator has four parameters: float <c>Speed</c> (m/s),
    /// triggers <c>Bite</c> and <c>Hit</c>, bool <c>Dead</c>, and states called <c>Attack</c> and <c>Death</c>.
    /// It also draws the model gliding between the body's network ticks, leaning into its turns.
    /// </summary>
    public sealed class NpcAnimationDriver : MonoBehaviour
    {
        private static readonly int SpeedId = Animator.StringToHash("Speed");
        private static readonly int BiteId = Animator.StringToHash("Bite");
        private static readonly int HitId = Animator.StringToHash("Hit");
        private static readonly int DeadId = Animator.StringToHash("Dead");
        private static readonly int AttackState = Animator.StringToHash("Attack");
        private static readonly int DeathState = Animator.StringToHash("Death");

        /// <summary>How long the model takes to catch up with the body (s): longer than a 33 ms tick, too short to notice.</summary>
        private const float GlideSeconds = 0.06f;
        private const float TurnGlideSeconds = 0.12f;

        /// <summary>Further than this (m) is a teleport, not a glide.</summary>
        private const float SnapDistance = 2f;

        /// <summary>Degrees of lean per degree/s of turn, up to a limit.</summary>
        private const float LeanPerTurnSpeed = 0.1f;
        private const float MaxLean = 22f;
        private const float LeanSeconds = 0.15f;

        [SerializeField]
        private Animator _animator;

        private Transform _model;
        private Vector3 _modelOffset;
        private Vector3 _shownPosition;
        private Vector3 _shownVelocity;
        private Quaternion _shownRotation;
        private float _turnSpeed;
        private float _lean;

        private NpcActor _actor;
        private NpcHealth _health;
        private Vector3 _lastPosition;
        private float _speed;
        private bool _started;

        private void Awake()
        {
            _actor = GetComponentInParent<NpcActor>();
            _health = GetComponentInParent<NpcHealth>();
            _model = _animator.transform;
            _modelOffset = _model.localPosition;
        }

        private void OnEnable()
        {
            _actor.BiteStarted += HandleBite;
            _actor.Flinched += HandleFlinch;
            _lastPosition = transform.position;
            _started = false;
            SnapModel();
        }

        private void OnDisable()
        {
            _actor.BiteStarted -= HandleBite;
            _actor.Flinched -= HandleFlinch;
        }

        private void Update()
        {
            Vector3 position = transform.position;
            float frameSpeed = Time.deltaTime > 0f ? (position - _lastPosition).magnitude / Time.deltaTime : 0f;
            _lastPosition = position;
            _speed = Mathf.Lerp(_speed, frameSpeed, 1f - Mathf.Exp(-10f * Time.deltaTime));
            _animator.SetFloat(SpeedId, _speed);
            _animator.SetBool(DeadId, _health.IsDead);

            // A corpse someone walks up to or joins onto already lies still; only a death they saw plays out.
            if (!_started && _health.IsDead)
            {
                _animator.Play(DeathState, 0, 1f);
            }

            _started = true;
        }

        private void LateUpdate()
        {
            float deltaTime = Time.deltaTime;
            if (deltaTime <= 0f)
            {
                return;
            }

            if ((transform.position - _shownPosition).sqrMagnitude > SnapDistance * SnapDistance)
            {
                SnapModel();
                return;
            }

            _shownPosition = Vector3.SmoothDamp(_shownPosition, transform.position, ref _shownVelocity, GlideSeconds);
            float yaw = Mathf.SmoothDampAngle(_shownRotation.eulerAngles.y, transform.eulerAngles.y, ref _turnSpeed, TurnGlideSeconds);
            _shownRotation = Quaternion.Euler(0f, yaw, 0f);
            float wantedLean = _health.IsDead ? 0f : Mathf.Clamp(-_turnSpeed * LeanPerTurnSpeed, -MaxLean, MaxLean);
            _lean = Mathf.Lerp(_lean, wantedLean, 1f - Mathf.Exp(-deltaTime / LeanSeconds));
            _model.SetPositionAndRotation(_shownPosition + (_shownRotation * _modelOffset), _shownRotation * Quaternion.Euler(0f, 0f, _lean));
        }

        private void SnapModel()
        {
            _shownPosition = transform.position;
            _shownRotation = transform.rotation;
            _shownVelocity = Vector3.zero;
            _turnSpeed = 0f;
            _lean = 0f;
            _model.SetPositionAndRotation(_shownPosition + (_shownRotation * _modelOffset), _shownRotation);
        }

        private void HandleBite()
        {
            _animator.ResetTrigger(HitId);
            _animator.SetTrigger(BiteId);
        }

        private void HandleFlinch()
        {
            // The bite still lands, so its tell stays visible, and a flinch isn't saved up for after it.
            if (_animator.GetCurrentAnimatorStateInfo(0).shortNameHash != AttackState)
            {
                _animator.SetTrigger(HitId);
            }
        }
    }
}
