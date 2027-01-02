#if UNITY_EDITOR
using JetBrains.Annotations;
using SS3D.Systems.Roles;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Toolbars;
using UnityEngine;

namespace SS3D.Editor
{
    /// <summary>
    /// The role dropdown beside <see cref="QuickplayTool"/>'s map one: Default follows your character's job preferences, any
    /// other choice makes Quickplay's round spawn you in that role, whatever you prefer. It lists every role in the game's
    /// <see cref="RolesAvailable"/> assets, so a new role shows up by itself. The choice is an <see cref="EditorPrefs"/> value,
    /// so it outlives the editor session; the Quickplay button hands it to the run it starts.
    /// </summary>
    public static class QuickplayRoleTool
    {
        private const string RolePath = "Tools/Quickplay Role";
        private const string RoleKey = "SS3D.Quickplay.Role";
        private const string DefaultRoleLabel = "Default role";

        /// <summary>The picked role's name, or empty to follow the job preferences.</summary>
        internal static string SelectedRole => EditorPrefs.GetString(RoleKey, string.Empty).Trim();

        /// <summary>Who you play as, for the Quickplay button's tooltip.</summary>
        internal static string Summary => SelectedRole is { Length: > 0 } role ? $"as {role}" : "in a job you prefer";

        /// <summary>Every registered role once, in the order the lobby lists them.</summary>
        internal static IReadOnlyList<RoleData> ListRoles() =>
            AssetDatabase.FindAssets($"t:{nameof(RolesAvailable)}")
                .Select(guid => AssetDatabase.LoadAssetAtPath<RolesAvailable>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(available => available != null && available.Roles != null)
                .SelectMany(available => available.Roles)
                .Select(entry => entry.Data)
                .Where(role => role != null)
                .GroupBy(role => role.Name)
                .Select(group => group.First())
                .ToList();

        /// <summary>The role dropdown: amber while it overrides your job preferences.</summary>
        [NotNull]
        [MainToolbarElement(RolePath, defaultDockPosition = MainToolbarDockPosition.Left, defaultDockIndex = 12)]
        private static MainToolbarElement RoleToolbar()
        {
            string role = SelectedRole;
            bool forced = role.Length > 0;
            string tooltip = "The role you spawn as in Quickplay's round. Default follows your character's job preferences.";

            if (forced && ListRoles().All(each => each.Name != role))
            {
                tooltip = $"'{role}' isn't a registered role any more, so Quickplay follows your job preferences. Pick another.";
            }

            return new MainToolbarDropdown(
                new MainToolbarContent
                {
                    text = forced ? role : DefaultRoleLabel,
                    image = ToolbarStyle.Icon(ToolbarGlyph.Figure, forced ? ToolbarStyle.Caution : ToolbarStyle.Off),
                    tooltip = tooltip,
                },
                ShowRoleDropdown);
        }

        private static void ShowRoleDropdown(Rect rect)
        {
            GenericMenu menu = new();

            menu.AddItem(new GUIContent("Default (your job preferences)"), SelectedRole.Length == 0, () => SelectRole(string.Empty));

            IReadOnlyList<RoleData> roles = ListRoles();
            AddSection(menu, "Jobs", roles.Where(role => !role.IsAntagonist));
            AddSection(menu, "Antagonists", roles.Where(role => role.IsAntagonist));
            menu.DropDown(rect);
        }

        private static void AddSection(GenericMenu menu, string title, IEnumerable<RoleData> roles)
        {
            menu.AddSeparator(string.Empty);
            menu.AddDisabledItem(new GUIContent(title));

            foreach (string name in roles.Select(role => role.Name))
            {
                menu.AddItem(new GUIContent(name), SelectedRole == name, () => SelectRole(name));
            }
        }

        private static void SelectRole(string role)
        {
            EditorPrefs.SetString(RoleKey, role);
            MainToolbar.Refresh(RolePath);
            MainToolbar.Refresh(QuickplayTool.ButtonPath);
        }
    }
}
#endif
