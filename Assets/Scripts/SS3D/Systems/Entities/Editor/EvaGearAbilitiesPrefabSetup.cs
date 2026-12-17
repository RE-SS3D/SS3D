#if UNITY_EDITOR
using System.IO;
using SS3D.Systems.Abilities;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers.Editor;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Entities.Editor
{
    /// <summary>
    /// Tier-B recipe (registered on <see cref="HumanPrefabRecipes"/>): the body's gear switches (<c>armor.md</c> §6) as
    /// ability-bar slots. Creates their <see cref="AbilityDefinition"/>s and puts <see cref="EvaGearAbilities"/> on
    /// Human.prefab's root, beside its <see cref="EvaGearController"/>. Idempotent: a second run changes nothing.
    /// </summary>
    public static class EvaGearAbilitiesPrefabSetup
    {
        private const string DefinitionFolder = "Assets/Content/Systems/Abilities";

        public const string InternalsPath = DefinitionFolder + "/Internals.asset";
        public const string MagbootsPath = DefinitionFolder + "/Magboots.asset";
        public const string HelmetPath = DefinitionFolder + "/SuitHelmet.asset";

        /// <summary>True when it changed a definition or the prefab.</summary>
        public static bool Wire()
        {
            bool changed = EnsureDefinition(InternalsPath, "internals", "Internals",
                "Breathe from your tank, through a mask or a sealed helmet.",
                "Assets/Art/Icons/Alerts/internals.png", out AbilityDefinition internals);
            changed |= EnsureDefinition(MagbootsPath, "magboots", "Magboots",
                "Hold the floor against moving air. You walk slower and cannot sprint.",
                "Assets/Art/Icons/Alerts/magboots.png", out AbilityDefinition magboots);
            changed |= EnsureDefinition(HelmetPath, "suit-helmet", "Helmet",
                "Deploy or retract your suit's built-in helmet.",
                "Assets/Art/Icons/Inventory/BeepHead.png", out AbilityDefinition helmet);

            GameObject root = PrefabUtility.LoadPrefabContents(SyndicateHardsuitSetup.HumanPath);
            try
            {
                if (!root.TryGetComponent(out EvaGearController _))
                    return changed;

                bool prefabChanged = false;
                if (!root.TryGetComponent(out EvaGearAbilities abilities))
                {
                    abilities = root.AddComponent<EvaGearAbilities>();
                    prefabChanged = true;
                }

                if (abilities.Internals != internals || abilities.Magboots != magboots || abilities.Helmet != helmet)
                {
                    abilities.SetDefinitions(internals, magboots, helmet);
                    prefabChanged = true;
                }

                if (prefabChanged)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, SyndicateHardsuitSetup.HumanPath);
                    UnityEngine.Debug.Log("[EvaGearAbilitiesPrefabSetup] EvaGearAbilities wired on Human.prefab");
                }

                return changed || prefabChanged;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static bool EnsureDefinition(string path, string id, string name, string description, string iconPath,
            out AbilityDefinition definition)
        {
            definition = AssetDatabase.LoadAssetAtPath<AbilityDefinition>(path);
            Sprite icon = AssetDatabase.LoadAssetAtPath<Sprite>(iconPath);
            if (definition != null && definition.Id == id && definition.DisplayName == name
                && definition.Description == description && definition.Sprite == icon)
                return false;

            if (definition == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                definition = ScriptableObject.CreateInstance<AbilityDefinition>();
                definition.Configure(id, name, description, null, icon);
                AssetDatabase.CreateAsset(definition, path);
            }
            else
            {
                definition.Configure(id, name, description, null, icon);
                EditorUtility.SetDirty(definition);
            }

            AssetDatabase.SaveAssets();
            return true;
        }
    }
}
#endif
