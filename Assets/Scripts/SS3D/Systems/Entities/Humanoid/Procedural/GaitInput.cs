using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>Per-frame input: where the character root is and how it moves.</summary>
    public struct GaitInput
    {
        public Vector3 RootPosition;
        public float RootYaw;
        /// <summary>Planar world velocity, m/s.</summary>
        public Vector3 Velocity;
        /// <summary>Yaw rate, degrees per second (positive turns right).</summary>
        public float YawRate;
        /// <summary>How fast the way it travels is turning, degrees per second (positive turns right): its path's curve.</summary>
        public float VelocityTurnRate;
        /// <summary>Where the body means to go, planar world velocity m/s, when <see cref="HasIntent"/> (the owner's input).</summary>
        public Vector3 IntendedVelocity;
        public bool HasIntent;
        public float DeltaTime;
        /// <summary>
        /// A planted leg is about to be out of reach, heel up (the pose measures it): the foot steps now rather than being
        /// dragged along on its toes.
        /// </summary>
        public bool LeftStretched;
        public bool RightStretched;
        /// <summary>The limping leg: -1 the left, +1 the right, 0 none.</summary>
        public float LimpFoot;
        /// <summary>How much it limps, 0 to 1.</summary>
        public float Limp;
    }
}
