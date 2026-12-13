using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>Orbit camera for the viewer: follows a point, right mouse drag orbits, wheel zooms.</summary>
    public sealed class ViewerOrbitCamera : MonoBehaviour
    {
        [SerializeField] private float _yaw = 150f;
        [SerializeField] private float _pitch = 14f;
        [SerializeField] private float _distance = 6.5f;
        [SerializeField] private float _orbitSpeed = 0.25f;
        [SerializeField] private float _followSmoothing = 0.15f;

        private Vector3 _focus;
        private Vector3 _focusVelocity;
        private bool _hasFocus;

        /// <summary>World point the camera looks at; set every frame by the viewer.</summary>
        public Vector3 Target { get; set; }

        /// <summary>Says whether a pointer position (screen pixels) is over a panel, which takes the wheel; null when nothing is.</summary>
        public System.Func<Vector2, bool> IsPointerBlocked { get; set; }

        public float Yaw
        {
            get => _yaw;
            set => _yaw = value;
        }

        public float Pitch
        {
            get => _pitch;
            set => _pitch = Mathf.Clamp(value, -10f, 85f);
        }

        public float Distance
        {
            get => _distance;
            set => _distance = Mathf.Clamp(value, 0.4f, 30f);
        }

        private void LateUpdate()
        {
            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                if (mouse.rightButton.isPressed)
                {
                    Vector2 delta = mouse.delta.ReadValue();
                    _yaw += delta.x * _orbitSpeed;
                    Pitch = _pitch - (delta.y * _orbitSpeed);
                }

                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f && !(IsPointerBlocked != null && IsPointerBlocked(mouse.position.ReadValue())))
                {
                    Distance = _distance * (scroll > 0f ? 0.9f : 1.1f);
                }
            }

            if (!_hasFocus)
            {
                _focus = Target;
                _hasFocus = true;
            }

            // Unscaled: the camera keeps following and orbiting while the viewer is slowed or paused.
            _focus = Vector3.SmoothDamp(_focus, Target, ref _focusVelocity, _followSmoothing, Mathf.Infinity, Time.unscaledDeltaTime);
            Quaternion rotation = Quaternion.Euler(_pitch, _yaw, 0f);
            transform.SetPositionAndRotation(_focus - (rotation * Vector3.forward * _distance), rotation);
        }
    }
}
