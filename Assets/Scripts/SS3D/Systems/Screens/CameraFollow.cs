using Coimbra.Services.Events;
using Coimbra.Services.PlayerLoopEvents;
using SS3D.Core.Behaviours;
using UnityEngine;
using System;
using System.Collections;
using SS3D.Core;
using SS3D.Systems.Inputs;
using UnityEngine.InputSystem;
using InputSubSystem = SS3D.Systems.Inputs.InputSubSystem;

namespace SS3D.Systems.Screens
{
    /// <summary>
    /// This handles the camera following the player when it is spawned.
    /// Also controls the rotation and zoom 
    /// </summary>
    public class CameraFollow : Actor
    {
        #region Fields
        /// <summary>
        /// The object to follow
        /// </summary>
        [Header("Camera Settings")]
        [SerializeField] private GameObject _target;
        /// <summary>
        /// total distance from the target
        /// </summary>
        [SerializeField] private float _cameraDistance = 3f;
        /// <summary>
        /// horizontal angle of the camera (around the z axis)
        /// </summary>
        [SerializeField] private float _horizontalAngle = 90f;
        /// <summary>
        /// angle above the player
        /// </summary>
        [SerializeField] private float _verticalAngle = 60f;
        /// <summary>
        /// Camera speed during transition
        /// </summary>
        private float _transitionSpeed;
        /// <summary>
        /// Becomes true at the begging of transition and false at the end
        /// </summary>
        private bool _inTransition;
        /// <summary>
        /// If distance between camera and end point less then this value, transition ends
        /// </summary>
        private float _endTransitionDistance;
        /// <summary>
        /// While in transition stores target's position at previous update 
        /// </summary>
        private Vector3 _prevTargetPosition;
        // Previous button downs for left and right axis movement
        private float _prevHorizontalAxisPress;
        private float _prevHorizontalRotation;
        private float _currentHorizontalAngle;
        private float _currentVerticalAngle;
        private float _currentDistance;
        /// <summary>
        /// Degrees added to <see cref="_verticalAngle"/> by the zoom (zero or negative), eased toward
        /// <see cref="AlternativeCameraControls.ZoomTiltDegrees"/>; always zero while the alternative controls are off.
        /// </summary>
        private float _zoomTilt;
        /// <summary>
        /// Metres past the head the camera looks, eased toward <see cref="AlternativeCameraControls.ZoomLookAhead"/>;
        /// always zero while the alternative controls are off.
        /// </summary>
        private float _zoomLookAhead;
        /// <summary>
        /// Metres the camera sits back from its orbit, away from the head over the floor, eased toward
        /// <see cref="AlternativeCameraControls.ZoomBack"/>; always zero while the alternative controls are off.
        /// </summary>
        private float _zoomBack;
        /// <summary>
        /// Offset of target transform position to camera focus point.
        /// </summary>
        private Vector3 _playerOffset;
        
        private Controls.CameraActions _controls;
        private InputSubSystem _inputSystem;
        private IInputHandle _gameplayHandle;
        private IInputHandle _transitionSuppress;
        private IInputHandle _mouseRotationSuppress;
        
        // Sensitivities and Accelerations
        private const float DistanceAcceleration = 10.0f;
        private const float AngleAcceleration = 8f;
        private const float TransitionAcceleration = 0.4f;
        /// <summary>
        /// Offset value for the end point of transition. The lower the value, the more transition slows down at the end
        /// </summary>
        private const float NewPositionOffsetMult = 0.1f;
        /// <summary>
        /// The exponential effect of distance
        /// </summary>
        private const float DistanceScaling = 1.18f;
        private const float HorizontalRotationSensitivity = 150f;
        private const float VerticalRotationSensitivity = 80f;

        /// <summary>
        /// Multiplier applied on top of <see cref="DistanceAcceleration"/>, adjustable from the map
        /// editor's camera options popover. 1 is the default speed.
        /// </summary>
        public float ZoomSpeedMultiplier
        {
            get => _zoomSpeedMultiplier;
            set => _zoomSpeedMultiplier = Mathf.Clamp(value, 0.2f, 3f);
        }

        /// <summary>
        /// Multiplier applied on top of the rotation sensitivities, adjustable from the map editor's
        /// camera options popover. 1 is the default speed.
        /// </summary>
        public float RotationSpeedMultiplier
        {
            get => _rotationSpeedMultiplier;
            set => _rotationSpeedMultiplier = Mathf.Clamp(value, 0.2f, 3f);
        }

