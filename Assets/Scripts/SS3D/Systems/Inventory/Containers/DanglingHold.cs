using UnityEngine;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// What hangs on this point (the PDA or ID card in the ID slot, on Human.prefab's <c>IDHold</c>) swings like something
    /// clipped to a belt: it lags as the body starts, stops or turns, knocks against the hip and settles hanging. A
    /// pendulum under the point turns the point, so the item keeps its own pose on it. Presentation only: each peer swings
    /// its own from where the point is, after the body is posed.
    /// </summary>
    [DefaultExecutionOrder(210)]
    public sealed class DanglingHold : MonoBehaviour
    {
        private const float StepSeconds = 1f / 120f;
        /// <summary>A longer frame swings as this long one, so a hitch doesn't fling the item.</summary>
        private const float LongestFrame = 0.1f;
        /// <summary>The point moved further than this in a frame: a teleport or spawn, and the item starts hanging.</summary>
        private const float JumpMetres = 1f;

        [Tooltip("Metres from the point down to the weight's middle: shorter swings quicker.")]
        [SerializeField] private float _length = 0.12f;

        [Tooltip("Pull downward, metres per second squared: less swings wider and slower.")]
        [SerializeField] private float _gravity = 9.81f;

        [Tooltip("How fast the swing dies, per second.")]
        [SerializeField] private float _damping = 4f;

        [Tooltip("How much the air holds it back while the body moves, per second: it trails behind a run.")]
        [SerializeField] private float _trail = 0.25f;

        [Tooltip("Furthest it swings from hanging, degrees.")]
        [SerializeField, Range(0f, 90f)] private float _maxSwing = 45f;

        [Tooltip("Furthest it swings in toward the body, degrees.")]
        [SerializeField, Range(0f, 45f)] private float _maxInward = 3f;

        [Tooltip("Share of the speed into the body that bounces back off it.")]
        [SerializeField, Range(0f, 1f)] private float _bounce = 0.3f;

        [Tooltip("Away from the body, in the parent bone's space.")]
        [SerializeField] private Vector3 _outward = Vector3.right;

        [Tooltip("Down while the body stands, in the parent bone's space.")]
        [SerializeField] private Vector3 _down = Vector3.down;

        private Quaternion _rest;
        private Vector3 _point;
        private Vector3 _weight;
        private Vector3 _velocity;
        private bool _swinging;

        private void Awake() => _rest = transform.localRotation;

        private void OnDisable() => Rest();

        private void LateUpdate() => Swing(Time.deltaTime);

        /// <summary>One frame of the swing; internal so the EditMode tests can step it.</summary>
        internal void Swing(float deltaTime)
        {
            Transform body = transform.parent;
            if (body == null || transform.childCount == 0)
            {
                Rest();
                return;
            }

            Vector3 point = transform.position;
            Vector3 down = body.TransformDirection(_down).normalized;
            if (!_swinging || (point - _point).sqrMagnitude > JumpMetres * JumpMetres)
            {
                _swinging = true;
                _point = point;
                _weight = point + (down * _length);
                _velocity = Vector3.zero;
            }

            float seconds = Mathf.Min(deltaTime, LongestFrame);
            if (seconds > 0f)
            {
                int steps = Mathf.CeilToInt(seconds / StepSeconds);
                float step = seconds / steps;
                Vector3 moved = (point - _point) / steps;
                Vector3 outward = body.TransformDirection(_outward).normalized;
                for (int i = 1; i <= steps; i++)
                {
                    Advance(_point + (moved * i), moved / step, down, outward, step);
                }

                _point = point;
            }

            transform.rotation = Quaternion.FromToRotation(down, _weight - point) * (body.rotation * _rest);
        }

        /// <summary>One step of the pendulum under <paramref name="point"/>, which moves at <paramref name="pointVelocity"/>.</summary>
        private void Advance(Vector3 point, Vector3 pointVelocity, Vector3 down, Vector3 outward, float step)
        {
            // The swing about the point dies; the air also holds back the whole.
            _velocity = pointVelocity + ((_velocity - pointVelocity) * Mathf.Exp(-_damping * step));
            _velocity *= Mathf.Exp(-_trail * step);
            _velocity.y -= _gravity * step;
            float inSpeed = Vector3.Dot(_velocity - pointVelocity, outward);

            Vector3 direction = (_weight + (_velocity * step) - point).normalized;
            float inward = Vector3.Dot(direction, outward) + Mathf.Sin(_maxInward * Mathf.Deg2Rad);
            bool hit = inward < 0f;
            if (hit)
            {
                direction = (direction - (outward * inward)).normalized;
            }

            direction = Vector3.RotateTowards(down, direction, _maxSwing * Mathf.Deg2Rad, 0f);
            Vector3 weight = point + (direction * _length);
            _velocity = (weight - _weight) / step;
            _weight = weight;
            if (hit && inSpeed < 0f)
            {
                _velocity += outward * ((-inSpeed * _bounce) - Vector3.Dot(_velocity - pointVelocity, outward));
            }
        }

        private void Rest()
        {
            if (!_swinging)
            {
                return;
            }

            _swinging = false;
            transform.localRotation = _rest;
        }
    }
}
