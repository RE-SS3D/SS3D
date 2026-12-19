using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace SS3D.Rendering.URP
{
    /// <summary>
    /// The T-ray scanner (<c>fov.md</c> §6b): draws the cable, pipes and disposal under the floor near the eye, faint and
    /// in their own colours, laid flat on the floor's top so whatever stands on the floor still hides them. It draws into
    /// the camera colour before the vision composite, so what is out of sight stays black. Runs only while the local
    /// body carries a switched-on scanner. The meshes come from <see cref="VisionAidsRenderContext.TRay"/>, read from
    /// the tile map whether or not their own renderers are hidden under the floor.
    /// </summary>
    public sealed class VisionTRayRenderPass : ScriptableRenderPass
    {
        private static readonly int FloorHeightId = Shader.PropertyToID("_TRayFloorHeight");
        private static readonly MaterialPropertyBlock Block = new();

        private readonly Material _material;

        public VisionTRayRenderPass(Material material)
        {
            _material = material;
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
            profilingSampler = new ProfilingSampler("Vision T-ray");
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (_material == null || !VisionAidsRenderContext.TRayActive || VisionAidsRenderContext.TRay.InstanceCount == 0)
                return;

            UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
            UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
            if (!resourceData.activeColorTexture.IsValid() || !resourceData.activeDepthTexture.IsValid() || resourceData.isActiveTargetBackBuffer)
                return;

            _material.SetFloat(FloorHeightId, VisionAidsRenderContext.TRayFloorHeight);

            using IRasterRenderGraphBuilder builder = renderGraph.AddRasterRenderPass("Vision T-ray", out PassData passData, profilingSampler);
            passData.Material = _material;
            passData.List = VisionAidsRenderContext.TRay;
            passData.View = cameraData.GetViewMatrix();
            passData.Projection = GL.GetGPUProjectionMatrix(cameraData.GetProjectionMatrix(), true);

            builder.SetRenderAttachment(resourceData.activeColorTexture, 0, AccessFlags.ReadWrite);
            builder.SetRenderAttachmentDepth(resourceData.activeDepthTexture, AccessFlags.ReadWrite);
            builder.AllowGlobalStateModification(true);
            builder.SetRenderFunc((PassData data, RasterGraphContext context) =>
            {
                context.cmd.SetViewProjectionMatrices(data.View, data.Projection);
                VisionMesonRenderPass.DrawList(context.cmd, data.List, data.Material, Block);
            });
        }

        private sealed class PassData
        {
            public Material Material;
            public VisionDrawList List;
            public Matrix4x4 View;
            public Matrix4x4 Projection;
        }
    }
}
