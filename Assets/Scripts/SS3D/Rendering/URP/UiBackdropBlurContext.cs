#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
namespace SS3D.Rendering.URP
{
    /// <summary>
    /// Dual Kawase fullscreen blur strength (0..1) for diegetic UI focus.
    /// Driven by <c>ScreenEffectsSubSystem.SetUiBackdropBlur</c>.
    /// </summary>
    public static class UiBackdropBlurContext
    {
        public static float Intensity { get; set; }

        /// <summary>World-only unconsciousness veil, composited before overlay UI.</summary>
        public static float BlackoutIntensity { get; set; }
    }
}
