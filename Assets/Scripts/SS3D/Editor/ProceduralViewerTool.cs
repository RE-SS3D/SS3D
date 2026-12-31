#if UNITY_EDITOR
using JetBrains.Annotations;
using SS3D.Systems.Entities.Humanoid.Procedural.Viewer;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Toolbars;
using UnityEngine;

namespace SS3D.Editor
{
    /// <summary>
    /// A button on the main editor toolbar that starts the Procedural Animation Viewer: it enters Play Mode in the
    /// viewer's scene, which builds the course and the bodies itself. The scene is swapped in as the play mode start
    /// scene for that one run, so the scene you have open is untouched and nothing asks to be saved. The button is a
    /// stop button while the viewer runs, and off while Play Mode is some other run.
    /// </summary>
    [InitializeOnLoad]
    public static class ProceduralViewerTool
    {
        private const string ToolbarPath = "Tools/Procedural Animation Viewer";
        private const string ViewerScenePath = "Assets/Content/Scenes/ProceduralAnimationViewer.unity";

        // Kept in session state because entering Play Mode reloads the domain.
        private const string RunningKey = "SS3D.ProceduralViewer.Running";
        private const string PreviousStartSceneKey = "SS3D.ProceduralViewer.PreviousStartScene";

        static ProceduralViewerTool()
        {
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;

            // A crash or a domain reload in the middle of a run can leave the start scene swapped.
            if (!EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EndRun();
            }
        }

        private static bool IsRunning => SessionState.GetBool(RunningKey, false);

        [NotNull]
        [MainToolbarElement(ToolbarPath, defaultDockPosition = MainToolbarDockPosition.Right, defaultDockIndex = 1005)]
        private static MainToolbarElement ViewerToolbar()
        {
            bool enabled = IsRunning || (!EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling);

            MainToolbarContent content = IsRunning
                ? new MainToolbarContent
                {
                    text = "Stop viewer",
                    image = ToolbarStyle.Icon(ToolbarGlyph.Stop, ToolbarStyle.Stop),
                    tooltip = "Stop the Procedural Animation Viewer.",
                }
                : new MainToolbarContent
                {
                    text = "Anim viewer",
                    image = ToolbarStyle.Icon(ToolbarGlyph.Figure, enabled ? ToolbarStyle.Anim : ToolbarStyle.Off),
                    tooltip = enabled
                        ? "Start the Procedural Animation Viewer: a procedural body beside its Animator twin on a test course. H opens its panel."
                        : "The viewer is off while Play Mode is running or scripts are compiling.",
                };

            return new MainToolbarButton(content, OnButtonClick) { enabled = enabled };
        }

        private static void OnButtonClick()
        {
            if (IsRunning)
            {
                // Unsaved edits: the button can be called off, which Unity's own stop button cannot.
                ProceduralAnimationViewer running = Object.FindAnyObjectByType<ProceduralAnimationViewer>();
                if (running == null || running.ConfirmStop())
                {
                    EditorApplication.isPlaying = false;
                }

                return;
            }

            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
            {
                return;
            }

            if (EditorUtility.scriptCompilationFailed)
            {
                Debug.LogWarning("Fix the compile errors before starting the Procedural Animation Viewer.");
                return;
            }

            SceneAsset viewer = AssetDatabase.LoadAssetAtPath<SceneAsset>(ViewerScenePath);

            if (viewer == null)
            {
                Debug.LogError($"The Procedural Animation Viewer scene is missing at {ViewerScenePath}.");
                return;
            }

            SessionState.SetString(PreviousStartSceneKey, AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
            SessionState.SetBool(RunningKey, true);
            EditorSceneManager.playModeStartScene = viewer;
            EditorApplication.isPlaying = true;
            MainToolbar.Refresh(ToolbarPath);
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                EndRun();
                return;
            }

            MainToolbar.Refresh(ToolbarPath);
        }

        /// <summary>Puts the start scene back after a run, then lets the button read Edit Mode again.</summary>
        private static void EndRun()
        {
            if (IsRunning)
            {
                string previous = SessionState.GetString(PreviousStartSceneKey, string.Empty);

                EditorSceneManager.playModeStartScene = string.IsNullOrEmpty(previous)
                    ? null
                    : AssetDatabase.LoadAssetAtPath<SceneAsset>(previous);
                SessionState.SetBool(RunningKey, false);
            }

            MainToolbar.Refresh(ToolbarPath);
        }
    }
}
#endif
