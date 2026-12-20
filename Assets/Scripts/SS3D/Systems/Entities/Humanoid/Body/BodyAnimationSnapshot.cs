using System;

namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>
    /// Compact networked animation state replicated to all clients.
    /// Packed into a single uint for bandwidth efficiency.
    /// </summary>
    [Serializable]
    public struct BodyAnimationSnapshot : IEquatable<BodyAnimationSnapshot>
    {
        public BodyState State;
        public LocomotionMode Locomotion;
        public ArmHoldPose ArmHold;
        public AnimationTriggerId ActiveTrigger;
        /// <summary>0–2 melee swing cycle index when <see cref="ActiveTrigger"/> is AttackSwing.</summary>
        public byte AttackVariant;
        /// <summary>
        /// Effective melee windup for the active AttackSwing, quantized by
        /// <see cref="MeleeSwingAnimation.QuantizeWindup"/> (0 = unknown). Observers time the strike frame with it.
        /// </summary>
        public byte AttackWindup;
        public HumanoidCombatMode CombatMode;
        public LimpSide LimpSide;
        public float AimYaw;
        public float AimPitch;
        /// <summary>Planar gait magnitude (walk 0.3, run 1.0), derived from <see cref="MovementVelX"/>/<see cref="MovementVelZ"/>.</summary>
        public float MovementSpeed;
        /// <summary>Body-local strafe axis in gait units.</summary>
        public float MovementVelX;
        /// <summary>Body-local forward axis in gait units (negative = backpedal).</summary>
        public float MovementVelZ;
        public float InjuredArmLeft;
        public float InjuredArmRight;
        /// <summary>Max left/right leg brute fraction — drives limp idle severity and additive weight.</summary>
        public float InjuredLeg;
        public bool IsSeated;
        public bool IsCrawling;
        public bool IsFloating;
        public bool IsDragging;

        /// <summary>
        /// Floating under a jetpack's control (<see cref="LocomotionMode.Hovering"/>): costs no bit, it is the locomotion mode
        /// a floating body has then.
        /// </summary>
        public readonly bool IsHovering => IsFloating && Locomotion == LocomotionMode.Hovering;

        /// <summary>True when the active hand is Left — mirrors Upper Body Mixamo holds/swings.</summary>
        public bool MirrorUpperBody;
        /// <summary>True when the wielded gun uses the pistol hold (Pistol Aim Idle and the pistol leg tree).</summary>
        public bool PistolHold;
        /// <summary>
        /// The other hand is not on the gun: with <see cref="PistolHold"/> it holds an item, so its arm leaves the grip; without
        /// it, the gun is aimed with one hand from the hip (<see cref="OneHandedAim"/>).
        /// </summary>
        public bool OffHandBusy;
        /// <summary>
        /// A gun that is not a pistol is aimed with one hand from the hip: carried as <see cref="OffHandBusy"/> without
        /// <see cref="PistolHold"/> (the combination a pistol never has), so it costs the replicated state no bit.
        /// </summary>
        public readonly bool OneHandedAim => OffHandBusy && !PistolHold;

        /// <summary>
        /// The off-hand flag a gun's hold is published with: a pistol's other hand holding an item, or the one-handed aim of a gun
        /// that is not a pistol (<see cref="OneHandedAim"/>). A gun that is not a pistol has no other use for it.
        /// </summary>
        public static bool OffHandFlag(bool pistolHold, bool offHandBusy, bool oneHanded) => oneHanded || (pistolHold && offHandBusy);
        /// <summary>The body kneels for a delayed interaction (defuse, CPR) while this is set (server).</summary>
        public bool InteractKneel;
        /// <summary>The body works at a wall for a construction step while this is set (server).</summary>
        public bool InteractWork;
        /// <summary>Someone drags this body (server). A Downed owner stops crawling while it's set (M15 Decision 14).</summary>
        public bool IsBeingDragged;

        public uint Pack()
        {
            uint packed = 0;
            packed |= (uint)State & 0x7;
            packed |= ((uint)Locomotion & 0x7) << 3;
            packed |= ((uint)ArmHold & 0x3) << 6;
            packed |= ((uint)ActiveTrigger & 0x7) << 8;
            packed |= ((uint)CombatMode & 0x3) << 11;
            packed |= ((uint)LimpSide & 0x3) << 13;
            if (IsSeated) packed |= 1u << 15;
            if (IsCrawling) packed |= 1u << 16;
            if (IsFloating) packed |= 1u << 17;
            if (IsDragging) packed |= 1u << 18;
            packed |= ((uint)AttackVariant & 0x3) << 19;
            if (MirrorUpperBody) packed |= 1u << 21;
            packed |= ((uint)AttackWindup & 0x1F) << 22;
            if (PistolHold) packed |= 1u << 27;
            if (OffHandBusy) packed |= 1u << 28;
            if (InteractKneel) packed |= 1u << 29;
            if (InteractWork) packed |= 1u << 30;
            if (IsBeingDragged) packed |= 1u << 31;
            return packed;
        }

        /// <summary>The Floating bit of a packed snapshot: a peer reads what the server says without unpacking the rest.</summary>
        public static bool PackedIsFloating(uint packed) => (packed & (1u << 17)) != 0;

        public static BodyAnimationSnapshot Unpack(
            uint packed,
            float aimYaw,
            float aimPitch,
            float movementVelX,
            float movementVelZ,
            float injuredArmLeft,
            float injuredArmRight,
            float injuredLeg)
        {
            return new BodyAnimationSnapshot
            {
                State = (BodyState)(packed & 0x7),
                Locomotion = (LocomotionMode)((packed >> 3) & 0x7),
                ArmHold = (ArmHoldPose)((packed >> 6) & 0x3),
                ActiveTrigger = (AnimationTriggerId)((packed >> 8) & 0x7),
                CombatMode = (HumanoidCombatMode)((packed >> 11) & 0x3),
                LimpSide = (LimpSide)((packed >> 13) & 0x3),
                IsSeated = (packed & (1u << 15)) != 0,
                IsCrawling = (packed & (1u << 16)) != 0,
                IsFloating = PackedIsFloating(packed),
                IsDragging = (packed & (1u << 18)) != 0,
                AttackVariant = (byte)((packed >> 19) & 0x3),
                MirrorUpperBody = (packed & (1u << 21)) != 0,
                AttackWindup = (byte)((packed >> 22) & 0x1F),
                PistolHold = (packed & (1u << 27)) != 0,
                OffHandBusy = (packed & (1u << 28)) != 0,
                InteractKneel = (packed & (1u << 29)) != 0,
                InteractWork = (packed & (1u << 30)) != 0,
                IsBeingDragged = (packed & (1u << 31)) != 0,
                AimYaw = aimYaw,
                AimPitch = aimPitch,
                MovementSpeed = (float)Math.Sqrt(movementVelX * movementVelX + movementVelZ * movementVelZ),
                MovementVelX = movementVelX,
                MovementVelZ = movementVelZ,
                InjuredArmLeft = injuredArmLeft,
                InjuredArmRight = injuredArmRight,
                InjuredLeg = injuredLeg,
            };
        }

        public bool Equals(BodyAnimationSnapshot other)
        {
            return Pack() == other.Pack()
                && Math.Abs(AimYaw - other.AimYaw) < 0.01f
                && Math.Abs(AimPitch - other.AimPitch) < 0.01f
                && Math.Abs(MovementVelX - other.MovementVelX) < 0.01f
                && Math.Abs(MovementVelZ - other.MovementVelZ) < 0.01f
                && Math.Abs(InjuredArmLeft - other.InjuredArmLeft) < 0.01f
                && Math.Abs(InjuredArmRight - other.InjuredArmRight) < 0.01f
                && Math.Abs(InjuredLeg - other.InjuredLeg) < 0.01f;
        }

        public override bool Equals(object obj) => obj is BodyAnimationSnapshot other && Equals(other);

        public override int GetHashCode() => Pack().GetHashCode();

        public static BodyAnimationSnapshot Default => new()
        {
            State = BodyState.Locomotion,
            Locomotion = LocomotionMode.Idle,
            ArmHold = ArmHoldPose.Default,
            CombatMode = HumanoidCombatMode.Peaceful,
        };
    }
}