        private float _zoomSpeedMultiplier = 1f;
        private float _rotationSpeedMultiplier = 1f;
        private float _shakeAmplitude;
        private float _shakeDuration;
        private float _shakeElapsed;
        // Limits
        private const float MinTransitionSpeed = 3f;
        private const float MaxTransitionSpeed = 6f;
        private const float MinVerticalAngle = 30f;
        private const float MaxVerticalAngle = 80f;
        private const float MinDistance = 3f;
        private const float MaxDistance = 15f;
        private const float SnapAngle = 45.1f;
        private const float MouseSnapThreshold = 0.04f;

        #endregion

        protected override void OnAwake()
        {
            base.OnAwake();
            
            _inputSystem = SubSystems.Get<InputSubSystem>();
            _controls = _inputSystem.Inputs.Camera;

            // LateUpdate, not Update: Coimbra gives no order between Update listeners, and this one
            // registers before the player spawns, so it read last frame's body position and the
            // owner's body jittered on screen by one frame of uneven movement.
            AddHandle(LateUpdateEvent.AddListener(HandleLateUpdate));
        }

        protected override void OnEnabled()
        {
            base.OnEnabled();
            SceneRegistry<CameraFollow>.Register(this);
            
            _controls.Zoom.performed += HandleZoom;
            _controls.SnapRight.performed += HandleSnapRight;
            _controls.SnapLeft.performed += HandleSnapLeft;
            _controls.MouseRotation.performed += HandleMouseRotation;
            _inputSystem.AlternativeSnapLeft.performed += HandleAlternativeSnapLeft;
            _inputSystem.AlternativeSnapRight.performed += HandleAlternativeSnapRight;

            _gameplayHandle = _inputSystem.PushContext(InputContext.Gameplay);
        }

        protected override void OnDisabled()
        {
            SceneRegistry<CameraFollow>.Unregister(this);
            base.OnDisabled();
            
            _controls.Zoom.performed -= HandleZoom;
            _controls.SnapRight.performed -= HandleSnapRight;
            _controls.SnapLeft.performed -= HandleSnapLeft;
            _controls.MouseRotation.performed -= HandleMouseRotation;
            _inputSystem.AlternativeSnapLeft.performed -= HandleAlternativeSnapLeft;
            _inputSystem.AlternativeSnapRight.performed -= HandleAlternativeSnapRight;

            _mouseRotationSuppress?.Dispose();
            _mouseRotationSuppress = null;
            _transitionSuppress?.Dispose();
            _transitionSuppress = null;
            _gameplayHandle?.Dispose();
            _gameplayHandle = null;
        }

        private void HandleLateUpdate(ref EventContext context, in LateUpdateEvent lateUpdateEvent)
        {
            // Coimbra player-loop events keep firing after enabled=false (same pitfall as
            // AnimationOrchestrator). Without this guard, ProcessCameraPosition overwrites
            // MapEditorSession's orbit every frame and hologram picks stay locked to the
            // follow-camera axes (mouse X = world east/west regardless of editor yaw).
            if (!isActiveAndEnabled)
            {
                return;
            }

            ProcessCameraPosition();
        }
        
        private void HandleZoom(InputAction.CallbackContext context) 
        {
           // Scrolling a UI panel (console, chat, inventory) scrolls the panel, not the camera.
           if (InputInterface.IsPointerOverInterface())
           {
               return;
           }

           _cameraDistance = Mathf.Clamp(_cameraDistance - context.ReadValue<float>() * _zoomSpeedMultiplier, MinDistance, MaxDistance);
        }
        
        // There are two button-type actions for snap, because Tap actions don't return values when performed
        private void HandleSnapLeft(InputAction.CallbackContext context) 
        {
           Snap(true); 
        }
        
        private void HandleSnapRight(InputAction.CallbackContext context) 
        {
           Snap(false); 
        }
        
        // 1 and 3, the alternative camera controls' snap keys: dead while that setting is off. They turn the view the
        // opposite way to Ctrl+Q / Ctrl+E on purpose (owner's call 2026-12-05: 1 and 3 felt inverted), so "left" and
        // "right" here name the key's place in the pair, not the direction Snap's flag means.
        private void HandleAlternativeSnapLeft(InputAction.CallbackContext context)
        {
            if (AlternativeCameraControls.Enabled)
            {
                Snap(false);
            }
        }

        private void HandleAlternativeSnapRight(InputAction.CallbackContext context)
        {
            if (AlternativeCameraControls.Enabled)
            {
                Snap(true);
            }
        }

