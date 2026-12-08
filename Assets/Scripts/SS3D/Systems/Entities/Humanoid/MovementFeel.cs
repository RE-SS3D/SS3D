using System;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Tunables for how a humanoid's movement follows its input (<see cref="MovementInertia"/>). Speeds are in gait units
    /// (walk 0.3, run 1.0). Tuned at a walk first: the owner expects people to walk far more than they run (2026-11-29).
    /// </summary>
    [Serializable]
    public sealed class MovementFeel
    {
        [Tooltip("Smooth time speeding up, seconds: about 90% of a change within twice this.")]
        public float AccelerationSmoothTime = MovementInertia.AccelerationSmoothTime;

        [Tooltip("Smooth time slowing down, seconds: shorter, so a release plants rather than slides.")]
        public float DecelerationSmoothTime = MovementInertia.DecelerationSmoothTime;

        [Tooltip("Facing where it goes (Peaceful), the fastest the way the body moves turns while nearly still, degrees per second.")]
        public float StandingTurnRate = 480f;

        [Tooltip("The same at a walk: a walking turnaround takes about 180 / this seconds. The owner found 260 too wide an arc "
            + "and too slow a turn (2026-11-29).")]
        public float WalkTurnRate = 360f;

        [Tooltip("The same at a run: a running turn takes a wider arc.")]
        public float RunTurnRate = 270f;

        [Tooltip("Smooth time of the turn itself, seconds: the heading eases into a turn and settles out of it rather than "
            + "starting and stopping it at the full turn rate (the owner, 2026-11-29: smooth turns).")]
        public float TurnSmoothTime = 0.08f;

        [Tooltip("Speed kept through a sharp turn, as a share of the input's: a turn of 30° or less keeps it all, one of "
            + "FullSlowdownDegrees or more this much. Less makes the arc tighter.")]
        public float SharpTurnSpeedShare = 0.2f;

        [Tooltip("A turn with this many degrees or more still to go slows all the way to SharpTurnSpeedShare, so a reversal brakes "
            + "before it swings round (the owner, 2026-11-29: the arc should stay within a tile, a third as wide).")]
        public float FullSlowdownDegrees = 90f;

        [Tooltip("Smooth time braking into a turn with more than 60° to go, seconds: quicker than a stop, as a person plants a foot to turn.")]
        public float SharpTurnBrakeTime = 0.05f;

        [Tooltip("Fastest the body turns to face where it moves, degrees per second. Above the turn rates, so it keeps up with them; "
            + "it only shows when the body faced elsewhere (after a combat stance or a held facing).")]
        public float FacingTurnRate = 720f;

        [Tooltip("Fastest a Downed body turns, lying, degrees per second: both the way it crawls and the way it faces (the owner, "
            + "2026-12-08: slow the lying turn a bit). The procedural body's hips trail the turn and its spine leads it.")]
        public float CrawlTurnRate = 200f;

        /// <summary>The heading's turn rate at <paramref name="speed"/> (gait units).</summary>
        public float TurnRateAt(float speed)
        {
            return speed <= MovementInertia.WalkGait
                ? Mathf.Lerp(StandingTurnRate, WalkTurnRate, speed / MovementInertia.WalkGait)
                : Mathf.Lerp(WalkTurnRate, RunTurnRate, Mathf.InverseLerp(MovementInertia.WalkGait, MovementInertia.RunGait, speed));
        }
    }
}
