using UnityEngine;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// A structure's resistance to weapon hits, after SS14's damage modifier sets: the flat reduction comes off first,
    /// then a piercing hit is scaled by <see cref="PiercingCoefficient"/> (SS14 <c>DamageSpecifier.ApplyModifierSet</c>).
    /// </summary>
    public readonly struct StructuralResistance
    {
        public static readonly StructuralResistance None = new(0f, 1f);

        /// <summary>Structural force every hit loses before it lands.</summary>
        public readonly float FlatReduction;

        /// <summary>Share of a bullet's remaining force that lands.</summary>
        public readonly float PiercingCoefficient;

        public StructuralResistance(float flatReduction, float piercingCoefficient)
        {
            FlatReduction = flatReduction;
            PiercingCoefficient = piercingCoefficient;
        }

        public float Apply(float force, bool piercing)
        {
            float landed = Mathf.Max(0f, force - FlatReduction);
            return piercing ? landed * PiercingCoefficient : landed;
        }
    }
}
