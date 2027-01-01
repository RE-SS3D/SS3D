namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>What a humanoid's controller moves and turns with, as set on its prefab (<see cref="HumanoidController.Tuning"/>).</summary>
    public readonly struct LocomotionTuning
    {
        public LocomotionTuning(float movementSpeed, float peacefulRunFactor, float combatWalkFactor, float combatRunFactor, float facingTurnRate,
            float combatTurnRate, float turnVelocityScale, MovementFeel feel)
        {
            MovementSpeed = movementSpeed;
            PeacefulRunFactor = peacefulRunFactor;
            CombatWalkFactor = combatWalkFactor;
            CombatRunFactor = combatRunFactor;
            FacingTurnRate = facingTurnRate;
            CombatTurnRate = combatTurnRate;
            TurnVelocityScale = turnVelocityScale;
            Feel = feel;
        }

        /// <summary>World speed of one gait unit, m/s.</summary>
        public float MovementSpeed { get; }

        public float PeacefulRunFactor { get; }

        public float CombatWalkFactor { get; }

        public float CombatRunFactor { get; }

        /// <summary>Turn toward the movement, per second (a slerp rate).</summary>
        public float FacingTurnRate { get; }

        /// <summary>Turn toward the aim in a combat stance, per second (a slerp rate).</summary>
        public float CombatTurnRate { get; }

        public float TurnVelocityScale { get; }

        /// <summary>The movement's inertia (<see cref="MovementInertia"/>).</summary>
        public MovementFeel Feel { get; }
    }
}
