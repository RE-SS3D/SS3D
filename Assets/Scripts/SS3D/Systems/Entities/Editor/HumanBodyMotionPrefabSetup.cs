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
    /// <see cref="HumanoidTurnLean"/> (banking into turns, pitching into starts and stops). Idempotent; registered
    /// in <see cref="HumanPrefabRecipes"/>.
    /// </summary>
    public static class HumanBodyMotionPrefabSetup
    {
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
