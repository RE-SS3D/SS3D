using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// Squash and stretch on an item's visual child when it's stepped on: flattened against the floor, spread out, then a
    /// springy wobble back to shape. Squashes along whichever of the visual's axes points up now, with the bottom held on
    /// the floor, so it reads the same however the item landed. Presentation only: the root and its collider never change.
    /// </summary>
    public sealed class SquishVisual : MonoBehaviour
    {
        [SerializeField] private Transform _visual;

        /// <summary>How flat a step leaves it (0 = untouched, 1 = paper), for a step and for a slip.</summary>
        [SerializeField] private float _stepAmount = 0.45f;
        [SerializeField] private float _slipAmount = 0.7f;

        /// <summary>The wobble: how fast it dies away (1/s), its frequency (rad/s) and how long it plays (s).</summary>
        [SerializeField] private float _damping = 6f;
        [SerializeField] private float _frequency = 22f;
        [SerializeField] private float _duration = 0.9f;

        private Vector3 _restScale = Vector3.one;
        private Vector3 _restPosition;
        private Bounds _bounds;
        private bool _hasBounds;
        private float _elapsed;
        private float _amount;
        private float _wobble;
        private int _axis = 1;
        private float _bottom;

        private void Awake()
        {
            if (_visual == null)
            {
                enabled = false;
                return;
            }

            _restScale = _visual.localScale;
            _restPosition = _visual.localPosition;
            if (_visual.TryGetComponent(out MeshFilter filter) && filter.sharedMesh != null)
            {
                _bounds = filter.sharedMesh.bounds;
                _hasBounds = true;
            }

            enabled = false;
        }

        /// <summary>Starts a squish; <paramref name="hard"/> for a slip.</summary>
        public void Play(bool hard)
        {
            if (_visual == null)
            {
                return;
            }

            // Which local axis points down now, and where the mesh's bottom sits on it.
            Vector3 down = _visual.InverseTransformDirection(Vector3.down);
            _axis = Mathf.Abs(down.x) > Mathf.Abs(down.y) ? (Mathf.Abs(down.x) > Mathf.Abs(down.z) ? 0 : 2) : (Mathf.Abs(down.y) > Mathf.Abs(down.z) ? 1 : 2);
            _bottom = _hasBounds ? (down[_axis] > 0f ? _bounds.max[_axis] : _bounds.min[_axis]) : 0f;
            // A little different every time: how flat it goes and how fast it wobbles back.
            _amount = (hard ? _slipAmount : _stepAmount) * Random.Range(0.85f, 1.15f);
            _wobble = _frequency * Random.Range(0.8f, 1.2f);
            _elapsed = 0f;
            enabled = true;
        }

        private void Update()
        {
            _elapsed += Time.deltaTime;
            if (_elapsed >= _duration)
            {
                _visual.localScale = _restScale;
                _visual.localPosition = _restPosition;
                enabled = false;
                return;
            }

            float squash = Squash(_elapsed, _amount, _damping, _wobble);
            // Keep the volume: what flattens on one axis spreads on the other two.
            float spread = 1f / Mathf.Sqrt(squash);
            Vector3 scale = new(spread, spread, spread);
            scale[_axis] = squash;
            _visual.localScale = Vector3.Scale(_restScale, scale);
            // Hold the bottom on the floor: scaling about the origin moved it by bottom * (1 - squash).
            Vector3 offset = Vector3.zero;
            offset[_axis] = _bottom * _restScale[_axis] * (1f - squash);
            _visual.localPosition = _restPosition + _visual.localRotation * offset;
        }

        /// <summary>The scale along the squashed axis at <paramref name="t"/> seconds: a damped spring released from 1 - amount.</summary>
        public static float Squash(float t, float amount, float damping, float frequency)
        {
            return Mathf.Max(0.05f, 1f - amount * Mathf.Exp(-damping * t) * Mathf.Cos(frequency * t));
        }
    }
}
