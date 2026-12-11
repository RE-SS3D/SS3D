using System.Globalization;
using System.Threading;
using UnityEngine;

namespace SS3D.Core
{
    /// <summary>
    /// Runs the game and the editor in the invariant culture, whatever the machine's locale. SS3D is English-only, and
    /// without this a comma-decimal Windows locale shows "88,4 kPa", reads the console's "12.5" as 125 and fails every
    /// test that compares a formatted number.
    /// </summary>
    public static class InvariantCultureBootstrap
    {
        /// <summary>Sets the invariant culture on this thread and as the default for every thread started later.</summary>
        public static void Apply()
        {
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
            CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;
            Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
            Thread.CurrentThread.CurrentUICulture = CultureInfo.InvariantCulture;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ApplyInPlayer() => Apply();

#if UNITY_EDITOR
        /// <summary>After each domain reload, so EditMode tests and editor tools format like the player.</summary>
        [UnityEditor.InitializeOnLoadMethod]
        private static void ApplyInEditor() => Apply();
#endif
    }
}
