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
        public float WalkBob = 0.012f;
        public float RunBob = 0.02f;
        [Tooltip("Hips shift toward the planted foot, metres.")]
        public float WalkSway = 0.025f;
        public float RunSway = 0.008f;
        [Tooltip("Hips turn with the leg that swings forward, degrees per metre the feet are apart along the body.")]
        public float PelvisYawPerMetre = 14f;
        public float MaxPelvisYaw = 8f;
        [Tooltip("The hip on the swinging side drops, degrees at the top of a swing.")]
        public float PelvisRoll = 5f;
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

        [Header("Lean")]
        [Tooltip("Forward lean per m/s² of acceleration, degrees.")]
        public float AccelerationLean = 1.2f;
        public float MaxAccelerationLean = 8f;
        [Tooltip("Sideways lean into a turn per (m/s × rad/s), degrees.")]
        public float TurnBank = 3f;
        public float MaxTurnBank = 10f;
        public float LeanSmoothing = 0.12f;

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

        [Header("Arms")]
        [Tooltip("Arm swing per metre the feet are apart along the body, degrees.")]
        public float WalkArmSwingPerMetre = 32f;
        public float RunArmSwingPerMetre = 32f;
        public float WalkMaxArmSwing = 20f;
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
        public float ShoulderSwingShare = 0.2f;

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
        public float MaxTorsoFollow = 6f;
        [Tooltip("0 lets the head ride the chest; 1 holds it level, facing the body's forward.")]
        public float HeadStabilization = 0.5f;
        [Tooltip("The head nods with the upper body's vertical lag, degrees per metre.")]
        public float HeadNodPerMetre = 70f;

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
