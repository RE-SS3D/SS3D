using UnityEngine.Rendering;

namespace SS3D.Rendering.URP
{
    /// <summary>How hard the edges of the view blur, 0–1, its middle staying sharp: <see cref="UiBackdropBlurRenderPass"/> draws it.</summary>
    public sealed class EdgeBlurVolume : VolumeComponent
    {
        public ClampedFloatParameter Intensity = new(0f, 0f, 1f);

        /// <summary>What the volumes make it for the camera being drawn.</summary>
        internal static float Current => VolumeManager.instance.stack?.GetComponent<EdgeBlurVolume>() is { } edge && edge.active ? edge.Intensity.value : 0f;
    }
}
