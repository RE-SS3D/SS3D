#if UNITY_EDITOR
using JetBrains.Annotations;
using SS3D.Application;
using SS3D.Data.Persistence;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Toolbars;
using UnityEngine;

namespace SS3D.Editor
{
    /// <summary>
    /// Quickplay on the left of the main editor toolbar, beside the Scene Switcher: one click enters Play Mode from Boot as a host,
    /// skips the intro and main menu, readies you up and starts the round (<c>QuickplaySubSystem</c>). The dropdown
    /// next to it picks which saved map that round is on. While it runs the button becomes Stop.
    /// <para>
    /// It replaces the Quickplay Multiplayer Play Mode scenario. The button raises
    /// <see cref="MultiplayerPlayModePlayer.QuickplaySessionKey"/> for the Play Mode it starts, which is what
    /// <see cref="MultiplayerPlayModePlayer.IsQuickplay"/> reads, and swaps Boot in as the play mode start scene for
    /// that one run, so the scene you have open is untouched. The chosen map is an <see cref="EditorPrefs"/> value
    /// (<see cref="MultiplayerPlayModePlayer.QuickplayMapKey"/>), so it outlives the editor session.
    /// </para>
    /// </summary>
    [InitializeOnLoad]
    public static class QuickplayTool
    {
        private const string ButtonPath = "Tools/Quickplay";
        private const string MapPath = "Tools/Quickplay Map";
        private const string BootScenePath = "Assets/Content/Scenes/Boot.unity";

        // The start scene to put back, kept in session state because entering Play Mode reloads the domain.
        private const string PreviousStartSceneKey = "SS3D.Quickplay.PreviousStartScene";
        private const string RestoreStartSceneKey = "SS3D.Quickplay.RestoreStartScene";

        private const string DefaultMapLabel = "Default map";
        private const int MaxMapLabelLength = 24;

        static QuickplayTool()
        {
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;

            // A crash or a domain reload in the middle of a run can leave the flag up with no Play Mode behind it.
            if (!EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EndRun();
            }
        }

        private static bool IsRunning => SessionState.GetBool(MultiplayerPlayModePlayer.QuickplaySessionKey, false);

        private static string SelectedMap => EditorPrefs.GetString(MultiplayerPlayModePlayer.QuickplayMapKey, string.Empty).Trim();

        /// <summary>
        /// The Quickplay button: a green play icon in Edit Mode, a red stop icon while its run is on, and off while Play Mode
        /// is some other run or scripts are compiling.
        /// </summary>
        [NotNull]
        [MainToolbarElement(ButtonPath, defaultDockPosition = MainToolbarDockPosition.Left, defaultDockIndex = 10)]
        private static MainToolbarElement QuickplayToolbar()
        {
            MainToolbarContent content;
            bool enabled = true;

            if (IsRunning)
            {
                content = new MainToolbarContent
                {
                    text = "Stop",
                    image = ToolbarStyle.Icon(ToolbarGlyph.Stop, ToolbarStyle.Stop),
                    tooltip = "Stop this Quickplay run.",
                };
            }
            else
            {
                string map = SelectedMap;
                string where = string.IsNullOrEmpty(map) ? "the default map" : map;

                enabled = !EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling;
                content = new MainToolbarContent
                {
                    text = "Quickplay",
                    image = ToolbarStyle.Icon(ToolbarGlyph.Play, enabled ? ToolbarStyle.Go : ToolbarStyle.Off),
                    tooltip = enabled
                        ? $"Play as a host on {where}: skips the intro, readies you up and starts the round. Pick the map in the dropdown beside it."
                        : "Quickplay is off while Play Mode is running or scripts are compiling.",
                };
            }

            return new MainToolbarButton(content, OnButtonClick) { enabled = enabled || IsRunning };
        }

        /// <summary>The map dropdown: which saved map Quickplay's round is on, coloured by who owns the map.</summary>
        [NotNull]
        [MainToolbarElement(MapPath, defaultDockPosition = MainToolbarDockPosition.Left, defaultDockIndex = 11)]
        private static MainToolbarElement MapToolbar()
        {
            string map = SelectedMap;
            MapListing? listing = Find(map);
            Color color = map.Length == 0 ? ToolbarStyle.Off : listing is { } known ? ColorOf(known.Class) : ToolbarStyle.Caution;
            string label = map.Length == 0 ? DefaultMapLabel : listing?.Label ?? map;

            if (label.Length > MaxMapLabelLength)
            {
                label = label.Substring(0, MaxMapLabelLength - 1) + "…";
            }

            string tooltip = map.Length > 0 && listing == null
                ? $"'{map}' isn't a saved map any more, so Quickplay plays the default one. Pick another."
                : "The map Quickplay's round is on. Other ways of playing keep the server's own map.";

            return new MainToolbarDropdown(
                new MainToolbarContent { text = label, image = ToolbarStyle.Icon(ToolbarGlyph.Map, color), tooltip = tooltip },
                ShowMapDropdown);
        }

