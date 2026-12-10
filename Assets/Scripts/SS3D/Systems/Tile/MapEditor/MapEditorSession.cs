using SS3D.Systems.Inputs;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Tile.MapEditor
{
    /// <summary>
    /// Client-only orbital camera used while the map editor is open.
    /// Focus stays on the construction ground plane (y = 0) and the camera orbits a point
    /// <see cref="PivotHeight"/> above it. Middle-mouse drag orbits, right-mouse drag grabs the ground and pans
    /// (a right click that doesn't move stays a click, <see cref="RightClicked"/>), the wheel zooms toward the cursor,
    /// WASD pans (Shift faster) and Q / E turn by 45°. Steps (wheel, Q / E, the dial, a jump) ease in; drags follow the
    /// hand at once. Orbiting freezes placement picks so holograms do not slide with the cursor.
    /// </summary>
    public sealed class MapEditorSession
    {
        private const float DefaultPitch = 45f;
        private const float DefaultDistance = 20f;
        private const float MinPitch = 15f;
        private const float MaxPitch = 80f;
        private const float MinDistance = 4f;
        private const float MaxDistance = 80f;
        // The camera turns and zooms about a point this far above the ground focus (chest height), so orbiting
        // swings around the walls and furniture instead of the floor under them. Panning stays on the ground plane.
        public const float PivotHeight = 1.25f;
        // Mouse.delta is pixels/frame — do not multiply by deltaTime.
        private const float OrbitDegreesPerPixel = 0.25f;
        // WASD speed per metre of camera distance: the view crosses the screen in the same time at any zoom.
        private const float PanSpeedPerDistance = 0.9f;
        private const float FastPanMultiplier = 2.5f;
        // One wheel notch (the Input System reports ±1) takes this share of the distance off.
        private const float ZoomPerNotch = 0.14f;
        private const float TurnStepDegrees = 45f;
        // How fast eased steps settle (1/s): about a tenth of a second.
        private const float EaseRate = 20f;
        // Pixels the cursor must travel with the right button down before it pans instead of clicking.
        private const float RightDragThreshold = 6f;

        private Camera _camera;
        private Transform _previousParent;
        private Vector3 _savedPosition;
        private Quaternion _savedRotation;
        private Vector3 _entryFocus;
        private bool _active;
        private bool _orbiting;

        // What the camera shows now, and where eased steps are taking it.
        private float _yaw;
        private float _pitch = DefaultPitch;
        private float _distance = DefaultDistance;
        private Vector3 _focus;
        private float _yawTarget;
        private float _pitchTarget = DefaultPitch;
        private float _distanceTarget = DefaultDistance;
        private Vector3 _focusTarget;

        private bool _rightHeld;
        private bool _rightDragged;
        private int _consumedPressFrame = -1;
        private bool _panning;
        private Vector2 _rightPressAt;
        private Vector3 _grabbed;

        private float _panSpeedMultiplier = 1f;
        private float _orbitSpeedMultiplier = 1f;
        private float _zoomSpeedMultiplier = 1f;

        public bool IsActive => _active;

        /// <summary>True while middle-mouse orbit is held (placement picks should freeze).</summary>
        public bool IsOrbiting => _orbiting;

        /// <summary>
        /// The right button came up this frame without having dragged: a click, which deletes what the open sub-tab covers
        /// under the cursor or clears the selection. A drag panned the camera instead.
        /// </summary>
        public bool RightClicked =>
            _active && Mouse.current != null && Mouse.current.rightButton.wasReleasedThisFrame && !_rightDragged;

        /// <summary>
        /// The right press in progress has done its job (it cancelled a drag): its release is no click. Works whichever
        /// of the session and the caller updates first in the press frame.
        /// </summary>
        public void ConsumeRightPress()
        {
            _rightDragged = true;
            _consumedPressFrame = Time.frameCount;
        }

        public void Enter(Camera camera, Vector3 entryPosition)
        {
            if (_active || camera == null)
                return;

            _camera = camera;
            _savedPosition = camera.transform.position;
            _savedRotation = camera.transform.rotation;
            _previousParent = camera.transform.parent;

            // Focus under the camera on the ground — never along a shallow look ray
            // (that lands hundreds of metres away and makes WASD feel wrong).
            _focus = new Vector3(entryPosition.x, 0f, entryPosition.z);
            Ray screenCenter = camera.ScreenPointToRay(new Vector3(Screen.width * 0.5f, Screen.height * 0.5f, 0f));
            if (new Plane(Vector3.up, 0f).Raycast(screenCenter, out float hit) && hit > 0f)
                _focus = screenCenter.GetPoint(hit);

            _entryFocus = _focus;
            _yaw = camera.transform.eulerAngles.y;
            _pitch = DefaultPitch;
            _distance = DefaultDistance;
            SnapTargets();
            _rightHeld = _rightDragged = _panning = false;

            camera.transform.SetParent(null);
            ApplyCamera();
            _active = true;
        }

        public void Exit()
        {
            if (!_active || _camera == null)
                return;

            EndOrbit();
            _rightHeld = _panning = false;
            _camera.transform.SetParent(_previousParent);
            _camera.transform.SetPositionAndRotation(_savedPosition, _savedRotation);
            _active = false;
            _camera = null;
        }

        public void CenterOn(Vector3 position)
        {
            if (!_active || _camera == null) return;
            _focusTarget = new Vector3(position.x, 0f, position.z);
        }

        public void ResetPosition()
        {
            _focusTarget = _entryFocus;
            _distanceTarget = DefaultDistance;
            _pitchTarget = DefaultPitch;
        }

        /// <summary>Nudges yaw by a fixed step — the camera dial's rotate-left/right buttons, and Q / E.</summary>
        public void RotateStep(float degrees)
        {
            if (!_active)
                return;

            _yawTarget += degrees;
        }

        /// <summary>Nudges distance by a fixed step — the camera dial's zoom-in/out buttons.</summary>
        public void ZoomStep(float amount)
        {
            if (!_active)
                return;

            _distanceTarget = Mathf.Clamp(_distanceTarget - amount, MinDistance, MaxDistance);
        }

        /// <summary>Finishes the eased steps at once: the camera sits where <see cref="CenterOn"/>, <see cref="RotateStep"/> and <see cref="ZoomStep"/> were taking it.</summary>
        public void Settle()
        {
            if (!_active || _camera == null)
                return;

            _focus = _focusTarget;
            _distance = _distanceTarget;
            _pitch = _pitchTarget;
            _yaw = _yawTarget;
            ApplyCamera();
        }

        /// <summary>
        /// Applies UI camera sliders. Speeds are on a 1–10 scale where 5 ≈ 1x.
        /// </summary>
        public void SetSpeeds(float zoomSpeed, float rotationSpeed)
        {
            _zoomSpeedMultiplier = Mathf.Max(0.1f, zoomSpeed / 5f);
            _orbitSpeedMultiplier = Mathf.Max(0.1f, rotationSpeed / 5f);
            _panSpeedMultiplier = _orbitSpeedMultiplier;
        }

        /// <param name="wheelZooms">False while something else counts with the wheel (filling a locker).</param>
        public void Update(float deltaTime, bool wheelZooms = true)
        {
            if (!_active || _camera == null)
                return;

            UpdateOrbit();
            UpdateGrabPan();
            UpdatePan(deltaTime);
            UpdateTurnKeys();
            if (wheelZooms)
                UpdateZoom();
            Ease(deltaTime);
            ApplyCamera();
        }

        private void UpdateOrbit()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null)
                return;

            bool wantOrbit = mouse.middleButton.isPressed;
            if (wantOrbit && !_orbiting)
                BeginOrbit();
            else if (!wantOrbit && _orbiting)
                EndOrbit();

            if (!_orbiting)
                return;

            Vector2 delta = mouse.delta.ReadValue();
            float turn = delta.x * OrbitDegreesPerPixel * _orbitSpeedMultiplier;
            _yaw += turn;
            _yawTarget += turn;
            _pitch = Mathf.Clamp(_pitch - delta.y * OrbitDegreesPerPixel * _orbitSpeedMultiplier, MinPitch, MaxPitch);
            _pitchTarget = _pitch;
        }

        /// <summary>Right-drag: the ground point under the press stays under the cursor while the view slides.</summary>
        private void UpdateGrabPan()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null)
                return;

            Vector2 pointer = mouse.position.ReadValue();
            if (mouse.rightButton.wasPressedThisFrame)
            {
                _rightHeld = !InputInterface.IsPointerOverInterface() && TryGroundAt(pointer, out _grabbed);
                _rightDragged = _consumedPressFrame == Time.frameCount;
                _panning = false;
                _rightPressAt = pointer;
            }

            if (!_rightHeld || !mouse.rightButton.isPressed)
            {
                _rightHeld = false;
                _panning = false;
                return;
            }

            if (!_panning && (pointer - _rightPressAt).sqrMagnitude > RightDragThreshold * RightDragThreshold)
                _panning = _rightDragged = true;

            if (!_panning || !TryGroundAt(pointer, out Vector3 under))
                return;

            Vector3 slide = _grabbed - under;
            slide.y = 0f;
            _focus += slide;
            _focusTarget += slide;
            ApplyCamera();
        }

        private void UpdatePan(float deltaTime)
        {
            // Session polls Keyboard directly (MapEditor context masks Movement). While a UITK
            // TextField holds InputTextEntryScope, WASD must not pan the camera.
            if (InputInterface.IsCapturingText)
                return;

            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
                return;

            // Ctrl/Cmd/Alt chords (Ctrl+S save, Alt replace, etc.) must not also pan.
            if (IsChordModifierPressed(keyboard))
                return;

            // Pan in yaw space only — never from camera.forward (near-vertical pitch
            // collapses the flattened forward and sends WASD in random directions).
            float yawRad = _yaw * Mathf.Deg2Rad;
            Vector3 forward = new(Mathf.Sin(yawRad), 0f, Mathf.Cos(yawRad));
            Vector3 right = new(Mathf.Cos(yawRad), 0f, -Mathf.Sin(yawRad));

            Vector3 move = Vector3.zero;
            if (keyboard.wKey.isPressed)
                move += forward;
            if (keyboard.sKey.isPressed)
                move -= forward;
            if (keyboard.aKey.isPressed)
                move -= right;
            if (keyboard.dKey.isPressed)
                move += right;

            if (move == Vector3.zero)
                return;

            float speed = PanSpeedPerDistance * _distance * _panSpeedMultiplier * deltaTime;
            if (keyboard.shiftKey.isPressed)
                speed *= FastPanMultiplier;

            Vector3 step = move.normalized * speed;
            _focus += step;
            _focusTarget += step;
            _focus.y = _focusTarget.y = 0f;
        }

        private void UpdateTurnKeys()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || InputInterface.IsCapturingText || IsChordModifierPressed(keyboard))
                return;

            if (keyboard.qKey.wasPressedThisFrame)
                RotateStep(-TurnStepDegrees);
            if (keyboard.eKey.wasPressedThisFrame)
                RotateStep(TurnStepDegrees);
        }

        private static bool IsChordModifierPressed(Keyboard keyboard) =>
            keyboard.ctrlKey.isPressed
            || keyboard.altKey.isPressed
            || keyboard.leftCommandKey.isPressed
            || keyboard.rightCommandKey.isPressed;

        /// <summary>The wheel takes a share of the distance per notch, toward the ground point under the cursor.</summary>
        private void UpdateZoom()
        {
            // Map editor polls devices directly (InputContext.MapEditor masks Camera/Zoom).
            // Wheel over UITK chrome (object library, popovers) must not zoom —
            // Input System SuppressBinding cannot gate raw Mouse.current.scroll.
            Mouse mouse = Mouse.current;
            if (mouse == null || InputInterface.IsPointerOverInterface())
                return;

            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) <= 0.01f)
                return;

            float scale = Mathf.Pow(1f - ZoomPerNotch, scroll * _zoomSpeedMultiplier);
            float distance = Mathf.Clamp(_distanceTarget * scale, MinDistance, MaxDistance);
            // Keep the point under the cursor under it: the focus closes on it by the same share as the distance.
            if (!_panning && TryGroundAt(mouse.position.ReadValue(), out Vector3 under))
            {
                Vector3 toFocus = _focusTarget - under;
                toFocus.y = 0f;
                _focusTarget = under + toFocus * (distance / _distanceTarget);
                _focusTarget.y = 0f;
            }

            _distanceTarget = distance;
        }

        private bool TryGroundAt(Vector2 screenPoint, out Vector3 ground)
        {
            ground = default;
            Ray ray = _camera.ScreenPointToRay(new Vector3(screenPoint.x, screenPoint.y, 0f));
            if (!new Plane(Vector3.up, 0f).Raycast(ray, out float hit) || hit <= 0f || hit > 1000f)
                return false;

            ground = ray.GetPoint(hit);
            return true;
        }

        private void Ease(float deltaTime)
        {
            float t = 1f - Mathf.Exp(-EaseRate * Mathf.Max(0f, deltaTime));
            _focus = Vector3.Lerp(_focus, _focusTarget, t);
            _distance = Mathf.Lerp(_distance, _distanceTarget, t);
            _pitch = Mathf.Lerp(_pitch, _pitchTarget, t);
            _yaw = Mathf.Lerp(_yaw, _yawTarget, t);
        }

        private void SnapTargets()
        {
            _focusTarget = _focus;
            _distanceTarget = _distance;
            _pitchTarget = _pitch;
            _yawTarget = _yaw;
        }

        private void BeginOrbit()
        {
            _orbiting = true;
        }

        private void EndOrbit()
        {
            _orbiting = false;
        }

        private void ApplyCamera()
        {
            // Pitch around X, yaw around Y; sit distance behind the pivot along -forward.
            Quaternion rotation = Quaternion.Euler(_pitch, _yaw, 0f);
            Vector3 pivot = _focus + Vector3.up * PivotHeight;
            _camera.transform.SetPositionAndRotation(
                pivot + rotation * new Vector3(0f, 0f, -_distance),
                rotation);
        }
    }
}
