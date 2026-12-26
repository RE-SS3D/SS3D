using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// The brush of a floor buffer turns while the <see cref="Janicart"/> it is in moves, ridden or dragged, and runs down once
    /// it stands. Each peer turns its own from the cart it sees.
    /// </summary>
    public sealed class BufferBrush : MonoBehaviour
    {
        /// <summary>Degrees a second at full speed.</summary>
        public const float FullSpeed = 540f;

        /// <summary>How quickly it takes up speed and loses it, per second.</summary>
        private const float Ease = 4f;

        /// <summary>Slower than this (m/s) the cart stands; faster it was put elsewhere.</summary>
        private const float Standing = 0.1f;
        private const float Placed = 20f;

        [SerializeField]
        private Transform _brush;

        private Janicart _cart;
        private Vector3 _last;
        private float _speed;

        /// <summary>Its speed (degrees a second) <paramref name="seconds"/> later, on a cart going at <paramref name="cartSpeed"/> (m/s).</summary>
        public static float SpeedAfter(float speed, float cartSpeed, float seconds)
        {
            float wanted = cartSpeed is > Standing and < Placed ? FullSpeed : 0f;
            float next = Mathf.Lerp(speed, wanted, 1f - Mathf.Exp(-Ease * seconds));
            return wanted <= 0f && next < 1f ? 0f : next;
        }

        private void OnEnable() => FindCart();

        private void OnTransformParentChanged() => FindCart();

        private void FindCart()
        {
            _cart = GetComponentInParent<Janicart>();
            _last = _cart != null ? _cart.transform.position : default;
        }

        private void LateUpdate()
        {
            if ((_cart == null && _speed <= 0f) || _brush == null || Time.deltaTime <= 0f)
            {
                return;
            }

            float cartSpeed = 0f;
            if (_cart != null)
            {
                Vector3 at = _cart.transform.position;
                cartSpeed = Vector3.Distance(at, _last) / Time.deltaTime;
                _last = at;
            }

            _speed = SpeedAfter(_speed, cartSpeed, Time.deltaTime);
            _brush.Rotate(Vector3.up, _speed * Time.deltaTime, Space.Self);
        }
    }
}
