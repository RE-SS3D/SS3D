using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace SS3D.Rendering.URP
{
    /// <summary>Draws the trip from the finished view and the last tripping frame, keeps the result for the next, and copies it back.</summary>
    public sealed class TripRenderPass : ScriptableRenderPass
    {
        // A trail older than this is from an earlier trip.
        private const float StaleSeconds = 0.25f;

        // Trails fade to a third in this long, whatever the frame rate.
        private const float TrailSeconds = 0.4f;

        private readonly Material _material;
        private readonly RTHandle[] _trails = new RTHandle[2];
        private int _newest;
        private float _drawnAt = float.NegativeInfinity;

        public TripRenderPass(Material material)
        {
            _material = material;
            renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
            requiresIntermediateTexture = true;
            profilingSampler = new ProfilingSampler("Trip");
        }

        public void Dispose()
        {
            _trails[0]?.Release();
            _trails[1]?.Release();
            _trails[0] = null;
            _trails[1] = null;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            UniversalResourceData resources = frameData.Get<UniversalResourceData>();
            TextureHandle view = resources.activeColorTexture;
            if (_material == null || resources.isActiveTargetBackBuffer || !view.IsValid())
            {
                return;
            }

            TextureDesc size = view.GetDescriptor(renderGraph);
            RenderTextureDescriptor wanted = new(size.width, size.height, size.colorFormat, GraphicsFormat.None);
            bool fresh = RenderingUtils.ReAllocateHandleIfNeeded(ref _trails[0], wanted, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "Trip0");
            fresh |= RenderingUtils.ReAllocateHandleIfNeeded(ref _trails[1], wanted, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "Trip1");

            float now = Time.unscaledTime;
            // Capped: before the first frame it is endless, and a shader given infinity can smear it into the trails.
            float since = Mathf.Min(now - _drawnAt, StaleSeconds * 2f);
            _drawnAt = now;
            TextureHandle before = renderGraph.ImportTexture(_trails[_newest]);
            _newest = 1 - _newest;
            TextureHandle result = renderGraph.ImportTexture(_trails[_newest]);

            using (IRasterRenderGraphBuilder builder = renderGraph.AddRasterRenderPass("Trip", out PassData data, profilingSampler))
            {
                data.Material = _material;
                data.View = view;
                data.Before = before;
                data.Trip = new Vector4(TripVolume.Current, Time.time, fresh || since > StaleSeconds ? 0f : Mathf.Exp(-since / TrailSeconds), since);
                data.Aspect = size.width / (float)size.height;
                builder.UseTexture(view);
                builder.UseTexture(before);
                builder.SetRenderAttachment(result, 0, AccessFlags.WriteAll);
                builder.SetRenderFunc(static (PassData pass, RasterGraphContext context) =>
                {
                    pass.Material.SetTexture("_TripView", pass.View);
                    pass.Material.SetTexture("_TripBefore", pass.Before);
                    pass.Material.SetVector("_Trip", pass.Trip);
                    pass.Material.SetFloat("_TripAspect", pass.Aspect);
                    context.cmd.DrawProcedural(Matrix4x4.identity, pass.Material, 0, MeshTopology.Triangles, 3);
                });
            }

            using (IRasterRenderGraphBuilder builder = renderGraph.AddRasterRenderPass("Trip Copy", out PassData data, profilingSampler))
            {
                data.Material = _material;
                data.View = result;
                builder.UseTexture(result);
                builder.SetRenderAttachment(view, 0, AccessFlags.WriteAll);
                builder.SetRenderFunc(static (PassData pass, RasterGraphContext context) =>
                    Blitter.BlitTexture(context.cmd, pass.View, new Vector4(1f, 1f, 0f, 0f), 0f, false));
            }
        }

        private sealed class PassData
        {
            public Material Material;
            public TextureHandle View;
            public TextureHandle Before;
            public Vector4 Trip;
            public float Aspect;
        }
    }
}
