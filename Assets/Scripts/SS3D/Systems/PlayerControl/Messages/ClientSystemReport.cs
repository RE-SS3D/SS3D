using System;
using FishNet.Broadcast;

namespace SS3D.Systems.PlayerControl.Messages
{
    /// <summary>
    /// Client → server, with the first <see cref="ClientHealthReport"/> and again whenever it changes: the machine and
    /// the display settings the game actually runs with, so a <c>ClientHealth</c> frame rate can be read against them
    /// (2026-12-06 playtest: a steady 57–60 fps could be a 60 Hz VSync cap or a slow PC, and the log could not say).
    /// </summary>
    [Serializable]
    public struct ClientSystemReport : IBroadcast
    {
        public string Gpu;
        public int VramMb;

        /// <summary>Graphics API, such as <c>Direct3D11</c> or <c>Vulkan</c>.</summary>
        public string GraphicsApi;

        public string Cpu;
        public int Cores;
        public int RamMb;
        public string Os;

        /// <summary>The game window, in pixels.</summary>
        public int ScreenWidth;

        public int ScreenHeight;

        /// <summary>The display's refresh rate.</summary>
        public float RefreshHz;

        /// <summary>Unity's <c>FullScreenMode</c>, such as <c>FullScreenWindow</c> or <c>Windowed</c>.</summary>
        public string WindowMode;

        /// <summary>The quality tier's name.</summary>
        public string Quality;

        /// <summary>0 is VSync off.</summary>
        public int VSyncCount;

        /// <summary>Unity's <c>targetFrameRate</c>: -1 is uncapped, and VSync on ignores it.</summary>
        public int FrameCap;

        /// <summary>The URP render scale: below 1 renders fewer pixels and upscales.</summary>
        public float RenderScale;
    }
}
