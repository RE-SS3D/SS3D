#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace SS3D.Rendering.URP
{
    /// <summary>
    /// Dual Kawase pyramid blur of the camera color target. Much stronger than URP Gaussian DoF,
    /// used so the world softens heavily behind diegetic machine UI overlays.
    /// </summary>
    public sealed class UiBackdropBlurRenderPass : ScriptableRenderPass
    {
        static readonly int BlitTextureId = Shader.PropertyToID("_BlitTexture");
        static readonly int BlitTexelSizeId = Shader.PropertyToID("_BlitTexture_TexelSize");
        static readonly int BlurOffsetId = Shader.PropertyToID("_BlurOffset");
        static readonly int BlackoutIntensityId = Shader.PropertyToID("_BlackoutIntensity");
        static readonly int EdgeIntensityId = Shader.PropertyToID("_EdgeIntensity");
        static readonly MaterialPropertyBlock PropertyBlock = new();

        const int MaxIterations = 4;
        const int UpPass = 1;
        const int EdgePass = 3;

        /// <summary>How far down the edges' blur goes: fixed, or the picture would jump as its strength moves.</summary>
        const int EdgeIterations = 3;

        readonly Material _material;

        public UiBackdropBlurRenderPass(Material material)
        {
            _material = material;
            renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
            profilingSampler = new ProfilingSampler("UI Backdrop Blur");
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            float intensity = UiBackdropBlurContext.Intensity;
            float blackout = Mathf.Clamp01(UiBackdropBlurContext.BlackoutIntensity);
            float edges = EdgeBlurVolume.Current;
            if (_material == null || (intensity < 0.001f && blackout < 0.001f && edges < 0.001f))
            {
                return;
            }

            UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
            TextureHandle activeColor = resourceData.activeColorTexture;
            if (!activeColor.IsValid())
            {
                return;
            }

            if (intensity >= 0.001f)
            {
                // intensity 1 ≈ soft modal focus (3 half-res steps), not a milky wash.
                int iterations = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(2f, 3.5f, intensity)), 2, MaxIterations);
                RecordBlur(renderGraph, activeColor, iterations, Mathf.Lerp(0.75f, 1.5f, intensity), UpPass, 0f);
            }

            if (edges >= 0.001f)
            {
                RecordBlur(renderGraph, activeColor, EdgeIterations, Mathf.Lerp(0.5f, 1.5f, edges), EdgePass, edges);
            }

            if (blackout >= 0.001f)
            {
                using var builder = renderGraph.AddRasterRenderPass<BlackoutPassData>(
                    "Health Blackout", out BlackoutPassData data, profilingSampler);
                data.Material = _material;
                data.Intensity = blackout;
                // Alpha blending needs the world color loaded; UI renders after this camera pass.
                builder.SetRenderAttachment(activeColor, 0, AccessFlags.ReadWrite);
                builder.SetRenderFunc(static (BlackoutPassData pass, RasterGraphContext context) =>
                {
                    PropertyBlock.Clear();
                    PropertyBlock.SetFloat(BlackoutIntensityId, pass.Intensity);
                    context.cmd.DrawProcedural(Matrix4x4.identity, pass.Material, 2,
                        MeshTopology.Triangles, 3, 1, PropertyBlock);
                });
            }
        }

        /// <summary>Blurs the picture and lays it back with <paramref name="finalPass"/>: over all of it, or over its edges by <paramref name="edges"/>.</summary>
        void RecordBlur(RenderGraph renderGraph, TextureHandle activeColor, int iterations, float offset, int finalPass, float edges)
        {
            TextureDesc sourceDesc = activeColor.GetDescriptor(renderGraph);
            TextureHandle[] pyramid = new TextureHandle[iterations];

            TextureHandle current = activeColor;
            for (int i = 0; i < iterations; i++)
            {
                TextureDesc downDesc = sourceDesc;
                downDesc.name = $"UiBackdropBlurDown{i}";
                downDesc.width = Mathf.Max(1, sourceDesc.width >> (i + 1));
                downDesc.height = Mathf.Max(1, sourceDesc.height >> (i + 1));
                downDesc.depthBufferBits = 0;
                downDesc.msaaSamples = MSAASamples.None;
                downDesc.clearBuffer = false;
                pyramid[i] = renderGraph.CreateTexture(downDesc);
                RecordKawaseBlit(renderGraph, current, pyramid[i], passIndex: 0, offset, 0f, $"UI Backdrop Down {i}");
                current = pyramid[i];
            }

            for (int i = iterations - 2; i >= 0; i--)
            {
                RecordKawaseBlit(renderGraph, current, pyramid[i], UpPass, offset, 0f, $"UI Backdrop Up {i}");
                current = pyramid[i];
            }

            RecordKawaseBlit(renderGraph, current, activeColor, finalPass, offset, edges, "UI Backdrop Final");
        }

        void RecordKawaseBlit(
            RenderGraph renderGraph,
            TextureHandle source,
            TextureHandle destination,
            int passIndex,
            float offset,
            float edges,
            string passName)
        {
            using var builder = renderGraph.AddRasterRenderPass<PassData>(
                passName,
                out PassData passData,
                profilingSampler);

            passData.Material = _material;
            passData.Source = source;
            passData.PassIndex = passIndex;
            passData.Offset = offset;
            passData.Edges = edges;

            builder.UseTexture(source, AccessFlags.Read);
            // The edges blend over the picture, so it has to be loaded.
            builder.SetRenderAttachment(destination, 0, passIndex == EdgePass ? AccessFlags.ReadWrite : AccessFlags.Write);

            builder.SetRenderFunc(static (PassData data, RasterGraphContext context) =>
            {
                PropertyBlock.Clear();
                RTHandle sourceHandle = data.Source;
                if (sourceHandle != null)
                {
                    PropertyBlock.SetTexture(BlitTextureId, sourceHandle);
                    RenderTexture rt = sourceHandle.rt;
                    if (rt != null)
                    {
                        float width = rt.width;
                        float height = rt.height;
                        PropertyBlock.SetVector(
                            BlitTexelSizeId,
                            new Vector4(1f / width, 1f / height, width, height));
                    }
                }

                PropertyBlock.SetFloat(BlurOffsetId, data.Offset);
                PropertyBlock.SetFloat(EdgeIntensityId, data.Edges);
                context.cmd.DrawProcedural(
                    Matrix4x4.identity,
                    data.Material,
                    data.PassIndex,
                    MeshTopology.Triangles,
                    3,
                    1,
                    PropertyBlock);
            });
        }

        sealed class PassData
        {
            public Material Material;
            public TextureHandle Source;
            public int PassIndex;
            public float Offset;
            public float Edges;
        }

        sealed class BlackoutPassData
        {
            public Material Material;
            public float Intensity;
        }
    }
}
