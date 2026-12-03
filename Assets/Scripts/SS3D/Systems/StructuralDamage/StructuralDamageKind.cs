namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// The SS14 damage type a weapon hit carries into a structure, so each material resists it its own way
    /// (<see cref="StructuralResistance"/>). Blasts carry none: resistance never applies to them.
    /// </summary>
    public enum StructuralDamageKind : byte
    {
        Blunt = 0,
        Slash = 1,
        Piercing = 2,
        Heat = 3,
    }
}
