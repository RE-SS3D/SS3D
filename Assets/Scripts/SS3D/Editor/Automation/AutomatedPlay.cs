using System;
using UnityEditor;

namespace SS3D.Editor.Automation
{
    /// <summary>
    /// Marks the rounds that pilots play as automated (<c>SS3D.Application.AutomatedRun</c>, which this assembly can't see):
    /// no paid calls to the station AI's service and no spoken announcements.
    /// </summary>
    [InitializeOnLoad]
    public static class AutomatedPlay
    {
        private const string Variable = "SS3D_AUTOMATED_RUN";

        // Also after a test run that was cancelled, or the developer's next round would have no AI.
        static AutomatedPlay() => EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredEditMode) Environment.SetEnvironmentVariable(Variable, null);
        };

        /// <summary>For this Play Mode; call it right before entering.</summary>
        public static void Mark() => Environment.SetEnvironmentVariable(Variable, "1");
    }
}
