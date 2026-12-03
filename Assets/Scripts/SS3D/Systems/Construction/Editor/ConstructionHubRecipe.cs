#if UNITY_EDITOR
using System.Collections.Generic;
using FishNet.Object;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Construction.Editor
{
    /// <summary>
    /// Tier-B recipe: puts <see cref="ConstructionPlacementSubSystem"/> on the NetworkSystemsHub prefab; FishNet
    /// lists it with the hub's other behaviours at runtime. The full hub rebuild
    /// (SS3D → Bootstrap → Rebuild NetworkSystemsHub Prefab) lists the type too. Idempotent.
    /// </summary>
    public static class ConstructionHubRecipe
    {
        public const string HubPath = "Assets/Resources/NetworkSystemsHub.prefab";

        public static bool SetupAll()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(HubPath);
            if (root == null)
            {
                Debug.LogError($"[ConstructionHubRecipe] Missing {HubPath}");
                return false;
            }

            try
            {
                if (root.GetComponent<ConstructionPlacementSubSystem>() != null)
                {
                    return false;
                }

                root.AddComponent<ConstructionPlacementSubSystem>();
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
