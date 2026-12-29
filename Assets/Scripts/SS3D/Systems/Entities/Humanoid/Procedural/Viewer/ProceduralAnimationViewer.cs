using System.Collections.Generic;
using Coimbra;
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
    /// the injuries, Downed and ragdoll, the captures from the twin, the timing check, the held item's place and the panel.
    /// </para>
    /// </remarks>
    [DefaultExecutionOrder(100)]
    public sealed class ProceduralAnimationViewer : MonoBehaviour
    {
        [Tooltip("Thrown when the throwing hand is empty (Peaceful, fists). The game throws whatever the hand holds.")]
        [SerializeField] private GameObject _throwable;
        [SerializeField] private GameObject _humanPrefab;
        [Tooltip("Item prefabs the bodies can hold. Guns go by their profile's hold style (rifle or pistol); anything else is melee.")]
        [SerializeField] private GameObject[] _heldItems = new GameObject[0];
        [SerializeField] private ViewerProgram _program = ViewerProgram.WalkCourse;
        [SerializeField] private ViewerStance _stance = ViewerStance.Peaceful;
        [SerializeField] private ViewerAimMode _aimMode = ViewerAimMode.Mouse;
        [Tooltip("A mouse aim on the floor is raised this far, metres (about chest height).")]
        [SerializeField] private float _aimHeight = 1.3f;
        [SerializeField] private bool _run;
        [SerializeField] private bool _showTwin = true;

        private readonly ViewerLocomotionDriver _driver = new();

        private GameObject _procedural;
        private ProceduralHumanoidAnimator _proceduralAnimator;
        private ViewerProgram _activeProgram;
        private ViewerPoseStore _poseStore;
        private ViewerExitGuard _exitGuard;

        // The viewer's parts, each one concern with its own state.
        public ViewerLoadout Loadout { get; private set; }
        public ViewerAim Aim { get; private set; }
        public ViewerHeldPlacement HeldPlacement { get; private set; }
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

        /// <summary>What the procedural body is told each frame, in place of the game's components.</summary>
        internal ViewerBodyFeed BodyFeed { get; private set; }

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

        /// <summary>In Peaceful the head turns to the aim point, as a player's does while they hold the look button.</summary>
        public bool LooksAtAim { get; set; }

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
        internal void SyncHeldGrip() => HeldPlacement.OneHanded = GunInOneHand;

        public ViewerAimMode AimMode
        {
            get => _aimMode;
            set => _aimMode = value;
        }

        /// <summary>
        /// The game's settings asset: the bodies here are set up from it as a round's are (<see cref="ProceduralHumanoidAnimator.SetUp"/>),
        /// and the libraries the viewer edits are the ones it names. Null when the project has none.
        /// </summary>
        public ProceduralAnimationSettings Settings { get; private set; }

        /// <summary>The body settings as the viewer edits them.</summary>
        internal ViewerBodySettings BodySettings { get; private set; }

        /// <summary>Everything the viewer edits that has to be saved.</summary>
        internal ViewerDocuments Documents { get; private set; }

        public HumanoidActionLibrary ActionLibrary => Settings != null ? Settings.Actions : null;

        /// <summary>
        /// The held item poses the bodies read and the modes edit: the viewer's working copy of the asset (only a save writes the asset,
        /// <see cref="PoseStore"/>); null before the viewer runs.
        /// </summary>
        public HeldItemPoseLibrary HeldItemPoses => _poseStore?.Working;

        /// <summary>The working copy of the held item poses and the asset it saves into.</summary>
        public ViewerPoseStore PoseStore => _poseStore;

        internal GameObject Procedural => _procedural;
        internal GameObject HumanPrefab => _humanPrefab;

        /// <summary>The numbers the game's Human moves, twists and reaches with.</summary>
        internal ViewerHuman Human { get; private set; }

        internal HumanoidKeyPoseLibrary PoseLibrary => Settings != null ? Settings.KeyPoses : null;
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
            Settings = ScriptableSettings.GetOrFind<ProceduralAnimationSettings>();
            _poseStore = new ViewerPoseStore(Settings != null ? Settings.HeldItemPoses : null);
            BodySettings = new ViewerBodySettings(Settings);
            Loadout = new ViewerLoadout(this);
            Aim = new ViewerAim(this);
            HeldPlacement = new ViewerHeldPlacement(this);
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
            BodyFeed = new ViewerBodyFeed(this);
            ClipCapture = new ViewerClipCapture(this);
            Documents = new ViewerDocuments(Workbench.Say, Workbench.Holds.Saving, HeldPlacement, Workbench.Seats.Drafts, Workbench.Floor, Workbench.Actions.Editor.Edits, BodySettings);
            _exitGuard = new ViewerExitGuard(Documents);
        }

        private void OnEnable()
        {
            // A script reload in Play mode keeps this component but none of the parts it made in Awake, and does not run Awake again.
            if (Controls == null)
            {
                enabled = false;
                UnityEngine.Debug.LogWarning("[ProceduralAnimationViewer] The scripts reloaded while the viewer ran: it stops. Start it again.", this);
                UnityEditor.EditorApplication.isPlaying = false;
            }
        }

        private void Start()
        {
            if (_humanPrefab == null || PoseLibrary == null)
            {
                UnityEngine.Debug.LogError("[ProceduralAnimationViewer] Assign the Human prefab here, and the key pose library in the project settings (SS3D/Entities/Procedural Animation).", this);
                enabled = false;
                return;
            }

            Human = new ViewerHuman(_humanPrefab);
            if (Human.Controller == null || Human.Orchestrator == null || Human.Ik == null)
            {
                enabled = false;
                return;
            }

            _driver.Tuning = Human.Controller.Tuning;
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
            _proceduralAnimator.SetUp(Settings);

            Twin.Build(_humanPrefab);
            TwinFloor.SetUp();

            // Close-ups (the hold modes) would cull the hands: their skinned meshes keep T-pose bounds, out at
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
            _exitGuard?.Dispose();
            // What was not saved stops playing in place of what is on disk (the assets outlive Play mode).
            Documents?.Close();
            _poseStore?.Dispose();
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
            HeldPlacement.Apply();
            Dummies.Update();
            Aim.Update(dt);
            if (dt > 0f)
            {
                TwinFloor.ApplyRootMotion();
                // A staggered or Downed body cannot run (the game's capabilities); injuries slow it and Downed crawls (health's
                // movement multiplier) and turns at the crawl's rate; the controller is off while the body blends or gets up; a
                // prone aim holds still.
                _driver.SpeedMultiplier = Downed.MovementMultiplier;
                _driver.Crawls = BodyFeed.Presentation == ProceduralPresentation.Downed;
                _driver.Frozen = !_proceduralAnimator.BodyCanMove;
                Vector2 input = Downed.ProneAiming ? Vector2.zero : Controls.ReadManualInput();
                _driver.Tick(Downed.ProneAiming ? ViewerProgram.Manual : _program, input,
                    (_run || ViewerControls.IsShiftHeld()) && BodyCapabilities.ForState(BodyFeed.State).CanRun,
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
            BodyFeed.Drive();
            Twin.Drive(dt);
            Twin.DriveTurnLean();
            Workbench.Tick();
            View.Update();

            Clock.EndFrame();
        }

        /// <summary>After both bodies are posed: the reports watch them, and the mode draws its marks.</summary>
        private void LateUpdate()
        {
            HeldPlacement.FollowShotKick();
            TwinMarks.Track();
            Throws.Track();
            Interactions.TrackContacts();
            Guns.Track();
            Hits.Track();
            Workbench.DrawGizmos();
        }

        private void OnGUI()
        {
            Panel.Draw();
        }

        /// <summary>Whether the viewer may stop: asks about what is not saved, and says no when the answer is to go on.</summary>
        public bool ConfirmStop() => _exitGuard == null || _exitGuard.ConfirmStop();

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
