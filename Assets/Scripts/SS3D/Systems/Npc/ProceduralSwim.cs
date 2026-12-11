using UnityEngine;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// The placeholder carp's whole animation, driven by <see cref="NpcAnimationDriver"/>: the body sways side to side
    /// faster the faster it swims, lunges forward on a bite, and rolls belly-up when it dies. Moves only its own
    /// transform (the visual child), never the networked root.
    /// </summary>
    public sealed class ProceduralSwim : MonoBehaviour
    {
        [SerializeField]
        private float _swayDegrees = 12f;

        [SerializeField]
        private float _idleFrequency = 1.5f;

        [SerializeField]
        private float _frequencyPerSpeed = 1.2f;

        [SerializeField]
        private float _lungeDistance = 0.35f;

        [SerializeField]
        private float _lungeSeconds = 0.3f;

        private Vector3 _restPosition;
        private Quaternion _restRotation;
        private float _phase;
        private float _lungeTime = float.PositiveInfinity;
        private float _roll;

        private void Awake()
        {
            _restPosition = transform.localPosition;
            _restRotation = transform.localRotation;
        }

        public void Lunge() => _lungeTime = 0f;

        public void Tick(float speed, bool dead, float deltaTime)
        {
            if (dead)
            {
                _roll = Mathf.MoveTowards(_roll, 180f, 360f * deltaTime);
                transform.localRotation = _restRotation * Quaternion.Euler(0f, 0f, _roll);
                transform.localPosition = _restPosition;
                return;
            }

            _phase += deltaTime * (_idleFrequency + (speed * _frequencyPerSpeed)) * Mathf.PI * 2f;
            float sway = Mathf.Sin(_phase) * _swayDegrees;

            float lunge = 0f;
            if (_lungeTime < _lungeSeconds)
            {
                _lungeTime += deltaTime;
                lunge = Mathf.Sin(Mathf.Clamp01(_lungeTime / _lungeSeconds) * Mathf.PI) * _lungeDistance;
            }

            transform.localRotation = _restRotation * Quaternion.Euler(0f, sway, 0f);
            transform.localPosition = _restPosition + (Vector3.forward * lunge);
        }
    }
}
