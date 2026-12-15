#if UNITY_EDITOR
using SS3D.Systems.Inventory.Containers.Editor;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Entities.Editor
{
    /// <summary>
    /// Sets the ragdoll's limb joint limits on <c>Human.prefab</c>: knees and elbows bend 135°, elbows overextend 5°, hips flex
    /// 95° and the upper arms swing 70° (the owner, 2026-12-15). At runtime <c>RagdollMuscles</c> turns these
    /// <see cref="CharacterJoint"/>s into soft-limited configurable joints. The spine, head and shoulders keep their
    /// hand-tuned limits. Idempotent; registered in <see cref="HumanPrefabRecipes"/>.
    /// </summary>
    public static class RagdollJointLimitsPrefabSetup
    {
        private readonly struct Limits
        {
            public readonly float Low;
            public readonly float High;
            public readonly float Swing1;
            public readonly float Swing2;

            public Limits(float low, float high, float swing1, float swing2)
            {
                Low = low;
                High = high;
                Swing1 = swing1;
                Swing2 = swing2;
            }
        }

        private static readonly Limits UpperArm = new(-90f, 40f, 70f, 25f);
        private static readonly Limits Forearm = new(-135f, 5f, 45f, 5f);
        private static readonly Limits Thigh = new(-20f, 95f, 30f, 0f);
        private static readonly Limits LowerLeg = new(-135f, 0f, 10f, 0f);

        /// <summary>True when a limit changed.</summary>
        public static bool Wire()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(SyndicateHardsuitSetup.HumanPath);
            try
            {
                bool changed = false;
                foreach (CharacterJoint joint in root.GetComponentsInChildren<CharacterJoint>(true))
                {
                    if (TryGetLimits(joint.gameObject.name, out Limits limits))
                    {
                        changed |= Apply(joint, limits);
                    }
                }

                if (changed)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, SyndicateHardsuitSetup.HumanPath);
                }

                return changed;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>The limits for a limb bone, named like <c>upper_arm_l</c> or <c>lower_leg_r</c>.</summary>
        private static bool TryGetLimits(string boneName, out Limits limits)
        {
            string limb = boneName.EndsWith("_l") || boneName.EndsWith("_r") ? boneName.Substring(0, boneName.Length - 2) : boneName;
            Limits? found = limb switch
            {
                "upper_arm" => UpperArm,
                "forearm" => Forearm,
                "thigh" => Thigh,
                "lower_leg" => LowerLeg,
                _ => null,
            };
            limits = found.GetValueOrDefault();
            return found.HasValue;
        }

        private static bool Apply(CharacterJoint joint, Limits limits)
        {
            SoftJointLimit low = joint.lowTwistLimit;
            SoftJointLimit high = joint.highTwistLimit;
            SoftJointLimit swing1 = joint.swing1Limit;
            SoftJointLimit swing2 = joint.swing2Limit;
            if (Mathf.Approximately(low.limit, limits.Low) && Mathf.Approximately(high.limit, limits.High)
                && Mathf.Approximately(swing1.limit, limits.Swing1) && Mathf.Approximately(swing2.limit, limits.Swing2))
            {
                return false;
            }

            low.limit = limits.Low;
            high.limit = limits.High;
            swing1.limit = limits.Swing1;
            swing2.limit = limits.Swing2;
            joint.lowTwistLimit = low;
            joint.highTwistLimit = high;
            joint.swing1Limit = swing1;
            joint.swing2Limit = swing2;
            return true;
        }
    }
}
#endif
