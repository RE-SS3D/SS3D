using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace SS3D.Rendering.URP
{
    /// <summary>
    /// Draws every fire. Flame particles (<see cref="FlameParticleStyle"/>) add their heat to a half-size buffer, and
    /// <c>FlamePaint.shader</c> colours the total over the scene, so flames that touch melt into one body. Costs nothing while no flame system exists.
    /// </summary>
    public sealed class FlameRendererFeature : ScriptableRendererFeature
    {
        [SerializeField] private Shader _paintShader;

        // Texels a side, as NOISE_CELLS in FlameVolume.shader.
        private const int NoiseCells = 32;
        private static readonly int NoiseId = Shader.PropertyToID("_SS3DFlameNoise");

        private Material _paintMaterial;
        private Texture3D _noise;
        private FlamePass _pass;
        private bool _reported;

        public override void Create()
        {
            if (_paintShader == null)
                _paintShader = Shader.Find("SS3D/FlamePaint");
            if (_paintShader != null && _paintMaterial == null)
                _paintMaterial = CoreUtils.CreateEngineMaterial(_paintShader);

            if (_noise == null)
                _noise = MakeNoise();

            // The gas passes' event, and listed after them in the renderer: their glow washed the colours out and their
            // heat shimmer smeared the edges. Still before the vision composite, so unseen fire stays black.
            _pass = new FlamePass(_paintMaterial) { renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing };
            _pass.ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            // Not for the Editor's previews or a reflection probe.
            if (!FlameSource.Any || renderingData.cameraData.cameraType is not (CameraType.Game or CameraType.SceneView))
                return;

            if (_paintMaterial == null)
            {
                if (!_reported)
                    Debug.LogError("Fire can't be drawn: the renderer's flame feature has no paint shader (SS3D/FlamePaint).", this);

                _reported = true;
                return;
            }

            Shader.SetGlobalTexture(NoiseId, _noise);
            renderer.EnqueuePass(_pass);
        }

        // Null the field: a renderer rebuild disposes this shared feature and then calls Create() in the same frame,
        // and in Play Mode CoreUtils.Destroy is deferred (see AtmosRendererFeature).
        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(_paintMaterial);
            _paintMaterial = null;
            CoreUtils.Destroy(_noise);
            _noise = null;
        }

        private static Texture3D MakeNoise()
        {
            byte[] texels = new byte[NoiseCells * NoiseCells * NoiseCells * 4];
            new System.Random(1).NextBytes(texels);
            Texture3D noise = new(NoiseCells, NoiseCells, NoiseCells, TextureFormat.RGBA32, false)
            {
                name = "Flame noise", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear,
            };
            noise.SetPixelData(texels, 0);
            noise.Apply(false, true);
            return noise;
        }

        private sealed class FlamePass : ScriptableRenderPass
        {
            private static readonly ShaderTagId HeatPass = new("SS3DFlame");

            private readonly Material _paint;

            public FlamePass(Material paint)
            {
                _paint = paint;
                profilingSampler = new ProfilingSampler("SS3D Flames");
            }

            private sealed class HeatData
            {
                public RendererListHandle Flames;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                UniversalResourceData resources = frameData.Get<UniversalResourceData>();
                TextureHandle depth = resources.cameraDepthTexture;
                if (_paint == null || resources.isActiveTargetBackBuffer || !resources.activeColorTexture.IsValid() || !depth.IsValid())
                    return;

                TextureDesc desc = renderGraph.GetTextureDesc(resources.activeColorTexture);
                desc.width = Mathf.Max(1, desc.width / 2);
                desc.height = Mathf.Max(1, desc.height / 2);
                desc.format = GraphicsFormat.R16_SFloat;
                desc.msaaSamples = MSAASamples.None;
                desc.bindTextureMS = false;
                desc.filterMode = FilterMode.Bilinear;
                desc.wrapMode = TextureWrapMode.Clamp;
                desc.clearBuffer = true;
                desc.clearColor = Color.clear;
                desc.name = "_SS3DFlameHeat";
                TextureHandle heat = renderGraph.CreateTexture(desc);

                using (IRasterRenderGraphBuilder builder = renderGraph.AddRasterRenderPass("SS3D Flame Heat", out HeatData data, profilingSampler))
                {
                    DrawingSettings drawing = RenderingUtils.CreateDrawingSettings(HeatPass, frameData.Get<UniversalRenderingData>(),
                        frameData.Get<UniversalCameraData>(), frameData.Get<UniversalLightData>(), SortingCriteria.None);
                    FilteringSettings filtering = new(RenderQueueRange.transparent);
                    data.Flames = renderGraph.CreateRendererList(new RendererListParams(
                        frameData.Get<UniversalRenderingData>().cullResults, drawing, filtering));
                    builder.UseRendererList(data.Flames);
                    builder.UseTexture(depth);
                    builder.SetRenderAttachment(heat, 0);
                    builder.SetRenderFunc(static (HeatData pass, RasterGraphContext context) => context.cmd.DrawRendererList(pass.Flames));
                }

                renderGraph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(heat, resources.activeColorTexture, _paint, 0),
                    "SS3D Flame Paint");
            }
        }
    }
}
