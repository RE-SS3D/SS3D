#if UNITY_EDITOR
using System;
using System.IO;
using SS3D.Systems.Abilities;
using SS3D.Systems.Entities.Observing;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Entities.Editor
{
    /// <summary>
    /// Tier-B recipe (registered on <see cref="HumanPrefabRecipes"/>, after <see cref="GhostJumpPrefabSetup"/>): the
    /// ghost features of <c>observer.md</c> §3 beyond the jump. Puts on Ghost.prefab's root the follow
    /// (<see cref="GhostFollowAbility"/>, <see cref="GhostOrbit"/>), the darkness toggle
    /// (<see cref="GhostDarknessAbility"/>), the admin ghost's switch (<see cref="GhostAdminInteract"/>), the click on a
    /// machine (<see cref="GhostMachineViewer"/>), the point (<see cref="GhostPointing"/>) and the Hide ghosts toggle
    /// (<see cref="GhostHideAbility"/>), and creates the four slots'
    /// <see cref="AbilityDefinition"/>s. Idempotent: a second run changes nothing.
    /// </summary>
    public static class GhostAbilitiesPrefabSetup
    {
        public const string FollowDefinitionPath = "Assets/Content/Systems/Abilities/GhostFollow.asset";
        public const string DarknessDefinitionPath = "Assets/Content/Systems/Abilities/GhostDarkness.asset";
        public const string AdminInteractDefinitionPath = "Assets/Content/Systems/Abilities/GhostAdminInteract.asset";
        public const string HideDefinitionPath = "Assets/Content/Systems/Abilities/GhostHide.asset";

        public const string FollowIconPath = "Assets/Art/Icons/External/delapouite/moon-orbit.svg";
        public const string DarknessIconPath = "Assets/Art/Icons/External/delapouite/ceiling-light.svg";
        public const string AdminInteractIconPath = "Assets/Art/Icons/External/delapouite/button-finger.svg";
        public const string HideIconPath = "Assets/Art/Icons/External/delapouite/floating-ghost.svg";

        /// <summary>True when it changed a definition or the prefab.</summary>
        public static bool Wire()
        {
            bool changed = EnsureDefinition(FollowDefinitionPath, "ghost-follow", "Follow a player",
                "Pick a player and circle them, the camera on them. Move, or use it again, to stop.", FollowIconPath,
                out AbilityDefinition follow);
            changed |= EnsureDefinition(DarknessDefinitionPath, "ghost-darkness", "Toggle darkness",
                "Step through how much of the dark you see: station lights, dim, bright, fullbright.", DarknessIconPath,
                out AbilityDefinition darkness);
            changed |= EnsureDefinition(AdminInteractDefinitionPath, "ghost-admin-interact", "Admin Interact",
                "Admins only. While on, a machine screen you click works for you, its lock included. Logged.", AdminInteractIconPath,
                out AbilityDefinition adminInteract);
            changed |= EnsureDefinition(HideDefinitionPath, "ghost-hide", "Hide ghosts",
                "Step through the ghosts you see, their bubbles and action lines too: all, only yours, none.", HideIconPath,
                out AbilityDefinition hide);

            GameObject root = PrefabUtility.LoadPrefabContents(GhostJumpPrefabSetup.GhostPrefabPath);
            try
            {
                changed |= Ensure<GhostOrbit>(root, out _);
                changed |= EnsureAbility<GhostFollowAbility>(root, follow, a => a.Definition, (a, d) => a.SetDefinition(d));
                changed |= EnsureAbility<GhostDarknessAbility>(root, darkness, a => a.Definition, (a, d) => a.SetDefinition(d));
                changed |= EnsureAbility<GhostAdminInteract>(root, adminInteract, a => a.Definition, (a, d) => a.SetDefinition(d));
                changed |= Ensure<GhostMachineViewer>(root, out _);
                changed |= Ensure<GhostPointing>(root, out _);
                changed |= EnsureAbility<GhostHideAbility>(root, hide, a => a.Definition, (a, d) => a.SetDefinition(d));

                if (changed)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, GhostJumpPrefabSetup.GhostPrefabPath);
                    UnityEngine.Debug.Log("[GhostAbilitiesPrefabSetup] Ghost follow, darkness, Admin Interact, machine viewing, pointing and Hide ghosts wired on Ghost.prefab");
                }

                return changed;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static bool Ensure<T>(GameObject root, out T component) where T : Component
        {
            if (root.TryGetComponent(out component))
                return false;

            component = root.AddComponent<T>();
            return true;
        }

        private static bool EnsureAbility<T>(GameObject root, AbilityDefinition definition, Func<T, AbilityDefinition> get,
            Action<T, AbilityDefinition> set) where T : Component
        {
            bool changed = Ensure(root, out T ability);
            if (get(ability) == definition)
                return changed;

            set(ability, definition);
            return true;
        }

        private static bool EnsureDefinition(string path, string id, string name, string description, string iconPath,
            out AbilityDefinition definition)
        {
            definition = AssetDatabase.LoadAssetAtPath<AbilityDefinition>(path);
            VectorImage icon = AssetDatabase.LoadAssetAtPath<VectorImage>(iconPath);
            if (icon == null)
                UnityEngine.Debug.LogWarning($"[GhostAbilitiesPrefabSetup] No vector icon at {iconPath}; the {name} slot will draw without one.");

            if (definition != null && definition.Id == id && definition.DisplayName == name && definition.Description == description
                && definition.Icon == icon)
            {
                return false;
            }

            if (definition == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                definition = ScriptableObject.CreateInstance<AbilityDefinition>();
                definition.Configure(id, name, description, icon);
                AssetDatabase.CreateAsset(definition, path);
            }
            else
            {
                definition.Configure(id, name, description, icon);
                EditorUtility.SetDirty(definition);
            }

            AssetDatabase.SaveAssets();
            return true;
        }
    }
}
#endif
