#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Economy.Editor
{
    /// <summary>
    /// Tier-B recipe: puts <see cref="EconomySubSystem"/> on the NetworkSystemsHub prefab; FishNet lists it with the
    /// hub's other behaviours at runtime. Idempotent.
    /// </summary>
    public static class EconomyHubRecipe
    {
        public const string HubPath = "Assets/Resources/NetworkSystemsHub.prefab";

        [MenuItem("SS3D/Economy/Add Economy To Network Hub")]
        public static void Run() => SetupAll();

        public static bool SetupAll()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(HubPath);
            if (root == null)
            {
                Debug.LogError($"[EconomyHubRecipe] Missing {HubPath}");
                return false;
            }

            try
            {
                if (root.GetComponent<EconomySubSystem>() != null)
                {
                    return false;
                }

                root.AddComponent<EconomySubSystem>();
                PrefabUtility.SaveAsPrefabAsset(root, HubPath);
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
