#if UNITY_EDITOR
using System.Collections.Generic;
using FishNet.Object;
using UnityEditor;
using UnityEngine;

namespace SS3D.Editor.PrefabKit
{
    /// <summary>FishNet's UpdateNetworkBehaviours for prefab assets a recipe has added components to.</summary>
    public static class NetworkPrefabBehaviours
    {
        public static void Rebuild(NetworkObject networkObject)
        {
            List<NetworkBehaviour> behaviours = new();
            Collect(networkObject.transform, behaviours);

            SerializedObject nobSo = new(networkObject);
            // FishNet 4 serializes the list as NetworkBehaviours (FishNet 3: _networkBehaviours).
            SerializedProperty listProp = nobSo.FindProperty("NetworkBehaviours") ?? nobSo.FindProperty("_networkBehaviours");
            listProp.arraySize = behaviours.Count;
            for (int i = 0; i < behaviours.Count; i++)
            {
                listProp.GetArrayElementAtIndex(i).objectReferenceValue = behaviours[i];

                SerializedObject behaviourSo = new(behaviours[i]);
                behaviourSo.FindProperty("_addedNetworkObject").objectReferenceValue = networkObject;
                behaviourSo.FindProperty("_networkObjectCache").objectReferenceValue = networkObject;
                behaviourSo.FindProperty("_componentIndexCache").intValue = i;
                behaviourSo.ApplyModifiedPropertiesWithoutUndo();
            }

            nobSo.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void Collect(Transform transform, List<NetworkBehaviour> behaviours)
        {
            behaviours.AddRange(transform.GetComponents<NetworkBehaviour>());
            for (int i = 0; i < transform.childCount; i++)
            {
                Transform child = transform.GetChild(i);
                if (!child.TryGetComponent(out NetworkObject _))
                {
                    Collect(child, behaviours);
                }
            }
        }
    }
}
#endif