        private static void OnButtonClick()
        {
            if (IsRunning)
            {
                EditorApplication.isPlaying = false;
                return;
            }

            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
            {
                return;
            }

            if (EditorUtility.scriptCompilationFailed)
            {
                Debug.LogWarning("Fix the compile errors before starting Quickplay.");
                return;
            }

            SceneAsset boot = AssetDatabase.LoadAssetAtPath<SceneAsset>(BootScenePath);

            if (boot == null)
            {
                Debug.LogError($"Quickplay needs the Boot scene at {BootScenePath}.");
                return;
            }

            SessionState.SetString(PreviousStartSceneKey, AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
            SessionState.SetBool(RestoreStartSceneKey, true);
            SessionState.SetBool(MultiplayerPlayModePlayer.QuickplaySessionKey, true);
            EditorSceneManager.playModeStartScene = boot;
            EditorApplication.isPlaying = true;
            MainToolbar.Refresh(ButtonPath);
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                EndRun();
                return;
            }

            // The button is Stop, or off, for as long as Play Mode runs.
            MainToolbar.Refresh(ButtonPath);
        }

        /// <summary>Puts the start scene back and lowers the flag, then lets the button read Edit Mode again.</summary>
        private static void EndRun()
        {
            if (SessionState.GetBool(RestoreStartSceneKey, false))
            {
                string previous = SessionState.GetString(PreviousStartSceneKey, string.Empty);

                EditorSceneManager.playModeStartScene = string.IsNullOrEmpty(previous)
                    ? null
                    : AssetDatabase.LoadAssetAtPath<SceneAsset>(previous);
                SessionState.SetBool(RestoreStartSceneKey, false);
            }

            SessionState.SetBool(MultiplayerPlayModePlayer.QuickplaySessionKey, false);
            MainToolbar.Refresh(ButtonPath);
        }

        private static void ShowMapDropdown(Rect rect)
        {
            string selected = SelectedMap;
            GenericMenu menu = new();

            menu.AddItem(new GUIContent("Default map (the official default)"), selected.Length == 0, () => SelectMap(string.Empty));

            MapClass? section = null;

            foreach (MapListing listing in ListMaps())
            {
                if (section != listing.Class)
                {
                    section = listing.Class;
                    menu.AddSeparator(string.Empty);
                    menu.AddDisabledItem(new GUIContent(SectionTitle(listing.Class)));
                }

                string name = listing.Name;

                menu.AddItem(
                    new GUIContent(listing.Label == name ? name : $"{listing.Label} ({name})"),
                    string.Equals(selected, name, System.StringComparison.OrdinalIgnoreCase),
                    () => SelectMap(name));
            }

            menu.DropDown(rect);
        }

        private static void SelectMap(string map)
        {
            EditorPrefs.SetString(MultiplayerPlayModePlayer.QuickplayMapKey, map);
            MainToolbar.Refresh(MapPath);
            MainToolbar.Refresh(ButtonPath);
        }

        private static MapListing? Find(string map)
        {
            if (map.Length == 0)
            {
                return null;
            }

            foreach (MapListing listing in ListMaps())
            {
                if (string.Equals(listing.Name, map, System.StringComparison.OrdinalIgnoreCase))
                {
                    return listing;
                }
            }

            return null;
        }

        /// <summary>
        /// The saved maps the game would list, read from the maps folder because the persistence subsystem only
        /// exists in Play Mode: official stations, then dev maps, then everyone's own.
        /// </summary>
        private static IReadOnlyList<MapListing> ListMaps()
        {
            string folder = MapFileSharing.StationTemplatesFolder;

            if (!Directory.Exists(folder))
            {
                return new List<MapListing>();
            }

            List<string> names = new();

            foreach (string file in Directory.GetFiles(folder, "*.json"))
            {
                // The official map list and the stub a release keeps for old updaters are files here, not maps.
                if (!MapManifest.IsManifest(Path.GetFileNameWithoutExtension(file)) && !MapManifest.IsPlaceholder(file))
                {
                    names.Add(Path.GetFileNameWithoutExtension(file));
                }
            }

            return MapManifest.Load().Classify(names);
        }

        private static Color ColorOf(MapClass mapClass) => mapClass switch
        {
            MapClass.Station => ToolbarStyle.Go,
            MapClass.Dev => ToolbarStyle.Caution,
            _ => ToolbarStyle.Join,
        };

        private static string SectionTitle(MapClass mapClass) => mapClass switch
        {
            MapClass.Station => "Official stations",
            MapClass.Dev => "Dev maps",
            _ => "Your maps",
        };
    }
}
#endif
