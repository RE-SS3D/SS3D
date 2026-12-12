#if UNITY_EDITOR
using FishNet.Object;
using SS3D.Systems.Admin.Inspector;
using UnityEditor;
using UnityEngine;

namespace SS3D.Editor.Bootstrap
{
    /// <summary>
    /// Appends the admin inspector to the hub without changing existing behaviour indices (Documents/architecture/2026-12_admin-inspector.md,
    /// Phase 1). Batch: <c>-executeMethod SS3D.Editor.Bootstrap.AdminInspectorHubRecipe.SetupAll</c>.
    /// </summary>
    public static class AdminInspectorHubRecipe
    {
        public static bool SetupAll()
        {
            const string path = "Assets/Resources/NetworkSystemsHub.prefab";
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                if (root.GetComponent<AdminInspectorSubSystem>() != null)
                {
                    return false;
                }

                root.AddComponent<AdminInspectorSubSystem>();
                // A prefab is no scene object: keep its scene id cleared, under whichever name this FishNet gives it.
                SerializedObject serialized = new(root.GetComponent<NetworkObject>());
                SerializedProperty sceneId = serialized.FindProperty("_scenePathHash") ?? serialized.FindProperty("SceneId");
                if (sceneId != null)
                {
                    sceneId.longValue = 0;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                }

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
