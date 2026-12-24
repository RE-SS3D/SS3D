#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace SS3D.Rendering.URP
{
    /// <summary>
    /// Softens the vision mask inward and composites it (systems/fov.md Render): a separable blur of the
    /// mask at half resolution, then the scene times mask × blur(mask) into a new colour target that
    /// becomes the camera colour. Hidden pixels stay fully black, so nothing about an unseen tile leaks.
    /// </summary>
    public sealed class VisionCompositeRenderPass : ScriptableRenderPass
    {
        /// <summary>How far the fade reaches into what is visible, as a fraction of screen height.</summary>
        const float EdgeWidth = 0.005f;

        const int HorizontalPass = 0;
        const int VerticalPass = 1;
        const int CompositePass = 2;
        const int CompositeMesonPass = 3;

        static readonly MaterialPropertyBlock PropertyBlock = new();
        static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        static readonly int MaskTexId = Shader.PropertyToID("_VisionMaskTex");
        static readonly int BlurTexId = Shader.PropertyToID("_VisionBlurTex");
        static readonly int BlurStepId = Shader.PropertyToID("_VisionBlurStep");
        static readonly int MesonTexId = Shader.PropertyToID("_VisionMesonTex");

        readonly Material _material;
        VisionRendererFeature _feature;

        public VisionCompositeRenderPass(Material material)
        {
            _material = material;
            renderPassEvent = (RenderPassEvent)((int)RenderPassEvent.BeforeRenderingPostProcessing + 1);
            profilingSampler = new ProfilingSampler("Vision Composite");
        }

        public void Setup(VisionRendererFeature feature)
        {
            _feature = feature;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (_material == null || _feature == null || !VisionRenderContext.Enabled)
                return;

            UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
            if (!resourceData.activeColorTexture.IsValid() || !frameData.Contains<VisionMaskData>() || resourceData.isActiveTargetBackBuffer)
                return;

            TextureDesc colorDesc = resourceData.activeColorTexture.GetDescriptor(renderGraph);
            TextureDesc halfDesc = new(Mathf.Max(1, colorDesc.width / 2), Mathf.Max(1, colorDesc.height / 2))
            {
                format = GraphicsFormat.R8_UNorm,
                msaaSamples = MSAASamples.None,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };

            halfDesc.name = "VisionBlurH";
            TextureHandle blurH = renderGraph.CreateTexture(halfDesc);
            halfDesc.name = "VisionBlur";
            TextureHandle blur = renderGraph.CreateTexture(halfDesc);

            TextureDesc outputDesc = colorDesc;
            outputDesc.name = "VisionComposite";
            outputDesc.depthBufferBits = DepthBits.None;
            outputDesc.msaaSamples = MSAASamples.None;
            TextureHandle output = renderGraph.CreateTexture(outputDesc);

            // Eight steps span the edge width; the horizontal step is scaled so both run the same screen distance.
            float stepY = EdgeWidth / 8f;
            float stepX = stepY * colorDesc.height / Mathf.Max(1, colorDesc.width);
            Vector4 step = new(stepX, stepY, 0f, 0f);

            TextureHandle mask = frameData.Get<VisionMaskData>().Mask;
            TextureHandle meson = _feature.MesonTexture;
            AddPass(renderGraph, "Vision Blur Horizontal", HorizontalPass, blurH, step, TextureHandle.nullHandle, mask, TextureHandle.nullHandle, TextureHandle.nullHandle);
            AddPass(renderGraph, "Vision Blur Vertical", VerticalPass, blur, step, TextureHandle.nullHandle, TextureHandle.nullHandle, blurH, TextureHandle.nullHandle);
            // fov.md §6a: with meson goggles on, what sight doesn't reach shows the scanner picture instead of black.
            AddPass(renderGraph, "Vision Composite", meson.IsValid() ? CompositeMesonPass : CompositePass, output, step,
                resourceData.activeColorTexture, mask, blur, meson);

            resourceData.cameraColor = output;
        }

        void AddPass(RenderGraph renderGraph, string name, int pass, TextureHandle target, Vector4 step,
            TextureHandle color, TextureHandle mask, TextureHandle blur, TextureHandle meson)
        {
            using IRasterRenderGraphBuilder builder = renderGraph.AddRasterRenderPass(name, out PassData passData, profilingSampler);
            passData.Material = _material;
            passData.Pass = pass;
            passData.Step = step;
            passData.Color = color;
            passData.Mask = mask;
            passData.Blur = blur;
            passData.Meson = meson;

            if (color.IsValid())
                builder.UseTexture(color, AccessFlags.Read);
            if (mask.IsValid())
                builder.UseTexture(mask, AccessFlags.Read);
            if (blur.IsValid())
                builder.UseTexture(blur, AccessFlags.Read);
            if (meson.IsValid())
                builder.UseTexture(meson, AccessFlags.Read);

            builder.SetRenderAttachment(target, 0, AccessFlags.Write);

            builder.SetRenderFunc((PassData data, RasterGraphContext context) =>
            {
                PropertyBlock.Clear();
                if (data.Color.IsValid())
                    PropertyBlock.SetTexture(MainTexId, data.Color);
                if (data.Mask.IsValid())
                    PropertyBlock.SetTexture(MaskTexId, data.Mask);
                if (data.Blur.IsValid())
                    PropertyBlock.SetTexture(BlurTexId, data.Blur);
                if (data.Meson.IsValid())
                    PropertyBlock.SetTexture(MesonTexId, data.Meson);
                PropertyBlock.SetVector(BlurStepId, data.Step);

                context.cmd.DrawProcedural(Matrix4x4.identity, data.Material, data.Pass, MeshTopology.Triangles, 3, 1, PropertyBlock);
            });
        }

        sealed class PassData
        {
            public Material Material;
            public int Pass;
            public Vector4 Step;
            public TextureHandle Color;
            public TextureHandle Mask;
            public TextureHandle Blur;
            public TextureHandle Meson;
        }
    }
}
