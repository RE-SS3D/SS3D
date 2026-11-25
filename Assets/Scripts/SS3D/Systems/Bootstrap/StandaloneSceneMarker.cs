using UnityEngine;

namespace SS3D.Systems.Bootstrap
{
    /// <summary>
    /// Marks a scene as a standalone tool (the procedural animation viewer): entering Play Mode in it does not
    /// cold-start the game, so <see cref="SystemsBootstrap"/> creates no subsystems and loads no Intro over it.
    /// Never put it in a game scene.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StandaloneSceneMarker : MonoBehaviour
    {
    }
}
