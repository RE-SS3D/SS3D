using System;

namespace SS3D.Attributes
{
    /// <summary>
    /// A type that holds matter: cell air, the floor's store, a container, a body's mixes, a pipe network, a canister, a tank
    /// (2026-12_matter-model.md Decision 81). Analyzer rule SS3D0011 lets none of its non-private members change its matter or
    /// hand out a writable view of it unless the member carries <see cref="SingleWriterAttribute"/>, and lets a
    /// <see cref="MatterStateAttribute"/> type be held only in such a type.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
    public sealed class MatterReservoirAttribute : Attribute
    {
    }

    /// <summary>
    /// A value that is matter (a mix of reagents, a floor tile's liquid, a tank's gas): analyzer rule SS3D0011 lets a field of
    /// it, or of a collection of it, be declared only in a <see cref="MatterReservoirAttribute"/> type, another matter-state
    /// type, the ledger or a job struct.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
    public sealed class MatterStateAttribute : Attribute
    {
    }

    /// <summary>
    /// A field that holds a copy of matter for a view (a client's picture of a floor, a print's strength) or scratch, never
    /// put back into the world as such: SS3D0011 lets it sit outside a reservoir. On a reservoir's method: it refreshes a
    /// copy (a synced list's working mirror) and changes no matter. The reason is stated.
    /// </summary>
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Method, Inherited = false)]
    public sealed class MatterCopyAttribute : Attribute
    {
        public MatterCopyAttribute(string reason)
        {
            Reason = reason;
        }

        public string Reason { get; }
    }
}
