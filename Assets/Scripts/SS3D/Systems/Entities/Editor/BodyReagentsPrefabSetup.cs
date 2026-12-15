#if UNITY_EDITOR
using SS3D.Systems.Health;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Entities.Editor
{
    /// <summary>
    /// Tier-B recipe (registered on <see cref="HumanPrefabRecipes"/>): a body's stomach and blood (2026-12_matter-model.md
    /// phase 3). Puts <see cref="BodyReagents"/> on Human.prefab's root, wired to its health. Idempotent.
    /// </summary>
    public static class BodyReagentsPrefabSetup
    {
        public const string HumanPrefabPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/Human.prefab";

        /// <summary>True when it changed the prefab.</summary>
        public static bool Wire()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(HumanPrefabPath);
            try
            {
                bool changed = false;
                if (!root.TryGetComponent(out BodyReagents reagents))
                {
                    reagents = root.AddComponent<BodyReagents>();
                    changed = true;
                }

                SerializedObject serialized = new(reagents);
                changed |= SetReference(serialized, "_health", root.GetComponent<HumanHealthController>());
                serialized.ApplyModifiedPropertiesWithoutUndo();

                if (changed)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, HumanPrefabPath);
                    UnityEngine.Debug.Log("[BodyReagentsPrefabSetup] BodyReagents wired on Human.prefab");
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
