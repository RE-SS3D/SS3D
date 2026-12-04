#if UNITY_EDITOR
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Inventory.Containers.Editor;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Entities.Editor
{
    /// <summary>
    /// Puts the procedural body motion from Eiko's Space Station 3D Deluxe character on <c>Human.prefab</c>'s root,
    /// beside its Animator: <see cref="HumanoidReachIk"/> (pickup and put-down reaches, bending at the waist) and
    /// <see cref="HumanoidTurnLean"/> (banking into turns, pitching into starts and stops) and
    /// <see cref="HumanoidHoldPoses"/> (hold positions, with the hold guide's grips). Idempotent; registered
    /// in <see cref="HumanPrefabRecipes"/>.
    /// </summary>
    public static class HumanBodyMotionPrefabSetup
    {
        /// <summary>The hold guide data <see cref="SS3D.Systems.Entities.Humanoid.HumanoidHoldPoses"/> poses the arms from.</summary>
        private const string HoldGuidePosesPath = "Assets/Art/Animations/Hand Keyed/Holds/HoldGuidePoses.json";

        /// <summary>True when a component was added.</summary>
        public static bool Wire()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(SyndicateHardsuitSetup.HumanPath);
            try
            {
                bool added = false;
                if (!root.TryGetComponent(out HumanoidReachIk _))
                {
                    root.AddComponent<HumanoidReachIk>();
                    added = true;
                }

                if (!root.TryGetComponent(out HumanoidTurnLean _))
                {
                    root.AddComponent<HumanoidTurnLean>();
                    added = true;
                }

                if (!root.TryGetComponent(out HumanoidHoldPoses holds))
                {
                    holds = root.AddComponent<HumanoidHoldPoses>();
                    added = true;
                }

                SerializedObject so = new(holds);
                SerializedProperty guide = so.FindProperty("_guide");
                TextAsset guidePoses = AssetDatabase.LoadAssetAtPath<TextAsset>(HoldGuidePosesPath);
                if (guide.objectReferenceValue != guidePoses)
                {
                    guide.objectReferenceValue = guidePoses;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    added = true;
                }

                if (added)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, SyndicateHardsuitSetup.HumanPath);
                }

                return added;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
#endif
