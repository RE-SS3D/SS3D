using System.Collections.Generic;
using SS3D.Systems.Entities.Character;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// Offline viewer for the procedural animator (Assets/Content/Scenes/ProceduralAnimationViewer.unity). Builds
    /// the course, a procedural Human and an Animator-driven twin, a camera and a light at runtime, and drives
    /// both bodies with the same <see cref="ViewerLocomotionDriver"/>, one per lane, in the same stance, holding the
    /// same item and aiming at the same point. No session, no subsystems. The debug panel (H) sets everything.
    /// </summary>
    /// <remarks>
    /// The panel's Mode switch picks what the scene is for: the animation tests (everything below), or Item holds
    /// (<see cref="ViewerHoldSetup"/>): the body stands holding one item at a time, in both hands, and the item's grips and
    /// hold style are set up and saved into its prefab.
    /// <para>
    /// Keys: H debug panel; 1–8 programs (Manual, Walk course, Run course, Strafe box, Start/stop, Turn in place,
    /// Circle, Aim sweep); C stance; V aim mode; Q swing (Melee), T throw, E pick up, X fire (held, at the gun's rate), Z reload
    /// (Rifle), J flinch, K stagger, N go down or stand up, B knock down; WASD move (Manual, crawls while Downed), Shift run, Tab strafe; Space pause, period steps a paused frame, [ and ] time scale; G debug
    /// lines; F focus (both, procedural, twin); R restart; right mouse orbits, wheel zooms. In Item holds: Up and Down step
    /// through the items.
    /// </para>
    /// <para>
    /// This component holds the scene's settings, builds the bodies and runs the frame in order. Each concern is a plain
    /// class it owns, with its own state: the twin, the held items, the aim, the swings, throws, interactions, guns and hits,
    /// the injuries, Downed and ragdoll, the captures from the twin, the timing check, item positioning and the panel.
    /// </para>
    /// </remarks>
    [DefaultExecutionOrder(100)]
    public sealed class ProceduralAnimationViewer : MonoBehaviour
    {
        [Tooltip("Actions the procedural body plays (the swings, throws and interactions), captured from the twin in the Actions section.")]
        [SerializeField] private HumanoidActionLibrary _actionLibrary;
        [Tooltip("Thrown when the throwing hand is empty (Peaceful, fists). The game throws whatever the hand holds.")]
        [SerializeField] private GameObject _throwable;
        [SerializeField] private GameObject _humanPrefab;
        [SerializeField] private HumanoidKeyPoseLibrary _poseLibrary;
        [Tooltip("Procedural grips per item (where each hand holds it, finger shapes). The viewer edits a copy of it live; a save writes the saved item's grips into it.")]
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
        private ProceduralHumanoidAnimator _proceduralAnimator;
        private ViewerProgram _activeProgram;
        private ViewerPoseStore _poseStore;

        // The viewer's parts, each one concern with its own state.
        public ViewerLoadout Loadout { get; private set; }
        public ViewerAim Aim { get; private set; }
        public ViewerItemPositioning ItemPositioning { get; private set; }
        public ViewerWorkbench Workbench { get; private set; }
        public ViewerSwings Swings { get; private set; }
        public ViewerThrows Throws { get; private set; }
        public ViewerInteractions Interactions { get; private set; }
        public ViewerGuns Guns { get; private set; }
        public ViewerHits Hits { get; private set; }
        public ViewerInjuries Injuries { get; private set; }
        public ViewerDowned Downed { get; private set; }
        public ViewerRagdoll Ragdoll { get; private set; }
        public ViewerTwinFloor TwinFloor { get; private set; }
        public ViewerTwinTwist TwinTwist { get; private set; }
        public ViewerActionCapture ActionCapture { get; private set; }
        public ViewerInjuryCapture InjuryCapture { get; private set; }
        public ViewerDownedCapture DownedCapture { get; private set; }
        public ViewerStanceCapture StanceCapture { get; private set; }
        public ViewerTimingCheck TimingCheck { get; private set; }
        internal ViewerPanel Panel { get; private set; }
        internal ViewerControls Controls { get; private set; }
        internal ViewerView View { get; private set; }
        internal ViewerClock Clock { get; private set; }
        internal ViewerTwin Twin { get; private set; }
        internal ViewerTwinMarks TwinMarks { get; private set; }
        internal ViewerTwinRagdoll TwinRagdoll { get; private set; }
        internal ViewerTargetDummies Dummies { get; private set; }
        internal ViewerActionState Actions { get; private set; }
        internal ViewerClipCapture ClipCapture { get; private set; }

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
                if (_stance != value)
                {
                    Loadout.MarkDirty();
                }

                _stance = value;
            }
        }

        /// <summary>
        /// The gun is aimed with one hand: a pistol held out with the other hand off it, any other gun from the hip (the Item holds
        /// mode's GUN HANDS: ONE). The other hand takes no part in the aim.
        /// </summary>
        public bool OneHandedAim { get; set; }

        /// <summary>
        /// The procedural body is given its stance as the game gives it (<c>ProceduralGameBody</c>): Harm stands in the Peaceful pose
        /// with the torso following the aim (<see cref="HumanoidCombatModeExtensions.ShownStance"/>), rather than the melee guard
        /// the animation tests show. The Actions mode sets it, so an action there looks as it does in a round.
        /// </summary>
        internal bool GameStance { get; set; }

        /// <summary>
        /// The gun is held in one hand, as the game's body reads it (<see cref="ProceduralCombatState.GunInOneHand"/>): aimed with one
        /// hand (<see cref="OneHandedAim"/>), or a pistol with its other hand busy (the Off hand busy toggle). Its one-handed grip is
        /// the one it hangs by, not the two-handed aim's.
        /// </summary>
        public bool GunInOneHand => OneHandedAim || (_stance == ViewerStance.Pistol && Loadout.OffHandBusy);

        /// <summary>
        /// The one rule for which grip the held item hangs by: the one-handed grip while <see cref="GunInOneHand"/>. Every frame,
        /// and again the moment the Item holds mode changes the aim or the hand, so nothing else writes it.
        /// </summary>
        internal void SyncHeldGrip() => ItemPositioning.OneHanded = GunInOneHand;

        public ViewerAimMode AimMode
        {
            get => _aimMode;
            set => _aimMode = value;
        }

        public HumanoidActionLibrary ActionLibrary => _actionLibrary;

        /// <summary>
        /// The held item poses the bodies read and the modes edit: the viewer's working copy of the asset while it runs (only a save
        /// writes the asset, <see cref="PoseStore"/>), the asset itself before then.
        /// </summary>
        public HeldItemPoseLibrary HeldItemPoses => _poseStore != null ? _poseStore.Working : _heldItemPoses;

        /// <summary>The working copy of the held item poses and the asset it saves into.</summary>
        public ViewerPoseStore PoseStore => _poseStore;

        /// <summary>The body's presentation, as the game's health and combat would set it.</summary>
        public ProceduralPresentation CurrentPresentation => Ragdoll.IsDead ? ProceduralPresentation.Dead
            : Ragdoll.IsCritical || Ragdoll.KnockdownLeft > 0f ? ProceduralPresentation.Collapsed
            : Downed.IsDowned ? ProceduralPresentation.Downed
            : ProceduralPresentation.Standing;

        internal GameObject Procedural => _procedural;
        internal GameObject HumanPrefab => _humanPrefab;
        internal HumanoidKeyPoseLibrary PoseLibrary => _poseLibrary;
        internal IReadOnlyList<GameObject> HeldItems => _heldItems;
        internal GameObject Throwable => _throwable;
        internal bool ShowTwin
        {
            get => _showTwin;
            set => _showTwin = value;
        }

        /// <summary>A mouse aim on the floor is raised this far, metres.</summary>
        internal float AimHeight
        {
            get => _aimHeight;
            set => _aimHeight = value;
        }

        private void Awake()
        {
            _poseStore = new ViewerPoseStore(_heldItemPoses);
            Loadout = new ViewerLoadout(this);
            Aim = new ViewerAim(this);
            ItemPositioning = new ViewerItemPositioning(this);
            Workbench = new ViewerWorkbench(this);
            Swings = new ViewerSwings(this);
            Throws = new ViewerThrows(this);
            Interactions = new ViewerInteractions(this);
            Guns = new ViewerGuns(this);
            Hits = new ViewerHits(this);
            Injuries = new ViewerInjuries(this);
            Downed = new ViewerDowned(this);
            Ragdoll = new ViewerRagdoll(this);
            TwinFloor = new ViewerTwinFloor(this);
            TwinTwist = new ViewerTwinTwist(this);
            ActionCapture = new ViewerActionCapture(this);
            InjuryCapture = new ViewerInjuryCapture(this);
            DownedCapture = new ViewerDownedCapture(this);
            StanceCapture = new ViewerStanceCapture(this);
            TimingCheck = new ViewerTimingCheck(this);
            Panel = new ViewerPanel(this);
            Controls = new ViewerControls(this);
            View = new ViewerView(this);
            Clock = new ViewerClock();
            Twin = new ViewerTwin(this);
            TwinMarks = new ViewerTwinMarks(this);
            TwinRagdoll = new ViewerTwinRagdoll(this);
            Dummies = new ViewerTargetDummies(this);
            Actions = new ViewerActionState(this);
            ClipCapture = new ViewerClipCapture(this);
        }

        private void Start()
        {
            if (_humanPrefab == null || _poseLibrary == null)
            {
                UnityEngine.Debug.LogError("[ProceduralAnimationViewer] Assign the Human prefab and the key pose library.", this);
                enabled = false;
                return;
            }

            ViewerCourse.Build(transform, new[] { ViewerScene.ProceduralLaneX, ViewerScene.TwinLaneX });
            Dummies.Build();
            Interactions.BuildReachMarkers();
            View.CreateLight();
            View.CreateCamera();
            Aim.BuildMarkers();

            // The Animator must never evaluate on the procedural body: the rig reads its hinges from the rest pose.
            _procedural = OfflineHumanoid.Instantiate(
                _humanPrefab,
                transform,
                "Procedural Human",
                copy => copy.GetComponent<Animator>().enabled = false);
            _proceduralAnimator = _procedural.AddComponent<ProceduralHumanoidAnimator>();
            _proceduralAnimator.Configure(_poseLibrary, _actionLibrary);

            Twin.Build(_humanPrefab);
            TwinFloor.SetUp();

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
            _poseStore?.Dispose();
            // The action clips being edited stop playing in place of the saved ones (the library asset outlives Play mode).
            Workbench?.Actions.Editor.Edits.Shutdown();
        }

        private void Update()
        {
            Controls.HandleKeys();
            if (_procedural == null)
            {
                return;
            }

            if (_program != _activeProgram)
            {
                Restart();
            }

            float dt = Time.deltaTime;
            Ragdoll.TickKnockdown(dt);
            Throws.Tick();
            Interactions.Tick();
            Guns.Tick();
            Loadout.Update();
            // The hold the item hangs by is the one for the hands the gun is held in (as the game's body picks it).
            SyncHeldGrip();
            ItemPositioning.Apply();
            Dummies.Update();
            Aim.Update(dt);
            if (dt > 0f)
            {
                TwinFloor.ApplyRootMotion();
                // A staggered or Downed body cannot run (the game's capabilities); injuries slow it and Downed crawls (health's
                // movement multiplier) and turns at the crawl's rate; the controller is off while the body blends or gets up; a
                // prone aim holds still.
                _driver.SpeedMultiplier = Downed.MovementMultiplier;
                _driver.Crawls = CurrentPresentation == ProceduralPresentation.Downed;
                _driver.Frozen = !_proceduralAnimator.BodyCanMove;
                Vector2 input = Downed.ProneAiming ? Vector2.zero : Controls.ReadManualInput();
                _driver.Tick(Downed.ProneAiming ? ViewerProgram.Manual : _program, input,
                    (_run || ViewerControls.IsShiftHeld()) && !Hits.Staggered && CurrentPresentation == ProceduralPresentation.Standing,
                    Controls.ManualStrafe, Controls.ManualStrafeYaw,
                    Aim.CombatFacingYaw(), dt);
                if (!TwinFloor.TwinRagdolled)
                {
                    // A ragdoll's root follows its hips instead (the twin's AlignToHips).
                    SnapToGround();
                }
            }

            Twin.EaseLocomotion(dt);
            PlaceBodies();
            Aim.UpdateMarkers();
            DriveProcedural();
            Twin.Drive(dt);
            Twin.DriveTurnLean();
            Workbench.Tick();
            View.Update();

            Clock.EndFrame();
        }

        /// <summary>After both bodies are posed: the reports watch them, and Item positioning draws its grips.</summary>
        private void LateUpdate()
        {
            ItemPositioning.FollowShotKick();
            TwinMarks.Track();
            Throws.Track();
            Interactions.TrackContacts();
            Guns.Track();
            Hits.Track();
            ItemPositioning.DrawGizmos();
            Workbench.DrawGizmos();
        }

        private void OnGUI()
        {
            Panel.Draw();
        }

        internal void Restart()
        {
            ResetFloor();
            Twin.ResetEasing();
            _activeProgram = _program;
            _driver.Position = new Vector3(0f, 0f, 2f);
            _driver.Yaw = 0f;
            _driver.ResetProgram();
            Aim.ResetSweep();
            SnapToGround();
            PlaceBodies();
        }

        /// <summary>Both bodies standing again: Downed, the twin's timeline, the ragdoll and the procedural body's floor states.</summary>
        private void ResetFloor()
        {
            Downed.Reset();
            TwinFloor.Reset();
            Ragdoll.Reset();
            _proceduralAnimator?.ResetFloor();
        }

        private void PlaceBodies()
        {
            Quaternion rotation = Quaternion.Euler(0f, _driver.Yaw, 0f);
            _procedural.transform.SetPositionAndRotation(ViewerScene.LaneOffset(ViewerScene.ProceduralLaneX) + _driver.Position, rotation);
            // The procedural body copies the twin's ragdoll, so the twin stays while it runs.
            Twin.Body.SetActive(_showTwin || !TwinFloor.IsWalking);
            if (TwinFloor.TwinRagdolled)
            {
                // Its root follows its own hips; the driver follows it.
                return;
            }

            // The twin's root keeps its own offset while a Downed sequence moves it differently from the procedural body's.
            Twin.Body.transform.SetPositionAndRotation(ViewerScene.LaneOffset(ViewerScene.TwinLaneX) + _driver.Position + TwinFloor.RootOffset,
                Quaternion.Euler(0f, _driver.Yaw + TwinFloor.YawOffset, 0f));
        }

        /// <summary>Puts the root on the floor under it, as the CharacterController's step offset does.</summary>
        private void SnapToGround()
        {
            Vector3 position = _driver.Position;
            Vector3 origin = new(ViewerScene.ProceduralLaneX + position.x, position.y + 1.2f, position.z);
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                position.y = hit.point.y;
            }

            _driver.Position = position;
        }

        private void DriveProcedural()
        {
            HumanoidCombatMode mode = ViewerScene.ModeOf(_stance);
            _proceduralAnimator.PreviewPose = Panel.PreviewPose;
            // As the game's body state builds it: a gun in one hand is a pistol held out with the other hand off it, or (any other
            // gun) held from the hip; neither has the other hand on the gun, and both hang by the item's one-handed grip.
            bool pistol = _stance == ViewerStance.Pistol;
            bool oneHanded = OneHandedAim && mode == HumanoidCombatMode.Ranged;
            bool hip = oneHanded && !pistol;
            bool offHandBusy = pistol && (Loadout.OffHandBusy || oneHanded);
            HeldItemPose held = ItemPositioning.HeldPose;
            bool twin = oneHanded && Workbench.Holds.Posing.TwinMuzzle != null;
            bool secondary = held != null && held.HasSecondary && !hip && !offHandBusy;
            ProceduralCombatState state = new()
            {
                Mode = GameStance ? mode.ShownStance() : mode,
                FollowsAim = GameStance && mode == HumanoidCombatMode.Melee && _proceduralAnimator.IsSwinging,
                ArmHold = Loadout.ArmHold,
                PistolHold = pistol,
                WeaponInLeftHand = Loadout.WeaponInLeftHand,
                OffHandBusy = offHandBusy,
                OneHanded = hip,
                HasAimPoint = Aim.HasAim,
                AimPoint = Aim.LanePoint + ViewerScene.LaneOffset(ViewerScene.ProceduralLaneX),
                Muzzle = mode == HumanoidCombatMode.Ranged ? Loadout.ProceduralMuzzle : null,
                OffHandMuzzle = twin ? Workbench.Holds.Posing.TwinMuzzle : null,
                DualOffset = twin ? Workbench.Holds.Grips.DualOffset : Vector3.zero,
                PrimaryGrip = held != null && held.Anchor != HeldItemAnchor.PrimaryHand && !hip && !ItemPositioning.HangFromHand ? ItemPositioning.PrimaryGrip : null,
                SecondaryGrip = secondary ? ItemPositioning.SecondaryGrip : null,
                PrimaryFingers = held?.PrimaryFingers,
                SecondaryFingers = secondary ? held.SecondaryFingers : null,
                // The second gun of a dual wield is held as the first, mirrored: its hand takes the first's finger base too.
                GripBaseLeft = ItemPositioning.FingerBaseFor(true, twin && !Loadout.WeaponInLeftHand),
                GripBaseRight = ItemPositioning.FingerBaseFor(false, twin && Loadout.WeaponInLeftHand),
            };
            Actions.Drive(ref state);
            Workbench.Holds.Stage.DriveThrowReady(ref state);
            _proceduralAnimator.Combat = state;
            DriveProceduralBody();
        }

        private void DriveProceduralBody()
        {
            _proceduralAnimator.BodyState = new ProceduralBodyState
            {
                Presentation = CurrentPresentation,
                LimpSide = Injuries.Limp,
                InjuredLeg = Injuries.InjuredLeg,
                InjuredArmLeft = Injuries.ArmLeft,
                InjuredArmRight = Injuries.ArmRight,
                WaveSequence = Injuries.WaveSequence,
                HasIntent = true,
                IntendedVelocity = _driver.IntendedVelocity,
            };
        }
    }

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
}
