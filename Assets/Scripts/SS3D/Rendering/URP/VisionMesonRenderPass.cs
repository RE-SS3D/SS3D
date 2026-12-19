using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace SS3D.Rendering.URP
{
    /// <summary>
    /// Meson vision (<c>fov.md</c> §6a): draws the walls and floors around the eye, and nothing else, into a target of
    /// their own, as an unlit scanner picture (R8 intensity with its own depth). The composite shows it wherever sight
    /// doesn't reach. Runs only while the local body wears meson goggles, so it costs nothing otherwise. The meshes come
    /// from <see cref="VisionAidsRenderContext.Meson"/>, gathered on the CPU for the tiles in reach only, so zooming out
    /// adds nothing.
    /// </summary>
    public sealed class VisionMesonRenderPass : ScriptableRenderPass
    {
        private static readonly int CenterReachId = Shader.PropertyToID("_MesonCenterReach");
        private static readonly Matrix4x4[] Chunk = new Matrix4x4[VisionDrawList.MaxInstancesPerDraw];

        private readonly Material _material;
        private VisionRendererFeature _feature;

        public VisionMesonRenderPass(Material material)
        {
            _material = material;
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
            profilingSampler = new ProfilingSampler("Vision Meson");
        }

        public void Setup(VisionRendererFeature feature) => _feature = feature;

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (_material == null || _feature == null || !VisionAidsRenderContext.MesonActive)
                return;

            UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
            UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
            if (!resourceData.activeColorTexture.IsValid() || resourceData.isActiveTargetBackBuffer)
                return;

            TextureDesc cameraDesc = resourceData.activeColorTexture.GetDescriptor(renderGraph);
            TextureDesc colorDesc = new(cameraDesc.width, cameraDesc.height)
            {
                name = "VisionMeson",
                format = GraphicsFormat.R8_UNorm,
                msaaSamples = MSAASamples.None,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };
            TextureDesc depthDesc = new(cameraDesc.width, cameraDesc.height)
            {
                name = "VisionMesonDepth",
                format = GraphicsFormat.D16_UNorm,
                msaaSamples = MSAASamples.None,
            };

            TextureHandle color = renderGraph.CreateTexture(colorDesc);
            TextureHandle depth = renderGraph.CreateTexture(depthDesc);
            _material.SetVector(CenterReachId, VisionAidsRenderContext.MesonCenterAndReach);

            using (IRasterRenderGraphBuilder builder = renderGraph.AddRasterRenderPass("Vision Meson", out PassData passData, profilingSampler))
            {
                passData.Material = _material;
                passData.List = VisionAidsRenderContext.Meson;
                passData.View = cameraData.GetViewMatrix();
                passData.Projection = GL.GetGPUProjectionMatrix(cameraData.GetProjectionMatrix(), true);

                builder.SetRenderAttachment(color, 0, AccessFlags.Write);
                builder.SetRenderAttachmentDepth(depth, AccessFlags.Write);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc((PassData data, RasterGraphContext context) => Draw(data, context.cmd));
            }

            _feature.MesonTexture = color;
        }

        private static void Draw(PassData data, RasterCommandBuffer cmd)
        {
            cmd.ClearRenderTarget(true, true, Color.clear);
            cmd.SetViewProjectionMatrices(data.View, data.Projection);
            DrawList(cmd, data.List, data.Material, null);
        }

        /// <summary>Draws every batch of <paramref name="list"/>, split into instanced draws of at most 1023.</summary>
        internal static void DrawList(RasterCommandBuffer cmd, VisionDrawList list, Material material, MaterialPropertyBlock block)
        {
            for (int b = 0; b < list.Batches.Count; b++)
            {
                VisionDrawList.Batch batch = list.Batches[b];
                block?.Clear();
                block?.SetFromSource(batch.Source);

                for (int start = 0; start < batch.Count; start += VisionDrawList.MaxInstancesPerDraw)
                {
                    int count = Mathf.Min(VisionDrawList.MaxInstancesPerDraw, batch.Count - start);
                    Matrix4x4[] matrices = batch.Matrices;
                    if (start > 0)
                    {
                        System.Array.Copy(batch.Matrices, start, Chunk, 0, count);
                        matrices = Chunk;
                    }

                    cmd.DrawMeshInstanced(batch.Mesh, batch.SubMesh, material, 0, matrices, count, block);
                }
            }
        }

        private sealed class PassData
        {
            public Material Material;
            public VisionDrawList List;
            public Matrix4x4 View;
            public Matrix4x4 Projection;
        }
    }

    internal static class VisionDrawBlockExtensions
    {
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        /// <summary>The palette a station material draws with: its main texture and colour (rendering.md, palette UVs).</summary>
        public static void SetFromSource(this MaterialPropertyBlock block, Material source)
        {
            Texture texture = source != null && source.HasProperty(MainTexId) ? source.GetTexture(MainTexId) : null;
            block.SetTexture(MainTexId, texture != null ? texture : Texture2D.whiteTexture);
            block.SetColor(ColorId, source != null && source.HasProperty(ColorId) ? source.GetColor(ColorId) : Color.white);
        }
    }
}
