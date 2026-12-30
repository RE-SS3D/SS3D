using SS3D.Core.Behaviours;
using UnityEngine;
using System;
using System.Collections;
using SS3D.Core;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Inputs;
using UnityEngine.InputSystem;
using InputSubSystem = SS3D.Systems.Inputs.InputSubSystem;

namespace SS3D.Systems.Screens
{
    /// <summary>
    /// This handles the camera following the player when it is spawned.
    /// Also controls the rotation and zoom
    /// <para>
    /// It looks at a point that follows the body's hips over the floor on a spring (<see cref="ElasticFollow"/>), a little ahead
    /// of a moving body, always at the same height. Following only ever slides the view; turning and zooming orbit it around that point, which comes
    /// in to the body while the view turns. Zooming in also lowers the angle down onto it, which the player cannot tilt.
    /// </para>
    /// </summary>
    /// <remarks>
    /// Runs after the procedural body and the layers over it (order 10 to 40) have posed, so the hips it reads are the ones
    /// drawn this frame.
    /// </remarks>
    [DefaultExecutionOrder(50)]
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
        [SerializeField] private float _cameraDistance = 11f;
        /// <summary>
        /// horizontal angle of the camera (around the z axis)
        /// </summary>
        [SerializeField] private float _horizontalAngle = 90f;
        /// <summary>
        /// angle above the player, fully zoomed out
        /// </summary>
        [SerializeField] private float _verticalAngle = 70.3f;
        [Tooltip("Degrees taken off the angle at the closest zoom, none at the farthest, evenly in between: zooming in looks from "
            + "lower down. The angle never goes under 30.")]
        [SerializeField] private float _zoomInAngleDrop = 18f;
        [Header("Follow")]
        [Tooltip("The spring that takes the camera along with the body. Response sets where it sits while the body moves: above 2 "
            + "ahead of it, 2 right on it, below 2 behind it. Higher frequency: tighter (- and = in play). Damping under 1 wobbles when the body stops.")]
        [SerializeField] private SpringShape _followSpring = new(1.78f, 1.2f, 2.4f);
        [Tooltip("The farthest the camera gets from the body, as a share of its distance to it, so close views hold the body tighter.")]
        [SerializeField] private float _maxStretch = 0.45f;
        [Tooltip("Metres the hips may shift over the body's root before the camera goes with them, so it does not sway with every step.")]
        [SerializeField] private float _hipSlack = 0.06f;
        [Tooltip("Height over the deck the camera looks at, in metres: the middle of a standing body. "
            + "The same for every body, whatever it is doing.")]
        [SerializeField] private float _focusHeight = 0.91f;
        [Tooltip("How much of the alternative controls' look past the head when zoomed in is used. 1 is all of it, which puts the "
            + "body low on the screen; 0 keeps the body in the middle.")]
        [SerializeField, Range(0f, 1f)] private float _zoomLookAheadShare = 1f;
        [Header("Zoom")]
        [Tooltip("The spring that eases the zoom to where the wheel put it. Damping 1: soft start, soft stop, no bounce.")]
        [SerializeField] private SpringShape _zoomSpring = new(2f, 1f, 0f);
        // A drunk's view at its worst: a few degrees to each side, slow enough not to make the player as sick as the character.
        private const float SwayDegrees = 3.5f;
        private const float SwayRadiansPerSecond = 1.1f;
        // Previous button downs for left and right axis movement
        private float _prevHorizontalAxisPress;
        private float _prevHorizontalRotation;
        private float _currentHorizontalAngle;
        /// <summary>The zoom as shown, easing toward <see cref="_cameraDistance"/>.</summary>
        private SecondOrderFloat _zoom;
        /// <summary>
        /// Metres past the head the camera looks, eased toward <see cref="AlternativeCameraControls.ZoomLookAhead"/>;
        /// always zero while the alternative controls are off.
        /// </summary>
        private float _zoomLookAhead;
        /// <summary>The target's hips, or null for one without a humanoid rig, which is followed by its root.</summary>
        private Transform _hips;
        private ProceduralHumanoidAnimator _body;
        private ElasticFollow _follow;
        /// <summary>What is left of the way from the last target to this one, easing to nothing.</summary>
        private SecondOrderVector _glide;
        /// <summary>The point the view is centred on, as of the last frame.</summary>
        private Vector3 _focus;

        private Controls.CameraActions _controls;
        private InputSubSystem _inputSystem;
        private IInputHandle _gameplayHandle;
        private IInputHandle _mouseRotationSuppress;
        
