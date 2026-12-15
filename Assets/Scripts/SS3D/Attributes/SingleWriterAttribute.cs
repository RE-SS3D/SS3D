using System;

namespace SS3D.Attributes
{
    /// <summary>
    /// State with one owner: only the declaring type and the named writer types may write it. On a field or property that is
    /// any assignment, <c>ref</c>/<c>out</c>, increment or compound assignment, and a mutating call on a SyncType or
    /// collection it holds (<c>Value</c>, <c>Add</c>, <c>Remove</c>, <c>Clear</c>, <c>Dirty</c>…); on a method, any call, so a
    /// public mutator can't launder the write. Analyzer rule SS3D0009 makes another writer a compile error
    /// (Documents/architecture/systems/analyzer-gate.md).
    /// <para>
    /// Writers are full type names, not <c>typeof</c>, so naming one adds no reference between folders.
    /// </para>
    /// </summary>
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Method, Inherited = false, AllowMultiple = false)]
    public sealed class SingleWriterAttribute : Attribute
    {
        public SingleWriterAttribute(params string[] writers)
        {
            Writers = writers;
        }

        /// <summary>Full names of the types that may write, besides the declaring type.</summary>
        public string[] Writers { get; }
    }
}
