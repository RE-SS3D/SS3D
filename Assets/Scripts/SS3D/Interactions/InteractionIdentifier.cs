using System;

namespace SS3D.Interactions
{
    /// <summary>
    /// Stable wire identifier for an interaction on a target: its <see cref="InteractionId"/> and which interaction target
    /// component offered it. Display names from <see cref="Interfaces.IInteraction.GetName"/> are not used on the network.
    /// </summary>
    public readonly struct InteractionIdentifier : IEquatable<InteractionIdentifier>
    {
        public const int SourceOnlyTargetIndex = -1;
        public const int SyntheticTargetIndex = -2;

        public InteractionId InteractionId { get; }
        public int TargetComponentIndex { get; }

        public InteractionIdentifier(InteractionId id, int targetComponentIndex)
        {
            InteractionId = id;
            TargetComponentIndex = targetComponentIndex;
        }

        public bool Equals(InteractionIdentifier other)
        {
            return TargetComponentIndex == other.TargetComponentIndex && InteractionId == other.InteractionId;
        }

        public override bool Equals(object obj)
        {
            return obj is InteractionIdentifier other && Equals(other);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(InteractionId, TargetComponentIndex);
        }

        public override string ToString() => $"{InteractionId}@{TargetComponentIndex}";

        public static bool operator ==(InteractionIdentifier left, InteractionIdentifier right) => left.Equals(right);

        public static bool operator !=(InteractionIdentifier left, InteractionIdentifier right) => !left.Equals(right);
    }
}