        // Sensitivities and Accelerations
        private const float AngleAcceleration = 8f;
        /// <summary>
        /// The exponential effect of distance
        /// </summary>
        private const float DistanceScaling = 1.18f;
        private const float HorizontalRotationSensitivity = 150f;
        // The follow spring's frequency under - and =: the loosest still trails the body, the tightest all but locks to it.
        private const float MinFollowFrequency = 0.4f;
        private const float MaxFollowFrequency = 8f;

        /// <summary>
        /// Multiplier on how far a wheel step zooms and how fast the view eases there, adjustable from the map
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
        private Vector3 _kick;
        private float _kickDuration;
        private float _kickElapsed;
        // Limits
        private const float MinVerticalAngle = 30f;
        private const float MaxVerticalAngle = 80f;
        private const float MinDistance = 3f;
        private const float MaxDistance = 15f;
        private const float SnapAngle = 45.1f;
        private const float MouseSnapThreshold = 0.04f;

        /// <summary>Takes the view from one target to the next: there in about half a second, without passing it.</summary>
        private static readonly SpringShape GlideSpring = new(1.2f, 1f, 0f);

        #endregion

        protected override void OnAwake()
        {
            base.OnAwake();
            
            _inputSystem = SubSystems.Get<InputSubSystem>();
            _controls = _inputSystem.Inputs.Camera;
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

            // Whoever held the camera while this was off (the map editor) left it elsewhere: start on the body, not on a swing back.
            _follow.Restart();
            _glide.Reset(Vector3.zero);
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
            _gameplayHandle?.Dispose();
            _gameplayHandle = null;
        }

