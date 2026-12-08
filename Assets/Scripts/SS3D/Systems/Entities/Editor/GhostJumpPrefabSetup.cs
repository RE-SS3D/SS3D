#if UNITY_EDITOR
using System.IO;
using SS3D.Systems.Abilities;
using SS3D.Systems.Entities.Observing;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Entities.Editor
{
    /// <summary>
    /// Tier-B recipe (registered on <see cref="HumanPrefabRecipes"/>): the ghost's jump to a player
    /// (<c>observer.md</c> §3) as an ability-bar slot. Creates its <see cref="AbilityDefinition"/> (the teleport icon)
    /// and puts <see cref="GhostJumpAbility"/> on Ghost.prefab's root. Idempotent: a second run changes nothing.
    /// </summary>
    public static class GhostJumpPrefabSetup
    {
        public const string GhostPrefabPath = "Assets/Content/WorldObjects/Entities/Humanoids/Ghost.prefab";
        public const string DefinitionPath = "Assets/Content/Systems/Abilities/GhostJump.asset";
        public const string IconPath = "Assets/Art/Icons/External/lorc/teleport.svg";

        /// <summary>True when it changed the definition or the prefab.</summary>
        public static bool Wire()
        {
            bool changed = EnsureDefinition(out AbilityDefinition definition);
            GameObject root = PrefabUtility.LoadPrefabContents(GhostPrefabPath);
            try
            {
                if (!root.TryGetComponent(out GhostJumpAbility ability))
                {
                    ability = root.AddComponent<GhostJumpAbility>();
                    changed = true;
                }

                if (ability.Definition != definition)
                {
                    ability.SetDefinition(definition);
                    changed = true;
                }

                if (changed)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, GhostPrefabPath);
                    UnityEngine.Debug.Log("[GhostJumpPrefabSetup] GhostJumpAbility wired on Ghost.prefab");
                }

                return changed;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static bool EnsureDefinition(out AbilityDefinition definition)
        {
            definition = AssetDatabase.LoadAssetAtPath<AbilityDefinition>(DefinitionPath);
            VectorImage icon = AssetDatabase.LoadAssetAtPath<VectorImage>(IconPath);
            const string name = "Jump to a player";
            const string description = "Pick a player from a list and move to them at once.";
            if (definition != null && definition.Id == "ghost-jump" && definition.DisplayName == name && definition.Icon == icon)
                return false;

            if (definition == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(DefinitionPath));
                definition = ScriptableObject.CreateInstance<AbilityDefinition>();
                definition.Configure("ghost-jump", name, description, icon);
                AssetDatabase.CreateAsset(definition, DefinitionPath);
            }
            else
            {
                definition.Configure("ghost-jump", name, description, icon);
                EditorUtility.SetDirty(definition);
            }

            AssetDatabase.SaveAssets();
            return true;
        }
    }
}
#endif
