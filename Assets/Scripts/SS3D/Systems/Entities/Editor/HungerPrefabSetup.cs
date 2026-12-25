#if UNITY_EDITOR
using SS3D.Systems.Health;
using SS3D.Systems.Hunger;
using SS3D.Systems.Inventory.Containers.Editor;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Entities.Editor
{
    /// <summary>
    /// Puts <see cref="HungerController"/> on <c>Human.prefab</c>'s root, beside its <see cref="HumanHealthController"/>,
    /// whose tick it runs on (hunger.md). Idempotent; registered in <see cref="HumanPrefabRecipes"/>.
    /// </summary>
    public static class HungerPrefabSetup
    {
        /// <summary>True when the component was added.</summary>
        public static bool Wire()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(SyndicateHardsuitSetup.HumanPath);
            try
            {
                if (root.TryGetComponent(out HungerController _) || !root.TryGetComponent(out HumanHealthController _))
                    return false;

                root.AddComponent<HungerController>();
                PrefabUtility.SaveAsPrefabAsset(root, SyndicateHardsuitSetup.HumanPath);
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
#endif
