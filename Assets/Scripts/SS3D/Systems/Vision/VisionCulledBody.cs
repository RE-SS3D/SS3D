using SS3D.Core;
using UnityEngine;

namespace SS3D.Systems.Vision
{
    /// <summary>
    /// Marks a moving body that isn't an <c>Entity</c> (a space carp) to be hidden out of sight like a person: whole or
    /// nothing, through <see cref="RendererHiding"/> (fov.md). Put it on the body's root; the culler tests it every frame.
    /// </summary>
    public sealed class VisionCulledBody : MonoBehaviour
    {
        private void OnEnable() => SceneRegistry<VisionCulledBody>.Register(this);

        private void OnDisable() => SceneRegistry<VisionCulledBody>.Unregister(this);
    }
}
