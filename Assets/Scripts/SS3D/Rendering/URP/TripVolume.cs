using UnityEngine.Rendering;

namespace SS3D.Rendering.URP
{
    /// <summary>How hard the view trips, 0–1: <c>ScreenEffectsSubSystem</c> sets it on its volume, <see cref="TripRendererFeature"/> draws it.</summary>
    public sealed class TripVolume : VolumeComponent
    {
        public ClampedFloatParameter Intensity = new(0f, 0f, 1f);

        /// <summary>What the volumes make it for the camera being drawn.</summary>
        internal static float Current => VolumeManager.instance.stack?.GetComponent<TripVolume>() is { } trip && trip.active ? trip.Intensity.value : 0f;
    }
}
