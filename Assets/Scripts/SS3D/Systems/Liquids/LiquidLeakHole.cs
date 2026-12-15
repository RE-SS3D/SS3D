using System;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// A puncture on a liquid container's casing, in its local space, replicated via <c>SyncList</c> so every
    /// client (including late joiners) renders the continuous liquid stream from the exact impact point.
    /// </summary>
    public struct LiquidLeakHole : IEquatable<LiquidLeakHole>
    {
        public Vector3 LocalPoint;
        public Vector3 LocalNormal;

        public bool Equals(LiquidLeakHole other) => LocalPoint.Equals(other.LocalPoint) && LocalNormal.Equals(other.LocalNormal);

        public override bool Equals(object obj) => obj is LiquidLeakHole other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(LocalPoint, LocalNormal);
    }
}
