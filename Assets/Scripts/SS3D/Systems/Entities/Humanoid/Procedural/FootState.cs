using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>One foot: planted on the floor, or swinging between two plants.</summary>
    public sealed class FootState
    {
        public FootState(float side)
        {
            Side = side;
        }

        /// <summary>-1 for the left foot, +1 for the right.</summary>
        public float Side { get; }

        public bool IsSwinging { get; internal set; }
        /// <summary>True for a stride step while moving, false for a standing correction step.</summary>
        public bool IsGaitStep { get; internal set; }
        /// <summary>The foot is in a stumble step: forced by a stagger, it lands where the push sent it, wherever the body goes.</summary>
        public bool IsStumbling => IsSwinging && IsStumble;

        /// <summary>Floor point under the ankle where the foot is (or will be) planted.</summary>
        public Vector3 PlantPoint { get; internal set; }
        public float PlantYaw { get; internal set; }
        public Vector3 PlantNormal { get; internal set; } = Vector3.up;
        /// <summary>Seconds since the foot last landed.</summary>
        public float PlantedTime { get; internal set; }
        /// <summary>
        /// A swing ended on the floor in the last tick: a footfall. False the rest of the time, and when the feet are placed
        /// afresh (a reset, a hand-back from the floor), which are not steps.
        /// </summary>
        public bool Landed { get; internal set; }
        /// <summary>The swing that just <see cref="Landed"/> was a stumble.</summary>
        public bool LandedStumble { get; internal set; }

        internal Vector3 SwingFromPoint;
        internal float SwingFromYaw;
        internal Vector3 SwingFromNormal = Vector3.up;
        internal float SwingElapsed;
        internal float SwingDuration;
        internal float SwingHeight;
        /// <summary>Sideways offset at the middle of the swing (a crossing foot bows round the other).</summary>
        internal Vector3 SwingBulge;
        /// <summary>How surely the swing passes the other foot on its own side, eased (0 crossing, 1 its own side).</summary>
        internal float SwingOwnSide;
        /// <summary>How far the swing is held out to its own side to clear the other foot, metres, eased.</summary>
        internal float SwingClear;
        /// <summary>
        /// Which end of the other leg a swing crossing it goes round, fixed when first needed: 1 its foot, -1 behind its hip,
        /// 0 not yet.
        /// </summary>
        internal float SwingRoundEnd;
        /// <summary>How far this stance's foot has turned on the spot, degrees.</summary>
        internal float Pivoted;
        /// <summary>The foot would have to turn further than a plant allows: it steps as soon as it can.</summary>
        internal bool WantsStep;
        /// <summary>A stumble step: its landing is fixed when it starts.</summary>
        internal bool IsStumble;
        /// <summary>How high the foot was when a swing in the air was turned into this one; the lift eases down from it.</summary>
        internal float SwingLiftFrom;

        /// <summary>Where the swing will land (equals the plant while planted).</summary>
        public Vector3 TargetPoint { get; internal set; }
        public float TargetYaw { get; internal set; }
        public Vector3 TargetNormal { get; internal set; } = Vector3.up;

        /// <summary>Current floor-level point under the ankle (along the swing path while swinging).</summary>
        public Vector3 Point { get; internal set; }
        /// <summary>Height above <see cref="Point"/> the foot is lifted.</summary>
        public float Lift { get; internal set; }
        public float Yaw { get; internal set; }
        public Vector3 Normal { get; internal set; } = Vector3.up;
        /// <summary>0..1 through the current swing; 0 while planted.</summary>
        public float SwingProgress { get; internal set; }
        public int StepCount { get; internal set; }

        /// <summary>The foot taken round <paramref name="pivot"/> with the body, its plant and its swing too, by <paramref name="degrees"/> (<paramref name="round"/>).</summary>
        internal void CarryRound(Vector3 pivot, Quaternion round, float degrees)
        {
            PlantPoint = pivot + (round * (PlantPoint - pivot));
            Point = pivot + (round * (Point - pivot));
            TargetPoint = pivot + (round * (TargetPoint - pivot));
            SwingFromPoint = pivot + (round * (SwingFromPoint - pivot));
            SwingBulge = round * SwingBulge;
            PlantYaw += degrees;
            Yaw += degrees;
            TargetYaw += degrees;
            SwingFromYaw += degrees;
        }
    }
}
