#if UNITY_EDITOR
using SS3D.Application;
using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace SS3D.Editor
{
    /// <summary>
    /// Lists the Quickplay play mode's player tag in this machine's Multiplayer Play Mode tags. Unity keeps those in
    /// the git-ignored <c>ProjectSettings/VirtualProjectsConfig.json</c>, and clears the tag of a play mode scenario
    /// when it isn't listed there, which would leave Quickplay playing like Default on a fresh checkout. Unity has no
    /// public call for adding a tag, hence the reflection.
    /// </summary>
    [InitializeOnLoad]
    public static class QuickplayPlayerTag
    {
        private const string SettingsTypeName =
            "Unity.Multiplayer.PlayMode.Editor.MultiplayerPlaymode, UnityEditor.MultiplayerModule";

        private const BindingFlags AnyMember =
            BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static QuickplayPlayerTag()
        {
            // Unity's own tag list is not ready yet while InitializeOnLoad types are being constructed.
            EditorApplication.delayCall += Register;
        }

        private static void Register()
        {
            // Clones share the main project's settings and never run Quickplay.
            if (MultiplayerPlayModePlayer.IsVirtualPlayer)
            {
                return;
            }

            try
            {
                object tags = Type.GetType(SettingsTypeName, true).GetProperty("PlayerTags", AnyMember)!.GetValue(null);
                MethodInfo contains = tags.GetType().GetMethod("Contains", AnyMember)!;

                if ((bool)contains.Invoke(tags, new object[] { MultiplayerPlayModePlayer.QuickplayTag }))
                {
                    return;
                }

                MethodInfo add = tags.GetType().GetMethods(AnyMember).First(method => method.Name == "Add");

                // Add(tag, out error)
                add.Invoke(tags, new object[] { MultiplayerPlayModePlayer.QuickplayTag, null });
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"Could not register the '{MultiplayerPlayModePlayer.QuickplayTag}' player tag, so the "
                    + "Quickplay play mode may do nothing. Add it under Project Settings > Multiplayer > Playmode. "
                    + exception.Message);
            }
        }
    }
}
#endif
