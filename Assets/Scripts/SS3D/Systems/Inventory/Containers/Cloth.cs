using System;
using Coimbra;
using SS3D.Logging;
using SS3D.Systems.Entities.Character;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// Worn body-mesh map for cloth-slot Items. Pair with <see cref="ClothingItemPresentation"/>
    /// for the folded world/hand child; <see cref="ClothesDisplayer"/> applies these meshes to
    /// <see cref="ClothedBodyPart"/> while the Item is hidden in a worn slot.
    /// </summary>
    public class Cloth : MonoBehaviour
    {
        [System.Serializable]
        public struct BodyMeshOverride
        {
            public string RendererName;
            public Mesh BodyMesh;
            public Mesh CoveredMesh;
        }

        /// <summary>Body renderers hidden by a full-coverage hardsuit (torso, limbs, hands and underwear).</summary>
        public static readonly string[] HardsuitBodyRenderers =
        {
            "HumanTorso", "HumanArmLeft", "HumanArmRight", "HumanLegLeft", "HumanLegRight",
            "HumanHandLeft", "HumanHandRight", "UnderwearTop", "UnderwearBottom",
        };

        /// <summary>Worn clothing slots hidden underneath a full-coverage hardsuit (jumpsuit and gloves).</summary>
        public static readonly ClothType[] HardsuitOccludedClothTypes =
        {
            ClothType.Jumpsuit, ClothType.GloveLeft, ClothType.GloveRight,
        };

        /// <summary>Worn clothing slots hidden underneath an enclosed hardsuit helmet (masks, eyewear and earwear).</summary>
        public static readonly ClothType[] HardsuitHelmetOccludedClothTypes =
        {
            ClothType.Mask, ClothType.Glasses, ClothType.EarLeft, ClothType.EarRight,
        };

        [SerializeField]
        private SerializableDictionary<ClothType, Mesh> _clothMeshes;

        [SerializeField]
        private Material[] _wornMaterials;

        [SerializeField]
        private string[] _occludedBodyRenderers;

        [Tooltip("Other worn clothing slots hidden while this garment is equipped (e.g. a hardsuit hiding gloves and jumpsuits, or a hardsuit helmet hiding masks and eyewear).")]
        [SerializeField]
        private ClothType[] _occludedClothTypes;

        [Tooltip("Hide spawned facial hair and eyebrows while worn (for full-face helmets and enclosed headgear).")]
        [SerializeField]
        private bool _hidesFacialStyle;

        [Tooltip("Hide who the wearer is while worn, without hiding their beard (a gas mask, a welding helmet). Headgear that hides facial hair always does.")]
        [SerializeField]
        private bool _hidesFace;

        [Tooltip("Leave the head hair visible while worn (a welding helmet sits in front of it). Off, anything worn on the head hides the hair.")]
        [SerializeField]
        private bool _showsHair;

        [SerializeField]
        private BodyMeshOverride[] _bodyMeshOverrides;

        /// <summary>Partial coverage keeps exposed skin (such as ankles) instead of hiding a whole limb.</summary>
        public BodyMeshOverride[] BodyMeshOverrides => _bodyMeshOverrides;

        /// <summary>Opaque equipment can conceal underlying body/clothing surfaces to prevent clipping.</summary>
        public string[] OccludedBodyRenderers => _occludedBodyRenderers;

        /// <summary>Whether it covers the legs (a full suit), as a coat doesn't.</summary>
        public bool CoversLegs => _occludedBodyRenderers != null && Array.IndexOf(_occludedBodyRenderers, "HumanLegLeft") >= 0;

        /// <summary>Other worn clothing slots concealed underneath this garment to prevent clipping.</summary>
        public ClothType[] OccludedClothTypes => _occludedClothTypes;

        /// <summary>
        /// Anything worn on the head (hats, helmets, hoods) hides the head hair, which would poke through it, unless the
        /// item sets <c>_showsHair</c> (the welding helmet).
        /// </summary>
        public bool HidesHair => !_showsHair && TryGetClothMesh(ClothType.Head, out _);

        /// <summary>Whether wearing this garment hides facial hair and eyebrows (e.g. enclosed helmets).</summary>
        public bool HidesFacialStyle => _hidesFacialStyle;

        /// <summary>Whether nobody can tell who wears this by their face (examine.md §5), as with /tg/'s <c>HIDEFACE</c>.</summary>
        public bool HidesFace => _hidesFace || _hidesFacialStyle;

        /// <summary>
        /// Whether wearing this item hides <paramref name="renderer"/>: a body renderer it names, an underlying
        /// worn clothing slot in <see cref="OccludedClothTypes"/>, the head hair when <see cref="HidesHair"/>,
        /// or facial hair and eyebrows when <see cref="HidesFacialStyle"/>.
        /// </summary>
        public bool Occludes(Renderer renderer)
        {
            if (renderer == null) return false;
            if (_occludedBodyRenderers != null && Array.IndexOf(_occludedBodyRenderers, renderer.name) >= 0) return true;
            if (_occludedClothTypes != null && _occludedClothTypes.Length > 0
                && renderer.TryGetComponent(out ClothedBodyPart part)
                && !TryGetClothMesh(part.Type, out _)
                && Array.IndexOf(_occludedClothTypes, part.Type) >= 0)
            {
                return true;
            }

            if (HidesHair && HumanoidStyleApplier.IsHeadHair(renderer.transform)) return true;
            return _hidesFacialStyle && HumanoidStyleApplier.IsFacialStyle(renderer.transform);
        }

        /// <summary>Optional per-item materials; empty preserves the body's palette material.</summary>
        public Material[] WornMaterials => _wornMaterials;

        /// <summary>
        /// Get the mesh associated to a cloth type.
        /// </summary>
        /// <param name="clothType">type of cloth for which mesh is required</param>
        /// <returns>Mesh of the required cloth type</returns>
        public Mesh GetClothMesh(ClothType clothType)
        {
            if (_clothMeshes.TryGetValue(clothType, out Mesh mesh))
            {
                return mesh;
            }

            Log.Error(this, "Cloth Mesh not found");

            return null;
        }

        /// <summary>The mesh this item shows on <paramref name="clothType"/>, if it covers that body part.</summary>
        public bool TryGetClothMesh(ClothType clothType, out Mesh mesh)
        {
            mesh = null;
            return _clothMeshes != null && _clothMeshes.TryGetValue(clothType, out mesh) && mesh != null;
        }
    }
}
