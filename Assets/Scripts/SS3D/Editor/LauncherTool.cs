#if UNITY_EDITOR
using Coimbra;
using JetBrains.Annotations;
using SS3D.Application;
using UnityEditor;
using UnityEditor.Toolbars;

namespace SS3D.Editor
{
    /// <summary>
    /// A toggle on the right side of the main editor toolbar for <see cref="ApplicationSettings.ForceLauncher"/>: pressed
    /// (green window icon) Play Mode opens in the launcher, like a built game does; released (grey) it opens in the intro.
    /// The state is kept in sync with changes made elsewhere (such as the Project Settings window) by
    /// <see cref="PollForExternalChanges"/>.
    /// </summary>
    [InitializeOnLoad]
    public static class LauncherTool
    {
        private const string ToolbarPath = "Tools/Launcher";

        private static readonly ApplicationSettings ApplicationSettings = ScriptableSettings.GetOrFind<ApplicationSettings>();

        private static bool LastForceLauncher = ApplicationSettings.ForceLauncher;

        /// <summary>
        /// Subscribes <see cref="PollForExternalChanges"/> to the editor update loop on load.
        /// </summary>
        static LauncherTool()
        {
            EditorApplication.update += PollForExternalChanges;
        }

        /// <summary>
        /// The native main toolbar caches each element's content and only rebuilds it when
        /// <see cref="MainToolbar.Refresh"/> is called, unlike the old IMGUI toolbar that re-read the
        /// settings every frame. This runs each editor update and refreshes the toggle only when
        /// <see cref="ApplicationSettings.ForceLauncher"/> has changed from any source, so it
        /// never goes stale.
        /// </summary>
        private static void PollForExternalChanges()
        {
            if (LastForceLauncher == ApplicationSettings.ForceLauncher)
            {
                return;
            }

            LastForceLauncher = ApplicationSettings.ForceLauncher;
            MainToolbar.Refresh(ToolbarPath);
        }

        /// <summary>
        /// Registers the toolbar toggle, built from the current setting each time the toolbar rebuilds the element.
        /// </summary>
        [NotNull]
        [MainToolbarElement(ToolbarPath, defaultDockPosition = MainToolbarDockPosition.Right, defaultDockIndex = 1000)]
        private static MainToolbarElement LauncherToolbar()
        {
            bool on = ApplicationSettings.ForceLauncher;

            MainToolbarContent content = new()
            {
                text = on ? "Launcher: On" : "Launcher: Off",
                image = ToolbarStyle.Icon(ToolbarGlyph.Window, on ? ToolbarStyle.Go : ToolbarStyle.Off),
                tooltip = on
                    ? "Play Mode opens in the launcher, like a built game. Click to open in the intro instead. Quickplay ignores this."
                    : "Play Mode opens in the intro. Click to open in the launcher, like a built game. Quickplay ignores this.",
            };

            return new MainToolbarToggle(content, on, OnToggled);
        }

        /// <summary>
        /// Sets <see cref="ApplicationSettings.ForceLauncher"/> and persists the asset; the poll
        /// then picks up the change and refreshes the toggle.
        /// </summary>
        private static void OnToggled(bool value)
        {
            ApplicationSettings.ForceLauncher = value;
            EditorUtility.SetDirty(ApplicationSettings);
            AssetDatabase.SaveAssetIfDirty(ApplicationSettings);
        }
    }
}
#endif
