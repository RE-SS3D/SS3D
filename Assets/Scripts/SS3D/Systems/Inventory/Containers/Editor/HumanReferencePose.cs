#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Poses a <c>Human.prefab</c> instance in its reference pose (the Animator's default state, idle at time 0) for
    /// the item pose previews (<see cref="ItemPoseRenderer"/>, the contact sheet and the Item Pose Editor).
    /// Documents/architecture/systems/inventory.md.
    /// </summary>
    public static class HumanReferencePose
    {
        public const string HumanPrefabPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/Human.prefab";

        /// <summary>A hand display must turn at least this far from the bind pose, or the rig was not posed.</summary>
        private const float MinPosedAngleDegrees = 1f;

        /// <summary>
        /// Pose a Human instance in the reference pose and run <paramref name="whilePosed"/> while it holds.
        /// Every transform in <paramref name="mustMove"/> has to turn away from the bind pose, or nothing runs
        /// and this returns false. The pose can revert after this returns (AnimationMode fallback).
        /// </summary>
        public static bool WithReferencePose(
            GameObject instance,
            IReadOnlyList<Transform> mustMove,
            System.Action whilePosed,
            out string error)
        {
            error = null;
            Animator animator = instance.GetComponent<Animator>();
            if (animator == null || animator.runtimeAnimatorController == null || !animator.isHuman)
            {
                error = "Human.prefab needs an Animator with a controller and a humanoid avatar.";
                return false;
            }

            List<Transform> moving = new(mustMove);
            Dictionary<Transform, Quaternion> bindRotations = new();
            foreach (Transform transform in moving)
            {
                bindRotations[transform] = transform.rotation;
            }

            if (PoseWithAnimator(animator, moving, bindRotations))
            {
                whilePosed();
                return true;
            }

            return PoseWithDefaultStateClip(instance, animator, moving, bindRotations, whilePosed, out error);
        }

        /// <summary>Evaluate the controller's default state at t=0, as the runtime Animator does on spawn.</summary>
        private static bool PoseWithAnimator(
            Animator animator,
            List<Transform> handDisplays,
            Dictionary<Transform, Quaternion> bindRotations)
        {
            animator.enabled = true;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.Rebind();
            animator.Update(0f);
            return AllMoved(handDisplays, bindRotations);
        }

        /// <summary>Fallback: sample the default state's motion (the idle child of a blend tree) directly.</summary>
        private static bool PoseWithDefaultStateClip(
            GameObject instance,
            Animator animator,
            List<Transform> handDisplays,
            Dictionary<Transform, Quaternion> bindRotations,
            System.Action record,
            out string error)
        {
            error = null;
            AnimatorController controller = animator.runtimeAnimatorController as AnimatorController;
            AnimatorState defaultState = controller != null && controller.layers.Length > 0
                ? controller.layers[0].stateMachine.defaultState
                : null;
            AnimationClip clip = defaultState != null ? IdleClip(defaultState.motion) : null;
            if (clip == null)
            {
                error = "The Animator did not pose the hands, and the default state has no clip to sample.";
                return false;
            }

            // AnimationMode reverts the pose on Stop, so record while sampling is active.
            AnimationMode.StartAnimationMode();
            try
            {
                AnimationMode.BeginSampling();
                AnimationMode.SampleAnimationClip(instance, clip, 0f);
                AnimationMode.EndSampling();

                if (!AllMoved(handDisplays, bindRotations))
                {
                    error = $"Neither the Animator nor sampling '{clip.name}' moved the hands from the bind pose; nothing written.";
                    return false;
                }

                record();
                return true;
            }
            finally
            {
                AnimationMode.StopAnimationMode();
            }
        }

        /// <summary>The clip nearest zero speed in a (nested) blend tree, or the clip itself.</summary>
        private static AnimationClip IdleClip(Motion motion)
        {
            if (motion is AnimationClip clip)
            {
                return clip;
            }

            if (motion is not BlendTree tree || tree.children.Length == 0)
            {
                return null;
            }

            ChildMotion best = tree.children[0];
            float bestDistance = float.MaxValue;
            foreach (ChildMotion child in tree.children)
            {
                float distance = tree.blendType == BlendTreeType.Simple1D
                    ? Mathf.Abs(child.threshold)
                    : child.position.sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = child;
                }
            }

            return IdleClip(best.motion);
        }

        private static bool AllMoved(List<Transform> displays, Dictionary<Transform, Quaternion> bindRotations)
        {
            foreach (Transform display in displays)
            {
                if (Quaternion.Angle(display.rotation, bindRotations[display]) < MinPosedAngleDegrees)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
#endif
