#if UNITY_EDITOR
using Coimbra;
using JetBrains.Annotations;
using SS3D.Networking;
using SS3D.Networking.Settings;
using System;
using UnityEditor;
using UnityEditor.Toolbars;
using UnityEngine;
using Random = UnityEngine.Random;

namespace SS3D.Editor
{
    /// <summary>
    /// A dropdown on the right side of the main editor toolbar for how this editor joins a game: its
    /// <see cref="NetworkSettings.NetworkType"/> (a colour-coded icon and name: green Host, blue Client, purple dedicated
    /// Server) and <see cref="NetworkSettings.ServerPort"/>, plus this editor's <see cref="SimulatedLag"/>, shown in
    /// amber when on. The label is kept in sync with changes made elsewhere (such as the Project Settings window) by
    /// <see cref="PollForExternalChanges"/>. The lag is kept in EditorPrefs so every Play Mode, and an MPPM virtual
    /// player started after it, joins with the same lag.
    /// </summary>
    [InitializeOnLoad]
    public static class NetworkSettingsTool
    {
        private const string ToolbarPath = "Tools/Network Settings";

        private const string LagPrefKey = "SS3D.SimulatedLagMs";

        /// <summary>The port a fresh <see cref="NetworkSettings"/> uses.</summary>
        private const ushort DefaultPort = 1151;

        private static readonly NetworkSettings NetworkSettings = ScriptableSettings.GetOrFind<NetworkSettings>();
        private static NetworkType LastNetworkType = NetworkSettings.NetworkType;
        private static ushort LastServerPort = NetworkSettings.ServerPort;
        private static string LastLag = SimulatedLag.Describe();

        /// <summary>The round trips the dropdown offers, in ms; the <c>lag</c> console command takes any value.</summary>
        private static readonly int[] LagChoices = { 50, 100, 150, 250, 400 };

        /// <summary>
        /// Subscribes <see cref="PollForExternalChanges"/> to the editor update loop on load.
        /// </summary>
        static NetworkSettingsTool()
        {
            EditorApplication.update += PollForExternalChanges;
            SimulatedLag.Set(EditorPrefs.GetInt(LagPrefKey, 0));
            LastLag = SimulatedLag.Describe();
        }

        /// <summary>
        /// The native main toolbar caches each element's content and only rebuilds it when
        /// <see cref="MainToolbar.Refresh"/> is called, unlike the old IMGUI toolbar that re-read the
        /// settings every frame. This runs each editor update and refreshes the dropdown only when
        /// <see cref="NetworkSettings.NetworkType"/> or <see cref="NetworkSettings.ServerPort"/> have
        /// changed from any source, so the label never goes stale.
        /// </summary>
        private static void PollForExternalChanges()
        {
            string lag = SimulatedLag.Describe();

            if (LastNetworkType == NetworkSettings.NetworkType && LastServerPort == NetworkSettings.ServerPort && LastLag == lag)
            {
                return;
            }

            LastNetworkType = NetworkSettings.NetworkType;
            LastServerPort = NetworkSettings.ServerPort;
            LastLag = lag;
            MainToolbar.Refresh(ToolbarPath);
        }

        /// <summary>
        /// Registers the toolbar dropdown, built from the current settings each time the toolbar rebuilds the element.
        /// </summary>
        [NotNull]
        [MainToolbarElement(ToolbarPath, defaultDockPosition = MainToolbarDockPosition.Right, defaultDockIndex = 1001)]
        private static MainToolbarElement NetworkToolbar()
        {
            return new MainToolbarDropdown(GetToolbarContent(), ShowDropdown);
        }

        /// <summary>
        /// Builds the label: the network type and port, with an icon in the type's colour. Simulated lag shows after them
        /// and turns the icon amber, so a slowed session can't be mistaken for a normal one.
        /// </summary>
        private static MainToolbarContent GetToolbarContent()
        {
            NetworkType type = NetworkSettings.NetworkType;
            Color color = SimulatedLag.IsOn ? ToolbarStyle.Caution : ColorOf(type);
            string lag = SimulatedLag.IsOn ? $" · lag {SimulatedLag.Describe()}" : string.Empty;

            return new MainToolbarContent
            {
                text = $"{NameOf(type)} · {NetworkSettings.ServerPort}{lag}",
                image = ToolbarStyle.Icon(ToolbarGlyph.Network, color),
                tooltip = $"{DescriptionOf(type)} Port {NetworkSettings.ServerPort}. Click to change how this editor plays.",
            };
        }

