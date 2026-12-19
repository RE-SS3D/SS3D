#if UNITY_EDITOR
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers.Editor;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Entities.Editor
{
    /// <summary>
    /// Tier-B recipe (registered on <see cref="HumanPrefabRecipes"/>): puts <see cref="CarriedAbilities"/> on
    /// Human.prefab's root, so carried items such as the T-ray scanner put their switch on the ability bar
    /// (<c>main-hud.md</c> §8a, <c>fov.md</c> §6b). Idempotent.
    /// </summary>
    public static class CarriedAbilitiesPrefabSetup
    {
        /// <summary>True when it added the component.</summary>
        public static bool Wire()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(SyndicateHardsuitSetup.HumanPath);
            try
            {
                if (root.TryGetComponent(out CarriedAbilities _))
                    return false;

                root.AddComponent<CarriedAbilities>();
                PrefabUtility.SaveAsPrefabAsset(root, SyndicateHardsuitSetup.HumanPath);
                UnityEngine.Debug.Log("[CarriedAbilitiesPrefabSetup] CarriedAbilities added to Human.prefab");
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
