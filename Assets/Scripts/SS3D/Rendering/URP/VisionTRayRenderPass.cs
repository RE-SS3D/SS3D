using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace SS3D.Rendering.URP
{
    /// <summary>
    /// The T-ray scanner (<c>fov.md</c> §6b): draws the cable, pipes and disposal under the floor near the eye in their own
    /// colours and real shape, as an x-ray through the floor; against the camera depth, whatever stands deeper in front
    /// (a wall, a crate) still hides them, and they fade out round the eye. It draws into
    /// the camera colour before the vision composite, so what is out of sight stays black. Runs only while the local
    /// body carries a switched-on scanner. The meshes come from <see cref="VisionAidsRenderContext.TRay"/>, read from
    /// the tile map whether or not their own renderers are hidden under the floor.
    /// </summary>
    public sealed class VisionTRayRenderPass : ScriptableRenderPass
    {
        private static readonly int CenterReachId = Shader.PropertyToID("_TRayCenterReach");
        private static readonly MaterialPropertyBlock Block = new();

        private readonly Material _material;

        public VisionTRayRenderPass(Material material)
        {
            _material = material;
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
            profilingSampler = new ProfilingSampler("Vision T-ray");
            ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (_material == null || !VisionAidsRenderContext.TRayActive || VisionAidsRenderContext.TRay.InstanceCount == 0)
                return;

            UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
            if (!resourceData.activeColorTexture.IsValid() || !resourceData.cameraDepthTexture.IsValid() || resourceData.isActiveTargetBackBuffer)
                return;

            _material.SetVector(CenterReachId, VisionAidsRenderContext.TRayCenterAndReach);

            using IRasterRenderGraphBuilder builder = renderGraph.AddRasterRenderPass("Vision T-ray", out PassData passData, profilingSampler);
            passData.Material = _material;
            passData.List = VisionAidsRenderContext.TRay;

            builder.SetRenderAttachment(resourceData.activeColorTexture, 0, AccessFlags.ReadWrite);
            builder.UseTexture(resourceData.cameraDepthTexture, AccessFlags.Read);
            builder.SetRenderFunc((PassData data, RasterGraphContext context) =>
            {
                VisionMesonRenderPass.DrawList(context.cmd, data.List, data.Material, Block);
            });
        }

        private sealed class PassData
        {
            public Material Material;
            public VisionDrawList List;
        }
    }
}
