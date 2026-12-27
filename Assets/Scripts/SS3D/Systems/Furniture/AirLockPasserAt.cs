using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Server: one <see cref="IAirLockPasser"/> and where it is this physics step, read once by
    /// <see cref="AirLockProximityService"/>, not again by each door.
    /// </summary>
    internal readonly struct AirLockPasserAt
    {
        public AirLockPasserAt(IAirLockPasser passer)
        {
            Passer = passer;
            Here = passer.Position + (Vector3.up * AirLockApproach.SampleHeight);
        }

        public IAirLockPasser Passer { get; }

        public Vector3 Here { get; }
    }
}
