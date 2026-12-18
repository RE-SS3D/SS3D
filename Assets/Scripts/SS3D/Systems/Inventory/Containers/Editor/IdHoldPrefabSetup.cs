#if UNITY_EDITOR
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Tier-B recipe (registered on <see cref="SS3D.Systems.Entities.Editor.HumanPrefabRecipes"/>): the ID slot's point,
    /// <c>Human.prefab</c>'s <c>IDHold</c> on the right hip, carries a <see cref="DanglingHold"/>, so the PDA or ID card
    /// hanging from it swings with the body. The one value it works out is <c>_down</c>, which is the hip's own
    /// space in the rest pose (the hip is tilted); the rest stay at the component's defaults, which are tuned there.
    /// Idempotent: a point that has one is left as it is, so tuning saved on the prefab survives a re-run.
    /// </summary>
    public static class IdHoldPrefabSetup
    {
        private const string HumanPrefabPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/Human.prefab";
        private const string HoldName = "IDHold";

        /// <summary>Whether it added the component to <c>IDHold</c> on <c>Human.prefab</c>.</summary>
        public static bool Wire() => Wire(HumanPrefabPath);

        /// <summary>Whether it added the component to <c>IDHold</c> in the prefab at <paramref name="prefabPath"/>.</summary>
        public static bool Wire(string prefabPath)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                Transform hold = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == HoldName);
                if (hold == null || hold.parent == null)
                {
                    Debug.LogError($"[IdHoldPrefabSetup] No {HoldName} under a bone in {prefabPath}.");
                    return false;
                }

                if (hold.TryGetComponent(out DanglingHold _))
                {
                    return false;
                }

                DanglingHold dangling = hold.gameObject.AddComponent<DanglingHold>();
                SerializedObject serialized = new(dangling);
                Vector3 down = hold.parent.InverseTransformDirection(root.transform.TransformDirection(Vector3.down));
                serialized.FindProperty("_down").vector3Value = down.normalized;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                Debug.Log($"[IdHoldPrefabSetup] {HoldName} now carries a DanglingHold in {prefabPath}.");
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
