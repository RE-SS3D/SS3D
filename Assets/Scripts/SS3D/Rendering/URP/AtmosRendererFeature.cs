#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace SS3D.Rendering.URP
{
    /// <summary>
    /// URP feature that composites turf gas scattering, emission, and heat distortion over the camera color buffer.
    /// </summary>
    public sealed class AtmosRendererFeature : ScriptableRendererFeature
    {
        public enum DebugView
        {
            Off = 0,
            Mask = 1,
            Pressure = 2,
            Temperature = 3,
            Fire = 4,
            Composition = 5,
            AtlasUV = 6,
        }

        /// <summary>Classic wall height: 2.585 m * 0.8 (ClassicWallHeight).</summary>
        private const float ClassicWallTop = 2.068f;

        /// <summary>Rows in the map of light on the floor that gas lying there is lit by: 12 pixels each at 1080p.</summary>
        private const int FloorLightHeight = 90;

        private static readonly int AtmosPressureId = Shader.PropertyToID("_AtmosPressure");
        private static readonly int AtmosTemperatureId = Shader.PropertyToID("_AtmosTemperature");
        private static readonly int AtmosCompositionId = Shader.PropertyToID("_AtmosComposition");
        private static readonly int AtmosHazeId = Shader.PropertyToID("_AtmosHaze");
        private static readonly int AtmosTobaccoId = Shader.PropertyToID("_AtmosTobacco");
        private static readonly int AtmosTobaccoColorId = Shader.PropertyToID("_AtmosTobaccoColor");
        private static readonly int AtmosFireId = Shader.PropertyToID("_AtmosFire");
        private static readonly int AtmosFlowId = Shader.PropertyToID("_AtmosFlow");
        private static readonly int AtmosMaskId = Shader.PropertyToID("_AtmosMask");
        private static readonly int AtmosAtlasBoundsId = Shader.PropertyToID("_AtmosAtlasBounds");
        private static readonly int AtmosVolumeHeightId = Shader.PropertyToID("_AtmosVolumeHeight");
        private static readonly int AtmosReferencePressureId = Shader.PropertyToID("_AtmosReferencePressure");
        private static readonly int AtmosFogPressureScaleId = Shader.PropertyToID("_AtmosFogPressureScale");
        private static readonly int AtmosScatterStrengthId = Shader.PropertyToID("_AtmosScatterStrength");
        private static readonly int AtmosScatterColorId = Shader.PropertyToID("_AtmosScatterColor");
        private static readonly int AtmosSlabStepsId = Shader.PropertyToID("_AtmosSlabSteps");
        private static readonly int AtmosDebugViewId = Shader.PropertyToID("_AtmosDebugView");
        private static readonly int AtmosInvViewProjId = Shader.PropertyToID("_AtmosInvViewProj");
        private static readonly int AtmosGlowStrengthId = Shader.PropertyToID("_AtmosGlowStrength");
        private static readonly int AtmosIgnitionTemperatureId = Shader.PropertyToID("_AtmosIgnitionTemperature");
        private static readonly int AtmosDistortionStrengthId = Shader.PropertyToID("_AtmosDistortionStrength");
        private static readonly int AtmosDistortionNoiseScaleId = Shader.PropertyToID("_AtmosDistortionNoiseScale");
        private static readonly int AtmosDistortionNoiseSpeedId = Shader.PropertyToID("_AtmosDistortionNoiseSpeed");
        private static readonly int AtmosTurbulenceStrengthId = Shader.PropertyToID("_AtmosTurbulenceStrength");
        private static readonly int AtmosFlowNoiseScaleId = Shader.PropertyToID("_AtmosFlowNoiseScale");
        private static readonly int AtmosFlowSpeedId = Shader.PropertyToID("_AtmosFlowSpeed");
        private static readonly int AtmosFlowVisualGainId = Shader.PropertyToID("_AtmosFlowVisualGain");
        private static readonly int AtmosFireCoreColorId = Shader.PropertyToID("_AtmosFireCoreColor");
        private static readonly int AtmosGasScatterId = Shader.PropertyToID("_AtmosGasScatter");
        private static readonly int AtmosGasEmissionId = Shader.PropertyToID("_AtmosGasEmission");
        private static readonly int AtmosGasMiscId = Shader.PropertyToID("_AtmosGasMisc");
        private static readonly int AtmosFlickerAmountId = Shader.PropertyToID("_AtmosFlickerAmount");
        private static readonly int AtmosFlickerSpeedId = Shader.PropertyToID("_AtmosFlickerSpeed");
        private static readonly int AtmosFireHeightBoostId = Shader.PropertyToID("_AtmosFireHeightBoost");
        private static readonly int AtmosCeilingHeightId = Shader.PropertyToID("_AtmosCeilingHeight");
        private static readonly int AtmosEdgeWarpId = Shader.PropertyToID("_AtmosEdgeWarp");
        private static readonly int AtmosEdgeWarpScaleId = Shader.PropertyToID("_AtmosEdgeWarpScale");
        private static readonly int AtmosScatterAmountStartId = Shader.PropertyToID("_AtmosScatterAmountStart");
        private static readonly int AtmosScatterAmountFullId = Shader.PropertyToID("_AtmosScatterAmountFull");
        private static readonly int AtmosHotSmokeGlowId = Shader.PropertyToID("_AtmosHotSmokeGlow");
        private static readonly int AtmosGlowMaxId = Shader.PropertyToID("_AtmosGlowMax");
        private static readonly int AtmosPlayerHazeId = Shader.PropertyToID("_AtmosPlayerHaze");
        private static readonly int AtmosPlayerHazeScaleId = Shader.PropertyToID("_AtmosPlayerHazeScale");
        private static readonly int AtmosPlayerHazeSpeedId = Shader.PropertyToID("_AtmosPlayerHazeSpeed");
        private static readonly int AtmosFireRiseStrengthId = Shader.PropertyToID("_AtmosFireRiseStrength");
        private static readonly int AtmosFireDistortionBoostId = Shader.PropertyToID("_AtmosFireDistortionBoost");

        [SerializeField] private Shader _scatterShader;
        [SerializeField] private Shader _glowShader;
        [SerializeField] private Shader _distortionShader;
        [SerializeField] private bool _enabled = true;
        [SerializeField] private DebugView _debugView = DebugView.Off;
        [SerializeField] private float _scatterStrength = 1f;
        [SerializeField] private Color _scatterColor = new(0.65f, 0.7f, 0.75f, 1f);
        [SerializeField] private float _glowStrength = 1f;
        [SerializeField] private float _distortionStrength = 0.02f;
        [SerializeField] private float _distortionNoiseScale = 0.35f;
        [SerializeField] private float _distortionNoiseSpeed = 1.5f;
        [SerializeField] private float _turbulenceStrength = 0.25f;
        [SerializeField] private float _flowNoiseScale = 0.5f;
        [SerializeField] private float _flowSpeed = 1f;
        [Header("Fire visuals")]
        [SerializeField] private Color _fireCoreColor = new(1f, 0.55f, 0.15f, 1f);
        [SerializeField] [Range(0f, 0.5f)] private float _flickerAmount = 0.15f;
        [SerializeField] private float _flickerSpeed = 8f;
        [SerializeField] private float _fireHeightBoost = 0.75f;
        [SerializeField] private float _fireRiseStrength = 0.5f;
        [SerializeField] private float _fireDistortionBoost = 3f;
        [Tooltip("Roll-off ceiling for glow brightness; 0 = unbounded.")]
        [SerializeField] private float _glowMax = 3f;
        [Tooltip("How far smoke over a burn takes the fire's colour instead of its own dark tint.")]
        [SerializeField] [Range(0f, 1f)] private float _hotSmokeGlow = 0.6f;
        [Header("Player heat haze")]
        [Tooltip("Screen UV wobble over the whole view at full Scorching.")]
        [SerializeField] private float _playerHazeStrength = 0.006f;
        [Tooltip("Haze ripples across the screen height.")]
        [SerializeField] private float _playerHazeScale = 9f;
        [SerializeField] private float _playerHazeSpeed = 1.6f;
        [Header("Smoke")]
        [Tooltip("Scattering gas (CO2) starts to show at this much of it, in standard atmospheres' worth of molecules.")]
        [SerializeField] private float _scatterAmountStart = 0.15f;
        [Tooltip("Scattering gas is at full strength from this much of it.")]
        [SerializeField] private float _scatterAmountFull = 0.75f;
        [Header("Tobacco smoke")]
        [Tooltip("Moles of smoke in a tile from which it shows. Under 0.05 the pass doesn't run.")]
        [SerializeField] private float _tobaccoFromMoles = 0.06f;
        [Tooltip("Moles in a tile at which it is as thick as it gets.")]
        [SerializeField] private float _tobaccoFullMoles = 0.9f;
        [Tooltip("How thick that is: 0.2 hides about a third of the floor.")]
        [SerializeField] [Range(0f, 1f)] private float _tobaccoStrength = 0.2f;
        [Tooltip("How unevenly it hangs: 0 is an even veil, 1 is banks with clear air between them.")]
        [SerializeField] [Range(0f, 1f)] private float _tobaccoBanks = 0.6f;
        [SerializeField] private Color _tobaccoColor = new(0.66f, 0.65f, 0.63f, 1f);
        [Header("Edges")]
        [Tooltip("Gas volume top, at most. Classic (dual-grid) wall height, so gas never shows above a wall.")]
        [SerializeField] private float _ceilingHeight = ClassicWallTop;
        [Tooltip("How far, in metres, the atlas lookup wobbles to hide tile-shaped gas edges.")]
        [SerializeField] [Range(0f, 0.6f)] private float _edgeWarp = 0.3f;
        [SerializeField] private float _edgeWarpScale = 1.7f;
        [Header("Volume")]
        [SerializeField] private float _volumeHeight = 2.5f;
        [SerializeField] private float _referencePressure = 101.325f;
        [SerializeField] private float _fogPressureScale = 80f;
        [SerializeField] [Range(1, 8)] private int _slabSteps = 6;

        AtmosFullscreenPass _scatterPass;
        AtmosFullscreenPass _glowPass;
        AtmosFullscreenPass _distortionPass;
        Material _scatterMaterial;
        Material _glowMaterial;
        Material _distortionMaterial;

        // Before the vision composite (BeforeRenderingPostProcessing + 1) so hidden pixels stay black
        // (systems/fov.md Render). At AfterRenderingPostProcessing the gas drew over the FOV darkness.
        const RenderPassEvent AtmosPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;

        public override void Create()
        {
            if (_scatterShader == null)
                _scatterShader = Shader.Find("Custom/AtmosScatter");
            if (_glowShader == null)
                _glowShader = Shader.Find("Custom/AtmosGlow");
            if (_distortionShader == null)
                _distortionShader = Shader.Find("Custom/AtmosDistortion");

            if (_scatterShader != null && _scatterMaterial == null)
                _scatterMaterial = CoreUtils.CreateEngineMaterial(_scatterShader);
            if (_glowShader != null && _glowMaterial == null)
                _glowMaterial = CoreUtils.CreateEngineMaterial(_glowShader);
            if (_distortionShader != null && _distortionMaterial == null)
                _distortionMaterial = CoreUtils.CreateEngineMaterial(_distortionShader);

            _scatterPass = new AtmosFullscreenPass(_scatterMaterial, "SS3D Atmos Scatter", "SS3D Atmos Copy Scene", readsFloorLight: true)
            {
                renderPassEvent = AtmosPassEvent,
                requiresIntermediateTexture = true,
            };
            _glowPass = new AtmosFullscreenPass(_glowMaterial, "SS3D Atmos Glow", "SS3D Atmos Copy Scene Glow")
            {
                renderPassEvent = AtmosPassEvent,
                requiresIntermediateTexture = true,
            };
            _distortionPass = new AtmosFullscreenPass(
                _distortionMaterial,
                "SS3D Atmos Distortion",
                "SS3D Atmos Copy Scene Distortion")
            {
                renderPassEvent = AtmosPassEvent,
                requiresIntermediateTexture = true,
            };

            _scatterPass.ConfigureInput(ScriptableRenderPassInput.Color | ScriptableRenderPassInput.Depth);
            _glowPass.ConfigureInput(ScriptableRenderPassInput.Color | ScriptableRenderPassInput.Depth);
            _distortionPass.ConfigureInput(ScriptableRenderPassInput.Color | ScriptableRenderPassInput.Depth);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (!_enabled || AtmosRenderContext.IsRenderingSuppressed)
                return;

            if (!AtmosRenderContext.TryGetRequest(out AtmosRenderContext.Request request))
                return;

            if (renderingData.cameraData.camera != request.SourceCamera)
                return;

            if (!AtmosRenderContext.TryGetSnapshot(out AtmosRenderContext.Snapshot snapshot))
                return;

            if (snapshot.Pressure == null || snapshot.Mask == null)
                return;

            bool debugActive = _debugView != DebugView.Off;
            bool playerHaze = AtmosRenderContext.PlayerHeatHaze > 0.001f && _playerHazeStrength > 0f;
            float fogScale = _fogPressureScale / Mathf.Max(_referencePressure, 1e-3f);
            AtmosVisualPeaks peaks = snapshot.Activity == null || debugActive
                ? AtmosVisualPeaks.Unknown
                : snapshot.Activity.InView(request.SourceCamera, GasTop, _edgeWarp, _referencePressure);

            bool scatterActive = debugActive
                || ((_scatterStrength > 0f || HasCompositionScatter(snapshot)) && peaks.Scatters(_scatterAmountStart, fogScale));
            bool glowActive = !debugActive && _glowStrength > 0f && peaks.Glows
                && snapshot.Temperature != null
                && snapshot.Composition != null
                && snapshot.FireIntensity != null;
            bool distortionActive = !debugActive && ((_distortionStrength > 0f && peaks.Distorts(fogScale)) || playerHaze)
                && snapshot.Temperature != null
                && snapshot.FireIntensity != null;

            if (!scatterActive && !glowActive && !distortionActive)
                return;

            ApplySharedMaterialSettings(snapshot, renderingData.cameraData.camera);

            if (scatterActive && _scatterMaterial != null)
            {
                ApplyScatterMaterialSettings();
                _scatterPass.Setup(snapshot);
                renderer.EnqueuePass(_scatterPass);
            }

            if (glowActive && _glowMaterial != null)
            {
                ApplyGlowMaterialSettings(snapshot);
                _glowPass.Setup(snapshot);
                renderer.EnqueuePass(_glowPass);
            }

            if (distortionActive && _distortionMaterial != null)
            {
                ApplyDistortionMaterialSettings(snapshot);
                _distortionPass.Setup(snapshot);
                renderer.EnqueuePass(_distortionPass);
            }
        }

        // Null the fields: a renderer rebuild disposes this shared feature and then calls Create() in the same
        // frame, and in Play Mode CoreUtils.Destroy is deferred, so Create() would keep the doomed materials.
        protected override void Dispose(bool disposing)
        {
            _scatterPass?.DisposePass();
            _glowPass?.DisposePass();
            _distortionPass?.DisposePass();
            CoreUtils.Destroy(_scatterMaterial);
            CoreUtils.Destroy(_glowMaterial);
            CoreUtils.Destroy(_distortionMaterial);
            _scatterMaterial = null;
            _glowMaterial = null;
            _distortionMaterial = null;
        }

        void ApplySharedMaterialSettings(AtmosRenderContext.Snapshot snapshot, Camera camera)
        {
            Material[] materials = { _scatterMaterial, _glowMaterial, _distortionMaterial };
            foreach (Material material in materials)
            {
                if (material == null)
                    continue;

                material.SetTexture(AtmosPressureId, snapshot.Pressure);
                material.SetTexture(AtmosMaskId, snapshot.Mask);

                if (snapshot.Temperature != null)
                    material.SetTexture(AtmosTemperatureId, snapshot.Temperature);
                if (snapshot.Composition != null)
                    material.SetTexture(AtmosCompositionId, snapshot.Composition);
                material.SetTexture(AtmosHazeId, snapshot.Haze != null ? snapshot.Haze : Texture2D.blackTexture);
                if (snapshot.FireIntensity != null)
                    material.SetTexture(AtmosFireId, snapshot.FireIntensity);
                if (snapshot.Flow != null)
                    material.SetTexture(AtmosFlowId, snapshot.Flow);

                material.SetVector(AtmosAtlasBoundsId, snapshot.AtlasBounds);
                material.SetFloat(AtmosVolumeHeightId, _volumeHeight);
                material.SetFloat(AtmosReferencePressureId, _referencePressure);
                material.SetFloat(AtmosFogPressureScaleId, _fogPressureScale);
                material.SetInt(AtmosSlabStepsId, _slabSteps);
                material.SetFloat(AtmosTurbulenceStrengthId, _turbulenceStrength);
                material.SetFloat(AtmosFlowNoiseScaleId, _flowNoiseScale);
                material.SetFloat(AtmosFlowSpeedId, _flowSpeed);
                material.SetFloat(AtmosFlowVisualGainId, snapshot.FlowVisualGain > 0f ? snapshot.FlowVisualGain : 1f);
                material.SetColor(AtmosFireCoreColorId, _fireCoreColor);
                if (snapshot.GasScatter != null)
                    material.SetVectorArray(AtmosGasScatterId, snapshot.GasScatter);
                if (snapshot.GasEmission != null)
                    material.SetVectorArray(AtmosGasEmissionId, snapshot.GasEmission);
                if (snapshot.GasMisc != null)
                    material.SetVectorArray(AtmosGasMiscId, snapshot.GasMisc);
                material.SetFloat(AtmosFlickerAmountId, _flickerAmount);
                material.SetFloat(AtmosFlickerSpeedId, _flickerSpeed);
                material.SetFloat(AtmosFireHeightBoostId, _fireHeightBoost);
                material.SetFloat(AtmosFireRiseStrengthId, _fireRiseStrength);
                material.SetFloat(AtmosFireDistortionBoostId, _fireDistortionBoost);
                material.SetFloat(AtmosCeilingHeightId, _ceilingHeight);
                material.SetFloat(AtmosEdgeWarpId, _edgeWarp);
                material.SetFloat(AtmosEdgeWarpScaleId, _edgeWarpScale);
                material.SetFloat(AtmosScatterAmountStartId, _scatterAmountStart);
                material.SetFloat(AtmosScatterAmountFullId, Mathf.Max(_scatterAmountFull, _scatterAmountStart + 0.01f));
                material.SetFloat(AtmosHotSmokeGlowId, _hotSmokeGlow);
                material.SetFloat(AtmosGlowMaxId, _glowMax);
                material.SetFloat(AtmosIgnitionTemperatureId, snapshot.IgnitionTemperature);

                if (camera != null)
                {
                    Matrix4x4 inverseViewProjection =
                        (camera.nonJitteredProjectionMatrix * camera.worldToCameraMatrix).inverse;
                    material.SetMatrix(AtmosInvViewProjId, inverseViewProjection);
                }
            }
        }

        // The highest the shaders draw gas (AtmosComputeSlabMarch).
        float GasTop => _ceilingHeight > 0f ? _ceilingHeight : _volumeHeight * (1f + _fireHeightBoost);

        static bool HasCompositionScatter(AtmosRenderContext.Snapshot snapshot)
        {
            if (snapshot.GasScatter == null)
                return false;

            foreach (Vector4 channel in snapshot.GasScatter)
            {
                if (channel.w > 0f)
                    return true;
            }

            return false;
        }

        void ApplyScatterMaterialSettings()
        {
            _scatterMaterial.SetFloat(AtmosScatterStrengthId, _scatterStrength);
            _scatterMaterial.SetColor(AtmosScatterColorId, _scatterColor);
            float tobaccoFull = Mathf.Max(_tobaccoFullMoles, _tobaccoFromMoles + 0.01f);
            _scatterMaterial.SetVector(AtmosTobaccoId, new Vector4(_tobaccoFromMoles, tobaccoFull, _tobaccoStrength, _tobaccoBanks));
            _scatterMaterial.SetColor(AtmosTobaccoColorId, _tobaccoColor);
            _scatterMaterial.SetInt(AtmosDebugViewId, (int)_debugView);
        }

        void ApplyGlowMaterialSettings(AtmosRenderContext.Snapshot snapshot)
        {
            _glowMaterial.SetFloat(AtmosGlowStrengthId, _glowStrength);
            _glowMaterial.SetFloat(AtmosIgnitionTemperatureId, snapshot.IgnitionTemperature);
            _glowMaterial.SetInt(AtmosDebugViewId, 0);
        }

        void ApplyDistortionMaterialSettings(AtmosRenderContext.Snapshot snapshot)
        {
            _distortionMaterial.SetFloat(AtmosDistortionStrengthId, _distortionStrength);
            _distortionMaterial.SetFloat(AtmosPlayerHazeId, AtmosRenderContext.PlayerHeatHaze * _playerHazeStrength);
            _distortionMaterial.SetFloat(AtmosPlayerHazeScaleId, _playerHazeScale);
            _distortionMaterial.SetFloat(AtmosPlayerHazeSpeedId, _playerHazeSpeed);
            _distortionMaterial.SetFloat(AtmosDistortionNoiseScaleId, _distortionNoiseScale);
            _distortionMaterial.SetFloat(AtmosDistortionNoiseSpeedId, _distortionNoiseSpeed);
            _distortionMaterial.SetFloat(AtmosIgnitionTemperatureId, snapshot.IgnitionTemperature);
            _distortionMaterial.SetInt(AtmosDebugViewId, 0);
        }

        sealed class AtmosFullscreenPass : ScriptableRenderPass
        {
            static readonly int BlitTextureId = Shader.PropertyToID("_BlitTexture");
            static readonly int BlitScaleBiasId = Shader.PropertyToID("_BlitScaleBias");
            static readonly int FloorLightId = Shader.PropertyToID("_AtmosFloorLight");
            static readonly int FloorLightTexelId = Shader.PropertyToID("_AtmosFloorLightTexel");
            static readonly MaterialPropertyBlock PropertyBlock = new();

            // AtmosScatter.shader's passes after the scatter itself.
            const int FloorLightPass = 1;
            const int FloorLightBlurPass = 2;

            readonly Material _material;
            readonly string _drawPassName;
            readonly string _copyPassName;
            readonly bool _readsFloorLight;
            AtmosRenderContext.Snapshot _snapshot;

            public AtmosFullscreenPass(Material material, string drawPassName, string copyPassName, bool readsFloorLight = false)
            {
                _readsFloorLight = readsFloorLight;
                _material = material;
                _drawPassName = drawPassName;
                _copyPassName = copyPassName;
                profilingSampler = new ProfilingSampler(drawPassName);
            }

            public void Setup(AtmosRenderContext.Snapshot snapshot)
            {
                _snapshot = snapshot;
            }

            public void DisposePass()
            {
            }

            class PassData
            {
                public Material Material;
                public TextureHandle Source;
                public TextureHandle FloorLight;
                public Vector4 FloorLightTexel;
                public int Pass;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                if (_material == null || !_snapshot.Valid)
                    return;

                UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();

                if (resourceData.isActiveTargetBackBuffer)
                    return;

                TextureHandle activeColor = resourceData.activeColorTexture;
                if (!activeColor.IsValid())
                    return;

                TextureDesc tempDesc = renderGraph.GetTextureDesc(activeColor);
                tempDesc.name = "_SS3DAtmosSceneCopy";
                tempDesc.clearBuffer = false;
                TextureHandle sceneCopy = renderGraph.CreateTexture(tempDesc);

                renderGraph.AddBlitPass(
                    activeColor,
                    sceneCopy,
                    Vector2.one,
                    Vector2.zero,
                    passName: _copyPassName);

                TextureHandle floorLight = _readsFloorLight
                    ? RecordFloorLight(renderGraph, resourceData, tempDesc)
                    : TextureHandle.nullHandle;

                using (var builder = renderGraph.AddRasterRenderPass<PassData>(
                    _drawPassName, out PassData passData, profilingSampler))
                {
                    passData.Material = _material;
                    passData.Source = sceneCopy;

                    builder.UseTexture(sceneCopy, AccessFlags.Read);
                    passData.FloorLight = floorLight;
                    passData.Pass = 0;
                    if (floorLight.IsValid())
                        builder.UseTexture(floorLight, AccessFlags.Read);
                    builder.SetRenderAttachment(activeColor, 0, AccessFlags.Write);

                    builder.SetRenderFunc(static (PassData data, RasterGraphContext context) => Draw(data, context));
                }
            }

            // Two small passes: the light on the floor (RG = brightness and floor share), then its blur.
            TextureHandle RecordFloorLight(RenderGraph renderGraph, UniversalResourceData resourceData, in TextureDesc screen)
            {
                int width = Mathf.Max(1, Mathf.RoundToInt(FloorLightHeight * (float)screen.width / Mathf.Max(1, screen.height)));
                TextureDesc desc = screen;
                desc.width = width;
                desc.height = FloorLightHeight;
                desc.format = GraphicsFormat.R16G16_SFloat;
                desc.filterMode = FilterMode.Bilinear;
                desc.wrapMode = TextureWrapMode.Clamp;
                desc.name = "_SS3DAtmosFloorLight";
                TextureHandle light = renderGraph.CreateTexture(desc);
                desc.name = "_SS3DAtmosFloorLightBlurred";
                TextureHandle blurred = renderGraph.CreateTexture(desc);
                Vector4 texel = new(1f / width, 1f / FloorLightHeight, 0f, 0f);

                using (var builder = renderGraph.AddRasterRenderPass<PassData>(
                    "SS3D Atmos Floor Light", out PassData passData, profilingSampler))
                {
                    passData.Material = _material;
                    passData.Source = TextureHandle.nullHandle;
                    passData.FloorLight = TextureHandle.nullHandle;
                    passData.FloorLightTexel = texel;
                    passData.Pass = FloorLightPass;
                    if (resourceData.cameraOpaqueTexture.IsValid())
                        builder.UseTexture(resourceData.cameraOpaqueTexture, AccessFlags.Read);
                    if (resourceData.cameraDepthTexture.IsValid())
                        builder.UseTexture(resourceData.cameraDepthTexture, AccessFlags.Read);
                    builder.SetRenderAttachment(light, 0, AccessFlags.WriteAll);
                    builder.SetRenderFunc(static (PassData data, RasterGraphContext context) => Draw(data, context));
                }

                using (var builder = renderGraph.AddRasterRenderPass<PassData>(
                    "SS3D Atmos Floor Light Blur", out PassData passData, profilingSampler))
                {
                    passData.Material = _material;
                    passData.Source = light;
                    passData.FloorLight = TextureHandle.nullHandle;
                    passData.FloorLightTexel = texel;
                    passData.Pass = FloorLightBlurPass;
                    builder.UseTexture(light, AccessFlags.Read);
                    builder.SetRenderAttachment(blurred, 0, AccessFlags.WriteAll);
                    builder.SetRenderFunc(static (PassData data, RasterGraphContext context) => Draw(data, context));
                }

                return blurred;
            }

            static void Draw(PassData data, RasterGraphContext context)
            {
                PropertyBlock.Clear();
                RTHandle source = data.Source;
                if (source != null)
                    PropertyBlock.SetTexture(BlitTextureId, source);
                RTHandle floorLight = data.FloorLight;
                if (floorLight != null)
                    PropertyBlock.SetTexture(FloorLightId, floorLight);
                PropertyBlock.SetVector(FloorLightTexelId, data.FloorLightTexel);
                PropertyBlock.SetVector(BlitScaleBiasId, new Vector4(1f, 1f, 0f, 0f));
                context.cmd.DrawProcedural(
                    Matrix4x4.identity,
                    data.Material,
                    data.Pass,
                    MeshTopology.Triangles,
                    3,
                    1,
                    PropertyBlock);
            }
        }
    }
}
