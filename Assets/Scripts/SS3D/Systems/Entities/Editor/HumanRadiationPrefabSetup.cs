#if UNITY_EDITOR
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers.Editor;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Entities.Editor
{
    /// <summary>
    /// Puts <see cref="BodyRadiation"/> on <c>Human.prefab</c>'s root, beside its <see cref="HumanHealthController"/>,
    /// so a body can be irradiated (supermatter-engine.plan.md <c>radiation</c>). Idempotent; registered in
    /// <see cref="HumanPrefabRecipes"/>.
    /// </summary>
    public static class HumanRadiationPrefabSetup
    {
        /// <summary>True when the component was added.</summary>
        public static bool Wire()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(SyndicateHardsuitSetup.HumanPath);
            try
            {
                if (root.TryGetComponent(out BodyRadiation _) || !root.TryGetComponent(out HumanHealthController _))
                    return false;

                root.AddComponent<BodyRadiation>();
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
