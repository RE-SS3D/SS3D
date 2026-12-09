using UnityEngine;

namespace SS3D.Systems.Atmospherics.Canisters
{
    /// <summary>A puncture in a canister's casing, in the canister's local space. Gas jets out along the normal.</summary>
    public struct CanisterHole
    {
        public Vector3 LocalPoint;
        public Vector3 LocalNormal;
    }
}
