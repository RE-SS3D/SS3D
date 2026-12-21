#if UNITY_EDITOR
using JetBrains.Annotations;
using SS3D.Rendering.URP;
using SS3D.Systems.Vision;
using UnityEditor;
using UnityEditor.Toolbars;
using UnityEngine;

namespace SS3D.Editor
{
    /// <summary>
    /// The right of the main editor toolbar's looking-at-the-game tools, after the Launcher and Network Settings: two
    /// toggles and a button to the item icon baker. The toggles are kept in <see cref="EditorPrefs"/>, so they hold
    /// across Play Modes and editor restarts, and both light amber while they change the picture, so a forgotten one
    /// is hard to miss.
    /// <list type="bullet">
    /// <item><b>Ignore FOV</b>: off by default, so the game plays with its field of view and fog of war. Pressed,
    /// everything shows (<see cref="VisionSubSystem.EditorFieldOfViewOff"/>), as it does inside the map editor.</item>
    /// <item><b>Flat shading</b>: the map editor's authoring fullbright, <c>_SS3DAuthoringFullbright</c>, which shades the
    /// station toon materials from the camera instead of the scene's lights, so dark rooms are readable. It is one
    /// request on <see cref="StationLightingRequests"/> beside the map editor's and a ghost's darkness toggle, so turning it
    /// off leaves theirs on.</item>
    /// <item><b>Icon baker</b>: opens the item icon baker window.</item>
    /// </list>
    /// </summary>
    [InitializeOnLoad]
    public static class ViewToolbarTools
    {
        private const string IgnoreFovPath = "Tools/Ignore FOV";
        private const string FlatShadingPath = "Tools/Flat Shading";
        private const string IconBakerPath = "Tools/Item Icon Baker";

        // Not renamed: the preference still means "the field of view is off", which is what Ignore FOV pressed is.
        private const string IgnoreFovKey = "SS3D.Toolbar.FieldOfViewOff";
        private const string FlatShadingKey = "SS3D.Toolbar.FlatShading";

        // Flat shading's request on the fullbright switch, beside the map editor's and a ghost's (StationLightingRequests).
        private static readonly object FlatShadingHolder = new();

        // The window's own menu item: it needs no reference to the inventory editor assembly.
        private const string IconBakerMenuItem = "SS3D/Inventory/Item Icon Baker";

        // Cached: EditorPrefs reads the registry on Windows, and KeepFlatShading runs every editor update.
        private static bool IgnoreFov = EditorPrefs.GetBool(IgnoreFovKey, false);
        private static bool FlatShading = EditorPrefs.GetBool(FlatShadingKey, false);

        static ViewToolbarTools()
        {
            VisionSubSystem.EditorFieldOfViewOff = IgnoreFov;
            EditorApplication.update += KeepFlatShading;
        }

        /// <summary>The Ignore FOV toggle: released (blue eye) is the normal game; pressed (amber, slashed eye) shows everything.</summary>
        [NotNull]
        [MainToolbarElement(IgnoreFovPath, defaultDockPosition = MainToolbarDockPosition.Right, defaultDockIndex = 1002)]
        private static MainToolbarElement IgnoreFovToolbar()
        {
            bool on = IgnoreFov;

            MainToolbarContent content = new()
            {
                text = "Ignore FOV",
                image = on
                    ? ToolbarStyle.Icon(ToolbarGlyph.EyeSlashed, ToolbarStyle.Caution)
                    : ToolbarStyle.Icon(ToolbarGlyph.Eye, ToolbarStyle.Join),
                tooltip = on
                    ? "The field of view and fog of war are ignored: everything shows. Click to play with them again."
                    : "The game plays with its field of view and fog of war. Click to ignore them and show everything.",
            };

            return new MainToolbarToggle(content, on, OnIgnoreFovToggled);
        }

        /// <summary>The flat shading toggle: pressed (amber sun) shades the station by the camera, released (grey) is the real lighting.</summary>
        [NotNull]
        [MainToolbarElement(FlatShadingPath, defaultDockPosition = MainToolbarDockPosition.Right, defaultDockIndex = 1003)]
        private static MainToolbarElement FlatShadingToolbar()
        {
            bool on = FlatShading;

            MainToolbarContent content = new()
            {
                text = "Flat shading",
                image = ToolbarStyle.Icon(ToolbarGlyph.Sun, on ? ToolbarStyle.Caution : ToolbarStyle.Off),
                tooltip = on
                    ? "The station is shaded flat, like in the map editor, whatever the lights do. Click for the real lighting."
                    : "The station uses its real lighting. Click to shade it flat, like in the map editor, so dark rooms are readable.",
            };

            return new MainToolbarToggle(content, on, OnFlatShadingToggled);
        }

        /// <summary>The icon baker button: a pink camera that opens the item icon baker window.</summary>
        [NotNull]
        [MainToolbarElement(IconBakerPath, defaultDockPosition = MainToolbarDockPosition.Right, defaultDockIndex = 1004)]
        private static MainToolbarElement IconBakerToolbar()
        {
            MainToolbarContent content = new()
            {
                text = "Icon baker",
                image = ToolbarStyle.Icon(ToolbarGlyph.Camera, ToolbarStyle.Tool),
                tooltip = "Open the item icon baker, which renders the inventory icons.",
            };

            return new MainToolbarButton(content, OnIconBakerClicked);
        }

        private static void OnIconBakerClicked()
        {
            if (!EditorApplication.ExecuteMenuItem(IconBakerMenuItem))
            {
                Debug.LogWarning($"Couldn't open the item icon baker: the menu item '{IconBakerMenuItem}' is gone.");
            }
        }

        private static void OnIgnoreFovToggled(bool ignore)
        {
            IgnoreFov = ignore;
            EditorPrefs.SetBool(IgnoreFovKey, ignore);
            VisionSubSystem.EditorFieldOfViewOff = ignore;
            MainToolbar.Refresh(IgnoreFovPath);
        }

        private static void OnFlatShadingToggled(bool flat)
        {
            FlatShading = flat;
            EditorPrefs.SetBool(FlatShadingKey, flat);
            StationLightingRequests.SetFullbright(FlatShadingHolder, flat);
            MainToolbar.Refresh(FlatShadingPath);
        }

        /// <summary>
        /// While the toggle is on, keeps its request on the fullbright switch: a domain reload or entering Play Mode
        /// clears every request and the editor can start with the global unset. Off, it leaves the switch to the map
        /// editor and the ghost's darkness toggle.
        /// </summary>
        private static void KeepFlatShading()
        {
            if (FlatShading && Shader.GetGlobalFloat(StationLightingRequests.FullbrightGlobal) < 0.5f)
            {
                StationLightingRequests.SetFullbright(FlatShadingHolder, true);
            }
        }
    }
}
#endif
