using UnityEngine;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>One damage type's line of an SS14 damage modifier set, in SS3D structural force.</summary>
    public readonly struct StructuralDamageModifier
    {
        public static readonly StructuralDamageModifier None = new(0f, 1f);

        /// <summary>Force every hit of this type loses before it lands.</summary>
        public readonly float FlatReduction;

        /// <summary>Share of what is left that lands.</summary>
        public readonly float Coefficient;

        public StructuralDamageModifier(float flatReduction, float coefficient)
        {
            FlatReduction = flatReduction;
            Coefficient = coefficient;
        }

        /// <summary>SS14's order (<c>DamageSpecifier.ApplyModifierSet</c>): the flat reduction, then the coefficient.</summary>
        public float Apply(float force) => Mathf.Max(0f, force - FlatReduction) * Coefficient;
    }

    /// <summary>
    /// A structure's resistance to weapon hits: an SS14 damage modifier set, one modifier per
    /// <see cref="StructuralDamageKind"/>. Sets live on <see cref="StructuralIntegrityRules"/>.
    /// </summary>
    public readonly struct StructuralResistance
    {
        public static readonly StructuralResistance None = new(StructuralDamageModifier.None, StructuralDamageModifier.None,
            StructuralDamageModifier.None, StructuralDamageModifier.None);

        public readonly StructuralDamageModifier Blunt;
        public readonly StructuralDamageModifier Slash;
        public readonly StructuralDamageModifier Piercing;
        public readonly StructuralDamageModifier Heat;

        public StructuralResistance(StructuralDamageModifier blunt, StructuralDamageModifier slash,
            StructuralDamageModifier piercing, StructuralDamageModifier heat)
        {
            Blunt = blunt;
            Slash = slash;
            Piercing = piercing;
            Heat = heat;
        }

        public StructuralDamageModifier For(StructuralDamageKind kind)
        {
            switch (kind)
            {
                case StructuralDamageKind.Slash:
                    return Slash;
                case StructuralDamageKind.Piercing:
                    return Piercing;
                case StructuralDamageKind.Heat:
                    return Heat;
                default:
                    return Blunt;
            }
        }

        public float Apply(float force, StructuralDamageKind kind) => For(kind).Apply(force);
    }
}
