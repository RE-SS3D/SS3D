using System;
using Coimbra;

namespace SS3D.Application
{
    /// <summary>
    /// Whether nobody plays this round: a PlayMode test, an editor pilot or a test script does. Such a run hosts on the
    /// developer's own settings, so what costs money or disturbs them (the station AI's service, spoken announcements)
    /// checks this first.
    /// </summary>
    public static class AutomatedRun
    {
        /// <summary>Set, to anything, in the process's environment while a test or pilot plays.</summary>
        public const string Variable = "SS3D_AUTOMATED_RUN";

        public static bool IsActive => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(Variable))
            || !string.IsNullOrEmpty(ScriptableSettings.GetOrFind<ApplicationSettings>()?.ActiveTestScriptPath);
    }
}
