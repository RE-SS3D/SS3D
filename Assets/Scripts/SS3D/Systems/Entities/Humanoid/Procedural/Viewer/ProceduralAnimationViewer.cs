using SS3D.Systems.Entities.Character;
using SS3D.Systems.Entities.Data;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// Offline viewer for the procedural animator (Assets/Content/Scenes/ProceduralAnimationViewer.unity). Builds
    /// the course, a procedural Human and an Animator-driven twin, a camera and a light at runtime, and drives
    /// both bodies with the same <see cref="ViewerLocomotionDriver"/>, one per lane. No session, no subsystems.
    /// </summary>
    /// <remarks>
    /// Keys: 1–7 programs (Manual, Walk course, Run course, Strafe box, Start/stop, Turn in place, Circle);
    /// WASD move (Manual), Shift run, Tab strafe; Space pause, period steps a paused frame, [ and ] time scale;
    /// G debug lines; F focus (both, procedural, twin); R restart; right mouse orbits, wheel zooms.
    /// </remarks>
    public sealed class ProceduralAnimationViewer : MonoBehaviour
    {
        private const float ProceduralLaneX = -1.5f;
        private const float TwinLaneX = 1.5f;
        private static readonly float[] TimeScales = { 0.1f, 0.25f, 0.5f, 1f };

        [SerializeField] private GameObject _humanPrefab;
        [SerializeField] private HumanoidKeyPoseLibrary _poseLibrary;
        [SerializeField] private ViewerProgram _program = ViewerProgram.WalkCourse;
        [SerializeField] private bool _run;
        [SerializeField] private bool _showTwin = true;
        [SerializeField] private ViewerLocomotionDriver _driver = new();

        [Header("Live (read only)")]
        [SerializeField] private float _speed;
        [SerializeField] private float _strideFrequency;
        [SerializeField] private float _dutyFactor;
        [SerializeField] private int _steps;
        [SerializeField] private string _problem;

        private GameObject _procedural;
        private GameObject _twin;
        private Animator _twinAnimator;
        private ProceduralHumanoidAnimator _proceduralAnimator;
        private ViewerOrbitCamera _camera;
        private ViewerProgram _activeProgram;
        private bool _manualStrafe;
        private float _manualStrafeYaw;
        private int _timeScaleIndex = TimeScales.Length - 1;
        private bool _paused;
        private bool _stepFrame;
        private int _focus;

        public ProceduralHumanoidAnimator ProceduralAnimator => _proceduralAnimator;
        public ViewerLocomotionDriver Driver => _driver;

        public ViewerProgram Program
        {
            get => _program;
            set => _program = value;
        }

        private void Start()
        {
            if (_humanPrefab == null || _poseLibrary == null)
            {
                UnityEngine.Debug.LogError("[ProceduralAnimationViewer] Assign the Human prefab and the key pose library.", this);
                enabled = false;
                return;
            }

            ViewerCourse.Build(transform, new[] { ProceduralLaneX, TwinLaneX });
            CreateLight();
            CreateCamera();

            // The Animator must never evaluate on the procedural body: the rig reads its hinges from the rest pose.
            _procedural = OfflineHumanoid.Instantiate(
                _humanPrefab,
                transform,
                "Procedural Human",
                copy => copy.GetComponent<Animator>().enabled = false);
            _proceduralAnimator = _procedural.AddComponent<ProceduralHumanoidAnimator>();
            _proceduralAnimator.Configure(_poseLibrary);

            _twin = OfflineHumanoid.Instantiate(_humanPrefab, transform, "Animator Human");
            _twinAnimator = _twin.GetComponent<Animator>();

            Restart();
            UnityEngine.Debug.Log("[ProceduralAnimationViewer] Procedural body on the left lane (x -1.5), Animator twin on the right (x +1.5). "
                + "Keys: 1-7 programs (Manual, Walk course, Run course, Strafe box, Start/stop, Turn in place, Circle); "
                + "WASD + Shift run + Tab strafe (Manual); Space pause, '.' step, [ ] time scale; G debug lines; F focus; R restart; "
                + "right mouse orbit, wheel zoom.", this);
        }

        private void OnDestroy()
        {
            Time.timeScale = 1f;
        }

        private void Update()
        {
            HandleKeys();
            if (_procedural == null)
            {
                return;
            }

            if (_program != _activeProgram)
            {
                Restart();
            }

            float dt = Time.deltaTime;
            if (dt > 0f)
            {
                _driver.Tick(_program, ReadManualInput(), _run || IsShiftHeld(), _manualStrafe, _manualStrafeYaw, dt);
                SnapToGround();
            }

            PlaceBodies();
            DriveTwin();
            UpdateCamera();
            UpdateReadout();

            if (_stepFrame)
            {
                _stepFrame = false;
                Time.timeScale = 0f;
            }
        }

        private void Restart()
        {
            _activeProgram = _program;
            _driver.Position = new Vector3(0f, 0f, 2f);
            _driver.Yaw = 0f;
            _driver.ResetProgram();
            SnapToGround();
            PlaceBodies();
        }

        private void PlaceBodies()
        {
            Quaternion rotation = Quaternion.Euler(0f, _driver.Yaw, 0f);
            _procedural.transform.SetPositionAndRotation(new Vector3(ProceduralLaneX, 0f, 0f) + _driver.Position, rotation);
            _twin.SetActive(_showTwin);
            _twin.transform.SetPositionAndRotation(new Vector3(TwinLaneX, 0f, 0f) + _driver.Position, rotation);
        }

        /// <summary>Puts the root on the floor under it, as the CharacterController's step offset does.</summary>
        private void SnapToGround()
        {
            Vector3 position = _driver.Position;
            Vector3 origin = new(ProceduralLaneX + position.x, position.y + 1.2f, position.z);
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                position.y = hit.point.y;
            }

            _driver.Position = position;
        }

        /// <summary>The parameters <c>AnimationOrchestrator</c> sets for locomotion, from the same driver state.</summary>
        private void DriveTwin()
        {
            if (_twinAnimator == null || !_twin.activeSelf)
            {
                return;
            }

            Vector2 gait = _driver.LocalGait;
            float speed = _driver.TargetMovement.magnitude;
            bool strafing = _driver.Strafing;
            _twinAnimator.SetBool(Animations.Humanoid.CombatMode, strafing);
            _twinAnimator.SetInteger(Animations.Humanoid.CombatStance, strafing ? 1 : 0);
            _twinAnimator.SetFloat(Animations.Humanoid.VelX, gait.x);
            _twinAnimator.SetFloat(Animations.Humanoid.VelZ, gait.y);
            _twinAnimator.SetFloat(Animations.Humanoid.MovementSpeed, speed);
            _twinAnimator.SetFloat(Animations.Humanoid.Turn, _driver.Turn);
            _twinAnimator.SetFloat(Animations.Humanoid.LocoRate, 1f);
        }

        private void UpdateCamera()
        {
            Vector3 procedural = _procedural.transform.position;
            Vector3 twin = _twin.transform.position;
            Vector3 target = _focus switch
            {
                1 => procedural,
                2 => twin,
                _ => _showTwin ? (procedural + twin) * 0.5f : procedural,
            };
            _camera.Target = target + (Vector3.up * 0.9f);
        }

        private void UpdateReadout()
        {
            GaitGenerator gait = _proceduralAnimator.Gait;
            _problem = _proceduralAnimator.Problem;
            if (gait == null)
            {
                return;
            }

            _speed = gait.Speed;
            _strideFrequency = gait.StrideFrequency;
            _dutyFactor = gait.DutyFactor;
            _steps = gait.Left.StepCount + gait.Right.StepCount;
        }

        private void HandleKeys()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                return;
            }

            Key[] programKeys = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7 };
            for (int i = 0; i < programKeys.Length; i++)
            {
                if (keyboard[programKeys[i]].wasPressedThisFrame)
                {
                    _program = (ViewerProgram)i;
                }
            }

            if (keyboard.tabKey.wasPressedThisFrame)
            {
                _manualStrafe = !_manualStrafe;
                _manualStrafeYaw = _camera != null ? _camera.Yaw : _driver.Yaw;
            }

            if (keyboard.spaceKey.wasPressedThisFrame)
            {
                _paused = !_paused;
                Time.timeScale = _paused ? 0f : TimeScales[_timeScaleIndex];
            }

            if (keyboard.periodKey.wasPressedThisFrame && _paused)
            {
                Time.timeScale = TimeScales[_timeScaleIndex];
                _stepFrame = true;
            }

            if (keyboard.leftBracketKey.wasPressedThisFrame)
            {
                SetTimeScaleIndex(_timeScaleIndex - 1);
            }

            if (keyboard.rightBracketKey.wasPressedThisFrame)
            {
                SetTimeScaleIndex(_timeScaleIndex + 1);
            }

            if (keyboard.gKey.wasPressedThisFrame && _proceduralAnimator != null)
            {
                _proceduralAnimator.DebugDraw = !_proceduralAnimator.DebugDraw;
            }

            if (keyboard.fKey.wasPressedThisFrame)
            {
                _focus = (_focus + 1) % 3;
            }

            if (keyboard.rKey.wasPressedThisFrame)
            {
                Restart();
            }
        }

        private void SetTimeScaleIndex(int index)
        {
            _timeScaleIndex = Mathf.Clamp(index, 0, TimeScales.Length - 1);
            if (!_paused)
            {
                Time.timeScale = TimeScales[_timeScaleIndex];
            }
        }

        private Vector2 ReadManualInput()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || _program != ViewerProgram.Manual)
            {
                return Vector2.zero;
            }

            Vector2 input = Vector2.zero;
            if (keyboard.wKey.isPressed)
            {
                input.y += 1f;
            }

            if (keyboard.sKey.isPressed)
            {
                input.y -= 1f;
            }

            if (keyboard.dKey.isPressed)
            {
                input.x += 1f;
            }

            if (keyboard.aKey.isPressed)
            {
                input.x -= 1f;
            }

            if (input.sqrMagnitude < 0.0001f)
            {
                return Vector2.zero;
            }

            // Camera-relative, as the game moves.
            float yaw = _camera != null ? _camera.Yaw : 0f;
            Vector3 world = Quaternion.Euler(0f, yaw, 0f) * new Vector3(input.x, 0f, input.y);
            return new Vector2(world.x, world.z).normalized;
        }

        private static bool IsShiftHeld()
        {
            Keyboard keyboard = Keyboard.current;
            return keyboard != null && keyboard.leftShiftKey.isPressed;
        }

        private void CreateLight()
        {
            GameObject lightObject = new("Sun");
            lightObject.transform.SetParent(transform, false);
            lightObject.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
            Light sun = lightObject.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.3f;
            sun.shadows = LightShadows.Soft;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.6f, 0.7f);
            RenderSettings.ambientEquatorColor = new Color(0.4f, 0.42f, 0.45f);
            RenderSettings.ambientGroundColor = new Color(0.2f, 0.2f, 0.22f);
        }

        private void CreateCamera()
        {
            GameObject cameraObject = new("Viewer Camera") { tag = "MainCamera" };
            cameraObject.transform.SetParent(transform, false);
            Camera viewerCamera = cameraObject.AddComponent<Camera>();
            viewerCamera.clearFlags = CameraClearFlags.SolidColor;
            viewerCamera.backgroundColor = new Color(0.16f, 0.18f, 0.21f);
            viewerCamera.nearClipPlane = 0.05f;
            viewerCamera.fieldOfView = 45f;
            _camera = cameraObject.AddComponent<ViewerOrbitCamera>();
        }
    }
}
