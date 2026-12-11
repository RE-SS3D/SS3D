using UnityEngine;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// Clients: plays a creature's state on its model. An animated model (the owner's carp) needs an Animator with three
    /// parameters: float <c>Speed</c> (m/s), trigger <c>Bite</c>, bool <c>Dead</c>. Without an Animator, the placeholder's
    /// <see cref="ProceduralSwim"/> moves the model instead. Swapping the model needs no code change.
    /// </summary>
    public sealed class NpcAnimationDriver : MonoBehaviour
    {
        private static readonly int SpeedId = Animator.StringToHash("Speed");
        private static readonly int BiteId = Animator.StringToHash("Bite");
        private static readonly int DeadId = Animator.StringToHash("Dead");

        [SerializeField]
        [Tooltip("The model's Animator; leave empty for the procedural placeholder.")]
        private Animator _animator;

        [SerializeField]
        private ProceduralSwim _procedural;

        private NpcActor _actor;
        private NpcHealth _health;
        private Vector3 _lastPosition;
        private float _speed;

        private void Awake()
        {
            _actor = GetComponentInParent<NpcActor>();
            _health = GetComponentInParent<NpcHealth>();
            _lastPosition = transform.position;
        }

        private void OnEnable()
        {
            _actor.BiteStarted += HandleBite;
            _health.Died += HandleDied;
        }

        private void OnDisable()
        {
            _actor.BiteStarted -= HandleBite;
            _health.Died -= HandleDied;
        }

        private void Update()
        {
            Vector3 position = transform.position;
            float frameSpeed = Time.deltaTime > 0f ? (position - _lastPosition).magnitude / Time.deltaTime : 0f;
            _lastPosition = position;
            _speed = Mathf.Lerp(_speed, frameSpeed, 1f - Mathf.Exp(-10f * Time.deltaTime));
            if (_animator != null)
            {
                _animator.SetFloat(SpeedId, _speed);
                _animator.SetBool(DeadId, _health.IsDead);
            }
            else if (_procedural != null)
            {
                _procedural.Tick(_speed, _health.IsDead, Time.deltaTime);
            }
        }

        private void HandleBite()
        {
            if (_animator != null)
            {
                _animator.SetTrigger(BiteId);
            }
            else if (_procedural != null)
            {
                _procedural.Lunge();
            }
        }

        private void HandleDied()
        {
            if (_animator != null)
            {
                _animator.SetBool(DeadId, true);
            }
        }
    }
}
