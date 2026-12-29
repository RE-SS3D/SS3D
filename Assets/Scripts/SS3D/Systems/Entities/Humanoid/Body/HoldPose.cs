using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The look of a hold (main-hud.md §7), for <see cref="HumanoidDragHold"/>, which lays it over the animation of both bodies.
    /// On their feet, the holder's arm lies across the held one's chest from the side, and the held one leans back
    /// against them. A held body on the floor has its chest lifted off it. Struggling, the held one twists from side to side
    /// and, unless cuffed, pulls at the arm with both hands. Where the two stand is <c>GrabRules.HoldPoint</c>'s business.
    /// </summary>
    internal static class HoldPose
    {
        /// <summary>The hand lies this far in front of the chest bone, m, and this far to the holding arm's side of its middle: past there the arm doesn't reach.</summary>
        private const float HandForward = 0.13f;
        private const float HandSideways = 0.12f;

        /// <summary>... and this far over it, clear of the held one's own arm and still under the throat.</summary>
        private const float HandRise = 0.04f;

        /// <summary>Choking, the hand goes to the throat instead: this far in front of the head bone, which sits at the mouth, m, to the arm's side and under it.</summary>
        private const float ThroatForward = 0.09f;
        private const float ThroatSideways = 0.06f;
        private const float ThroatDrop = 0.12f;

        /// <summary>... the holder leans further in, and the held one's head is forced back, degrees.</summary>
        private const float ChokeLean = 6f;
        private const float ChokeHeadBack = 22f;

        /// <summary>The holder's holding shoulder comes forward this far, degrees, and they lean into it.</summary>
        private const float HolderTwist = 18f;
        private const float HolderLean = 6f;

        /// <summary>The held one leans back, degrees.</summary>
        private const float HeldLean = 7f;

        /// <summary>The held one's twisting while they struggle: turn, tilt, degrees, and how often a second.</summary>
        private const float StruggleTurn = 14f;
        private const float StruggleTilt = 7f;
        private const float StruggleHz = 1.6f;

        /// <summary>A held body on the floor has its chest raised this far, degrees.</summary>
        private const float ChestLift = 38f;

        /// <summary>A body on the floor is held by the chest this high above the holder's feet, m, and this far from them.</summary>
        private const float LyingHeight = 0.7f;
        private const float LyingReach = 0.32f;

        /// <summary>The bone the shoulders hang on: the neck's parent, as the Human avatar maps no Chest. Null on another rig.</summary>
        public static Transform ChestOf(Animator animator)
        {
            if (animator == null || !animator.isHuman)
            {
                return null;
            }

            Transform neck = animator.GetBoneTransform(HumanBodyBones.Neck);
            return neck != null ? neck.parent : animator.GetBoneTransform(HumanBodyBones.Spine);
        }

        /// <summary>Where the holder's hand has the chest of a body on the floor at <paramref name="body"/>.</summary>
        public static Vector3 LyingGrip(Vector3 holderFeet, Vector3 body)
        {
            Vector3 toward = body - holderFeet;
            toward.y = 0f;
            return holderFeet + Vector3.ClampMagnitude(toward, LyingReach) + (Vector3.up * LyingHeight);
        }

        /// <summary>Lifts the chest of a posed body on the floor, on a figure that has begun.</summary>
        public static void RaiseChest(GripFigure held, float weight, bool struggling)
        {
            Vector3 trunk = held.Head.position - held.Hips.position;
            Vector3 axis = Vector3.Cross(trunk, Vector3.up);
            if (weight <= 0f || axis.sqrMagnitude < 0.0001f)
            {
                return;
            }

            held.Spine.rotation = Quaternion.AngleAxis(ChestLift * weight, axis.normalized)
                * Quaternion.AngleAxis(Swing(struggling) * StruggleTurn * weight, trunk.normalized) * held.Spine.rotation;
        }

        /// <summary>
        /// Both bodies on their feet, <paramref name="choke"/> of the way from a hold to a choke, over the poses <see cref="HumanoidDragHold"/> has just laid (so neither figure begins again).
        /// </summary>
        public static void Upright(GripFigure holder, GripFigure held, ReachLunge lunge, HandSide hand, float weight, float choke, bool struggling, bool cuffed)
        {
            float side = hand == HandSide.Left ? -1f : 1f;
            int limb = hand == HandSide.Left ? 0 : 1;
            Transform heldRoot = held.Root;
            float swing = Swing(struggling);
            held.Spine.rotation = Quaternion.AngleAxis(-HeldLean * weight, heldRoot.right)
                * Quaternion.AngleAxis(swing * StruggleTurn * weight, Vector3.up)
                * Quaternion.AngleAxis(swing * StruggleTilt * weight, heldRoot.forward) * held.Spine.rotation;
            held.Head.rotation = Quaternion.AngleAxis(-ChokeHeadBack * choke * weight, heldRoot.right) * held.Head.rotation;

            Transform root = holder.Root;
            Transform upper = holder.Limbs.Upper(limb);
            Transform lower = holder.Limbs.Lower(limb);
            Transform end = holder.Limbs.End(limb);
            lunge.RememberFeet();
            holder.Spine.rotation = Quaternion.AngleAxis(-side * HolderTwist * weight, Vector3.up)
                * Quaternion.AngleAxis((HolderLean + (ChokeLean * choke)) * weight, root.right) * holder.Spine.rotation;
            holder.Head.rotation = Quaternion.AngleAxis(side * HolderTwist * weight, Vector3.up) * holder.Head.rotation;

            Vector3 across = held.Chest.position + (heldRoot.forward * HandForward) + (root.right * (side * HandSideways))
                + (Vector3.up * HandRise);
            Vector3 throat = held.Head.position + (heldRoot.forward * ThroatForward) + (root.right * (side * ThroatSideways))
                - (Vector3.up * ThroatDrop);
            across = Vector3.Lerp(across, throat, choke);
            lunge.Apply(root, upper, lower, end, across, 0f, weight);
            // Over their arm: the elbow well out, a little up.
            Vector3 elbow = (root.right * side) + (Vector3.up * Mathf.Lerp(0.4f, 0.9f, choke));
            HumanoidReachIk.TwoBone(upper, lower, end, Vector3.Lerp(end.position, across, weight), elbow);
            holder.End();

            if (struggling && !cuffed)
            {
                PullAtArm(held, lower.position, end.position, weight);
            }

            held.End();
        }

        /// <summary>The held one's hands on the arm across them: one near the wrist, the other near the elbow.</summary>
        private static void PullAtArm(GripFigure held, Vector3 elbow, Vector3 wrist, float weight)
        {
            for (int arm = 0; arm < HumanoidLimbs.ArmCount; arm++)
            {
                Transform upper = held.Limbs.Upper(arm);
                Transform end = held.Limbs.End(arm);
                float outward = arm == 0 ? -1f : 1f;
                bool elbowSide = Vector3.Dot(elbow - wrist, held.Root.right) * outward > 0f;
                Vector3 on = Vector3.Lerp(wrist, elbow, elbowSide ? 0.6f : 0.1f) + (held.Root.forward * 0.05f);
                Vector3 pole = (held.Root.right * outward) + Vector3.down;
                HumanoidReachIk.TwoBone(upper, held.Limbs.Lower(arm), end, Vector3.Lerp(end.position, on, weight), pole);
            }
        }

        private static float Swing(bool struggling) => struggling ? Mathf.Sin(Time.time * StruggleHz * 2f * Mathf.PI) : 0f;
    }
}
