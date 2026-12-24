using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace SS3D.Rendering.URP
{
    /// <summary>
    /// Fullscreen pass: scene depth → R8 visibility mask (1 seen, 0 hidden) at full resolution. It runs as soon as the depth
    /// prepass is done, so the station shaders and the ambient occlusion can leave out what the composite paints black.
    /// </summary>
    public sealed class VisionMaskRenderPass : ScriptableRenderPass
    {
        static readonly int InvViewProjId = Shader.PropertyToID("_PlayerCameraInvViewProj");
        static readonly int EntityLayerId = Shader.PropertyToID("_VisionEntityLayer");
        static readonly int SightMaskId = Shader.PropertyToID("_SS3DSightMask");
        static readonly int SightMaskOnId = Shader.PropertyToID("_SS3DSightMaskOn");
        static readonly int UseRenderingLayersId = Shader.PropertyToID("_VisionUseRenderingLayers");

        readonly Material _maskMaterial;
        bool _debugToScreen;

        public VisionMaskRenderPass(Material maskMaterial)
        {
            _maskMaterial = maskMaterial;
            profilingSampler = new ProfilingSampler("Vision Mask");
            ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        public void Setup(bool debugToScreen)
        {
            _debugToScreen = debugToScreen;
            // The debug picture goes over the finished scene.
            renderPassEvent = debugToScreen ? RenderPassEvent.BeforeRenderingPostProcessing : RenderPassEvent.AfterRenderingPrePasses;
        }

        /// <summary>
        /// Whether the station shaders leave out what the mask has black. Every camera sets it for itself, off first: a
        /// preview or a picture of the map would otherwise be cut by the player's mask.
        /// </summary>
        public static void SetInUse(bool inUse) => Shader.SetGlobalFloat(SightMaskOnId, inUse ? 1f : 0f);

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (_maskMaterial == null || !VisionRenderContext.Enabled)
                return;

            UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
            UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();

            if (!resourceData.activeColorTexture.IsValid())
                return;

            Camera camera = cameraData.camera;
            // GPU projection must match the matrix used when the camera depth texture was
            // written (same as Seteron's VisionMaskEffect). Atmos's nonJittered path is for
            // plane unproject, not depth reconstruction.
            Matrix4x4 gpuProjection = GL.GetGPUProjectionMatrix(camera.projectionMatrix, false);
            Matrix4x4 viewProjection = gpuProjection * camera.worldToCameraMatrix;
            _maskMaterial.SetMatrix(InvViewProjId, viewProjection.inverse);

            // Written by the depth-normals prepass the Decal feature's rendering layers turn on; without it,
            // culling alone keeps people whole (D9 fallback).
            TextureHandle renderingLayers = resourceData.renderingLayersTexture;
            bool useRenderingLayers = renderingLayers.IsValid();
            _maskMaterial.SetInteger(EntityLayerId, (int)VisionRenderingLayers.Entity);
            _maskMaterial.SetFloat(UseRenderingLayersId, useRenderingLayers ? 1f : 0f);

            TextureDesc colorDesc = resourceData.activeColorTexture.GetDescriptor(renderGraph);
            TextureDesc maskDesc = new(colorDesc.width, colorDesc.height)
            {
                name = "VisionMask",
                format = GraphicsFormat.R8_UNorm,
                msaaSamples = MSAASamples.None,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                clearBuffer = true,
            };

            TextureHandle maskTexture = renderGraph.CreateTexture(maskDesc);
            frameData.GetOrCreate<VisionMaskData>().Mask = maskTexture;
            SetInUse(!_debugToScreen);

            RenderGraphUtils.BlitMaterialParameters blitParams = new(
                resourceData.activeColorTexture,
                maskTexture,
                _maskMaterial,
                0);

            using (var builder = renderGraph.AddBlitPass(blitParams, passName: "Vision Mask", returnBuilder: true))
            {
                builder.SetGlobalTextureAfterPass(maskTexture, SightMaskId);
                builder.UseTexture(resourceData.cameraDepthTexture, AccessFlags.Read);
                if (useRenderingLayers)
                    builder.UseTexture(renderingLayers, AccessFlags.Read);
            }

            if (_debugToScreen)
            {
                RenderGraphUtils.BlitMaterialParameters debugParams = new(
                    maskTexture,
                    resourceData.activeColorTexture,
                    Blitter.GetBlitMaterial(TextureDimension.Tex2D),
                    0);
                renderGraph.AddBlitPass(debugParams, passName: "Vision Mask Debug");
            }
        }
    }
}
