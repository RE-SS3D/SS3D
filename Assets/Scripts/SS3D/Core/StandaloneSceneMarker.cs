using SS3D.Attributes;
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
        [ProcessScoped("the marker of the scene that is loaded; it goes with its scene")]
        private static StandaloneSceneMarker Loaded;

        /// <summary>
        /// The scene that is loaded is a standalone tool, so nothing of the game may start in it. Set in <c>Awake</c>, before
        /// any <c>RuntimeInitializeLoadType.AfterSceneLoad</c> method runs.
        /// </summary>
        public static bool IsLoaded => Loaded != null;

        private void Awake() => Loaded = this;

        [SessionReset(StateScope.Domain)]
        private static int ResetStatics()
        {
            Loaded = null;
            return 0;
        }
    }
}
