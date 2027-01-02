#if UNITY_EDITOR
using SS3D.Systems.Inventory.Items;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Tier-B recipe: puts <see cref="NameLabelSubSystem"/> on the NetworkSystemsHub prefab, appended last so existing
    /// component indices are unchanged; FishNet lists it with the hub's other behaviours at runtime. Idempotent.
    /// </summary>
    public static class NameLabelHubRecipe
    {
        public const string HubPath = "Assets/Resources/NetworkSystemsHub.prefab";

        public static bool SetupAll()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(HubPath);
            if (root == null)
            {
                Debug.LogError($"[NameLabelHubRecipe] Missing {HubPath}");
                return false;
            }

            try
            {
                if (root.GetComponent<NameLabelSubSystem>() != null)
                    return false;

                root.AddComponent<NameLabelSubSystem>();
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
