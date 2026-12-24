#if UNITY_EDITOR
using FishNet.Object;
using SS3D.Systems.Entities.Humanoid;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Entities.Editor
{
    /// <summary>
    /// Tier-B recipe (registered on <see cref="HumanPrefabRecipes"/>): puts <see cref="FallDownAction"/> on Human.prefab's
    /// root, so a player can let their own body fall (combat.md §5), and lists it on the root NetworkObject. It is appended:
    /// the other behaviours keep their indices. Idempotent.
    /// </summary>
    public static class FallDownActionPrefabSetup
    {
        /// <summary>True when it changed the prefab.</summary>
        public static bool Wire()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(BodyDraggablePrefabSetup.HumanPrefabPath);
            try
            {
                bool added = !root.TryGetComponent(out FallDownAction action);
                if (added)
                {
                    action = root.AddComponent<FallDownAction>();
                }

                if (!List(root.GetComponent<NetworkObject>(), action) && !added)
                {
                    return false;
                }

                PrefabUtility.SaveAsPrefabAsset(root, BodyDraggablePrefabSetup.HumanPrefabPath);
                UnityEngine.Debug.Log("[FallDownActionPrefabSetup] FallDownAction wired on Human.prefab");
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>Appends a behaviour of the root to the NetworkObject's serialized behaviours; false when it is listed already.</summary>
        internal static bool List(NetworkObject networkObject, NetworkBehaviour action)
        {
            SerializedObject owner = new(networkObject);
            SerializedProperty behaviours = owner.FindProperty("NetworkBehaviours");
            for (int i = 0; i < behaviours.arraySize; i++)
            {
                if (behaviours.GetArrayElementAtIndex(i).objectReferenceValue == action)
                {
                    return false;
                }
            }

            int index = behaviours.arraySize;
            behaviours.arraySize = index + 1;
            behaviours.GetArrayElementAtIndex(index).objectReferenceValue = action;
            owner.ApplyModifiedPropertiesWithoutUndo();

            SerializedObject listed = new(action);
            listed.FindProperty("_componentIndexCache").intValue = index;
            listed.FindProperty("_addedNetworkObject").objectReferenceValue = networkObject;
            listed.FindProperty("_networkObjectCache").objectReferenceValue = networkObject;
            listed.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }
    }
}
#endif
