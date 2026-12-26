using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The limbs' share of a hit that floors a body (the owner, 2026-12-15): one spin each, when the ragdoll starts, about the
    /// axis across the hit (the impact's direction crossed with up). The upper arms swing back against the push, flung up as
    /// the body goes; the thighs swing with it, as feet held by the floor would leave them. Each limb's spin is scaled by its
    /// own random 0.8–1.2, so a body doesn't land in the same symmetrical shape twice.
    /// </summary>
    public static class RagdollLimbImpact
    {
        /// <summary>Spin given to each upper arm, as a change of angular velocity (rad/s).</summary>
        public const float ArmSpin = 7f;

        /// <summary>Spin given to each thigh (rad/s).</summary>
        public const float ThighSpin = 4f;

        public const float MinScale = 0.8f;
        public const float MaxScale = 1.2f;

        private static readonly HumanBodyBones[] Arms = { HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm };
        private static readonly HumanBodyBones[] Thighs = { HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg };

        /// <summary>The axis the limbs spin about for a push along <paramref name="impact"/>; zero for a push with no level part.</summary>
        public static Vector3 SpinAxis(Vector3 impact)
        {
            impact.y = 0f;
            return impact.sqrMagnitude < 1e-6f ? Vector3.zero : Vector3.Cross(impact.normalized, Vector3.up);
        }

        /// <summary>Spins the upper arms and thighs of <paramref name="animator"/>'s ragdoll for a push along <paramref name="impact"/>.</summary>
        public static void Apply(Animator animator, Vector3 impact)
        {
            Vector3 axis = SpinAxis(impact);
            if (animator == null || !animator.isHuman || axis == Vector3.zero)
            {
                return;
            }

            // About this axis a hanging limb's far end moves along the impact.
            Spin(animator, Arms, -axis * ArmSpin);
            Spin(animator, Thighs, axis * ThighSpin);
        }

        /// <summary>Speed the struck part is knocked along the hit (m/s, a change of velocity).</summary>
        public const float StruckPartSpeed = 4f;

        /// <summary>A struck leg is swept up a little as well as along the hit, so the feet go out from under the body.</summary>
        public const float LegSweepLift = 0.35f;

        /// <summary>
        /// Knocks the part of the body the hit landed on (<paramref name="bone"/>, or the nearest ragdoll part above it) along
        /// <paramref name="impact"/>: an arm hit flings that arm, a leg hit sweeps that leg, a head hit snaps the head back.
        /// </summary>
        /// <param name="strength">The share of <see cref="StruckPartSpeed"/> it is knocked at.</param>
        public static void ApplyAtBone(Animator animator, HumanBodyBones bone, Vector3 impact, float strength = 1f)
        {
            if (animator == null || !animator.isHuman || impact == Vector3.zero)
            {
                return;
            }

            Transform transform = animator.GetBoneTransform(bone);
            Rigidbody body = transform != null ? transform.GetComponentInParent<Rigidbody>() : null;
            if (body == null || body.isKinematic)
            {
                return;
            }

            bool leg = bone is HumanBodyBones.LeftUpperLeg or HumanBodyBones.RightUpperLeg
                or HumanBodyBones.LeftLowerLeg or HumanBodyBones.RightLowerLeg or HumanBodyBones.LeftFoot or HumanBodyBones.RightFoot;
            Vector3 change = impact.normalized * StruckPartSpeed;
            if (leg)
            {
                change += Vector3.up * (StruckPartSpeed * LegSweepLift);
            }

            body.AddForce(strength * Random.Range(MinScale, MaxScale) * change, ForceMode.VelocityChange);
        }

        private static void Spin(Animator animator, HumanBodyBones[] bones, Vector3 spin)
        {
            foreach (HumanBodyBones bone in bones)
            {
                Transform transform = animator.GetBoneTransform(bone);
                if (transform != null && transform.TryGetComponent(out Rigidbody body) && !body.isKinematic)
                {
                    body.AddTorque(spin * Random.Range(MinScale, MaxScale), ForceMode.VelocityChange);
                }
            }
        }
    }
}