        private void Snap(bool isLeft)
        {
            int direction = isLeft? 1 : -1;
            _horizontalAngle = Mathf.Round((_horizontalAngle + SnapAngle * direction) / 90.0f) * 90.0f;
        }
        private void HandleMouseRotation(InputAction.CallbackContext context)
        {
            float value = context.ReadValue<float>() * _inputSystem.MouseSensitivity;
            // The alternative controls keep a middle-mouse hold a smooth rotate whatever the speed: snapping is on 1 and 3.
            if (Math.Abs(value) > MouseSnapThreshold && !AlternativeCameraControls.Enabled)
            {
                Snap(value > 0);
                _mouseRotationSuppress ??= _inputSystem.SuppressAction(_controls.MouseRotation);
                StartCoroutine(MouseRotationTimeout(.4f));
            }
            else
            {
                _horizontalAngle += value * HorizontalRotationSensitivity * _rotationSpeedMultiplier;
            }
        }

        private IEnumerator MouseRotationTimeout(float time)
        {
            yield return new WaitForSeconds(time);
            _mouseRotationSuppress?.Dispose();
            _mouseRotationSuppress = null;
        }

        /// <summary>
        /// Determine camera position after any physics/player movement
        /// </summary>
        private void ProcessCameraPosition()
        {
            // if there is no target exit out of update
            if (!_target)
            {
                return;
            }

            if (_inTransition)
            {
                TransitToNewTarget();
            }
            else
            {
                MoveAroundTarget();
            }
        }
        /// <summary>
        /// Move around and with target
        /// </summary>
        private void MoveAroundTarget()
        {
            _horizontalAngle = (_horizontalAngle + _controls.HorizontalRotation.ReadValue<float>()
                * HorizontalRotationSensitivity * _rotationSpeedMultiplier * Time.deltaTime) % 360;
            _verticalAngle = Mathf.Clamp(_verticalAngle + _controls.VerticalRotation.ReadValue<float>()
                * VerticalRotationSensitivity * _rotationSpeedMultiplier * Time.deltaTime, MinVerticalAngle, MaxVerticalAngle);
            // Smooth the distance and angle before using it
            _currentHorizontalAngle = Mathf.LerpAngle(_currentHorizontalAngle, _horizontalAngle,
                Time.deltaTime * AngleAcceleration);
            _currentVerticalAngle = Mathf.LerpAngle(_currentVerticalAngle, _verticalAngle,
                Time.deltaTime * AngleAcceleration);
            _currentDistance = Mathf.MoveTowards(_currentDistance, _cameraDistance,
                Time.deltaTime * DistanceAcceleration * _zoomSpeedMultiplier);
            // Zooming in lowers the view a little (alternative camera controls); eased, so the setting never jumps the view.
            float zoomTiltTarget = AlternativeCameraControls.Enabled
                ? AlternativeCameraControls.ZoomTiltDegrees(_verticalAngle, _currentDistance, MinDistance, MaxDistance, MinVerticalAngle)
                : 0f;
            _zoomTilt = Mathf.Lerp(_zoomTilt, zoomTiltTarget, Time.deltaTime * AngleAcceleration);
            // The position is determined by the orientation and the distance, where distance has an exponential effect.
            Vector3 relativePosition = Quaternion.Euler(0, _currentHorizontalAngle, _verticalAngle + _zoomTilt)
                                       * new Vector3(Mathf.Pow(DistanceScaling, _currentDistance), 0, 0);
            // Determine the part of the target we want to follow
            Vector3 targetPosition = DeckPosition(_target) + _playerOffset;

            // Zoomed in (alternative camera controls), the camera slides back and looks a little past the head, both along
            // the direction it faces over the floor: the head sinks in the frame and the view shows more of what is in
            // front, from a camera that is not almost over the head. Eased like the tilt.
            float lookAheadTarget = 0f;
            float backTarget = 0f;
            if (AlternativeCameraControls.Enabled)
            {
                float angle = _verticalAngle + _zoomTilt;
                float radius = relativePosition.magnitude;
                lookAheadTarget = AlternativeCameraControls.ZoomLookAhead(angle, radius, _currentDistance, MinDistance, MaxDistance, MinVerticalAngle);
                backTarget = AlternativeCameraControls.ZoomBack(angle, radius, _currentDistance, MinDistance, MaxDistance, MinVerticalAngle);
            }

            _zoomLookAhead = Mathf.Lerp(_zoomLookAhead, lookAheadTarget, Time.deltaTime * AngleAcceleration);
            _zoomBack = Mathf.Lerp(_zoomBack, backTarget, Time.deltaTime * AngleAcceleration);
            Vector3 away = ViewDirectionOverFloor(relativePosition);

            // Look at that part from the correct position
            Position = targetPosition + relativePosition - away * _zoomBack;
            LookAt(targetPosition + away * _zoomLookAhead);
            ApplyShakeOffset();
        }
        /// <summary>
        /// Move to the new target
        /// </summary>
        private void TransitToNewTarget()
        {
            // The position is determined by the orientation and the distance, where distance has an exponential effect.
            Vector3 relativePosition = Quaternion.Euler(0, _currentHorizontalAngle, _verticalAngle + _zoomTilt) * new Vector3(Mathf.Pow(DistanceScaling, _currentDistance), 0, 0);
            Vector3 targetPosition = DeckPosition(_target);
            // End point of transition
            Vector3 newPosition = targetPosition + _playerOffset + relativePosition - ViewDirectionOverFloor(relativePosition) * _zoomBack;
            if (Vector3.Distance(Position, newPosition) <= _endTransitionDistance)
            {
                _inTransition = false;
                _transitionSuppress?.Dispose();
                _transitionSuppress = null;
                return;
            }
            //The lower the offset, the more transition slows down at the end
            Vector3 newPositionOffset = Vector3.Normalize(newPosition - Position) * NewPositionOffsetMult;
            Position = Vector3.Lerp(Position, newPosition + newPositionOffset, _transitionSpeed * Time.deltaTime);
            Position += targetPosition - _prevTargetPosition;
            _prevTargetPosition = targetPosition;
            ApplyShakeOffset();
        }
        /// <summary>
        /// The direction the camera faces over the floor, from where it sits (<paramref name="relativePosition"/>, its
        /// offset from the target) toward the target.
        /// </summary>
        private static Vector3 ViewDirectionOverFloor(Vector3 relativePosition)
        {
            return new Vector3(-relativePosition.x, 0f, -relativePosition.z).normalized;
        }
        /// <summary>
        /// Set variables for moving to the new target
        /// </summary>
        /// <param name="newTarget"></param>
        private void TransitToNewTargetStart(GameObject newTarget)
        {
            if (_target == null)
                return;
            _inTransition = true;
            Vector3 targetPosition = DeckPosition(newTarget);
            float distance = Vector3.Distance(transform.position, targetPosition);
            // Larger distance - larger speed
            _transitionSpeed = Math.Clamp(distance * TransitionAcceleration, MinTransitionSpeed, MaxTransitionSpeed);
            // Smoothes movement at the end
            _endTransitionDistance = 0.05f / _transitionSpeed;
            _prevTargetPosition = targetPosition;
            _transitionSuppress ??= _inputSystem.SuppressMap(_controls.Get());
        }

