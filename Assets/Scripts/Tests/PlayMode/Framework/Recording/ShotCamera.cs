#if UNITY_EDITOR
using SS3D.Systems.Screens;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.Recording
{
    /// <summary>
    /// Holds the player's camera at a <see cref="Shot"/> of the filmed body. It runs after <c>CameraFollow</c>, which stays on
    /// (switching it off drops the gameplay input), and overrides where that put the camera.
    /// </summary>
    [DefaultExecutionOrder(10000)]
    public sealed class ShotCamera : MonoBehaviour
    {
        private const float FieldOfView = 50f;
        private const float FocusHeight = 0.85f;
        // Over the camera's side of the body, so its face to the camera is lit: a room's middle is too dark to judge a pose in.
        private const float LightHeight = 2.7f;
        private const float LightTowardCamera = 1.3f;
        private const float LightIntensity = 5f;
        private const float LightRange = 8f;

        // On the zoom wheel's scale, 3 to 15.
        private const float GameViewZoom = 5f;

        private Camera _camera;
        private Light _light;
        private float _gameFieldOfView;
        private Shot _shot;
        private Transform _subject;
        private float _sceneYaw;

        /// <summary>Films <paramref name="subject"/>, in a scene that faces <paramref name="sceneForward"/>.</summary>
        public void Film(Shot shot, Transform subject, Vector3 sceneForward, bool studioLight)
        {
            _light.enabled = studioLight;
            _shot = shot;
            _subject = subject;
            _sceneYaw = Quaternion.LookRotation(sceneForward).eulerAngles.y;
            _camera.fieldOfView = shot.IsGameView ? _gameFieldOfView : FieldOfView;
        }

        private void Awake()
        {
            _camera = GetComponent<Camera>();
            _gameFieldOfView = _camera.fieldOfView;
            SerializedObject follow = new(GetComponent<CameraFollow>());
            follow.FindProperty("_cameraDistance").floatValue = GameViewZoom;
            follow.ApplyModifiedPropertiesWithoutUndo();
            _light = new GameObject("Studio light").AddComponent<Light>();
            _light.type = LightType.Point;
            _light.range = LightRange;
            _light.intensity = LightIntensity;
            _light.enabled = false;
        }

        private void OnDestroy()
        {
            if (_camera != null)
            {
                _camera.fieldOfView = _gameFieldOfView;
            }
        }

        private void LateUpdate()
        {
            if (_subject == null)
            {
                return;
            }

            Vector3 ahead = Quaternion.Euler(0f, _sceneYaw, 0f) * Vector3.forward;
            Vector3 focus = _subject.position + (Vector3.up * FocusHeight) + (ahead * _shot.Ahead);
            Vector3 side = Quaternion.Euler(0f, _sceneYaw + _shot.Yaw, 0f) * Vector3.forward;
            _light.transform.position = _subject.position + (Vector3.up * LightHeight) + (side * LightTowardCamera);
            if (_shot.IsGameView)
            {
                return;
            }

            Vector3 away = Quaternion.Euler(-_shot.Pitch, _sceneYaw + _shot.Yaw, 0f) * Vector3.forward;
            transform.position = focus + (away * _shot.Distance);
            transform.LookAt(focus);
        }
    }
}
#endif
