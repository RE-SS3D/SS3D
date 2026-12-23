using System.Collections.Generic;
using Coimbra;
using UnityEngine;

namespace SS3D.Systems.Entities.Character
{
    /// <summary>
    /// One body's own copies of its skin, eye and hair materials, in that character's colours. The colours are in the
    /// materials and not in property blocks because a block takes every draw of its renderer out of the SRP Batcher: with
    /// some twenty meshes to a person, a crowd of twenty spent 3.5 ms of a frame on it. The body owns the copies and
    /// destroys them with itself, so picking colours in the lobby recolours a copy and leaves none behind.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BodyTintMaterials : MonoBehaviour
    {
        // HumanHair.mat uses _Color; _BaseColor covers URP/Lit style meshes.
        private static readonly int ShaderColorId = Shader.PropertyToID("_Color");
        private static readonly int ShaderBaseColorId = Shader.PropertyToID("_BaseColor");

        // Hair, beard and eyebrows share one material asset in up to three colours, so a copy is for one use of its source.
        private readonly Dictionary<(Material Source, string Use), Material> _copies = new();
        private readonly HashSet<Material> _own = new();

        /// <summary>The tints of the body <paramref name="root"/> is, made on first use.</summary>
        public static BodyTintMaterials For(GameObject root) =>
            root.TryGetComponent(out BodyTintMaterials tints) ? tints : root.AddComponent<BodyTintMaterials>();

        /// <summary>
        /// <paramref name="material"/> in <paramref name="color"/>: this body's copy of it for <paramref name="use"/>, or
        /// the material itself, recoloured, when it already is one. A copy keeps its source's name, which skin and eye
        /// slots are found by.
        /// </summary>
        public Material Tint(Material material, string use, Color color)
        {
            if (material == null)
            {
                return null;
            }

            Material copy = material;
            if (!_own.Contains(material) && (!_copies.TryGetValue((material, use), out copy) || copy == null))
            {
                copy = new Material(material) { name = material.name };
                _copies[(material, use)] = copy;
                _own.Add(copy);
            }

            SetColor(copy, ShaderColorId, color);
            SetColor(copy, ShaderBaseColorId, color);
            return copy;
        }

        private static void SetColor(Material material, int property, Color color)
        {
            if (material.HasProperty(property))
            {
                material.SetColor(property, color);
            }
        }

        private void OnDestroy()
        {
            foreach (Material copy in _own)
            {
                copy.Dispose(true);
            }

            _own.Clear();
            _copies.Clear();
        }
    }
}
