#if UNITY_EDITOR
using SS3D.Systems.Cleaning;
using SS3D.Systems.Inventory.Containers.Editor;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Entities.Editor
{
    /// <summary>
    /// What a body leaves on the floor (tier B): puts <see cref="BodyWaste"/> on <c>Human.prefab</c>'s root and
    /// <see cref="HandWasteExtension"/>, which offers Pee and Poop, on both hand prefabs. Idempotent; runs from
    /// <see cref="HumanPrefabRecipes"/>.
    /// </summary>
    public static class BodyWastePrefabSetup
    {
        private const string HandsFolder = "Assets/Content/WorldObjects/Entities/Humanoids/Human/HumanBodyParts/";

        /// <summary>True when anything was added.</summary>
        public static bool Wire()
        {
            bool hand = Ensure<HandWasteExtension>(HandsFolder + "HumanHandLeft.prefab");
            hand |= Ensure<HandWasteExtension>(HandsFolder + "HumanHandRight.prefab");
            return Ensure<BodyWaste>(SyndicateHardsuitSetup.HumanPath) | hand;
        }

        private static bool Ensure<T>(string path) where T : Component
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                if (root.TryGetComponent(out T _))
                {
                    return false;
                }

                root.AddComponent<T>();
                PrefabUtility.SaveAsPrefabAsset(root, path);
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
