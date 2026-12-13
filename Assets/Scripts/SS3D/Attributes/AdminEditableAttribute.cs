using System;

namespace SS3D.Attributes
{
    /// <summary>
    /// Lets an Administrator change this field from the admin inspector's All fields tab
    /// (Documents/architecture/2026-12_admin-inspector.md, Decision 2). Every other field shows there read-only.
    /// <see cref="Setter"/> names a server method on the same type taking one value of the field's type
    /// (a <c>SyncVar&lt;T&gt;</c>'s <c>T</c>): it runs the real logic, so an edit never leaves the thing half-changed.
    /// Supported value types: bool, int, float, an enum and string.
    /// </summary>
    [AttributeUsage(AttributeTargets.Field, Inherited = false, AllowMultiple = false)]
    public sealed class AdminEditableAttribute : Attribute
    {
        public AdminEditableAttribute(string setter)
        {
            Setter = setter;
        }

        /// <summary>The server method that applies a new value, e.g. <c>nameof(ServerSetWelded)</c>.</summary>
        public string Setter { get; }

        /// <summary>Lowest value a number may be set to.</summary>
        public float Min { get; set; } = float.MinValue;

        /// <summary>Highest value a number may be set to.</summary>
        public float Max { get; set; } = float.MaxValue;
    }
}
