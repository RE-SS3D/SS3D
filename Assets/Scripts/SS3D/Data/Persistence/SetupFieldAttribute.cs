using System;

namespace SS3D.Data.Persistence
{
    /// <summary>
    /// Shows a setup field in the map editor's Settings panel (<see cref="IEditableSetup"/>): a toggle for a bool, a
    /// number for an int or float, kept within <see cref="Min"/> and <see cref="Max"/>, or a choice of
    /// <see cref="Choices"/>' names for a numeric field holding one of that enum's values. UI only: what a template saves is
    /// still the whole setup object.
    /// </summary>
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class SetupFieldAttribute : Attribute
    {
        public SetupFieldAttribute(string label) => Label = label;

        public string Label { get; }

        public float Min { get; set; } = float.MinValue;

        public float Max { get; set; } = float.MaxValue;

        /// <summary>What the panel's − and + add; 1 by default.</summary>
        public float Step { get; set; } = 1f;

        /// <summary>Shown after the number, such as "kPa".</summary>
        public string Unit { get; set; } = string.Empty;

        /// <summary>An enum whose values the field holds; the panel offers its names.</summary>
        public Type Choices { get; set; }
    }
}
