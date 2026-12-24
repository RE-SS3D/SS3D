using UnityEngine;

namespace SS3D.Systems.Tile.Connections
{
    /// <summary>What one half tile under an airlock wears. The default value wears nothing: the half stays open.</summary>
    public readonly struct AirlockHalfLook
    {
        public AirlockHalfLook(Material material, Vector2? flatUv = null)
        {
            Material = material;
            FlatUv = flatUv;
        }

        public Material Material { get; }

        /// <summary>The one atlas point that colours the whole half (<see cref="FloorEdgeSwatch"/>); null keeps the half mesh's own UVs.</summary>
        public Vector2? FlatUv { get; }

        public bool IsOpen => Material == null;
    }
}