        /// <summary>
        /// The target's position brought to deck height. The camera follows it over the floor only: play is on one
        /// level, and a collision that lifts the target's root must not move the view up and down.
        /// </summary>
        private static Vector3 DeckPosition(GameObject target)
        {
            Vector3 position = target.transform.position;
            position.y = StationBounds.DeckHeight;
            return position;
        }

        /// <summary>
        /// Sets the zoom the camera eases toward, as the scroll wheel would (<c>zoom</c> console command).
        /// </summary>
        /// <returns>The zoom after clamping to the 3 to 15 range.</returns>
        public float SetZoomDistance(float distance)
        {
            _cameraDistance = Mathf.Clamp(distance, MinDistance, MaxDistance);
            return _cameraDistance;
        }

        /// <summary>
        /// Update the target the camera is meant to follow
        /// </summary>
        /// <param name="newTarget">The target for the camera to follow</param>
        public void SetTarget(GameObject newTarget)
        {
            // Set the player height based on the character controller, if one is found
            CharacterController character = newTarget.GetComponent<CharacterController>();
            if (character)
            {
                _playerOffset = new Vector3(0, character.height);
            }
            TransitToNewTargetStart(newTarget);
            _target = newTarget;
        }

        /// <summary>
        /// Short positional impulse (blast rumble). Stacks by taking the stronger amplitude/duration.
        /// </summary>
        public void AddImpulse(float amplitude, float duration)
        {
            if (amplitude <= 0f || duration <= 0f)
                return;

            _shakeAmplitude = Mathf.Max(_shakeAmplitude, amplitude);
            _shakeDuration = Mathf.Max(_shakeDuration, duration);
            _shakeElapsed = 0f;
        }

        private void ApplyShakeOffset()
        {
            if (_shakeDuration <= 0f || _shakeElapsed >= _shakeDuration)
            {
                _shakeAmplitude = 0f;
                _shakeDuration = 0f;
                return;
            }

            _shakeElapsed += Time.deltaTime;
            float t = 1f - Mathf.Clamp01(_shakeElapsed / _shakeDuration);
            Vector3 offset = UnityEngine.Random.insideUnitSphere * (_shakeAmplitude * t * t);
            Position += offset;
        }
    }
}
