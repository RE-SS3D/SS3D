using System;

namespace SS3D.Systems.Entities.Humanoid.Body
{
    public enum BodyState : byte
    {
        Locomotion = 0,
        Seated = 1,
        Crawling = 2,
        Staggered = 3,
        Ragdoll = 4,
        Dead = 5,
        Unconscious = 6,
    }

    public enum LocomotionMode : byte
    {
        Idle = 0,
        Walk = 1,
        Run = 2,
        LimpLeft = 3,
        LimpRight = 4,
        Floating = 5,
        /// <summary>
        /// Floating under a worn jetpack's control (armor.md §3): <see cref="BodyAnimationSnapshot.IsFloating"/> stays set, but
        /// the body is upright and in control: it goes where the keys point, and floats higher.
        /// </summary>
        Hovering = 6,
    }

    public enum LimpSide : byte
    {
        None = 0,
        Left = 1,
        Right = 2,
    }

    public enum HumanoidCombatMode : byte
    {
        Peaceful = 0,
        Melee = 1,
        Ranged = 2,
    }

    public static class HumanoidCombatModeExtensions
    {
        public static bool IsCombat(this HumanoidCombatMode mode) =>
            mode == HumanoidCombatMode.Melee || mode == HumanoidCombatMode.Ranged;

        /// <summary>
        /// The stance a body in <paramref name="mode"/> stands in: an aimed gun is raised, but Harm otherwise keeps the
        /// Peaceful pose (the owner, 2026-12-08). Only the pose: in Melee the body still faces its aim and swings.
        /// </summary>
        public static HumanoidCombatMode ShownStance(this HumanoidCombatMode mode) =>
            mode == HumanoidCombatMode.Melee ? HumanoidCombatMode.Peaceful : mode;

        /// <summary>
        /// The stance Harm takes, given what the wielded item allows (<paramref name="wielded"/>: Ranged for a gun). A gun is
        /// Ranged, raised and firing, only while it is aimed (the right button held); otherwise Harm is Melee and swings, a gun
        /// in hand included (the owner, 2026-12-08).
        /// </summary>
        public static HumanoidCombatMode HarmStance(this HumanoidCombatMode wielded, bool aimed) =>
            aimed && wielded == HumanoidCombatMode.Ranged ? HumanoidCombatMode.Ranged : HumanoidCombatMode.Melee;
    }

    public enum ArmHoldPose : byte
    {
        Default = 0,
        Item = 1,
        Weapon = 2,
    }

    public enum AnimationTriggerId : byte
    {
        None = 0,
        AttackSwing = 1,
        AttackStab = 2,
        Throw = 3,
        Emote = 4,
        Flinch = 5,
        FireRifle = 6,
        Reload = 7,
    }

    [Serializable]
    public struct BodyCapabilities
    {
        public bool CanMove;
        public bool CanRotate;
        public bool CanRun;
        public bool CanUseHands;
        public bool CanInteract;
        public bool CanBeInterrupted;
        public bool CanClimb;

        public static BodyCapabilities ForState(BodyState state)
        {
            return state switch
            {
                BodyState.Locomotion => FullLocomotion(),
                BodyState.Seated => new BodyCapabilities
                {
                    CanMove = false,
                    CanRotate = false,
                    CanRun = false,
                    CanUseHands = true,
                    CanInteract = true,
                    CanBeInterrupted = true,
                },
                BodyState.Crawling => new BodyCapabilities
                {
                    CanMove = true,
                    CanRotate = true,
                    CanRun = false,
                    CanUseHands = true,
                    CanInteract = true,
                    CanBeInterrupted = true,
                },
                BodyState.Staggered => new BodyCapabilities
                {
                    CanMove = true,
                    CanRotate = true,
                    CanRun = false,
                    CanUseHands = false,
                    CanInteract = false,
                    CanBeInterrupted = true,
                },
                BodyState.Ragdoll => None(),
                BodyState.Dead => None(),
                BodyState.Unconscious => None(),
                _ => FullLocomotion(),
            };
        }

        public static BodyCapabilities FullLocomotion() => new()
        {
            CanMove = true,
            CanRotate = true,
            CanRun = true,
            CanUseHands = true,
            CanInteract = true,
            CanBeInterrupted = true,
            CanClimb = true,
        };

        public static BodyCapabilities None() => default;

        /// <summary>Seated in a rolling seat: moves and turns at a roll, never runs (<see cref="SeatRules.RollSpeedFactor"/>).</summary>
        /// <summary>Seated in a fixed seat: the body doesn't move but turns, spinning the seat (<see cref="SeatRules.Spin"/>).</summary>
        public static BodyCapabilities SpinningSeat()
        {
            BodyCapabilities capabilities = ForState(BodyState.Seated);
            capabilities.CanRotate = true;
            return capabilities;
        }

        public static BodyCapabilities RollingSeat()
        {
            BodyCapabilities capabilities = ForState(BodyState.Seated);
            capabilities.CanMove = true;
            capabilities.CanRotate = true;
            return capabilities;
        }
    }
}
