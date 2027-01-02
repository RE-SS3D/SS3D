using SS3D.Core.Behaviours;
using UnityEngine;

namespace SS3D.Systems.Bots
{
    /// <summary>Every peer: a MULEbot's wheels roll as far as it drives, those on the inside of a turn less.</summary>
    public sealed class MuleLook : Actor
    {
        /// <summary>Further than this in a frame (m) it was put somewhere, not driven.</summary>
        private const float Jump = 0.5f;

        [SerializeField]
        private Transform[] _wheels = System.Array.Empty<Transform>();

        [SerializeField]
        private float _wheelRadius = 0.143f;

        private Quaternion[] _rest;
        private float[] _turned;
        private Vector3[] _was;

        private void Start()
        {
            _rest = System.Array.ConvertAll(_wheels, wheel => wheel.localRotation);
            _was = System.Array.ConvertAll(_wheels, wheel => wheel.position);
            _turned = new float[_wheels.Length];
        }

        private void LateUpdate()
        {
            for (int i = 0; i < _wheels.Length; i++)
            {
                Transform wheel = _wheels[i];
                float rolled = Vector3.Dot(wheel.position - _was[i], transform.forward);
                _was[i] = wheel.position;
                if (rolled == 0f || Mathf.Abs(rolled) > Jump)
                {
                    continue;
                }

                _turned[i] = Mathf.Repeat(_turned[i] + (rolled / _wheelRadius * Mathf.Rad2Deg), 360f);
                Quaternion axle = Quaternion.Inverse(wheel.parent.rotation) * Quaternion.AngleAxis(_turned[i], transform.right) * wheel.parent.rotation;
                wheel.localRotation = axle * _rest[i];
            }
        }
    }
}
