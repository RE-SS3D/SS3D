using System.Collections.Generic;
using Coimbra;
using SS3D.Systems.Entities.Character;
using SS3D.Systems.Entities.Data;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>The stance the viewer puts both bodies in (Rifle and Pistol are the game's Ranged mode).</summary>
    public enum ViewerStance
    {
        Peaceful,
        Melee,
        Rifle,
        Pistol,
    }

    /// <summary>Where the aim point comes from.</summary>
    public enum ViewerAimMode
    {
        Off,
        /// <summary>Under the mouse cursor (raised by the aim height when it lands on a floor).</summary>
        Mouse,
        /// <summary>A target that sweeps round the body and up and down.</summary>
        Sweep,
        /// <summary>A fixed point down the lane.</summary>
        Fixed,
        /// <summary>The selected zone of the target dummy (Actions; Manual program).</summary>
        Dummy,
    }

    /// <summary>
    /// Offline viewer for the procedural animator (Assets/Content/Scenes/ProceduralAnimationViewer.unity). Builds
    /// the course, a procedural Human and an Animator-driven twin, a camera and a light at runtime, and drives
    /// both bodies with the same <see cref="ViewerLocomotionDriver"/>, one per lane, in the same stance, holding the
    /// same item and aiming at the same point. No session, no subsystems. The debug panel (H) sets everything.
    /// </summary>
    /// <remarks>
    /// Keys: H debug panel; 1–8 programs (Manual, Walk course, Run course, Strafe box, Start/stop, Turn in place,
    /// Circle, Aim sweep); C stance; V aim mode; Q swing (Melee), T throw, E pick up, X fire (held, at the gun's rate), Z reload
    /// (Rifle), J flinch, K stagger, N go down or stand up, B knock down; WASD move (Manual, crawls while Downed), Shift run, Tab strafe; Space pause, period steps a paused frame, [ and ] time scale; G debug
    /// lines; F focus (both, procedural, twin); R restart; right mouse orbits, wheel zooms.
    /// </remarks>
    [DefaultExecutionOrder(100)]
    public sealed partial class ProceduralAnimationViewer : MonoBehaviour
    {
        private const float ProceduralLaneX = -1.5f;
        private const float TwinLaneX = 1.5f;
        private const int UpperBodyLayer = 1;
        private static readonly float[] TimeScales = { 0.1f, 0.25f, 0.5f, 1f };
        private static readonly Vector3 FixedAimPoint = new(0f, 1.4f, 7.5f);
        private static readonly int RifleAimIdleState = Animator.StringToHash("Rifle Aim Idle");
        private static readonly int PistolAimIdleState = Animator.StringToHash(PistolStanceAnimation.AimIdleState);
        private static readonly int HoldDefaultState = Animator.StringToHash("Hold Default");

        [SerializeField] private GameObject _humanPrefab;
        [SerializeField] private HumanoidKeyPoseLibrary _poseLibrary;
        [Tooltip("Procedural grips per item (where each hand holds it, finger shapes). Edited live in Item positioning mode.")]
        [SerializeField] private HeldItemPoseLibrary _heldItemPoses;
        [Tooltip("Item prefabs the bodies can hold. Guns go by their profile's hold style (rifle or pistol); anything else is melee.")]
        [SerializeField] private GameObject[] _heldItems = new GameObject[0];
        [SerializeField] private ViewerProgram _program = ViewerProgram.WalkCourse;
        [SerializeField] private ViewerStance _stance = ViewerStance.Peaceful;
        [SerializeField] private ViewerAimMode _aimMode = ViewerAimMode.Mouse;
        [Tooltip("A mouse aim on the floor is raised this far, metres (about chest height).")]
        [SerializeField] private float _aimHeight = 1.3f;
        [SerializeField] private bool _run;
        [SerializeField] private bool _showTwin = true;
        [SerializeField] private ViewerLocomotionDriver _driver = new();

        private GameObject _procedural;
        private GameObject _twin;
        private Animator _twinAnimator;
        private readonly HashSet<int> _twinParameters = new();
        private ProceduralHumanoidAnimator _proceduralAnimator;
        private ViewerOrbitCamera _camera;
        private ViewerProgram _activeProgram;
        private bool _manualStrafe;
        private float _manualStrafeYaw;
        private int _timeScaleIndex = TimeScales.Length - 1;
        private bool _paused;
        private bool _stepFrame;
        private int _focus;

        private GameObject _weapon;
        private bool _weaponInLeftHand;
        private bool _offHandBusy;
        private bool _heldDirty = true;
        private readonly List<GameObject> _heldCopies = new();
        private Transform _proceduralMuzzle;
        private string _previewPose;

        private Vector3 _aimLane;
        private bool _hasAim;
        private float _aimTime;
        private Transform _aimMarkerProcedural;
        private Transform _aimMarkerTwin;

        private HumanoidCombatMode _twinMode;
        private bool _twinPistolStance;
        private float _twinPistol;
        private float _twinUpperWeight;

        public ProceduralHumanoidAnimator ProceduralAnimator => _proceduralAnimator;
        public ViewerLocomotionDriver Driver => _driver;

        public ViewerProgram Program
        {
            get => _program;
            set => _program = value;
        }

        public ViewerStance Stance
        {
            get => _stance;
            set
            {
                _heldDirty |= _stance != value;
                _stance = value;
            }
        }

        public ViewerAimMode AimMode
        {
            get => _aimMode;
            set => _aimMode = value;
        }

        /// <summary>The item prefab held in the current stance (null in Peaceful, and in Melee when empty-handed).</summary>
        public GameObject Weapon => _stance == ViewerStance.Peaceful || (_stance == ViewerStance.Melee && _emptyHanded) ? null : _weapon;

        /// <summary>The aim point in the procedural body's lane, world space; false when nothing is aimed at.</summary>
        public bool TryGetAimPoint(out Vector3 point)
        {
            point = _aimLane + LaneOffset(ProceduralLaneX);
            return _hasAim;
        }

        private static HumanoidCombatMode ModeOf(ViewerStance stance) => stance switch
        {
            ViewerStance.Melee => HumanoidCombatMode.Melee,
            ViewerStance.Rifle or ViewerStance.Pistol => HumanoidCombatMode.Ranged,
            _ => HumanoidCombatMode.Peaceful,
        };

        private static Vector3 LaneOffset(float laneX) => new(laneX, 0f, 0f);

        private void Start()
        {
            if (_humanPrefab == null || _poseLibrary == null)
            {
                UnityEngine.Debug.LogError("[ProceduralAnimationViewer] Assign the Human prefab and the key pose library.", this);
                enabled = false;
                return;
            }

            ViewerCourse.Build(transform, new[] { ProceduralLaneX, TwinLaneX });
            BuildDummies();
            BuildReachMarkers();
            CreateLight();
            CreateCamera();
            _aimMarkerProcedural = CreateAimMarker("Aim Target (procedural)");
            _aimMarkerTwin = CreateAimMarker("Aim Target (twin)");

            // The Animator must never evaluate on the procedural body: the rig reads its hinges from the rest pose.
            _procedural = OfflineHumanoid.Instantiate(
                _humanPrefab,
                transform,
                "Procedural Human",
                copy => copy.GetComponent<Animator>().enabled = false);
            _proceduralAnimator = _procedural.AddComponent<ProceduralHumanoidAnimator>();
            _proceduralAnimator.Configure(_poseLibrary, _actionLibrary);

            _twin = OfflineHumanoid.Instantiate(_humanPrefab, transform, "Animator Human");
            _twinAnimator = _twin.GetComponent<Animator>();
            SetUpTwinBodyMotion();
            foreach (AnimatorControllerParameter parameter in _twinAnimator.parameters)
            {
                _twinParameters.Add(parameter.nameHash);
            }

            SetUpTwinFloor();

            // Close-ups (item positioning) would cull the hands: their skinned meshes keep T-pose bounds, out at
            // shoulder height. Viewer copies only; the prefab is untouched (entities map, Pitfalls).
            foreach (SkinnedMeshRenderer skin in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                skin.updateWhenOffscreen = true;
            }

            Restart();
            UnityEngine.Debug.Log("[ProceduralAnimationViewer] Procedural body on the left lane (x -1.5), Animator twin on the right (x +1.5). "
                + "H toggles the debug panel (program, stance, weapon, aim, key-pose preview, view, time).", this);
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
            TickKnockdown(dt);
            TickThrows();
            TickInteractions();
            TickGuns();
            UpdateHeldItems();
            ApplyHeldItemPose();
            UpdateDummies();
            UpdateAim(dt);
            if (dt > 0f)
            {
                ApplyFloorRootMotion();
                // A staggered or Downed body cannot run (the game's capabilities); injuries slow it and Downed crawls (health's
                // movement multiplier); the controller is off while the body falls, blends, rolls or gets up; a prone aim holds still.
                _driver.SpeedMultiplier = MovementMultiplier;
                _driver.Frozen = !_proceduralAnimator.BodyCanMove;
                Vector2 input = ProneAiming ? Vector2.zero : ReadManualInput();
                _driver.Tick(ProneAiming ? ViewerProgram.Manual : _program, input,
                    (_run || IsShiftHeld()) && !Staggered && CurrentPresentation == ProceduralPresentation.Standing, _manualStrafe, _manualStrafeYaw,
                    CombatFacingYaw(), dt);
                if (!TwinRagdolled)
                {
                    // A ragdoll's root follows its hips instead (the twin's AlignToHips).
                    SnapToGround();
                }
            }

            EaseTwinLocomotion(dt);
            PlaceBodies();
            UpdateAimMarkers();
            DriveProcedural();
            DriveTwin(dt);
            DriveTwinTurnLean();
            // The Animator's Speed as published this frame (eased, as the orchestrator sets it): what the game's Ragdoll reads
            // when the next frame goes Downed.
            _publishedGaitSpeed = _easedSpeed;
            UpdateCamera();

            if (_stepFrame)
            {
                _stepFrame = false;
                Time.timeScale = 0f;
            }
        }

        private void Restart()
        {
            ResetDowned();
            _easedGait = Vector2.zero;
            _easedSpeed = 0f;
            _activeProgram = _program;
            _driver.Position = new Vector3(0f, 0f, 2f);
            _driver.Yaw = 0f;
            _driver.ResetProgram();
            _aimTime = 0f;
            SnapToGround();
            PlaceBodies();
        }

        private void PlaceBodies()
        {
            Quaternion rotation = Quaternion.Euler(0f, _driver.Yaw, 0f);
            _procedural.transform.SetPositionAndRotation(LaneOffset(ProceduralLaneX) + _driver.Position, rotation);
            // The procedural body copies the twin's ragdoll, so the twin stays while it runs.
            _twin.SetActive(_showTwin || _twinRagdoll != TwinRagdollState.Walking);
            if (TwinRagdolled)
            {
                // Its root follows its own hips; the driver follows it.
                return;
            }

            // The twin's root keeps its own offset while a Downed sequence moves it differently from the procedural body's.
            _twin.transform.SetPositionAndRotation(LaneOffset(TwinLaneX) + _driver.Position + _twinRootOffset,
                Quaternion.Euler(0f, _driver.Yaw + _twinYawOffset, 0f));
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

        /// <summary>
        /// The item for the stance (the chosen one if it suits, else the first that does), copied into both bodies'
        /// gun hand, and a melee item into the other hand when a pistol is held with the off hand busy.
        /// </summary>
        private void UpdateHeldItems()
        {
            if (!_heldDirty)
            {
                return;
            }

            _heldDirty = false;
            foreach (GameObject copy in _heldCopies)
            {
                copy.Dispose(true);
            }

            _heldCopies.Clear();
            _proceduralWeaponCopy = null;
            _twinWeaponCopy = null;
            _proceduralMuzzle = null;
            _twinMuzzle = null;
            _proceduralMagazine = default;
            _twinMagazine = default;
            _proceduralStrikePoint = null;
            _twinStrikePoint = null;
            ClearHeldGrip();
            if (_stance == ViewerStance.Peaceful || (_stance == ViewerStance.Melee && _emptyHanded))
            {
                return;
            }

            ViewerItemKind kind = KindFor(_stance);
            if (_weapon == null || ViewerHeldItem.KindOf(_weapon) != kind)
            {
                _weapon = FirstItem(kind);
            }

            if (_weapon != null)
            {
                Hold(_weapon, _weaponInLeftHand, true);
            }

            GameObject offHandItem = _stance == ViewerStance.Pistol && _offHandBusy ? FirstItem(ViewerItemKind.Melee) : null;
            if (offHandItem != null)
            {
                Hold(offHandItem, !_weaponInLeftHand, false);
            }

            UpdateStrikePoints();
        }

        private void Hold(GameObject prefab, bool leftHand, bool isWeapon)
        {
            ProceduralRig rig = _proceduralAnimator.Rig;
            Transform proceduralDisplay = rig != null ? (leftHand ? rig.HoldLeft : rig.HoldRight) : null;
            if (proceduralDisplay != null)
            {
                GameObject pivot = ViewerHeldItem.Attach(prefab, proceduralDisplay, leftHand, out Transform muzzle, out Transform itemRoot);
                GameObject copy = isWeapon ? AdoptGrip(prefab, pivot, itemRoot, leftHand) : pivot;
                _heldCopies.Add(copy);
                if (isWeapon)
                {
                    _proceduralMuzzle = muzzle;
                    _proceduralWeaponCopy = copy;
                    _proceduralMagazine = new HeldMagazine(prefab, itemRoot);
                }
            }

            Transform twinDisplay = FindDeep(_twin.transform, leftHand ? HumanoidBoneNames.HoldLeft : HumanoidBoneNames.HoldRight);
            if (twinDisplay != null)
            {
                GameObject copy = ViewerHeldItem.Attach(prefab, twinDisplay, leftHand, out Transform twinMuzzle, out Transform twinItemRoot);
                _heldCopies.Add(copy);
                if (isWeapon)
                {
                    _twinItemRoot = twinItemRoot;
                    _twinWeaponCopy = copy;
                    _twinMuzzle = twinMuzzle;
                    _twinMagazine = new HeldMagazine(prefab, twinItemRoot);
                }
            }
        }

        private static ViewerItemKind KindFor(ViewerStance stance) => stance switch
        {
            ViewerStance.Rifle => ViewerItemKind.Rifle,
            ViewerStance.Pistol => ViewerItemKind.Pistol,
            _ => ViewerItemKind.Melee,
        };

        private GameObject FirstItem(ViewerItemKind kind)
        {
            foreach (GameObject item in _heldItems)
            {
                if (item != null && ViewerHeldItem.KindOf(item) == kind)
                {
                    return item;
                }
            }

            return null;
        }

        private void UpdateAim(float dt)
        {
            _aimTime += dt;
            switch (_aimMode)
            {
                case ViewerAimMode.Off:
                    _hasAim = false;
                    break;
                case ViewerAimMode.Mouse:
                    UpdateMouseAim();
                    break;
                case ViewerAimMode.Sweep:
                {
                    float yaw = 100f * Mathf.Sin(0.55f * _aimTime);
                    float height = 1.35f + (0.9f * Mathf.Sin((0.37f * _aimTime) + 1f));
                    _aimLane = _driver.Position + (Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * 4f) + (Vector3.up * height);
                    _hasAim = true;
                    break;
                }

                case ViewerAimMode.Fixed:
                    _aimLane = FixedAimPoint;
                    _hasAim = true;
                    break;
                case ViewerAimMode.Dummy:
                    _hasAim = TryGetDummyAim(out _aimLane);
                    break;
            }
        }

        private void UpdateMouseAim()
        {
            Mouse mouse = Mouse.current;
            Camera viewCamera = _camera != null ? _camera.GetComponent<Camera>() : null;
            if (mouse == null || viewCamera == null)
            {
                return;
            }

            Vector2 screen = mouse.position.ReadValue();
            if (IsOverPanel(screen))
            {
                return;
            }

            Ray ray = viewCamera.ScreenPointToRay(screen);
            if (!Physics.Raycast(ray, out RaycastHit hit, 100f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                return;
            }

            // Into lane space from whichever lane the cursor is over.
            float laneX = Mathf.Abs(hit.point.x - ProceduralLaneX) <= Mathf.Abs(hit.point.x - TwinLaneX) ? ProceduralLaneX : TwinLaneX;
            _aimLane = hit.point - LaneOffset(laneX);
            if (hit.normal.y > 0.7f)
            {
                _aimLane.y += _aimHeight;
            }

            _hasAim = true;
        }

        /// <summary>In a combat stance the body faces its aim (strafing), as the game faces the mouse in combat.</summary>
        private float? CombatFacingYaw()
        {
            if (_stance == ViewerStance.Peaceful || !_hasAim || !string.IsNullOrEmpty(_previewPose))
            {
                return null;
            }

            Vector3 toAim = _aimLane - _driver.Position;
            toAim.y = 0f;
            return toAim.sqrMagnitude > 0.09f ? Mathf.Atan2(toAim.x, toAim.z) * Mathf.Rad2Deg : _driver.Yaw;
        }

        private void UpdateAimMarkers()
        {
            bool show = _hasAim && _aimMode != ViewerAimMode.Off && _stance != ViewerStance.Peaceful;
            _aimMarkerProcedural.gameObject.SetActive(show);
            _aimMarkerTwin.gameObject.SetActive(show && _showTwin);
            _aimMarkerProcedural.position = _aimLane + LaneOffset(ProceduralLaneX);
            _aimMarkerTwin.position = _aimLane + LaneOffset(TwinLaneX);
        }

        private void DriveProcedural()
        {
            HumanoidCombatMode mode = ModeOf(_stance);
            _proceduralAnimator.PreviewPose = _previewPose;
            ProceduralCombatState state = new()
            {
                Mode = mode,
                ArmHold = Weapon != null ? ArmHoldPose.Weapon : ArmHoldPose.Default,
                PistolHold = _stance == ViewerStance.Pistol,
                WeaponInLeftHand = _weaponInLeftHand,
                OffHandBusy = _stance == ViewerStance.Pistol && _offHandBusy,
                HasAimPoint = _hasAim,
                AimPoint = _aimLane + LaneOffset(ProceduralLaneX),
                Muzzle = mode == HumanoidCombatMode.Ranged ? _proceduralMuzzle : null,
                PrimaryGrip = _heldPose != null && _heldPose.Anchor != HeldItemAnchor.PrimaryHand ? _primaryGrip : null,
                SecondaryGrip = _heldPose != null && _heldPose.HasSecondary ? _secondaryGrip : null,
                PrimaryFingers = _heldPose?.PrimaryFingers,
                SecondaryFingers = _heldPose != null && _heldPose.HasSecondary ? _heldPose.SecondaryFingers : null,
                GripBaseLeft = FingerBaseFor(true),
                GripBaseRight = FingerBaseFor(false),
            };
            DriveProceduralAction(ref state);
            _proceduralAnimator.Combat = state;
            DriveProceduralBody();
        }

        /// <summary>The parameters <c>AnimationOrchestrator</c> sets for locomotion and combat, from the same viewer state.</summary>
        private void DriveTwin(float dt)
        {
            if (_twinAnimator == null || !_twin.activeSelf)
            {
                return;
            }

            // The game's Ragdoll runs first; while it holds the pose (a bone blend, a get-up) the drivers are off.
            if (!TickTwinFloor())
            {
                return;
            }

            TickTwinSwingTempo();
            Vector2 gait = _easedGait;
            float speed = _easedSpeed;
            bool strafing = _driver.Strafing;
            if (_twinGait != Vector2.zero)
            {
                // Stance capture: the twin walks or runs one way where it stands (its clips have no root motion here).
                gait = _twinGait;
                speed = _twinGait.magnitude;
                strafing = false;
            }

            HumanoidCombatMode mode = ModeOf(_stance);
            bool combat = mode.IsCombat();
            bool pistol = _stance == ViewerStance.Pistol;

            SetTwinBool(Animations.Humanoid.CombatMode, combat || strafing);
            SetTwinInt(Animations.Humanoid.CombatStance, combat ? (int)mode : strafing ? 1 : 0);
            SetTwinFloat(Animations.Humanoid.VelX, gait.x);
            SetTwinFloat(Animations.Humanoid.VelZ, gait.y);
            SetTwinFloat(Animations.Humanoid.RangedVelX, _weaponInLeftHand ? -gait.x : gait.x);
            SetTwinFloat(Animations.Humanoid.MovementSpeed, speed);
            SetTwinFloat(Animations.Humanoid.Turn, _driver.Turn);
            SetTwinFloat(Animations.Humanoid.LocoRate, 1f);
            SetTwinInt(Animations.Humanoid.ArmHold, combat && Weapon != null ? (int)ArmHoldPose.Weapon : (int)ArmHoldPose.Default);
            SetTwinBool(Animations.Humanoid.MirrorUpperBody, _weaponInLeftHand);
            // As AnimationOrchestrator.ApplyLocomotion and ApplyFullBodyOverride: Downed crawls on Full Body Override.
            bool downed = CurrentPresentation == ProceduralPresentation.Downed;
            SetTwinBool(Animations.Humanoid.IsCrawling, downed);
            if (_twinAnimator.layerCount > FullBodyOverrideLayer)
            {
                _twinAnimator.SetLayerWeight(FullBodyOverrideLayer, downed ? 1f : 0f);
            }

            DriveTwinInteractions();
            DriveTwinInjuries();
            DriveTwinHits(dt);

            _twinPistol = Mathf.MoveTowards(_twinPistol, pistol ? 1f : 0f, dt / PistolStanceAnimation.BlendSeconds);
            SetTwinFloat(Animations.Humanoid.PistolHold, _twinPistol);
            _twinUpperWeight = TwinUpperBodyWeight(combat, dt);
            if (_twinAnimator.layerCount > UpperBodyLayer)
            {
                _twinAnimator.SetLayerWeight(UpperBodyLayer, _twinUpperWeight);
            }

            // As AnimationOrchestrator.ApplyCombat: entering Ranged cross-fades to the aim idle for the hold.
            if (mode == HumanoidCombatMode.Ranged && (_twinMode != HumanoidCombatMode.Ranged || _twinPistolStance != pistol))
            {
                _twinAnimator.CrossFadeInFixedTime(pistol ? PistolAimIdleState : RifleAimIdleState, 0.1f, UpperBodyLayer);
            }
            else if (mode == HumanoidCombatMode.Melee && _twinMode == HumanoidCombatMode.Ranged)
            {
                _twinAnimator.CrossFadeInFixedTime(HoldDefaultState, 0.1f, UpperBodyLayer);
            }

            _twinMode = mode;
            _twinPistolStance = pistol;
        }

        private void SetTwinFloat(int hash, float value)
        {
            if (_twinParameters.Contains(hash))
            {
                _twinAnimator.SetFloat(hash, value);
            }
        }

        private void SetTwinInt(int hash, int value)
        {
            if (_twinParameters.Contains(hash))
            {
                _twinAnimator.SetInteger(hash, value);
            }
        }

        private void SetTwinBool(int hash, bool value)
        {
            if (_twinParameters.Contains(hash))
            {
                _twinAnimator.SetBool(hash, value);
            }
        }

        private void UpdateCamera()
        {
            if (TryGetPositioningFocus(out Vector3 hands))
            {
                _camera.Target = hands;
                return;
            }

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

        private void HandleKeys()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                return;
            }

            Key[] programKeys = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8 };
            for (int i = 0; i < programKeys.Length; i++)
            {
                if (keyboard[programKeys[i]].wasPressedThisFrame)
                {
                    _program = (ViewerProgram)i;
                }
            }

            if (keyboard.hKey.wasPressedThisFrame)
            {
                _showPanel = !_showPanel;
            }

            if (keyboard.cKey.wasPressedThisFrame)
            {
                Stance = (ViewerStance)(((int)_stance + 1) % 4);
            }

            if (keyboard.vKey.wasPressedThisFrame)
            {
                _aimMode = (ViewerAimMode)(((int)_aimMode + 1) % 5);
            }

            if (keyboard.qKey.wasPressedThisFrame)
            {
                Swing();
            }

            if (keyboard.tKey.wasPressedThisFrame)
            {
                Throw();
            }

            if (keyboard.eKey.wasPressedThisFrame)
            {
                InteractByName("Pickup");
            }

            if (keyboard.xKey.wasPressedThisFrame)
            {
                Fire();
            }

            if (keyboard.zKey.wasPressedThisFrame)
            {
                Reload();
            }

            if (keyboard.jKey.wasPressedThisFrame)
            {
                Flinch();
            }

            if (keyboard.kKey.wasPressedThisFrame)
            {
                Stagger();
            }

            if (keyboard.bKey.wasPressedThisFrame)
            {
                KnockDown();
            }

            if (keyboard.nKey.wasPressedThisFrame)
            {
                if (_downed)
                {
                    StandUp();
                }
                else
                {
                    GoDown();
                }
            }

            if (keyboard.tabKey.wasPressedThisFrame)
            {
                _manualStrafe = !_manualStrafe;
                _manualStrafeYaw = _camera != null ? _camera.Yaw : _driver.Yaw;
            }

            if (keyboard.spaceKey.wasPressedThisFrame)
            {
                TogglePause();
            }

            if (keyboard.periodKey.wasPressedThisFrame)
            {
                StepFrame();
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

        private void TogglePause()
        {
            _paused = !_paused;
            Time.timeScale = _paused ? 0f : TimeScales[_timeScaleIndex];
        }

        private void StepFrame()
        {
            if (!_paused)
            {
                return;
            }

            Time.timeScale = TimeScales[_timeScaleIndex];
            _stepFrame = true;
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

        private static Transform FindDeep(Transform parent, string childName)
        {
            if (parent.name == childName)
            {
                return parent;
            }

            for (int i = 0; i < parent.childCount; i++)
            {
                Transform found = FindDeep(parent.GetChild(i), childName);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }

        private Transform CreateAimMarker(string markerName)
        {
            GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            marker.name = markerName;
            DestroyImmediate(marker.GetComponent<Collider>());
            marker.transform.SetParent(transform, false);
            marker.transform.localScale = Vector3.one * 0.09f;
            Renderer markerRenderer = marker.GetComponent<Renderer>();
            Material material = markerRenderer.material;
            material.color = new Color(1f, 0.2f, 0.8f);
            if (material.HasProperty("_BaseColor"))
            {
                material.SetColor("_BaseColor", new Color(1f, 0.2f, 0.8f));
            }

            marker.SetActive(false);
            return marker.transform;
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
