namespace SS3D.Rendering.URP
{
    /// <summary>
    /// Rendering-layer bits for URP DecalProjector filtering (requires Decal Renderer
    /// Feature "Use Rendering Layers"). Floor blood projectors target
    /// <see cref="ReceiveWorldDecals"/> only so they never paint characters, who stay
    /// on Default for lighting (<c>m_LightLayerMask: 1</c>).
    /// </summary>
    public static class DecalRenderingLayers
    {
        public const uint DefaultLayer = 1u << 0;
        public const uint ReceiveWorldDecals = 1u << 1;

        /// <summary>Mask for floor/world DecalProjectors.</summary>
        public const uint WorldFloorProjectorMask = ReceiveWorldDecals;

        /// <summary>Mask for body wound DecalProjectors (characters stay on Default).</summary>
        public const uint CharacterProjectorMask = DefaultLayer;

        /// <summary>
        /// On an airlock's leaf renderers (<c>DoorwayClip</c>). A bullet hole on a leaf rides it with this bit alone,
        /// so it paints only the leaves, and ends at the doorway where their discarded pixels do.
        /// </summary>
        public const uint DoorwayLeaf = 1u << 3;

        /// <summary>
        /// On the fixed things a gib sprayed (<c>GibSpatter</c>): the station shader draws the latest bursts' blood on
        /// them in world space (<c>SS3D_SPATTER_RENDERING_LAYER</c> in <c>StationBlood.hlsl</c>).
        /// </summary>
        public const uint BloodSpatter = 1u << 4;

        public static uint WithWorldDecals(uint existing) => existing | ReceiveWorldDecals;
    }
}
