using System.Diagnostics;
using UnityEngine;

namespace SS3D.Core.Behaviours
{
    /// <summary>What a dedicated server leaves out, for nobody looks at its screen.</summary>
    public static class DedicatedServer
    {
        /// <summary>
        /// Call from the Awake of a component that only shows something: a dedicated server build never runs it. Compiled out of
        /// every other build, a host's included.
        /// </summary>
        [Conditional("UNITY_SERVER")]
        public static void TurnOff(Behaviour presentation) => presentation.enabled = false;
    }
}
