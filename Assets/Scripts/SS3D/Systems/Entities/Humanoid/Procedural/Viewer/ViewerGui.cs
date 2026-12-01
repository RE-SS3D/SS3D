using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>The panel's shared IMGUI pieces.</summary>
    internal static class ViewerGui
    {
        internal static void Section(string title)
        {
            GUILayout.Space(4f);
            GUILayout.Label(title, GUI.skin.box, GUILayout.ExpandWidth(true));
        }

        internal static GUIStyle SmallLabel()
        {
            return new GUIStyle(GUI.skin.label) { fontSize = 10, wordWrap = true };
        }
    }
}
