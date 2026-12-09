#if UNITY_EDITOR
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Entities.Editor
{
    /// <summary>
    /// Tier-B recipe (registered on <see cref="HumanPrefabRecipes"/>): fire soot on people. Puts
    /// <see cref="CharacterSoot"/> on Human.prefab's root, wired to its health and clothes. Idempotent.
    /// </summary>
    public static class CharacterSootPrefabSetup
    {
        public const string HumanPrefabPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/Human.prefab";

        /// <summary>True when it changed the prefab.</summary>
        public static bool Wire()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(HumanPrefabPath);
            try
            {
                bool changed = false;
                if (!root.TryGetComponent(out CharacterSoot soot))
                {
                    soot = root.AddComponent<CharacterSoot>();
                    changed = true;
                }

                SerializedObject serialized = new(soot);
                changed |= SetReference(serialized, "_health", root.GetComponent<HumanHealthController>());
                changed |= SetReference(serialized, "_clothes", root.GetComponent<ClothesDisplayer>());
                serialized.ApplyModifiedPropertiesWithoutUndo();

                if (changed)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, HumanPrefabPath);
                    UnityEngine.Debug.Log("[CharacterSootPrefabSetup] CharacterSoot wired on Human.prefab");
                }

                return changed;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static bool SetReference(SerializedObject serialized, string field, Object value)
        {
            SerializedProperty property = serialized.FindProperty(field);
            if (property.objectReferenceValue == value)
                return false;

            property.objectReferenceValue = value;
            return true;
        }
    }
}
#endif
