using UnityEngine;

namespace SS3D.Rendering.URP
{
    /// <summary>
    /// Rendering-layer bit for the station's structure: walls (windows and girders among them) and doors. Fixed light
    /// fixtures take their shadows from this layer only (their <c>UniversalAdditionalLightData</c> has custom shadow
    /// layers set to it), so people, items and furniture don't throw shadows from ceiling lights; lights that move,
    /// like flashlights, keep shadows from everything. It is the named layer <c>StructureShadows</c> (index 3 in
    /// <c>TagManager</c>): URP drops unnamed bits.
    /// </summary>
    public static class ShadowRenderingLayers
    {
        public const uint Structure = 1u << 3;

        /// <summary>ORs <see cref="Structure"/> onto every renderer under <paramref name="root"/>.</summary>
        public static void StampStructure(GameObject root)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                renderers[i].renderingLayerMask |= Structure;
            }
        }
    }
}
