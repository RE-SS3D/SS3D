#if UNITY_EDITOR
using FishNet.Object;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Entities.Editor
{
    /// <summary>
    /// Tier-B recipe (registered on <see cref="HumanPrefabRecipes"/>): the body walks with FishNet's prediction v2
    /// (Documents/architecture/2026-12_body-network-state.md Phase 4, P4.2). Turns prediction on for <c>Human.prefab</c>'s root
    /// <see cref="NetworkObject"/>, of the Other type (a <c>CharacterController</c>, no rigidbody), with state forwarding off
    /// (Decision 20: no client gets another body's input) and no graphical object or network transform: the root eases
    /// itself between steps (<c>BodyRootSmoother</c>), and watchers see it through the body's timeline.
    /// Idempotent: a second run changes nothing.
    /// </summary>
    public static class BodyPredictionPrefabSetup
    {
        /// <summary>FishNet's <c>NetworkObject.PredictionType.Other</c> (internal there): no rigidbody to predict.</summary>
        private const int OtherPredictionType = 0;

        /// <summary>Whether it changed the prefab.</summary>
        public static bool Wire()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(BodyDraggablePrefabSetup.HumanPrefabPath);
            try
            {
                SerializedObject networkObject = new(root.GetComponent<NetworkObject>());
                bool changed = SetBool(networkObject, "_enablePrediction", true);
                changed |= SetEnum(networkObject, "_predictionType", OtherPredictionType);
                changed |= SetBool(networkObject, "_enableStateForwarding", false);
                changed |= ClearReference(networkObject, "_graphicalObject");
                changed |= ClearReference(networkObject, "_networkTransform");
                if (changed)
                {
                    networkObject.ApplyModifiedPropertiesWithoutUndo();
                    PrefabUtility.SaveAsPrefabAsset(root, BodyDraggablePrefabSetup.HumanPrefabPath);
                    UnityEngine.Debug.Log("[BodyPredictionPrefabSetup] Human.prefab predicts its walk, state forwarding off");
                }

                return changed;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static bool SetBool(SerializedObject target, string name, bool value)
        {
            SerializedProperty property = target.FindProperty(name);
            if (property.boolValue == value)
            {
                return false;
            }

            property.boolValue = value;
            return true;
        }

        private static bool SetEnum(SerializedObject target, string name, int value)
        {
            SerializedProperty property = target.FindProperty(name);
            if (property.enumValueIndex == value)
            {
                return false;
            }

            property.enumValueIndex = value;
            return true;
        }

        private static bool ClearReference(SerializedObject target, string name)
        {
            SerializedProperty property = target.FindProperty(name);
            if (property.objectReferenceValue == null)
            {
                return false;
            }

            property.objectReferenceValue = null;
            return true;
        }
    }
}
#endif