        // Unity's LateUpdate, not an Update listener or Coimbra's LateUpdateEvent: the body is drawn by then (in Update its
        // position is last frame's and it jittered on screen), it runs after the body's pose, and it stops while this is
        // disabled, when another script (the map editor) holds the camera.
        private void LateUpdate()
        {
            if (_target)
            {
                MoveAroundTarget();
            }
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
        /// Move around and with target
        /// </summary>
        private void MoveAroundTarget()
        {
            float turn = _controls.HorizontalRotation.ReadValue<float>() + _inputSystem.CameraStick.ReadValue<float>();
            _horizontalAngle = (_horizontalAngle + turn
                * HorizontalRotationSensitivity * _rotationSpeedMultiplier * Time.deltaTime) % 360;
            _verticalAngle = Mathf.Clamp(_verticalAngle, MinVerticalAngle, MaxVerticalAngle);
            // - and = loosen and tighten the follow (the action keeps its old tilt name; = reads negative). Doubles or halves
            // in a second, so it moves as evenly at the loose end as at the tight one.
            _followSpring.Frequency = Mathf.Clamp(
                _followSpring.Frequency * Mathf.Pow(2f, -_controls.VerticalRotation.ReadValue<float>() * Time.deltaTime),
                MinFollowFrequency, MaxFollowFrequency);
            // Smooth the turn and the distance before using them
            float previousHorizontalAngle = _currentHorizontalAngle;
            _currentHorizontalAngle = Mathf.LerpAngle(_currentHorizontalAngle, _horizontalAngle,
                Time.deltaTime * AngleAcceleration);
            _follow.Turn(Mathf.DeltaAngle(previousHorizontalAngle, _currentHorizontalAngle), Time.deltaTime);
            SpringShape zoomSpring = _zoomSpring;
            zoomSpring.Frequency *= _zoomSpeedMultiplier;
            float distance = _zoom.Update(_cameraDistance, Time.deltaTime, zoomSpring);
            // Zooming in lowers the view; the eased distance eases it.
            float angle = Mathf.Max(_verticalAngle - _zoomInAngleDrop * Mathf.InverseLerp(MaxDistance, MinDistance, distance),
                MinVerticalAngle);
            // The position is determined by the orientation and the distance, where distance has an exponential effect.
            Vector3 relativePosition = Quaternion.Euler(0, _currentHorizontalAngle, angle)
                                       * new Vector3(Mathf.Pow(DistanceScaling, distance), 0, 0);
            float radius = relativePosition.magnitude;
            _focus = _follow.Step(FollowedPoint(), radius * _maxStretch, _followSpring, Time.deltaTime)
                + _glide.Update(Vector3.zero, Time.deltaTime, GlideSpring);

            // Zoomed in (alternative camera controls), the camera can look a little past the head, along the direction it faces
            // over the floor: the head sinks in the frame and the view shows more of what is in front. Off at a share of 0.
            float lookAheadTarget = AlternativeCameraControls.Enabled
                ? _zoomLookAheadShare
                    * AlternativeCameraControls.ZoomLookAhead(angle, radius, distance, MinDistance, MaxDistance, MinVerticalAngle)
                : 0f;
            _zoomLookAhead = Mathf.Lerp(_zoomLookAhead, lookAheadTarget, Time.deltaTime * AngleAcceleration);

            // Look at the focus from the correct position
            Position = _focus + relativePosition;
            LookAt(_focus + ViewDirectionOverFloor(relativePosition) * _zoomLookAhead);
            ApplyShakeOffset();
            ApplyKickOffset();
            if (Sway > 0f)
            {
                transform.Rotate(0f, 0f, Mathf.Sin(Time.time * SwayRadiansPerSecond) * SwayDegrees * Sway, Space.Self);
            }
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
        /// The point the camera follows: over the target's hips, at a fixed height. Only where they are over the floor counts:
        /// play is on one level, and a step, a fall or a collision that lifts the body must not move the view up and down. The
        /// hips' sway over the root within <see cref="_hipSlack"/> is left out, and past it they are followed all the way.
        /// A blow's lunge and kickback are left out too: the view stays put when the player hits something.
        /// </summary>
        private Vector3 FollowedPoint()
        {
            Vector3 point = _target.transform.position;
            if (_hips != null)
            {
                Vector3 blow = _body != null ? _body.StrikeHipShift : Vector3.zero;
                Vector3 shift = _hips.position - blow - point;
                shift.y = 0f;
                point += Vector3.MoveTowards(shift, Vector3.zero, _hipSlack);
            }

            point.y = StationBounds.DeckHeight + _focusHeight;
            return point;
        }

        /// <summary>
        /// The zoom the camera is at or easing toward, on the wheel's 3 to 15 scale.
        /// </summary>
        public float ZoomDistance => _cameraDistance;

        /// <summary>
        /// Sets the zoom the camera eases toward, as the scroll wheel would (<c>zoom</c> console command).
        /// </summary>
        /// <param name="distance">The zoom, on the wheel's scale.</param>
        /// <param name="instant">Show it from the next frame on instead of easing there.</param>
        /// <returns>The zoom after clamping to the 3 to 15 range.</returns>
        public float SetZoomDistance(float distance, bool instant = false)
        {
            _cameraDistance = Mathf.Clamp(distance, MinDistance, MaxDistance);
            if (instant)
            {
                _zoom.Reset(_cameraDistance);
            }

            return _cameraDistance;
        }

        /// <summary>What the camera follows, or null.</summary>
        public GameObject Target => _target;

        /// <summary>
        /// Update the target the camera is meant to follow. The view glides over from the last one if it is still there.
        /// </summary>
        /// <param name="newTarget">The target for the camera to follow</param>
        public void SetTarget(GameObject newTarget)
        {
            // A body is announced more than once (its ownership, then its mind).
            if (newTarget == _target)
            {
                return;
            }

            bool glides = _target != null && _follow.Following;
            _target = newTarget;
            _hips = newTarget.TryGetComponent(out Animator animator) && animator.isHuman
                ? animator.GetBoneTransform(HumanBodyBones.Hips)
                : null;
            newTarget.TryGetComponent(out _body);
            _follow.Restart();
            _glide.Reset(glides ? _focus - FollowedPoint() : Vector3.zero);
        }

        /// <summary>0–1: how far the view rolls from side to side (a drunk's, set each frame by the screen effects).</summary>
        public float Sway { get; set; }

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

        /// <summary>
        /// The view jumps along <paramref name="direction"/> by <paramref name="share"/> of the camera's distance and settles
        /// back over <paramref name="duration"/> (a gun's kick). A new kick replaces the last rather than adding to it, so
        /// automatic fire does not walk the view away.
        /// </summary>
        public void AddKick(Vector3 direction, float share, float duration)
        {
            if (share <= 0f || duration <= 0f)
                return;

            _kick = direction.normalized * (share * Mathf.Pow(DistanceScaling, _zoom.Value));
            _kickDuration = duration;
            _kickElapsed = 0f;
        }

        private void ApplyKickOffset()
        {
            if (_kickElapsed >= _kickDuration)
                return;

            float t = 1f - (_kickElapsed / _kickDuration);
            _kickElapsed += Time.deltaTime;
            Position += _kick * (t * t);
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
