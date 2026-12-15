using System;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// Marks where a reagent's string id may be resolved at runtime (analyzer rule SS3D0010, matter model Decision 60 (3)):
    /// saves, authored data read at load, console commands and the connect handshake. Everywhere else a reagent is its
    /// <c>ushort</c> registry index. Say why in <paramref name="reason"/>.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Method | AttributeTargets.Constructor
        | AttributeTargets.Property)]
    public sealed class ReagentIdBoundaryAttribute : Attribute
    {
        public ReagentIdBoundaryAttribute(string reason)
        {
            Reason = reason;
        }

        public string Reason { get; }
    }
}
