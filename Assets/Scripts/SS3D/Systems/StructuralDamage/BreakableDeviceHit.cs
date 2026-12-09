using UnityEngine;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>One hit that wore a <see cref="BreakableDevice"/>'s casing down, as it landed.</summary>
    public readonly struct BreakableDeviceHit
    {
        /// <summary>Force left after the casing's resistance.</summary>
        public readonly float LandedForce;
        public readonly StructuralDamageSource Source;
        public readonly StructuralDamageKind Kind;

        /// <summary>World point the hit struck; zero when the caller had none (a blast).</summary>
        public readonly Vector3 Point;

        /// <summary>World surface normal at <see cref="Point"/>; zero when the caller had none.</summary>
        public readonly Vector3 Normal;

        public BreakableDeviceHit(float landedForce, StructuralDamageSource source, StructuralDamageKind kind, Vector3 point,
            Vector3 normal)
        {
            LandedForce = landedForce;
            Source = source;
            Kind = kind;
            Point = point;
            Normal = normal;
        }

        public bool HasPoint => Normal.sqrMagnitude > 0.0001f;
    }
}
