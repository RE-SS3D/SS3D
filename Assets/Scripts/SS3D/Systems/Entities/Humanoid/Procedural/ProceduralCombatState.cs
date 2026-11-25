using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// What the body is doing with its hands and eyes, the procedural counterpart of the combat fields of
    /// <see cref="BodyAnimationSnapshot"/>: the stance, the pistol hold, which hand holds the gun, and where to aim.
    /// </summary>
    public struct ProceduralCombatState
    {
        public HumanoidCombatMode Mode;
        /// <summary>What the active hand holds (the game's <c>ArmHold</c>): a melee <see cref="ArmHoldPose.Weapon"/> is raised ready.</summary>
        public ArmHoldPose ArmHold;
        /// <summary>With <see cref="HumanoidCombatMode.Ranged"/>: the gun is held as a pistol (arms out to a grip on the aim line).</summary>
        public bool PistolHold;
        /// <summary>The held weapon is in the left hand (the game's <c>MirrorUpperBody</c>).</summary>
        public bool WeaponInLeftHand;
        /// <summary>With a pistol: the other hand holds something, so it leaves the grip and swings free.</summary>
        public bool OffHandBusy;
        public bool HasAimPoint;
        /// <summary>World point the body aims at.</summary>
        public Vector3 AimPoint;
        /// <summary>The held gun's muzzle, if any: the rifle aim turns the torso until it points at <see cref="AimPoint"/>.</summary>
        public Transform Muzzle;
        /// <summary>
        /// Where the holding hand grips the item when the item is placed by the body (a transform on the item): that hand
        /// reaches it by IK and takes its rotation. Null when the item hangs from the hand.
        /// </summary>
        public Transform PrimaryGrip;
        /// <summary>
        /// Where the other hand holds the held item (its hand bone pose, a transform on the item); null when one hand
        /// holds it. That hand reaches it by IK and takes its rotation.
        /// </summary>
        public Transform SecondaryGrip;
        /// <summary>The holding hand's finger shape on the item (null: the stance's own fingers).</summary>
        public HandShape PrimaryFingers;
        /// <summary>The other hand's finger shape at <see cref="SecondaryGrip"/>.</summary>
        public HandShape SecondaryFingers;
        /// <summary>
        /// Gripping finger local rotations per hand (<see cref="HeldItemPoseLibrary.GripBase"/>) the shapes start from;
        /// null keeps the pose's fingers as the base.
        /// </summary>
        public Quaternion[] GripBaseLeft;
        public Quaternion[] GripBaseRight;
    }
}
