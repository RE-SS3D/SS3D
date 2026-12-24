using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;

namespace SS3D.Rendering.URP
{
    /// <summary>
    /// This camera's field of view mask (<see cref="VisionMaskRenderPass"/>: 1 seen, 0 black), for the passes after it. Not in
    /// the frame data of a camera without a field of view.
    /// </summary>
    internal sealed class VisionMaskData : ContextItem
    {
        public TextureHandle Mask;

        public override void Reset() => Mask = TextureHandle.nullHandle;
    }
}
