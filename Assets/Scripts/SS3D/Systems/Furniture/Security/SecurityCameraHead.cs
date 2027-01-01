using SS3D.Core;
using SS3D.Systems.Comms;
using UnityEngine;

namespace SS3D.Systems.Furniture.Security
{
    /// <summary>
    /// The part of a <see cref="SecurityCamera"/> that turns on its bracket: slowly from side to side, and to whoever the
    /// station AI speaks to through it. Only for the eye: what it sees doesn't depend on it. A few sines in place of an
    /// Animator, and only while this screen shows it and the camera works.
    /// </summary>
    [RequireComponent(typeof(Renderer))]
    public sealed class SecurityCameraHead : MonoBehaviour, IDeviceMouth
    {
        /// <summary>Degrees it looks down into the room.</summary>
        public const float Tilt = 18f;

        private const float SweepDegrees = 35f;
        private const float SweepSeconds = 16f;
        private const float FurthestTurn = 60f;
        private const float TurnSpeed = 3f;

        [SerializeField] private SecurityCamera _camera;

        /// <summary>Its rotation under the arm, which hangs it upside down; <paramref name="yaw"/> is degrees to the camera's right.</summary>
        public static Quaternion Aim(float yaw) => Quaternion.Euler(-Tilt, -yaw, 0f);

        private float _phase;
        private float _yaw;
        private Vector3? _toward;

        public Vector3 Mouth => _camera.Mouth;

        private void Awake()
        {
            Vector3 position = transform.position;
            // Cameras side by side don't turn as one.
            _phase = Mathf.Repeat((position.x * 0.37f) + (position.z * 0.61f), 1f);
            enabled = false;
            SceneRegistry<IDeviceMouth>.Register(this);
        }

        private void OnDestroy() => SceneRegistry<IDeviceMouth>.Unregister(this);

        private void OnBecameVisible() => enabled = true;

        private void OnBecameInvisible() => enabled = false;

        public void BeginSpeaking(Vector3? toward) => _toward = toward;

        public void EndSpeaking() => _toward = null;

        private void Update()
        {
            if (!_camera.IsWorking) return;
            float wanted;
            if (_toward is { } person)
            {
                Vector3 way = _camera.transform.InverseTransformPoint(person);
                wanted = Mathf.Clamp(Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg, -FurthestTurn, FurthestTurn);
            }
            else
            {
                // Flattened at the ends: it waits there before it turns back.
                float wave = Mathf.Sin(((Time.time / SweepSeconds) + _phase) * 2f * Mathf.PI);
                wanted = Mathf.Clamp(wave * 1.4f, -1f, 1f) * SweepDegrees;
            }

            float yaw = Mathf.Lerp(_yaw, wanted, 1f - Mathf.Exp(-TurnSpeed * Time.deltaTime));
            if (Mathf.Abs(yaw - _yaw) < 0.01f) return;
            _yaw = yaw;
            transform.localRotation = Aim(yaw);
        }
    }
}
