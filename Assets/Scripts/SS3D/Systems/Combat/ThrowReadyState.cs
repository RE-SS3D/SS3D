using System;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// What a body in throw mode is ready for, as the server and the other clients are told: to throw what its active hand
    /// holds, or with that hand empty to catch (<see cref="ThrownCatch"/>).
    /// </summary>
    public struct ThrowReadyState : IEquatable<ThrowReadyState>
    {
        /// <summary>Throw mode on and a throwable item in hand.</summary>
        public bool Active;
        /// <summary>The throw it readies (<see cref="ThrowAnimation"/>).</summary>
        public byte Variant;
        /// <summary>How far the cursor is, 0 to 255 of the item's range: the further, the further it winds back.</summary>
        public byte Reach;
        /// <summary>Throw mode on and nothing in hand.</summary>
        public bool Catching;

        /// <summary>An empty hand in throw mode.</summary>
        public static ThrowReadyState ToCatch => new() { Catching = true };

        public bool Equals(ThrowReadyState other) =>
            Active == other.Active && Variant == other.Variant && Reach == other.Reach && Catching == other.Catching;

        public override bool Equals(object obj) => obj is ThrowReadyState other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(Active, Variant, Reach, Catching);
    }
}
