using System;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>Tunables for <see cref="GaitGenerator"/>. Speeds in m/s; stride frequency in full strides (two steps) per second.</summary>
    [Serializable]
    public sealed class GaitSettings
    {
        [Tooltip("Below this planar speed the body stands and only takes correction steps.")]
        public float MoveThreshold = 0.15f;
        [Tooltip("Speed the walk values apply at (Peaceful walk is 1.5 m/s).")]
        public float WalkSpeed = 1.5f;
        [Tooltip("Speed the run values apply at (Peaceful run is 4 m/s).")]
        public float RunSpeed = 4f;

        public float SlowStrideFrequency = 0.7f;
        public float WalkStrideFrequency = 1.1f;
        public float RunStrideFrequency = 1.7f;
        [Tooltip("Stepping sideways or backward, the stride quickens by up to this share (shorter, quicker steps): a leg "
            + "reaches much less far to the side than ahead, so a sideways stride the length of a forward one leaves the "
            + "trailing foot out of reach.")]
        public float OffAxisCadence = 1.2f;
        [Tooltip("Fraction of a stride each foot is on the floor. Above 0.5 both feet overlap (walk); below, the body flies (run).")]
        public float WalkDutyFactor = 0.56f;
        public float RunDutyFactor = 0.32f;

        [Tooltip("Half the distance between the feet across the body while moving.")]
        public float WalkHalfWidth = 0.085f;
        public float RunHalfWidth = 0.045f;
        [Tooltip("Smallest gap kept between the feet across the body, so side steps do not cross the legs.")]
        public float MinFootGap = 0.18f;
        [Tooltip("A side step pulls a landing back to its own side of the other foot by at most this much, metres. A step "
            + "that would need more crosses over instead.")]
        public float MaxSideStepPull = 0.15f;
        [Tooltip("Strafing (travelling across the body without turning), by up to this much instead: the feet shuffle, and "
            + "the legs never pass through each other.")]
        public float StrafeSideStepPull = 0.8f;
        [Tooltip("Turning fast (as for TurningFootTwist), a landing is pulled back to its own side by up to this much before it "
            + "crosses over: the body's frame turns under the feet, and a crossing step there reads as the legs trampling each "
            + "other (the owner, 2026-11-30).")]
        public float TurningSideStepPull = 0.4f;
        [Tooltip("A foot crossing the other lands at least this far in front of or behind it, metres, and a swing that "
            + "passes the other foot bows round it by as much, so the legs pass instead of going through each other.")]
        public float CrossOverClearance = 0.25f;
        [Tooltip("Furthest a foot lands from its hip along the ground.")]
        public float MaxStepReach = 0.62f;
        [Tooltip("How far ahead of the hip a foot lands, as a fraction of the distance the body travels while it is down. 0.5 centres the stance under the hip; less leaves room for the heel-to-toe roll.")]
        public float LeadFraction = 0.4f;
        [Tooltip("LeadFraction at run speed: running lands further ahead, so the trailing leg does not reach as far back.")]
        public float RunLeadFraction = 0.45f;

        public float WalkStepHeight = 0.08f;
        public float RunStepHeight = 0.2f;

        [Tooltip("Standing: a foot steps when it is further than this from its rest spot.")]
        public float IdleStepDistance = 0.13f;
        [Tooltip("Standing: a foot steps when it is turned further than this from the body.")]
        public float IdleStepYaw = 32f;
        public float IdleStepDuration = 0.28f;
        public float IdleStepHeight = 0.06f;
        [Tooltip("A foot stays down at least this long before a correction step.")]
        public float IdleMinPlantedTime = 0.08f;

        [Tooltip("A foot never faces further than this from the body: a planted one pivots in place, a swinging one turns with the body.")]
        public float MaxFootTwist = 50f;
        [Tooltip("Turning fast (from 90°/s, fully at 300°/s), a foot never faces further than this from the body: a planted one "
            + "turns with it and a wound one steps round, so the whole leg turns together instead of the body twisting over a "
            + "foot left behind (the owner, 2026-11-29: the legs looked spider-like in quick turns).")]
        public float TurningFootTwist = 20f;
        [Tooltip("Turning while moving, the stride quickens so no single step carries more than this much of the turn, degrees: "
            + "the feet step round with the body instead of one planted foot spinning under it.")]
        public float StepTurnBudget = 70f;
        [Tooltip("A planted foot turns on the spot by at most this much, degrees; turned further, it steps instead of "
            + "spinning round under the leg (it still never faces further from the body than MaxFootTwist).")]
        public float MaxPlantPivot = 35f;
        [Tooltip("A planted foot turned this far on the spot, degrees, asks to step.")]
        public float PivotStepAt = 20f;
        [Tooltip("A stumble step is pulled back to its own side of the other foot by at most this much, metres.")]
        public float StumbleSideStepPull = 0.15f;
        [Tooltip("Fastest the stride quickens for a turn, full strides (two steps) per second.")]
        public float MaxTurnStrideFrequency = 2.2f;
        [Tooltip("How fast the stride rate follows a change, strides per second each second: quickening, and slowing again. "
            + "A turn that ends slows it gently, or the planted foot would wait a long stride while the body walks off.")]
        public float CadenceRiseRate = 20f;
        public float CadenceFallRate = 1.2f;
        [Tooltip("A swinging foot hurried by the stride (a quicker cadence, or a planted foot out of reach) never takes less "
            + "than this for a whole swing, seconds, so it does not flick across the floor.")]
        public float MinSwingDuration = 0.16f;
        [Tooltip("The other foot out of reach, a swinging foot lands within this long, seconds.")]
        public float HurriedLanding = 0.07f;
        [Tooltip("A swing that lands on its own side of the other foot passes it at least this far to the side, metres, so the "
            + "legs do not brush through each other (the owner, 2026-11-30: the legs looked like they trampled each other).")]
        public float SwingClearance = 0.2f;
        [Tooltip("Fastest that sideways clearance builds and lets go, m/s, so a swinging foot never jumps across the other "
            + "(the owner, 2026-11-30: the legs crossed in an instant while turning).")]
        public float SwingClearanceRate = 1.2f;
        [Tooltip("A swing whose path would cross the other leg (from under its hip out to its foot) goes round the end of it "
            + "instead, this far beyond the other foot (or behind its hip, for a leg lifting crossed over it), metres: the outer arc a running foot takes catching up after a turn "
            + "back, rather than sweeping through the other leg (the owner, 2026-12-08).")]
        public float SwingPassClearance = 0.15f;
        [Tooltip("The body turning more than this in one tick, and faster than any turn it walks (a throw or a pickup "
            + "snapping it to face), takes the feet round with it, degrees.")]
        public float SnapTurnDegrees = 45f;
        [Tooltip("Moving, a planted foot this far across to the other foot's side of it (metres, across the body) steps back "
            + "to its own side as soon as the other foot is down.")]
        public float CrossedTolerance = 0.03f;
        [Tooltip("Knowing where the body means to go (the owner's input), how quickly its velocity is expected to get there, "
            + "seconds: about the movement's inertia (MovementInertia's turn and speed-up). The feet aim their landings along it.")]
        public float IntentResponse = 0.15f;
        [Tooltip("The input is eased over this long before the feet aim along it, seconds, so a key flipping back and forth "
            + "does not throw the landings from side to side.")]
        public float IntentSmoothing = 0.2f;
        [Tooltip("Fastest a swing's landing spot may move while the foot is in the air, m/s. A sudden reversal bends the swing instead of snapping it.")]
        public float MaxRetargetSpeed = 6f;
        [Tooltip("Moving, a planted foot further than this from its hip (a turnaround, a sudden change of direction) steps at once "
            + "instead of waiting for its turn in the stride, metres.")]
        public float CatchUpDistance = 0.66f;
        [Tooltip("Running, a planted foot this far behind the body lifts now, metres, before the leg stretches out after it "
            + "(the owner, 2026-11-30).")]
        public float RunMaxTrail = 0.34f;
        [Tooltip("A stumble step (a stagger's forced step) takes this long, seconds, and lifts the foot this high, metres.")]
        public float StumbleStepDuration = 0.25f;
        [Tooltip("Moving, a stumble by a foot already in the air keeps the rest of its swing, but takes at least this long, seconds.")]
        public float StumbleMinDuration = 0.15f;
        [Tooltip("At a full limp the bad leg's swing lifts this share of a normal step's height: it drags along the floor "
            + "(the twin's injured walk drags it 1-2 cm up).")]
        public float LimpSwingHeight = 0.15f;
        [Tooltip("At a full limp the bad leg lands this share of a normal step's lead ahead of its hip (the twin's injured walk: "
            + "its bad foot travels 52 cm a stride to the good one's 61).")]
        public float LimpStepShare = 0.85f;
        public float StumbleStepHeight = 0.05f;
    }
}
