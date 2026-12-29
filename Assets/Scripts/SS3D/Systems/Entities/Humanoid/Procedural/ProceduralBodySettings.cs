using System;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>Tunables for the pelvis, spine, feet, arms and head layers of <see cref="ProceduralHumanoidAnimator"/>.</summary>
    [Serializable]
    public sealed class ProceduralBodySettings
    {
        [Header("Pelvis")]
        [Tooltip("How far the hips sink (bent knees) when walking and running, metres.")]
        public float WalkCrouch = 0.02f;
        public float RunCrouch = 0.06f;
        [Tooltip("Hips rise and fall per step, metres, on top of the dip the legs' reach makes at each landing. "
            + "Walking peaks over the planted foot; running dips there.")]
        public float WalkBob = 0.018f;
        public float RunBob = 0.02f;
        [Tooltip("Hips shift toward the planted foot, metres.")]
        public float WalkSway = 0.032f;
        public float RunSway = 0.008f;
        [Tooltip("Hips turn with the leg that swings forward, degrees per metre the feet are apart along the body.")]
        public float PelvisYawPerMetre = 22f;
        public float MaxPelvisYaw = 12f;
        [Tooltip("The hip on the swinging side drops, degrees at the top of a swing.")]
        public float PelvisRoll = 6.5f;
        [Tooltip("The body's weight on the hips: they give a little further at each landing, then come back. "
            + "Only ever lower than the legs need, never higher.")]
        public SpringShape HipsWeightSpring = new(3f, 0.4f, 1.2f);
        [Tooltip("Seconds the hips take to follow the floor under the feet (stairs, ramps).")]
        public float FloorHeightSmoothing = 0.08f;
        [Tooltip("0 puts the hips over the feet's average floor height; 1 over the higher foot's (less crouch on stairs).")]
        [Range(0f, 1f)]
        public float FloorHighFootBias = 0.5f;

        [Header("Posture")]
        [Tooltip("While moving, the stance pose's upright, slightly arched back gives way to a walker's: forward pitch "
            + "added to each spine bone, degrees, walking and running. Most of it comes from the hips and lower back, "
            + "and the neck tips back so the head stays over the chest.")]
        public SpinePosture WalkPosture = new(5f, 6f, 1f, -4f);
        public SpinePosture RunPosture = new(11f, 10f, 3f, -7f);
        [Tooltip("While moving, the hips and shoulders turn to face the way the body travels, undoing any twist the stance "
            + "pose stands with (0 keeps the twist, 1 squares them up).")]
        [Range(0f, 1f)]
        public float SquareUpWhileMoving = 1f;
        [Tooltip("While moving, both upper arms swing about this hang, degrees forward of plumb, wherever the stance pose "
            + "holds them: walking, and running (carried further back, elbows bent).")]
        public float WalkArmHang = -5f;
        public float RunArmHang = -20f;

        [Header("Walk and run cycles")]
        [Tooltip("The baked walk (HumanActions.asset, HumanoidKeyPoseBaker.BakeWalkCycle) the Peaceful walk mixes in under the "
            + "procedural motion, played on the gait's stride clock.")]
        public string WalkCycleAction = "Walk Cycle";
        [Tooltip("How much of the Peaceful walking pose comes from the baked walk cycle: 0 is the Idle pose alone, 1 the cycle "
            + "alone. The gait still places the feet; walking sideways or back and the combat stances leave it out.")]
        [Range(0f, 1f)]
        public float WalkCycleWeight = 0.35f;
        [Tooltip("The baked run (HumanActions.asset, HumanoidKeyPoseBaker.BakeRunCycle) the Peaceful run mixes in, as the walk "
            + "cycle does the walk.")]
        public string RunCycleAction = "Run Cycle";
        [Tooltip("How much of the Peaceful running pose comes from the baked run cycle: 0 is the Idle pose alone, 1 the cycle alone.")]
        [Range(0f, 1f)]
        public float RunCycleWeight = 0.5f;
        [Tooltip("How much of the procedural arm swing, hang, elbow bend, flare and spread, the lean, hip bob, sway, roll and "
            + "stride turn give way to a cycle's share: 0 keeps them all on top of the cycle's own, 1 leaves that share to the cycle.")]
        [Range(0f, 1f)]
        public float CycleTakesOver = 1f;

        [Header("Feet")]
        [Tooltip("Heel-strike toe lift at walk and run, degrees.")]
        public float WalkHeelStrike = 14f;
        public float RunHeelStrike = 6f;
        [Tooltip("Seconds after landing the foot takes to roll flat.")]
        public float HeelStrikeSettle = 0.12f;
        [Tooltip("Heel lift per metre a planted foot is behind its hip, past the dead zone, degrees.")]
        public float HeelLiftPerMetre = 70f;
        public float HeelLiftDeadZone = 0.12f;
        public float MaxHeelLift = 50f;
        [Tooltip("Distance from the ankle back to the heel's floor contact, metres.")]
        public float HeelBack = 0.05f;
        [Tooltip("Legs straighten to at most this fraction of their length.")]
        public float MaxLegExtension = 0.99f;
        [Tooltip("The most a foot's ground can be above the body's floor, metres: a ramp or a kerb. Anything taller (a table, a "
            + "chair seat, a low machine) is not ground, so the feet stay on the floor beside it.")]
        public float FootStepUp = 0.3f;
        [Tooltip("A planted leg that would be out of reach this far ahead, seconds, with its heel lifted StretchHeelShare of "
            + "the way up, steps now.")]
        public float StepAheadSeconds = 0f;
        [Range(0f, 1f)]
        public float StretchHeelShare = 0.85f;
        [Tooltip("How far a swinging knee turns toward the facing the foot lands with, at the top of the swing.")]
        [Range(0f, 1f)]
        public float KneeLead = 0.15f;

        [Header("Arms")]
        [Tooltip("Arm swing per metre the feet are apart along the body, degrees.")]
        public float WalkArmSwingPerMetre = 42f;
        public float RunArmSwingPerMetre = 32f;
        public float WalkMaxArmSwing = 27f;
        public float RunMaxArmSwing = 28f;
        [Tooltip("How the swing follows the legs: a little behind, with a small overshoot at each end. Keep it well above "
            + "the run's stride frequency, or the arms resonate and fall a quarter cycle behind the legs.")]
        public SpringShape ArmSwingSpring = new(2.8f, 0.55f, 0f);
        [Tooltip("Elbow bend added to the stance pose's while moving, degrees.")]
        public float WalkElbowFlex = 0f;
        public float RunElbowFlex = 65f;
        [Tooltip("Extra elbow bend per degree the arm swings forward.")]
        public float ForwardSwingElbowFlex = 0.2f;
        [Tooltip("The forearm trails the upper arm.")]
        public SpringShape ElbowSpring = new(3.5f, 0.5f, 0f);
        [Tooltip("Arms out from the stance pose's, away from the body's sides, degrees, standing, walking and running: "
            + "the elbows stand off the ribs and the hands clear the hips as they swing past.")]
        public float IdleArmSpread = 2f;
        public float WalkArmSpread = 9f;
        public float RunArmSpread = 16f;
        [Tooltip("While moving, the upper arm rolls inward about its length, degrees, walking and running: the bent elbow "
            + "points out and the forearm comes in under it, so the elbows stand off the body without the hands going wide. "
            + "Keep running's low: with the elbow bent near 90° the roll swings the hand straight into the belly.")]
        public float WalkElbowFlare = 36f;
        public float RunElbowFlare = 0f;
        [Tooltip("Running, the upper arm rolls inward as it swings forward, degrees at the front of the swing: the forearm "
            + "comes across the body, then back out as the arm swings back.")]
        public float RunCrossBody = 55f;

        [Header("Hands")]
        [Tooltip("The hand hangs forward of the stance pose's at the wrist, degrees, standing, walking and running.")]
        public float IdleWristDroop = 17f;
        public float WalkWristDroop = 17f;
        public float RunWristDroop = 25f;
        [Tooltip("The hand trails the arm's swing through a spring at the wrist: it lags behind, then flicks past at each end.")]
        public SpringShape WristSpring = new(2.5f, 0.4f, 0f);
        public float MaxWristLag = 20f;
        [Tooltip("Fingers curl past the stance pose's at each joint, degrees, standing, walking and running (a loose fist).")]
        public float IdleFingerCurl = 4f;
        public float WalkFingerCurl = 11f;
        public float RunFingerCurl = 55f;
        [Tooltip("The shoulder girdle turns with the arms, degrees per degree of arm swing.")]
        public float ShoulderSwingShare = 0.35f;

        [Header("Spine and head")]
        [Tooltip("Share of the hips' turn the chest turns back (above 1 counter-rotates the shoulders).")]
        public float ChestCounterYaw = 1.6f;
        [Tooltip("The upper body's mass following the hips. Response 2 ignores steady travel, so only bobs, sways and changes of speed show.")]
        public SpringShape TorsoSpring = new(2.6f, 0.45f, 2f);
        [Tooltip("Forward flex per metre the upper body lags above the hips (it folds a little as the hips drop), degrees.")]
        public float TorsoFlexPerMetre = 70f;
        [Tooltip("Tilt per metre the upper body lags behind or ahead of the hips, degrees.")]
        public float TorsoTiltPerMetre = 60f;
        [Tooltip("Side bend per metre the upper body lags to the side of the hips, degrees.")]
        public float TorsoSideBendPerMetre = 140f;
        public float MaxTorsoFollow = 9f;
        [Tooltip("0 lets the head ride the chest; 1 holds it level, facing the body's forward.")]
        public float HeadStabilization = 0.5f;
        [Tooltip("The head nods with the upper body's vertical lag, degrees per metre.")]
        public float HeadNodPerMetre = 70f;
        [Tooltip("Turning, the chest, neck and head look into the turn ahead of the hips, by up to this many degrees in all "
            + "(the owner, 2026-11-29: smooth turns). On the owner toward where the input means to go, elsewhere where the "
            + "body will face TurnLeadSeconds ahead. Not in a combat stance, whose aim holds the upper body.")]
        public float MaxTurnLead = 60f;
        public float TurnLeadSeconds = 0.2f;
        [Tooltip("Share of the turn lead the spine, the chest and the head each turn to, from the root's facing, so the turn "
            + "runs up the body from the hips to the head (the owner, 2026-11-30: the chest and spine did not move ahead "
            + "enough; it all moved in one go). The neck sits between the chest and the head.")]
        public float TurnLeadSpine = 0.25f;
        public float TurnLeadChest = 0.55f;
        public float TurnLeadHead = 1f;
        [Range(0f, 1f)]
        public float TurnLeadNeckShare = 0.4f;
        [Tooltip("How long each takes to get there, seconds: the head first, then the chest, then the spine.")]
        public float SpineTurnSeconds = 0.16f;
        public float ChestTurnSeconds = 0.11f;
        public float HeadTurnSeconds = 0.05f;
        [Tooltip("Fastest each turns in the world, degrees per second. The head's must stay well above the body's own turn "
            + "rates (MovementFeel: up to 480), or it cannot get ahead of the body and looks fixed to the torso (the owner, "
            + "2026-11-30).")]
        public float SpineTurnRate = 330f;
        public float ChestTurnRate = 380f;
        public float HeadTurnRate = 650f;
        [Tooltip("The chest turns no further than this from the hips, degrees.")]
        public float MaxChestTwist = 36f;
        [Tooltip("The hips turn this share of the way toward where the feet face, so in a turn they trail the body behind the "
            + "planted feet while the chest leads: the turn twists through the torso instead of turning it as one piece.")]
        public float PelvisFollowFeet = 0.5f;
        [Tooltip("Furthest the hips turn after the feet, degrees.")]
        public float MaxPelvisFollowFeet = 25f;
        [Tooltip("The hips follow the feet's facing through this much smoothing, seconds, so a foot stepping round does not "
            + "whip them with it.")]
        public float PelvisFollowSeconds = 0.15f;
        [Tooltip("Natural hip rotation: the knee turns out from the way the pelvis faces at most this far, degrees, and in at "
            + "most HipInternalRotation.")]
        public float HipExternalRotation = 40f;
        public float HipInternalRotation = 10f;

        [Header("Stances")]
        [Tooltip("Key poses for the combat stances. Armed melee, the rifle and the pistol are the Animator-driven Human's "
            + "own held poses, captured in the procedural viewer with a walking pose per direction of travel; unarmed melee "
            + "is the SS3D-Art guard. Without a captured pistol pose the pistol hold starts from the standing pose and "
            + "reaches the arms out to the grip.")]
        public string MeleePose = "Melee";
        public string MeleeWeaponPose = "MeleeWeapon";
        public string RiflePose = "RifleAim";
        public string PistolPose = "PistolAim";
        [Tooltip("Seconds a change of stance takes to blend.")]
        public float StanceBlendSeconds = 0.25f;
        [Tooltip("Share of the walking arm swing, hang, spread and hand motion an unarmed melee guard keeps (1 = a free arm).")]
        [Range(0f, 1f)]
        public float MeleeArmFreedom = 0.3f;
        [Tooltip("Fingers close round a held weapon's grip by this much past the pose, at each joint, degrees.")]
        public float GripFingerCurl = 30f;
        [Tooltip("Unarmed melee, both fists come up to guard at this point from their shoulder joints, metres (out to "
            + "their side, up, forward).")]
        public Vector3 MeleeGuardOffset = new(-0.1f, -0.3f, 0.26f);

        [Header("Aim")]
        [Tooltip("Share of the aim turn the spine takes; the chest takes the rest (as the game's ranged aim correction).")]
        [Range(0f, 1f)]
        public float AimSpineShare = 0.4f;
        [Tooltip("Largest torso turn toward the aim, degrees: past it the body turning (combat facing) has to carry it.")]
        public float AimMaxYaw = 35f;
        [Tooltip("Largest torso pitch toward the aim, degrees.")]
        public float AimMaxPitch = 60f;
        [Tooltip("Rate the aim point follows its target, per second (exponential); the correction itself is exact every frame.")]
        public float AimSmoothing = 14f;
        [Tooltip("Rate the aim fades in and out when combat starts or ends, per second.")]
        public float AimBlendRate = 8f;
        [Tooltip("Aim points nearer than this to the muzzle (or chest) are read from this far back, so the aim stays steady, metres.")]
        public float MinAimDistance = 0.8f;
        [Tooltip("Share of the head's turn toward the aim point (the game's look-at head weight).")]
        [Range(0f, 1f)]
        public float HeadLookWeight = 0.65f;
        public float MaxHeadLookYaw = 70f;
        public float MaxHeadLookPitch = 45f;
        [Tooltip("Share of the head's turn toward the spot under the cursor while the look button is held (Help intent), "
            + "within the same yaw and pitch limits as the aim's head look.")]
        [Range(0f, 1f)]
        public float LookPointWeight = 0.9f;
        [Tooltip("Rate the head's look angles follow the cursor's, per second (exponential).")]
        public float LookPointSmoothing = 12f;
        [Tooltip("Fastest the head turns toward the cursor, degrees per second: a cursor that goes round the body or jumps "
            + "is a turn to follow, not a snap.")]
        public float LookPointTurnRate = 240f;
        [Tooltip("Rate the head turns to the look and back, per second.")]
        public float LookPointBlendRate = 6f;
        [Tooltip("Share of the turn toward the cursor the torso takes while the look button is held; the head takes the rest.")]
        [Range(0f, 1f)]
        public float LookTorsoShare = 0.4f;
        [Tooltip("Furthest the torso turns toward the cursor, degrees. Beyond it the head, then (standing still) the whole body.")]
        public float MaxLookTorsoTwist = 28f;
        [Tooltip("Rate the torso follows the turn it is asked for, per second (exponential); slower than the head, which leads it.")]
        public float LookTorsoSmoothing = 5f;
        [Tooltip("Fastest the torso turns toward the cursor, degrees per second.")]
        public float LookTorsoTurnRate = 120f;
        [Tooltip("Melee turns only this share of the aim's pitch into the torso: a guard watches, it does not point.")]
        [Range(0f, 1f)]
        public float MeleePitchShare = 0.4f;
        [Tooltip("Harm without a gun, in the Peaceful pose: the share of the aim's pitch the torso turns into, more than a guard's, "
            + "so the body leans toward the mouse (the owner, 2026-12-08).")]
        [Range(0f, 1f)]
        public float HarmPitchShare = 0.7f;
        [Tooltip("Harm without a gun: the share of the head's turn toward the aim point, more than a combat stance's (HeadLookWeight).")]
        [Range(0f, 1f)]
        public float HarmHeadLookWeight = 0.9f;

        [Header("Hip hold (a gun aimed with one hand)")]
        [Tooltip("The gun hand sits this far out along the aim line from the base of the neck, metres.")]
        public float HipAimReach = 0.4f;
        [Tooltip("And this far below the base of the neck, metres (about the waist).")]
        public float HipAimDrop = 0.55f;
        [Tooltip("And this far out to the side of the gun hand, metres.")]
        public float HipAimSide = 0.1f;
        [Tooltip("The torso takes this share of the aim's pitch; the arm raises or lowers the gun for the rest.")]
        [Range(0f, 1f)]
        public float HipPitchShare = 0.3f;

        [Header("Pistol hold")]
        [Tooltip("The grip sits this far out along the aim line from the base of the neck, metres.")]
        public float PistolReach = 0.5f;
        [Tooltip("And this far below the aim line, metres (sights just under the eyes).")]
        public float PistolDrop = 0.12f;
        [Tooltip("The torso takes this share of the aim's pitch; the arms raise or lower the gun for the rest.")]
        [Range(0f, 1f)]
        public float PistolPitchShare = 0.4f;

        [Header("Dual wield (a gun in each hand)")]
        [Tooltip("Each hand's lateral distance from the body's centre line, metres, for a pistol held out and for a gun held at the hip "
            + "(this replaces the hip hold's own side). A shoulder is about 0.2 out, so more than that spreads the arms wider than the body.")]
        public float DualHandSide = 0.26f;
        [Tooltip("Two pistols held out: each grip sits this far out along the aim line from the base of the neck, metres "
            + "(a pistol held with both hands uses the pistol hold's own reach).")]
        public float DualPistolReach = 0.5f;
        [Tooltip("And this far below the aim line, metres.")]
        public float DualPistolDrop = 0.15f;
        [Tooltip("How long the arms, fingers and guns take to move into the new pose when a second gun joins or leaves a dual wield, or the "
            + "aim swaps to the gun in the other hand (Swap Hands), seconds. 0 snaps.")]
        public float GunSwitchSeconds = 0.3f;
        [Tooltip("The support hand cups the gun hand: this far toward its own side, below and ahead of it, metres.")]
        public Vector3 SupportHandOffset = new(0.045f, -0.035f, 0.01f);
        [Tooltip("How much the gun arm keeps the body's own arm motion (the walking swing, the shoulder's turn, the wrist's droop and "
            + "the fingers' walking curl) while a pistol hangs from the gun hand: one held out in one hand, or one whose combat hold's "
            + "anchor is the primary hand, in its captured stance. 0 holds the arm as the stance and the aim set it, 1 leaves it as "
            + "free as an arm at the side. The aim still puts the gun on the target. A pistol placed from the chest or the body has "
            + "both hands on its grips: this does not touch it.")]
        [Range(0f, 1f)]
        public float PistolArmFreedom = 0.35f;

        [Header("Actions")]
        [Tooltip("During a swing the torso's turn toward the aim steps aside at this rate per second, and comes back after "
            + "(the game's look-at body weight during a swing); the head keeps looking.")]
        public float SwingAimStepAsideRate = 6f;
        [Tooltip("An empty hand's punch plays its follow-through (after the strike) this many times faster than the take, so the "
            + "fist snaps back (the owner, 2026-12-08: \"speed the punching up\"). Its windup already matches the fists'. Near 2 the "
            + "torso springs back up in a frame after a punch it bowed for.")]
        public float PunchFollowThroughRate = 1.7f;
        [Tooltip("A held weapon's swing plays its follow-through (after the strike) this many times faster than the take.")]
        public float SwingFollowThroughRate = 3f;
        [Tooltip("A swing or punch that strikes something holds still at its contact this long, seconds, so the blow reads as "
            + "landing (the owner, 2026-12-25); the body a melee blow hits holds as long. 0 turns both off.")]
        public float HitPauseSeconds = 0.05f;
        [Tooltip("A body hit by a melee blow gives way for this long, seconds, before it holds.")]
        public float HitPauseLeadSeconds = 0.04f;
        [Tooltip("A punch leaves for the body's own pose over at most this long, seconds.")]
        public float PunchBlendOutSeconds = 0.18f;
        [Tooltip("A weapon's swing leaves for the body's own pose over at most this long, seconds.")]
        public float SwingBlendOutSeconds = 0.16f;
        [Tooltip("Furthest a swing's striking end is pulled toward its target by the arm, metres. Beyond it the swing plays as captured.")]
        public float MaxStrikePull = 0.25f;
        [Tooltip("Seconds of the follow-through over which the strike pull eases off after contact.")]
        public float StrikePullRecoverySeconds = 0.4f;
        [Tooltip("A swing strikes what the aim ray from the head meets (the floor, a wall, a body) when it is within this many "
            + "metres of the body across the floor; further, the swing plays toward the aim as captured (SwingTarget).")]
        public float SwingTargetReach = 1.1f;
        [Tooltip("A punch puts the fist on what it strikes, the take as its path (the owner, 2026-12-08: \"if I punch the ground I "
            + "want that fist touching the ground\"): the torso bows forward from the spine for what the arm cannot reach, by at most "
            + "this many degrees, and the legs bend for the rest.")]
        public float MaxPunchLean = 75f;
        [Tooltip("Furthest a punch sinks the hips toward what the lean leaves out of reach, metres; the feet stay put.")]
        public float MaxPunchCrouch = 0.6f;
        [Tooltip("How much each punch differs from the last (PunchVariation): its windup's ease, its follow-through's speed, the "
            + "elbow's flare and the fist's roll. 0 plays every punch alike.")]
        [Range(0f, 1f)]
        public float PunchVariety = 1f;

        [Header("Strike kickback")]
        [Tooltip("How hard a blow that lands throws back the body that swings it (StrikeKickback), as a multiple of everything below. 0 turns it off.")]
        [Range(0f, 3f)]
        public float StrikeKickback = 1f;
        [Tooltip("The least a punch kicks, 1 being a plain weapon's blow (a crowbar's is 1.44): by its stamina cost alone a fist's hardly shows.")]
        public float StrikePunchHeft = 1.3f;
        [Tooltip("The striking hand's spring (Response unused): kicked once as the blow lets go of its contact.")]
        public SpringShape StrikeArmSpring = new(3f, 0.35f, 0f);
        [Tooltip("How far a plain weapon's blow on a wall throws the hand back at its peak, metres.")]
        public float StrikeArmBack = 0.11f;
        [Tooltip("How far it tips the hand back at the wrist, a held weapon with it, degrees.")]
        public float StrikeWristDegrees = 20f;
        [Tooltip("The torso's and hips' spring (Response unused): slower than the arm's, so the blow travels up it into the body. "
            + "Its damping is how much the body jiggles: lower swings back and forth more times.")]
        public SpringShape StrikeBodySpring = new(2.3f, 0.24f, 0f);
        [Tooltip("How far it rocks the torso back, degrees.")]
        public float StrikeTorsoDegrees = 10f;
        [Tooltip("How far it throws the striking shoulder back, degrees.")]
        public float StrikeSpinDegrees = 14f;
        [Tooltip("How far it shoves the hips back, metres; the feet stay put.")]
        public float StrikeHipShove = 0.06f;
        [Tooltip("How far the hips sink with it, metres.")]
        public float StrikeHipDip = 0.045f;
        [Tooltip("How much the head and arms trail behind the torso as it is thrown (1: they keep their place at first).")]
        public float StrikeTrail = 1.2f;
        [Tooltip("The head's and arms' spring behind the torso (Response unused). Off the torso's own beat, so they flop against it.")]
        public SpringShape StrikeTrailSpring = new(1.8f, 0.25f, 0f);
        [Tooltip("The share of all that when the blow lands on a body, which gives way under it; a wall gives all of it.")]
        [Range(0f, 1f)]
        public float StrikeOnBodyShare = 0.6f;
        [Tooltip("The share when it lands on a loose item, which is knocked away.")]
        [Range(0f, 1f)]
        public float StrikeOnItemShare = 0.4f;

        [Header("Swing weight")]
        [Tooltip("How much of the body goes into a swing (SwingWeight), as a multiple of the amounts below. 0 swings the arm alone.")]
        [Range(0f, 3f)]
        public float SwingWeight = 1f;
        [Tooltip("How the body follows the swing: it comes in a little behind the arm and settles.")]
        public SpringShape SwingWeightSpring = new(4.5f, 0.6f, 1f);
        [Tooltip("How far a plain weapon's swing brings the striking shoulder through, degrees.")]
        public float SwingSpinDegrees = 13f;
        [Tooltip("How far it leans the torso into the blow, degrees.")]
        public float SwingLeanDegrees = 6f;
        [Tooltip("How far it moves the hips in, metres; the feet stay put.")]
        public float SwingHipShift = 0.045f;
        [Tooltip("How far the body draws back first, as a share of how far it then comes in.")]
        [Range(0f, 1f)]
        public float SwingCoil = 0.35f;
        [Tooltip("The same for how far a punch turns its shoulder back: its windup is so short that only a strong turn shows. Above "
            + "0.7 the torso comes back round in one frame.")]
        [Range(0f, 1f)]
        public float PunchCoil = 0.6f;
        [Tooltip("How the shoulder follows a punch up to its blow: quicker than a weapon's, to draw back and be in again within its windup.")]
        public SpringShape PunchWindupSpring = new(9f, 0.7f, 1f);
        [Tooltip("How far a punch first draws its fist back from what it strikes, metres.")]
        public float PunchDrawBack = 0.14f;
        [Tooltip("How much of a punch's windup draws back, before the fist goes in.")]
        [Range(0f, 0.6f)]
        public float PunchDrawShare = 0.33f;
        [Tooltip("How much further a swing that meets nothing carries the body, as a share of a blow that lands.")]
        public float SwingMissCarry = 0.5f;
        [Tooltip("Seconds the body takes to come back from a swing that met nothing.")]
        public float SwingMissSeconds = 0.35f;

        [Header("Swing settle")]
        [Tooltip("How loosely the arm comes back from a swing (ArmSettle): it drags, runs on a little and settles. 0 stops it dead.")]
        [Range(0f, 2f)]
        public float SwingSettle = 1f;
        [Tooltip("The hand's spring behind the pose. Response 2 shows only changes of speed; lower lags on the way too.")]
        public SpringShape SwingSettleSpring = new(4f, 0.5f, 1.4f);
        [Tooltip("The furthest the hand strays from the pose, metres (it closes on this and never reaches it).")]
        public float SwingSettleMax = 0.18f;
        [Tooltip("Seconds the arm stays on its spring after the swing is over.")]
        public float SwingSettleSeconds = 0.4f;

        [Header("Stops and turns")]
        [Tooltip("The furthest the body leans back as it brakes, degrees. The whole body leans about its feet, so more lifts the toes.")]
        public float LeanMaxBrakeDegrees = 3.5f;
        [Tooltip("How the lean into starts and stops settles: 1 without rocking, lower rocks past upright once.")]
        public float LeanPitchDamping = 0.55f;
        [Tooltip("How the bank into turns settles, the same way.")]
        public float LeanBankDamping = 0.6f;
        [Tooltip("The arms keep the body's speed as it changes: degrees they swing forward for each metre a second it lost, and back for each it gained.")]
        public float ArmCarryPerSpeed = 7f;
        [Tooltip("The furthest that swings them, degrees (they close on this and never reach it).")]
        public float ArmCarryMax = 28f;
        [Tooltip("The arms' spring as they catch up (Response unused).")]
        public SpringShape ArmCarrySpring = new(1.8f, 0.5f, 0f);

        [Header("Throws and reaches")]
        [Tooltip("During a throw or a standing reach the spine and chest turn toward the target by whatever the body's facing "
            + "leaves, up to this many degrees (the game's throw twist, HumanoidIkController).")]
        public float ThrowMaxTwist = 70f;
        [Tooltip("The spine's share of the throw twist; the chest takes the rest.")]
        public float ThrowTwistSpineShare = 0.4f;
        [Tooltip("How fast the throw twist comes in while a throw plays and goes after, per second.")]
        public float ThrowTwistBlendRate = 8f;
        [Tooltip("How fast the twist follows its target (exponential rate per second, the game's ranged aim smoothing).")]
        public float ThrowTwistSmoothing = 14f;
        [Tooltip("Furthest an interaction's hand is carried toward its target at contact, metres. Beyond it the reach plays as captured.")]
        public float MaxReach = 0.3f;
        [Tooltip("A shove's hand stops this far short of the point it pushes, toward its shoulder, metres: the palm on the surface, "
            + "not the grip inside it.")]
        public float ShoveStandoff = 0.07f;
        [Tooltip("Seconds after contact over which the reach's correction eases off.")]
        public float ReachRecoverySeconds = 0.35f;
        [Tooltip("Share of the reach's correction the torso takes by leaning from the spine; the arm takes the rest, and the torso "
            + "leans further where the arm cannot reach.")]
        public float ReachLeanShare = 0.4f;
        [Tooltip("Furthest the torso leans to help a reach, degrees.")]
        public float MaxReachLean = 30f;
        [Tooltip("Furthest a whole-body reach (a floor bend) sinks its hips for a target below its hand, or carries them toward one "
            + "the lean cannot reach, metres; the legs bend and the feet stay put.")]
        public float MaxReachCrouch = 0.25f;
        [Tooltip("How far the middles of two bodies are apart in a hug, metres: its clip closes the arms round someone there, and from "
            + "further off the body steps in to them.")]
        public float HugDistance = 0.34f;
        [Tooltip("As the hug's distance, for a pat on the head.")]
        public float PatDistance = 0.37f;
        [Tooltip("Furthest a hug or a pat steps in, metres.")]
        public float MaxHugStep = 1.25f;
        [Tooltip("Furthest a hug or a pat sinks for someone lower (seated), metres.")]
        public float MaxHugSink = 0.3f;
        [Tooltip("How far a hugged body leans in to the hugger, degrees.")]
        public float HuggedLeanDegrees = 8f;
        [Tooltip("How far a hugged body's head tilts past the hugger's, degrees.")]
        public float HuggedHeadDegrees = 16f;
        [Tooltip("How far a patted head nods at each pat, degrees.")]
        public float PatNodDegrees = 14f;
        [Tooltip("The nod's spring: how fast the head goes down under a pat and comes back.")]
        public SpringShape PatNodSpring = new(4.5f, 0.5f, 0f);
        [Tooltip("How far the hips give under a pat or a hug, metres.")]
        public float TouchDip = 0.015f;
        [Tooltip("How far a shaken body on the floor rocks to each side, degrees.")]
        public float ShakeRockDegrees = 10f;
        [Tooltip("A whole-body one-shot (a floor bend) leaves for the walk as soon as the body moves faster than this, m/s "
            + "(the controller's exit on Speed).")]
        public float WholeBodyMoveExitSpeed = 0.1f;
        [Tooltip("Seconds that early exit takes (the controller's entry crossfade).")]
        public float WholeBodyMoveExitSeconds = 0.15f;

        [Header("Recoil")]
        [Tooltip("The shot kick's spring (Response unused): each shot kicks it once, sized so a lone shot peaks at the gun's "
            + "amounts below. The default peaks 30 ms after the shot and settles as the game's pistol kick does "
            + "(PistolStanceAnimation.EvaluateShotKick); shots closer together add up.")]
        public SpringShape ShotKick = new(4.83f, 1.3f, 0f);
        [Tooltip("A pistol shot pitches the forearms up this far at the kick's peak, degrees (PistolStanceAnimation.ShotKickDegrees); "
            + "the support hand stays on the gun.")]
        public float PistolKickDegrees = 9f;
        [Tooltip("A rifle shot pitches the spine and chest back this far at the kick's peak, degrees: the arms and the rifle ride "
            + "the chest, so the muzzle climbs as much.")]
        public float RifleKickDegrees = 2.5f;
        [Range(0f, 1f)]
        [Tooltip("Share of the rifle kick's pitch on the spine; the chest takes the rest.")]
        public float RifleKickSpineShare = 0.4f;
        [Tooltip("A rifle shot pushes both hands back along the barrel this far at the kick's peak, metres (the arms give with "
            + "the recoil; the support hand stays on the rifle).")]
        public float RifleKickHandsBack = 0.015f;

        [Header("Hit reactions")]
        [Tooltip("The flinch's spring (Response unused): a hit kicks it once, sized so the torso tips the amounts below at its peak, "
            + "then it rebounds a little and settles.")]
        public SpringShape FlinchSpring = new(1.25f, 0.45f, 0f);
        [Tooltip("How far the weakest flinch (strength 0, a pistol round) tips the torso away from the hit at its peak, degrees.")]
        public float FlinchMinDegrees = 14f;
        [Tooltip("How far the strongest flinch (strength 3, just short of a stagger) tips the torso at its peak, degrees.")]
        public float FlinchMaxDegrees = 40f;
        [Tooltip("How far a stagger tips the torso at its peak, degrees.")]
        public float StaggerDegrees = 55f;
        [Range(0f, 1f)]
        [Tooltip("Share of the torso's tip on the spine; the chest takes the rest.")]
        public float FlinchSpineShare = 0.4f;
        [Tooltip("The head and arms follow the torso's jolt through this spring (Response unused): they lag behind it, then "
            + "swing past and settle.")]
        public SpringShape FlinchTrailSpring = new(1.2f, 0.45f, 0f);
        [Tooltip("How much of that lag the head shows (1: it keeps its place in the world as the torso moves under it, at first).")]
        public float FlinchHeadTrail = 0.9f;
        [Tooltip("How much of that lag the upper arms show.")]
        public float FlinchArmTrail = 1.1f;
        [Tooltip("A stagger's stumble step goes this far along the hit, metres; a strong flinch's a bit over half as far.")]
        public float StumbleDistance = 0.55f;
        [Tooltip("The hips' spring (Response unused): a hit shoves them once, to the distances below at its peak.")]
        public SpringShape ShoveSpring = new(1.5f, 0.55f, 0f);
        [Tooltip("How far the weakest flinch shoves the hips along the hit, metres.")]
        public float FlinchMinShove = 0.06f;
        [Tooltip("How far the strongest flinch shoves the hips, metres.")]
        public float FlinchMaxShove = 0.16f;
        [Tooltip("How far a stagger shoves the hips, metres.")]
        public float StaggerShove = 0.28f;
        [Tooltip("How far the hips sink for each metre they are shoved: the knees buckle.")]
        public float HitDip = 0.6f;
        [Tooltip("Degrees the hips tilt along the hit for each metre they are shoved.")]
        public float HitHipTilt = 45f;
        [Tooltip("Degrees the shoulders spin for each degree the torso tips: the struck one goes back.")]
        public float HitSpinShare = 0.55f;
        [Tooltip("Degrees the upper arms fly out for each degree the torso tips.")]
        public float HitArmFling = 0.8f;
        [Tooltip("A stagger cuts the action playing off over this long, seconds.")]
        public float StaggerCutSeconds = 0.1f;

        [Header("Injuries")]
        [Tooltip("The Injured stance captured from the twin (its idle, walking and running poses): it replaces the base stance "
            + "while the body limps.")]
        public string InjuredPose = "Injured";
        [Tooltip("The twin's stumble idle, which the Injured stance's idle turns into as InjuredLeg passes 0.55 to 0.7.")]
        public string InjuredStumblePose = "Injured Stumble";
        [Tooltip("Seconds the Injured stance takes to come in or go (the controller's limp transitions).")]
        public float InjuredBlendSeconds = 0.2f;
        [Tooltip("InjuredLeg at which the limp starts (the game's limp line) and at which it is full (a disabled leg).")]
        public float LimpFrom = 0.3f;
        public float LimpFull = 1f;
        [Tooltip("How fast the limp follows a change of injury, per second.")]
        public float LimpBlendRate = 2f;
        [Tooltip("At a full limp the body walks this share of its healthy speed (health's disabled-leg multiplier): it counts as "
            + "fully walking at that share of the healthy walking speed.")]
        public float LimpSlowestShare = 0.35f;
        [Tooltip("At a full limp the bad foot tips onto its toes while planted, degrees.")]
        public float LimpHeelLift = 10f;
        [Tooltip("At a full limp the bad foot rises this far off the floor at the middle of its stance (a smooth bump), metres: it "
            + "bears no weight. The twin's injured walk holds the bad foot about 11 cm up on average there, 6 cm above the good "
            + "foot's.")]
        public float LimpHover = 0.08f;
        [Tooltip("At a full limp the hips rise up to this far over the bad leg and drop as far over the good one, metres, peaking "
            + "mid-swing: about 2 cm each way on average, as the twin's.")]
        public float LimpHipsSeeSaw = 0.035f;
        [Tooltip("At a full limp the chest rocks over whichever leg bears the body, degrees each way (the twin's chest sits 2.4 cm "
            + "over the bad side while that leg is down and 0.4 cm while the good one is).")]
        public float LimpLean = 20f;
        [Tooltip("How fast the hurting overlay's weight moves, per second (the orchestrator's Additive layer lerp).")]
        public float HurtingOverlayRate = 8f;

        [Header("Downed")]
        [Tooltip("A floor blend (onto the floor, a roll, into a get-up) plays on the motion the body had as it "
            + "started, slowing by half every this many seconds, instead of freezing it. 0 starts every blend from a still pose.")]
        public float FloorCarryHalfLife = 0.05f;
        [Tooltip("The game's crawl speed, m/s: its walk speed times DownedCrawlSpeedMultiplier (5 x 0.3 x 0.25), which the "
            + "controller's Crawl tree is calibrated to. The crawl loop is captured at it; its clock runs a second per this many metres.")]
        public float CrawlSpeed = 0.375f;
        [Tooltip("Turning on the floor counts as crawling the arc at this radius, metres (it advances the crawl's clock and shows the crawl).")]
        public float CrawlTurnRadius = 0.4f;
        [Tooltip("The fastest the crawl loop plays, times its captured speed: turning counts as crawling the arc, and a lying "
            + "body turns as fast as a standing one, which would race through the loop.")]
        public float CrawlMaxPlayRate = 1.5f;
        [Tooltip("Seconds a lying body takes to go from the still pose into the crawl the first time it moves, in a wave: the arms "
            + "reach first, the spine follows, the legs come last. It keeps the crawl's pose from then on.")]
        public float CrawlStartSeconds = 0.45f;
        [Tooltip("Lying, the hips trail the body's turn and catch up over about this many seconds (a time constant), while the "
            + "spine bends the chest and head round to where it turns. 0 turns the whole body at once.")]
        public float LyingTurnFollowSeconds = 0.3f;
        [Tooltip("The most the hips trail a lying body's turn, degrees: the spine's bend at its fullest.")]
        public float LyingMaxTurnLag = 60f;
        [Tooltip("How fast a lying body settles onto a change of floor (ramps, steps), per second.")]
        public float FloorFollowRate = 10f;
        [Tooltip("How far above the body the floor probes under a lying body start, metres.")]
        public float FloorProbeHeight = 0.6f;
        [Tooltip("The most a lying body tilts to follow the floor, degrees (each way, along and across it).")]
        public float MaxFloorTilt = 30f;
        [Tooltip("Prone aim: how far the gun arm reaches toward the aim, as a share of its length.")]
        public float ProneAimReach = 0.92f;
        [Tooltip("Prone aim: the gun hand stays at least this far above the floor, metres.")]
        public float ProneAimClearance = 0.1f;
        [Tooltip("Prone aim: how much of the way the head turns to look at the aim, and the most it turns, degrees.")]
        [Range(0f, 1f)]
        public float ProneHeadLookWeight = 0.8f;
        public float ProneHeadMaxTurn = 70f;

        [Tooltip("Getting up off the floor, from the belly and from the back.")]
        public GetUpSettings GetUp = new();

        [Header("Seated")]
        [Tooltip("How far the hips tip back on a seat, degrees.")]
        public float SeatHipsTilt = 6f;
        [Tooltip("Seated, how far in front of the hips the ankles rest, metres, and how far each is from the middle.")]
        public float SeatFootForward = 0.42f;
        public float SeatFootSpread = 0.12f;
        [Tooltip("Seated with free hands, where each rests: this share of the way from hip to knee, this far above the thigh "
            + "and this far out to its side, metres.")]
        [Range(0f, 1f)]
        public float SeatHandAlongThigh = 0.65f;
        public float SeatHandAboveThigh = 0.07f;
        public float SeatHandOut = 0.04f;
        [Tooltip("Hands on handles that turn (a vehicle's bars): the share of the turn the shoulders follow.")]
        [Range(0f, 1f)]
        public float SeatHandlesTorsoShare = 0.3f;
        [Tooltip("Sitting down and getting up, the torso leans forward over the knees by up to this many degrees, most at "
            + "the middle.")]
        public float SeatTransitionLean = 28f;

        [Header("Seated flop")]
        [Tooltip("The torso leans against the seat's acceleration: degrees per m/s², up to Max Lean.")]
        public float SeatFlopLeanPerAccel = 6f;
        public float SeatFlopMaxLean = 25f;
        [Tooltip("The torso twists behind the seat's spin: degrees per degree a second.")]
        public float SeatFlopTwistPerSpin = 0.04f;
        [Tooltip("The torso's spring: wobbles a second, and damping (below 1 overshoots; lower wobbles longer).")]
        public float SeatFlopFrequency = 2.2f;
        [Range(0.05f, 1f)]
        public float SeatFlopDamping = 0.35f;
        [Tooltip("The head follows the torso's lean this much more, on a slower spring, so it lags and whips.")]
        public float SeatFlopHeadFollow = 1.4f;
        public float SeatFlopHeadFrequency = 1.6f;
        [Tooltip("Free arms (peaceful) swing against the seat's acceleration, degrees per m/s², and fling out on a spin, degrees "
            + "per degree a second, up to Arm Max; on their own, slower spring.")]
        public float SeatFlopArmSwingPerAccel = 9f;
        public float SeatFlopArmSpinFling = 0.08f;
        public float SeatFlopArmMax = 60f;
        public float SeatFlopArmFrequency = 1.3f;
        [Tooltip("Rolling faster than this, m/s, the feet lift off the floor over Lift Seconds: the knees come up this many "
            + "degrees and the shins kick out this many.")]
        public float SeatFootLiftSpeed = 0.4f;
        public float SeatFootLiftSeconds = 0.25f;
        public float SeatFootLiftDegrees = 22f;
        public float SeatFootKickDegrees = 35f;

        [Header("Standing")]
        [Tooltip("Breaths per second; the chest lifts and the shoulders rise a little on each.")]
        public float BreathRate = 0.22f;
        public float BreathChestPitch = 1.4f;
        public float BreathShoulderLift = 1.2f;
        [Tooltip("Slow side-to-side weight shift while standing: cycles per second, metres, degrees of hip roll.")]
        public float IdleSwayRate = 0.11f;
        public float IdleSway = 0.012f;
        public float IdleSwayRoll = 1.5f;
    }
}
