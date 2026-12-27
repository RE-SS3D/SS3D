using SS3D.Systems.PlayerControl.Messages;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SS3D.Systems.PlayerControl
{
    /// <summary>
    /// Reads <see cref="ClientSystemReport"/> from the engine rather than from the player's saved settings, so it shows
    /// what really runs (a quality tier clamped to the levels the build has, the refresh rate the display gave).
    /// </summary>
    public static class ClientSystemProbe
    {
        public static ClientSystemReport Read()
        {
            UniversalRenderPipelineAsset urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            Camera camera = Camera.main;
            return new ClientSystemReport
            {
                Gpu = SystemInfo.graphicsDeviceName,
                VramMb = SystemInfo.graphicsMemorySize,
                GraphicsApi = SystemInfo.graphicsDeviceType.ToString(),
                Cpu = SystemInfo.processorType,
                Cores = SystemInfo.processorCount,
                RamMb = SystemInfo.systemMemorySize,
                Os = SystemInfo.operatingSystem,
                ScreenWidth = Screen.width,
                ScreenHeight = Screen.height,
                RefreshHz = (float)Screen.currentResolution.refreshRateRatio.value,
                WindowMode = Screen.fullScreenMode.ToString(),
                Quality = QualitySettings.names[QualitySettings.GetQualityLevel()],
                VSyncCount = QualitySettings.vSyncCount,
                FrameCap = UnityEngine.Application.targetFrameRate,
                RenderScale = urp != null ? urp.renderScale : 1f,
                Upscaler = urp != null && urp.renderScale < 1f ? urp.upscalingFilter.ToString() : "none",
                AntiAliasing = camera != null && camera.TryGetComponent(out UniversalAdditionalCameraData data) ? data.antialiasing.ToString() : "?",
            };
        }
    }
}
