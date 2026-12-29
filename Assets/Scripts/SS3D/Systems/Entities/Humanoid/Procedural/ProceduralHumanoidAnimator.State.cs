using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// What the body is doing, read from its layers, and the root moves it asks for: for the game's bridge, the viewer and
    /// the tests.
    /// </summary>
    public sealed partial class ProceduralHumanoidAnimator
    {
        /// <summary>The key pose the stance is in or blending toward.</summary>
        public string StanceName => _stances.Target != null ? _stances.Target.Name : null;

        /// <summary>
        /// Degrees between where the held gun's muzzle points and the aim point after this frame's aim (the rifle
        /// correction and the pistol grip); negative when there is no gun or no aim to measure.
        /// </summary>
        public float AimErrorDegrees => _aim.Error;

        /// <summary>How much the body limps now, 0 to 1 (eased toward <see cref="LimpModel.LimpAmount"/>).</summary>
        public float Limp => _limp.Amount;

        /// <summary>How far the Injured stance holds the base now, 0 to 1.</summary>
        public float InjuredBlend => _limp.InjuredBlend;

        /// <summary>The hurting overlay's weight now.</summary>
        public float HurtingOverlayWeight => _hurting.Weight;

        /// <summary>The playing action's name (its Animator state), or null.</summary>
        public string ActionName => _actions.Throw.Playing ? _actions.Throw.Name : _actions.Current?.Source.Name;

        /// <summary>The playing action's time, seconds at natural speed (the windup runs faster or slower in real time).</summary>
        public float ActionTime => _actions.Clock;

        /// <summary>
        /// The viewer's timeline: holds the playing action at this time (seconds at natural speed), blended in and as the take was
        /// keyed, until set back to NaN, when it plays on from there. The game never sets it.
        /// </summary>
        public float ActionHeldTime
        {
            get => _actions.HeldTime;
            set => _actions.HeldTime = value;
        }

        /// <summary>The playing action's source, or null (a throw is posed in code and has none).</summary>
        public HumanoidAction PlayingAction => _actions.Throw.Playing ? null : _actions.Current?.Source;

        /// <summary>Drops the playing action and held loop at once (the viewer starts them over).</summary>
        public void StopAction()
        {
            _actions.Stop();
            _actions.Loop.Drop();
        }

        /// <summary>The playing action plays mirrored (with the left hand).</summary>
        internal bool PlayingActionMirrored => _actions.Current != null && _actions.Current.Mirrored;

        /// <summary>
        /// The viewer's clip editing: the arm is not carried onto the action's target (<see cref="StrikePull"/>,
        /// <see cref="ReachSolver"/>), so playing the action shows the same pose as holding it. The game never sets it.
        /// </summary>
        internal bool TargetPullOff { get; set; }

        /// <summary>
        /// How far a blow moves the hips this frame, world: toward its target (<see cref="StrikePull"/>, <see cref="SwingWeight"/>), and
        /// back from it once it landed (<see cref="StrikeKickback"/>).
        /// </summary>
        public Vector3 StrikeHipShift => _actions.Strike.Lunge + _swingWeight.HipShift + _kickback.HipShift;

        /// <summary>How far a landed blow has thrown the torso back, as a share of a plain weapon's peak on a wall.</summary>
        public float StrikeKick => _kickback.Value;

        /// <summary>How far the body's weight is into its swing: 1 for a plain blow, more when it carries past, below 0 drawn back.</summary>
        public float SwingDrive => _swingWeight.Value;

        /// <summary>Whatever lays the hold poses over this body settles its arms after them (<see cref="SettleArms"/>).</summary>
        internal bool SettlesAfterHolds { get; set; }

        /// <summary>The windup's playback rate of the playing (or last) action.</summary>
        public float ActionWindupRate => _actions.WindupRate;

        /// <summary>How much of the upper body the action holds now (0 with none, 1 once blended in).</summary>
        public float ActionWeight => _actions.Ownership;

        /// <summary>When the playing (or last) action's clock started (<see cref="Time.time"/>).</summary>
        public float ActionStartTime => _actions.StartTime;

        /// <summary>
        /// When the playing (or last) action passed its timing mark (a swing's strike, a throw's release), or negative
        /// infinity before it has.
        /// </summary>
        public float ActionMarkTime => _actions.MarkTime;

        /// <summary>
        /// When the playing (or last) action passed its mark named <paramref name="markName"/> (<see cref="Time.time"/>); false
        /// when it has no such mark or has not passed it yet. Covers every mark (the reload's six), not only the main one.
        /// </summary>
        public bool TryGetMarkTime(string markName, out float time) => _actions.TryGetMarkTime(markName, out time);

        /// <summary><paramref name="bone"/>'s turn as a clip keys it (<see cref="ActionPlayer.KeyedRotation"/>).</summary>
        internal Quaternion KeyedRotation(Transform bone) => _actions.KeyedRotation(bone);

        /// <summary>The playing (or last) action's kind.</summary>
        public ProceduralAction ActionKind => _actions.Kind;

        /// <summary>A swing plays now.</summary>
        public bool IsSwinging => _actions.Current != null && _actions.Kind == ProceduralAction.Swing;

        /// <summary>The last <see cref="ProceduralCombatState.ActionSequence"/> the body has seen (and started, if it had the action).</summary>
        public int ActionSequence => _actions.Sequence;

        /// <summary>The throw twist on the spine and chest this frame (a throw's or a standing reach's), degrees (positive turns toward +yaw).</summary>
        public float ThrowTwist => _throwTwist.Applied;

        /// <summary>The playing (or last) action holds the whole body (a floor bend).</summary>
        public bool ActionIsWholeBody => _actions.Current != null && _actions.Current.WholeBody;

        /// <summary>The held loop playing (kneel, wall work), or null.</summary>
        public string LoopName => _actions.Loop.Current?.Source.Name;

        /// <summary>How much of the body the held loop holds now (0 to 1).</summary>
        public float LoopWeight => _actions.Loop.Weight;

        /// <summary>Seconds into the held loop's cycle.</summary>
        public float LoopClock => _actions.Loop.Clock;

        /// <summary>
        /// Where the playing interaction's hand would be at contact without the reach, world space (the capture's hold point on
        /// the body as it is now); false when the action reaches for nothing.
        /// </summary>
        public bool TryGetReachPrediction(out Vector3 point) => _actions.Reach.TryGetPrediction(_frame, _actions, out point);

        /// <summary>
        /// The playing reload's time as a share of its clip (as the game's reload state's normalized time), or -1 when the body
        /// is not reloading. It tells the magazine's presentation where the reload is, as the game reads its reload state's time.
        /// </summary>
        public float ReloadNormalizedTime => _actions.ReloadNormalizedTime;

        /// <summary>
        /// The shot kick this frame, as a share of a lone shot's peak (0 at rest, 1 at a lone shot's peak, more when shots
        /// pile up). Multiply by the gun's amount for degrees.
        /// </summary>
        public float ShotKick => _recoil.Value;

        /// <summary>Where the body is between standing and lying.</summary>
        public ProceduralFloorPhase FloorPhase => _floor.Timeline.Phase;

        /// <summary>How much of the body the floor pose holds (1 from going down until the body stands again).</summary>
        public float FloorWeight => _floor.Timeline.Weight;

        /// <summary>The running get-up and its clock, seconds (null outside it).</summary>
        public string GetUpName => _floor.Timeline.GetUpName;

        public float FloorClock => _floor.Timeline.Clock;

        /// <summary>How far the prone aim has come in (0 to 1), and how far off the aim the muzzle points, degrees (-1: not aiming).</summary>
        public float ProneAim => _floor.ProneAim.Amount;

        public float ProneAimError => _floor.ProneAim.Error;

        /// <summary>How much of the crawl the lying pose shows (0 still, 1 crawling at full speed).</summary>
        public float CrawlWeight => _floor.Timeline.CrawlWeight;

        /// <summary>
        /// The game would let the body move now (its controller is on): standing, lying or crawling, and from a get-up's control
        /// return; not while it blends, rolls or gets up. For the viewer's driver.
        /// </summary>
        public bool BodyCanMove => _floor.Timeline.BodyCanMove;

        /// <summary>
        /// The body moved its root itself since the last call, lining a lying or get-up pose up with where the body lies, as the
        /// game's bone blend does: by <paramref name="shift"/> (world) and <paramref name="turn"/> degrees about up.
        /// </summary>
        public bool TakeRootShift(out Vector3 shift, out float turn) => _floor.TakeRootShift(out shift, out turn);

        /// <summary>Stands the body straight up with no get-up (a restart).</summary>
        public void ResetFloor() => _floor.Reset();

        /// <summary>The torso's tip this frame, degrees, in root space (x toward the right, z forward): where the hit pushed it.</summary>
        public Vector3 FlinchTip => _reactions.Tip;

        /// <summary>Where the body last showed its head, or its chest, world space.</summary>
        internal Vector3 ShownPoint(bool head) => transform.position + (transform.rotation * (head ? _reactions.Touch.ShownHead : _reactions.Touch.ShownChest));

        /// <summary>How far the head and arms lag behind the torso's tip this frame, degrees, in root space.</summary>
        public Vector3 FlinchLag => _reactions.Lag;

        /// <summary>Whether both hands hold the held item now, and how to put the other one back on it after moving the arms.</summary>
        internal bool TryHoldWithBoth(out SupportGrip grip) => SupportGrip.TryHold(_frame, out grip);

        /// <summary>How many stumble steps the body has started (each stagger starts one).</summary>
        public int StumbleCount => _reactions.StumbleCount;
    }
}
