#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
namespace SS3D.Rendering.URP
{
    /// <summary>
    /// What the vision render passes read each frame. Written only by <c>VisionSubSystem</c>, which owns the
    /// vision state (systems/fov.md State); the rendering assembly can't reference it directly.
    /// </summary>
    public static class VisionRenderContext
    {
        /// <summary>True while the FOV mask should be drawn for the game camera.</summary>
        public static bool Enabled { get; private set; }

        /// <summary>Called by <c>VisionSubSystem</c> when its state changes.</summary>
        public static void Publish(bool enabled) => Enabled = enabled;
    }
}
