#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Coimbra;
using SS3D.UI.Shell;
using SS3D.UI.Shell.Hud;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace SS3D.Systems.Settings
{
    /// <summary>
    /// Writes <see cref="PlayerDisplaySettings"/> into the engine: window (<see cref="Screen"/>), quality tier
    /// (<see cref="QualitySettings"/>, one URP asset per tier), render scale/upscaler on the active URP asset, camera
    /// anti-aliasing and UI scale on registered screen-space panels: the player's UI Scale times the screen size's (HUD
    /// settings' screen sizes, followed every frame). In the editor it restores every asset it touched
    /// when play stops, because runtime writes to assets persist there.
    /// </summary>
    internal sealed class PlayerDisplayApplier
    {
        private readonly HashSet<PanelSettings> _panels = new();
        private PlayerAntiAliasing _antiAliasing = PlayerAntiAliasing.Smaa;
        private float _uiScale = 1f;
        private float _screenFactor = 1f;
        private Transform _owner;
        private Volume _noBloom;
#if UNITY_EDITOR
        private readonly Dictionary<UniversalRenderPipelineAsset, (float Scale, UpscalingFilterSelection Filter)> _assetOriginals = new();
        private readonly Dictionary<PanelSettings, float> _panelOriginals = new();
        private int _editorQualityLevel = -1;
#endif

        private static bool? _stpResourcesInBuild;

        /// <summary>
        /// STP needs SM5 compute and its compute shaders in the build. A build strips those shaders when no URP asset
        /// selects STP, and STP then throws every frame and the camera draws nothing; treat that as unsupported so the
        /// plan falls back to FSR 1.
        /// </summary>
        public static bool StpSupported => STP.IsSupported() && StpResourcesInBuild;

        /// <summary>
        /// Whether <c>STP.RuntimeResources</c> (internal to core RP) is registered in GraphicsSettings. Assumes yes if
        /// the lookup itself is missing, so an API rename cannot switch STP off; StpResourcesTests catches that.
        /// </summary>
        internal static bool StpResourcesInBuild => _stpResourcesInBuild ??= ProbeStpResources();

        internal static bool? ProbeStpResourcesOrNull()
        {
            Type resources = typeof(STP).GetNestedType("RuntimeResources", BindingFlags.NonPublic | BindingFlags.Public);
            MethodInfo get = typeof(GraphicsSettings).GetMethods(BindingFlags.Public | BindingFlags.Static)
                .FirstOrDefault(m => m.Name == nameof(GraphicsSettings.GetRenderPipelineSettings)
                    && m.IsGenericMethodDefinition && m.GetParameters().Length == 0);
            if (resources == null || get == null) return null;
            try
            {
                return get.MakeGenericMethod(resources).Invoke(null, null) != null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static bool ProbeStpResources() => ProbeStpResourcesOrNull() ?? true;

        public static Vector2Int Native => new(Display.main.systemWidth, Display.main.systemHeight);

        public static Vector2Int[] ResolutionChoices()
        {
            Vector2Int[] choices = PlayerResolutions.Choices(Screen.resolutions.Select(r => new Vector2Int(r.width, r.height)));
            return choices.Length > 0 ? choices : new[] { Native };
        }

        public static Vector2Int CurrentResolution(PlayerDisplaySettings display) =>
            PlayerResolutions.Resolve(display.ResolutionWidth, display.ResolutionHeight, ResolutionChoices(), Native);

        /// <param name="owner">Holds the objects this makes, so they live as long as the settings do.</param>
        public void Enable(Transform owner)
        {
            _owner = owner;
            RenderPipelineManager.beginCameraRendering += HandleBeginCameraRendering;
        }

        public void Disable()
        {
            RenderPipelineManager.beginCameraRendering -= HandleBeginCameraRendering;
            ApplyBloom(true);
#if UNITY_EDITOR
            foreach (KeyValuePair<UniversalRenderPipelineAsset, (float Scale, UpscalingFilterSelection Filter)> pair in _assetOriginals)
            {
                if (pair.Key == null) continue;
                pair.Key.renderScale = pair.Value.Scale;
                pair.Key.upscalingFilter = pair.Value.Filter;
            }
            foreach (KeyValuePair<PanelSettings, float> pair in _panelOriginals)
                if (pair.Key != null) pair.Key.scale = pair.Value;
            UiReferenceScale.ScreenFactor = 1f;
            if (_editorQualityLevel >= 0) QualitySettings.SetQualityLevel(_editorQualityLevel, false);
#endif
        }

        /// <summary>
        /// The launch apply. Unity reopens a windowed game at the size it was last closed at, dragged sizes included, so
        /// a window that is already windowed is left alone: the saved resolution would snap it back (to native by default).
        /// </summary>
        public void ApplyAtBoot(PlayerDisplaySettings display)
        {
            bool keepWindow = display.WindowMode == PlayerWindowMode.Windowed && Screen.fullScreenMode == FullScreenMode.Windowed;
            if (!keepWindow) ApplyWindow(display);
            ApplyRendering(display);
        }

        public void ApplyAll(PlayerDisplaySettings display)
        {
            ApplyWindow(display);
            ApplyRendering(display);
        }

        private void ApplyRendering(PlayerDisplaySettings display)
        {
            ApplyQuality(display);
            ApplyUiScale(display.UiScale);
            RefreshScreenScale();
        }

        public void ApplyWindow(PlayerDisplaySettings display)
        {
#if UNITY_EDITOR
            // The Game view owns its size in the editor; Screen.SetResolution would only resize a build window.
            _ = display;
#else
            // Borderless always covers the desktop at native size. A smaller borderless swapchain is stretched
            // to the screen, but on Linux/X11 the pointer still reports desktop pixels, so every UI (map editor,
            // diegetic screens) clicked with a growing offset. Lower-res rendering is render scale's job.
            Vector2Int size = display.WindowMode == PlayerWindowMode.Borderless ? Native : CurrentResolution(display);
            FullScreenMode mode = display.WindowMode switch
            {
                PlayerWindowMode.Fullscreen => FullScreenMode.ExclusiveFullScreen,
                PlayerWindowMode.Windowed => FullScreenMode.Windowed,
                _ => FullScreenMode.FullScreenWindow,
            };
            RefreshRate refresh = Screen.resolutions.Where(r => r.width == size.x && r.height == size.y)
                .Select(r => r.refreshRateRatio).OrderByDescending(r => r.value).FirstOrDefault();
            Screen.SetResolution(size.x, size.y, mode, refresh);
#endif
        }

        /// <summary>The Display defaults on this computer; see <see cref="PlayerDisplayPlan.FirstLaunch"/>.</summary>
        public static PlayerDisplaySettings MachineDefaults() =>
            PlayerDisplayPlan.FirstLaunch(SystemInfo.graphicsDeviceName, SystemInfo.graphicsMemorySize);

        /// <summary>See <see cref="PlayerDisplayPlan.IsWeakCard"/>.</summary>
        public static bool IsWeakCard => PlayerDisplayPlan.IsWeakCard(SystemInfo.graphicsDeviceName, SystemInfo.graphicsMemorySize);

        /// <summary>Tier, then frame pacing (each level carries its own vSyncCount), then the URP asset fields.</summary>
        public void ApplyQuality(PlayerDisplaySettings display)
        {
            int level = Mathf.Clamp((int)display.Quality, 0, QualitySettings.count - 1);
#if UNITY_EDITOR
            if (_editorQualityLevel < 0) _editorQualityLevel = QualitySettings.GetQualityLevel();
#endif
            if (QualitySettings.GetQualityLevel() != level) QualitySettings.SetQualityLevel(level, true);

            ApplyPacing(display);

            RenderPlan plan = PlayerDisplayPlan.Resolve(display, StpSupported);
            _antiAliasing = plan.AntiAliasing;
            ApplyBloom(PlayerDisplayPlan.HasBloom(display.Quality));
            if (GraphicsSettings.currentRenderPipeline is not UniversalRenderPipelineAsset asset) return;
#if UNITY_EDITOR
            if (!_assetOriginals.ContainsKey(asset)) _assetOriginals[asset] = (asset.renderScale, asset.upscalingFilter);
#endif
            asset.renderScale = plan.RenderScale;
            asset.upscalingFilter = plan.Upscaler switch
            {
                PlayerUpscaler.Stp => UpscalingFilterSelection.STP,
                PlayerUpscaler.Fsr1 => UpscalingFilterSelection.FSR,
                PlayerUpscaler.Bilinear => UpscalingFilterSelection.Linear,
                _ => UpscalingFilterSelection.Auto,
            };
        }

        public void ApplyPacing(PlayerDisplaySettings display)
        {
            FramePacing pacing = PlayerDisplayPlan.Pace(display.VSync, display.FrameCap);
            QualitySettings.vSyncCount = pacing.VSyncCount;
            UnityEngine.Application.targetFrameRate = pacing.TargetFrameRate;
        }

        /// <summary>
        /// Without bloom, a global volume above every other one holds it at zero, so the lobby's and the round's profiles stay
        /// as they are and URP skips the pass.
        /// </summary>
        private void ApplyBloom(bool on)
        {
            if (on == (_noBloom == null)) return;
            if (on)
            {
                UnityEngine.Object.Destroy(_noBloom.profile);
                _noBloom.gameObject.Dispose(true);
                _noBloom = null;
                return;
            }

            GameObject host = new("No Bloom Volume");
            host.transform.SetParent(_owner, false);
            _noBloom = host.AddComponent<Volume>();
            _noBloom.priority = 1000f;
            _noBloom.profile.Add<Bloom>().intensity.Override(0f);
        }

        public void RegisterPanel(PanelSettings panel)
        {
            if (panel == null || !_panels.Add(panel)) return;
#if UNITY_EDITOR
            _panelOriginals[panel] = panel.scale;
#endif
            panel.scale = _uiScale * _screenFactor;
        }

        public void ApplyUiScale(float scale)
        {
            _uiScale = scale;
            ApplyPanelScales();
        }

        /// <summary>
        /// Follows the screen's height (a resized window, a new resolution, an edited screen-size row): once a frame, and
        /// the panels are rescaled only when the factor changes.
        /// </summary>
        public void RefreshScreenScale()
        {
            float factor = HudSettings.Current.ScreenScaleFor(Screen.height);
            if (Mathf.Abs(factor - _screenFactor) < 0.0001f) return;
            _screenFactor = factor;
            ApplyPanelScales();
        }

        private void ApplyPanelScales()
        {
            // Set before the panels, so a surface that fits the screen by itself reads the player's scale alone.
            UiReferenceScale.ScreenFactor = _screenFactor;
            float scale = _uiScale * _screenFactor;
            foreach (PanelSettings panel in _panels)
                if (panel != null) panel.scale = scale;
        }

        /// <summary>Player-view cameras only: render-texture cameras (preview booth, icon generator) keep their own AA.</summary>
        private void HandleBeginCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if (camera.cameraType != CameraType.Game || camera.targetTexture != null) return;
            if (!camera.TryGetComponent(out UniversalAdditionalCameraData data)) return;
            AntialiasingMode mode = _antiAliasing switch
            {
                PlayerAntiAliasing.Fxaa => AntialiasingMode.FastApproximateAntialiasing,
                PlayerAntiAliasing.Smaa => AntialiasingMode.SubpixelMorphologicalAntiAliasing,
                PlayerAntiAliasing.Taa => AntialiasingMode.TemporalAntiAliasing,
                _ => AntialiasingMode.None,
            };
            if (data.antialiasing != mode) data.antialiasing = mode;
        }
    }
}
