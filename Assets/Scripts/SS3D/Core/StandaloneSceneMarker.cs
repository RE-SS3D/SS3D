using UnityEngine;

namespace SS3D.Core
{
    /// <summary>
    /// Marks a scene as a standalone tool (the procedural animation viewer): entering Play Mode in it starts nothing of the
    /// game. <c>SystemsBootstrap</c> creates no subsystems and loads no Intro over it, and every host that builds itself after
    /// the scene loads asks <see cref="IsLoaded"/> first (<c>StandaloneSceneHostTests</c> checks that they do).
    /// Never put it in a game scene.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StandaloneSceneMarker : MonoBehaviour
    {
        /// <summary>
        /// The scene that is loaded is a standalone tool, so nothing of the game may start in it. Looks through the scene: for the
        /// one question each host asks when it starts, not for every frame.
        /// </summary>
        public static bool IsLoaded => FindAnyObjectByType<StandaloneSceneMarker>() != null;
    }
}
