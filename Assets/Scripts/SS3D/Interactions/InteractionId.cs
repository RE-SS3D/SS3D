using System;

namespace SS3D.Interactions
{
    /// <summary>
    /// What an interaction is, on the wire and in dispatch: its type, plus a variant key when one type stands for several
    /// interactions (an assembly step per rule, a store per container). It comes from the type, so a new interaction needs
    /// no name and can't share one by accident (contributor-scale debt I7). Display text is <see cref="Interfaces.IInteraction.GetName"/>.
    /// </summary>
    public readonly struct InteractionId : IEquatable<InteractionId>
    {
        private const uint FnvOffset = 2166136261;
        private const uint FnvPrime = 16777619;

        /// <summary>FNV-1a of the type's full name and the variant: what the RPCs send. Zero is no interaction.</summary>
        public uint Value { get; }

        /// <summary>For logs and tests: the variant when there is one, else the type's name.</summary>
        public string Name { get; }

        private InteractionId(uint value, string name)
        {
            Value = value;
            Name = name;
        }

        public bool IsNone => Value == 0;

        public static InteractionId Of(Type type) => Of(type, null);

        public static InteractionId Of<T>() => Of(typeof(T), null);

        public static InteractionId Of<T>(string variant) => Of(typeof(T), variant);

        /// <summary>
        /// The id of <paramref name="type"/>'s interaction <paramref name="variant"/>. Variants only need to differ within
        /// their type; the type is part of the value.
        /// </summary>
        public static InteractionId Of(Type type, string variant)
        {
            uint hash = Hash(FnvOffset, type.FullName);
            if (!string.IsNullOrEmpty(variant))
            {
                hash = Hash(Hash(hash, "/"), variant);
            }

            return new InteractionId(hash == 0 ? 1 : hash, string.IsNullOrEmpty(variant) ? type.Name : variant);
        }

        /// <summary>An id read off the wire; <see cref="Name"/> is unknown until it is matched to an interaction.</summary>
        public static InteractionId FromWire(uint value) => new(value, null);

        private static uint Hash(uint hash, string text)
        {
            foreach (char c in text)
            {
                hash = (hash ^ c) * FnvPrime;
            }

            return hash;
        }

        public bool Equals(InteractionId other) => Value == other.Value;

        public override bool Equals(object obj) => obj is InteractionId other && Equals(other);

        public override int GetHashCode() => (int)Value;

        public override string ToString() => Name ?? "#" + Value.ToString("x8");

        public static bool operator ==(InteractionId left, InteractionId right) => left.Equals(right);

        public static bool operator !=(InteractionId left, InteractionId right) => !left.Equals(right);
    }
}
