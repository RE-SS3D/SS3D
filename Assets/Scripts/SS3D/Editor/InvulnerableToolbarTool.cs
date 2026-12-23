#if UNITY_EDITOR
using System;
using System.Reflection;
using JetBrains.Annotations;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Tile.MapEditor;
using UnityEditor;
using UnityEditor.Toolbars;

namespace SS3D.Editor
{
    /// <summary>
    /// The main toolbar's Invulnerable toggle: pressed (amber shield), your player in Play Mode takes no damage and walks
    /// over open space, though it still floats when the station's gravity is off (<see cref="EntityInvincibility"/>).
    /// It is the same flag as the map editor's Player Invincible setting and the <c>invulnerable</c> console command,
    /// and it follows them: switch either and the toggle shows it.
    /// <para>
    /// Kept in <see cref="EditorPrefs"/> like the view toggles, so it holds across Play Modes: each session's first
    /// connection gets it, released as well as pressed, so in the editor the map editor no longer turns invincibility
    /// on by itself when it opens. Test Runner jobs are left alone: their scenarios reset the flag and expect damage.
    /// </para>
    /// </summary>
    [InitializeOnLoad]
    public static class InvulnerableToolbarTool
    {
        private const string ToolbarPath = "Tools/Invulnerable";
        private const string InvulnerableKey = "SS3D.Toolbar.Invulnerable";

        // Cached: EditorPrefs reads the registry on Windows, and KeepInvulnerable runs every editor update.
        private static bool Invulnerable = EditorPrefs.GetBool(InvulnerableKey, false);

        // The client's mirror as last seen, so a change made by the map editor or the console shows on the toggle.
        private static bool LastSeen;

        // The Test Framework's internal "a job is running" (as TestRunPlayModeGuard reads it); false if it's gone.
        private static readonly Func<bool> TestRunActive = FindIsRunActive();

        static InvulnerableToolbarTool()
        {
            EditorApplication.update += KeepInvulnerable;
        }

        /// <summary>The Invulnerable toggle: released (grey shield) is the normal game; pressed (amber) protects your player.</summary>
        [NotNull]
        [MainToolbarElement(ToolbarPath, defaultDockPosition = MainToolbarDockPosition.Right, defaultDockIndex = 1006)]
        private static MainToolbarElement InvulnerableToolbar()
        {
            bool on = Invulnerable;

            MainToolbarContent content = new()
            {
                text = "Invulnerable",
                image = ToolbarStyle.Icon(ToolbarGlyph.Shield, on ? ToolbarStyle.Caution : ToolbarStyle.Off),
                tooltip = on
                    ? "Your player is invulnerable in Play Mode: no damage, and it walks over open space. It still floats " +
                      "without gravity. Same as the map editor's Player Invincible and the invulnerable command. Click to turn it off."
                    : "Your player takes damage and falls into open space as anyone does. Click to make it invulnerable in Play Mode.",
            };

            return new MainToolbarToggle(content, on, OnInvulnerableToggled);
        }

        private static void OnInvulnerableToggled(bool on)
        {
            Remember(on);
            if (EditorApplication.isPlaying && SubSystems.TryGet(out MapEditorSubSystem editor) && editor.IsClientInitialized)
            {
                editor.RequestInvincible(on);
            }
        }

        private static void Remember(bool on)
        {
            Invulnerable = on;
            EditorPrefs.SetBool(InvulnerableKey, on);
            MainToolbar.Refresh(ToolbarPath);
        }

        /// <summary>
        /// In Play Mode: hands each session's first connection the toggle's state, then follows the client's mirror, so
        /// the map editor's switch and the console command move the toggle too.
        /// </summary>
        private static void KeepInvulnerable()
        {
            if (!EditorApplication.isPlaying || TestRunActive())
            {
                LastSeen = false;
                return;
            }

            // Cleared with the mirror when the client stops, so a session's end never reads as a change.
            if (!EntityInvincibility.EditorSettingSent)
            {
                LastSeen = false;
                if (SubSystems.TryGet(out MapEditorSubSystem editor) && editor.IsClientInitialized)
                {
                    editor.RequestInvincible(Invulnerable);
                }

                return;
            }

            bool live = EntityInvincibility.LocalPlayerInvincible;
            if (live == LastSeen)
            {
                return;
            }

            LastSeen = live;
            if (live != Invulnerable)
            {
                Remember(live);
            }
        }

        private static Func<bool> FindIsRunActive()
        {
            Type api = Type.GetType("UnityEditor.TestTools.TestRunner.Api.TestRunnerApi, UnityEditor.TestRunner");
            MethodInfo method = api?.GetMethod("IsRunActive", BindingFlags.NonPublic | BindingFlags.Static, null, Type.EmptyTypes, null);
            return method != null && method.ReturnType == typeof(bool)
                ? (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), method)
                : () => false;
        }
    }
}
#endif