        /// <summary>
        /// Builds the dropdown: how to play (the active one is ticked), the port, and simulated lag.
        /// </summary>
        private static void ShowDropdown(Rect rect)
        {
            GenericMenu menu = new();

            foreach (NetworkType type in Enum.GetValues(typeof(NetworkType)))
            {
                NetworkType choice = type;

                menu.AddItem(
                    new GUIContent($"Play as/{NameOf(type)}: {DescriptionOf(type)}"),
                    NetworkSettings.NetworkType == type,
                    () => OnNetworkTypeSelected(choice));
            }

            menu.AddItem(new GUIContent($"Port/Random (now {NetworkSettings.ServerPort})"), false, OnRandomPortSelected);
            menu.AddItem(new GUIContent($"Port/Default ({DefaultPort})"), NetworkSettings.ServerPort == DefaultPort, OnDefaultPortSelected);

            // A client's extra round trip (SimulatedLag); a host or server ignores it, so in MPPM it lags the virtual players.
            menu.AddItem(new GUIContent("Simulated lag/Off"), !SimulatedLag.IsOn, () => OnLagSelected(0));

            foreach (int ms in LagChoices)
            {
                bool selected = SimulatedLag.IsOn && SimulatedLag.RoundTripMs == ms
                    && SimulatedLag.JitterMs == 0 && SimulatedLag.LossPercent == 0;

                menu.AddItem(new GUIContent($"Simulated lag/{ms} ms round trip"), selected, () => OnLagSelected(ms));
            }

            menu.DropDown(rect);
        }

        private static string NameOf(NetworkType type) => type switch
        {
            NetworkType.DedicatedServer => "Server",
            _ => type.ToString(),
        };

        private static string DescriptionOf(NetworkType type) => type switch
        {
            NetworkType.Host => "you play and serve.",
            NetworkType.Client => "you join a server that is already running.",
            NetworkType.DedicatedServer => "serves with no player of its own.",
            _ => string.Empty,
        };

        private static Color ColorOf(NetworkType type) => type switch
        {
            NetworkType.Host => ToolbarStyle.Go,
            NetworkType.Client => ToolbarStyle.Join,
            NetworkType.DedicatedServer => ToolbarStyle.Server,
            _ => ToolbarStyle.Off,
        };

        /// <summary>
        /// Assigns a random server port, then persists the change.
        /// </summary>
        private static void OnRandomPortSelected()
        {
            NetworkSettings.ServerPort = (ushort)Random.Range(1000, 10000);
            OnNetworkSettingsModified();
        }

        /// <summary>
        /// Puts the server port back to its default, then persists the change.
        /// </summary>
        private static void OnDefaultPortSelected()
        {
            NetworkSettings.ServerPort = DefaultPort;
            OnNetworkSettingsModified();
        }

        /// <summary>
        /// Sets the lag for this editor, applied at once to a running client, and saves it for the next Play Mode.
        /// </summary>
        private static void OnLagSelected(int roundTripMs)
        {
            SimulatedLag.Set(roundTripMs);
            EditorPrefs.SetInt(LagPrefKey, SimulatedLag.RoundTripMs);
        }

        /// <summary>
        /// Applies the selected network type, then persists the change.
        /// </summary>
        private static void OnNetworkTypeSelected(NetworkType type)
        {
            NetworkSettings.NetworkType = type;
            OnNetworkSettingsModified();
        }

        /// <summary>
        /// Marks the settings asset dirty and saves it; the poll then refreshes the toolbar label.
        /// </summary>
        private static void OnNetworkSettingsModified()
        {
            EditorUtility.SetDirty(NetworkSettings);
            AssetDatabase.SaveAssetIfDirty(NetworkSettings);
        }
    }
}
#endif
