using UnityEngine;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// Shoes and gloves are one item worn on both sides, kept in the left container. The right
    /// container only takes over once the left side is gone from the body.
    /// </summary>
    public static class PairedClothing
    {
        /// <summary>The other side of a paired cloth type, as a body part and as a container.</summary>
        public static bool TryGetOtherSide(ClothType type, out ClothType otherCloth, out ContainerType otherContainer)
        {
            (otherCloth, otherContainer) = type switch
            {
                ClothType.ShoeLeft => (ClothType.ShoeRight, ContainerType.ShoeRight),
                ClothType.ShoeRight => (ClothType.ShoeLeft, ContainerType.ShoeLeft),
                ClothType.GloveLeft => (ClothType.GloveRight, ContainerType.GloveRight),
                ClothType.GloveRight => (ClothType.GloveLeft, ContainerType.GloveLeft),
                _ => (type, ContainerType.None),
            };
            return otherContainer != ContainerType.None;
        }

        /// <summary>
        /// Ears are one slot, not a pair: an earpiece goes on the left ear and only falls back to the right one when
        /// the left ear is gone. True for <see cref="ClothType.EarRight"/>, with the left ear as <paramref name="preferred"/>.
        /// </summary>
        public static bool TryGetPreferredSide(ClothType type, out ClothType preferred)
        {
            preferred = type == ClothType.EarRight ? ClothType.EarLeft : type;
            return type == ClothType.EarRight;
        }

        /// <summary>
        /// Whether a fully intact body wearing <paramref name="cloth"/> shows it on <paramref name="part"/>: every
        /// part the item has a mesh for, except a fallback side when it also has a mesh for the preferred side.
        /// </summary>
        public static bool ShowsOnIntactBody(Cloth cloth, ClothType part, out Mesh mesh)
        {
            if (!cloth.TryGetClothMesh(part, out mesh)) return false;
            return !TryGetPreferredSide(part, out ClothType preferred) || !cloth.TryGetClothMesh(preferred, out _);
        }

        /// <summary>The left side of a right container, a pair's or the ears', or None: while the left is on the body, the right takes nothing.</summary>
        public static ContainerType FirstSideOf(ContainerType type) => type switch
        {
            ContainerType.ShoeRight => ContainerType.ShoeLeft,
            ContainerType.GloveRight => ContainerType.GloveLeft,
            ContainerType.EarRight => ContainerType.EarLeft,
            _ => ContainerType.None,
        };
    }
}
